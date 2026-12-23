using System.IO.Compression;
using ActivityExplorer.Core.Contracts;
using ActivityExplorer.Core.Domain;
using ActivityExplorer.Core.Models;
using ActivityExplorer.Infrastructure.Storage;

namespace ActivityExplorer.Infrastructure.Import;

public sealed class ArchiveActivityImporter(
    AppDataPaths paths,
    FitActivityImporter fit,
    XmlActivityImporter xml) : IActivityImporter
{
    private const int MaxEntries = 50_000;
    private const long MaxEntryBytes = 4L * 1024 * 1024 * 1024;
    private const long MaxExpandedBytes = 20L * 1024 * 1024 * 1024;
    private const int MaxDepth = 3;
    private static readonly HashSet<string> StravaColumns = new(StringComparer.OrdinalIgnoreCase)
    {
        "Activity ID", "Activity Name", "Activity Type", "Activity Description", "Activity Gear", "Filename"
    };

    public string Name => "Garmin/Strava archive";

    public bool CanImport(string path)
    {
        var extension = Path.GetExtension(path);
        return extension.Equals(".zip", StringComparison.OrdinalIgnoreCase)
            || extension.Equals(".gz", StringComparison.OrdinalIgnoreCase);
    }

    public async Task<IReadOnlyList<ImportCandidate>> ReadAsync(
        string path,
        SourceKind sourceKind,
        CancellationToken cancellationToken = default) =>
        (await ReadWithDiagnosticsAsync(path, sourceKind, cancellationToken)).Candidates;

    internal async Task<(IReadOnlyList<ImportCandidate> Candidates, ImporterDiagnostics Diagnostics)> ReadWithDiagnosticsAsync(
        string path, SourceKind sourceKind, CancellationToken cancellationToken = default)
    {
        var candidates = new List<ImportCandidate>();
        var plan = await OpenAsync(path, sourceKind, recoverableExtraction: false, cancellationToken);
        try
        {
            var diagnostics = await plan.VisitAsync(candidates.Add, cancellationToken);
            // Bulk readers retain usable candidate file paths under the input's staging directory.
            return (candidates, diagnostics);
        }
        catch
        {
            plan.Dispose();
            throw;
        }
    }

    public async Task<ImporterDiagnostics> VisitAsync(string path, SourceKind sourceKind, Action<ImportCandidate> visit,
        bool recoverableExtraction = false, CancellationToken cancellationToken = default)
    {
        using var plan = await OpenAsync(path, sourceKind, recoverableExtraction, cancellationToken);
        return await plan.VisitAsync(visit, cancellationToken);
    }

    internal async Task<ArchiveImportPlan> OpenAsync(string path, SourceKind sourceKind, bool recoverableExtraction,
        CancellationToken cancellationToken)
    {
        paths.EnsureCreated();
        var extractionRoot = recoverableExtraction
            ? ManagedStagingDirectory.Create(paths.StagingPath)
            : Path.Combine(Path.GetDirectoryName(path) ?? paths.StagingPath, $"expanded-{Guid.NewGuid():N}");
        Directory.CreateDirectory(extractionRoot);

        try
        {
            var state = new ExtractionState();
            await ExpandAsync(path, extractionRoot, Path.GetFileName(path), 0, state, cancellationToken);
            return CreatePlan(CleanupExtraction, sourceKind, state, cancellationToken);
        }
        catch
        {
            CleanupExtraction();
            throw;
        }

        void CleanupExtraction()
        {
            if (!recoverableExtraction) { TryDeleteDirectory(extractionRoot); return; }
            try { ManagedStagingDirectory.DeleteOwned(paths.StagingPath, extractionRoot); }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or InvalidDataException)
            {
                // The startup sweep can retry while ownership and protection remain recorded.
            }
        }
    }

    private ArchiveImportPlan CreatePlan(Action cleanup, SourceKind sourceKind, ExtractionState state,
        CancellationToken cancellationToken)
    {
        var metadata = sourceKind == SourceKind.StravaArchive
            ? ReadStravaMetadata(state.Files, cancellationToken)
            : StravaMetadata.Empty;

        var supportedFiles = state.Files
            .Where(candidate => fit.CanImport(candidate.PhysicalPath) || xml.CanImport(candidate.PhysicalPath))
            .ToArray();
        var hasGarminLayout = sourceKind == SourceKind.GarminArchive &&
            supportedFiles.Any(candidate => IsGarminUploadedFile(candidate.LogicalPath));
        var hasStravaLayout = sourceKind == SourceKind.StravaArchive && metadata.HasActivitiesCsv;
        var activityFiles = sourceKind switch
        {
            SourceKind.GarminArchive when hasGarminLayout =>
                supportedFiles.Where(candidate => IsGarminUploadedFile(candidate.LogicalPath)).ToArray(),
            SourceKind.StravaArchive when hasStravaLayout =>
                supportedFiles.Where(metadata.IsActivityFile).ToArray(),
            _ => supportedFiles
        };
        var unsupported = hasGarminLayout
            ? state.Files.Count(file => IsGarminUploadedFile(file.LogicalPath) &&
                !fit.CanImport(file.PhysicalPath) && !xml.CanImport(file.PhysicalPath))
            : hasStravaLayout
                ? state.Files.Count(file => metadata.IsActivityFile(file) &&
                    !fit.CanImport(file.PhysicalPath) && !xml.CanImport(file.PhysicalPath))
                : 0;
        if (activityFiles.Length == 0 && unsupported == 0 && state.CorruptEntries == 0) unsupported = 1;
        return new ArchiveImportPlan(cleanup, sourceKind, fit, metadata, activityFiles, unsupported, state.CorruptEntries);
    }

    internal sealed class ArchiveImportPlan(Action cleanup, SourceKind sourceKind, FitActivityImporter fit,
        StravaMetadata metadata, IReadOnlyList<ExtractedFile> activityFiles, int unsupported, int corrupt) : IDisposable
    {
        private bool HasMetadataWarning => metadata.AmbiguousColumns.Count > 0;
        public int EntryCount => activityFiles.Count;
        public int FilesDiscovered => EntryCount + unsupported + corrupt;
        public int DiscoveryUnsupported => unsupported;
        public int DiscoveryWarnings => corrupt + (HasMetadataWarning ? 1 : 0);

        public async Task<ArchiveEntry> ReadEntryAsync(int index, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            var file = activityFiles[index];
            try
            {
                var meta = metadata.Find(file);
                var candidates = fit.CanImport(file.PhysicalPath)
                    ? await fit.ReadAsync(file.PhysicalPath, sourceKind, cancellationToken)
                    : await XmlActivityImporter.ReadAsync(file.PhysicalPath, sourceKind,
                        meta is null ? null : Value(meta, "Activity Type"), cancellationToken);
                var candidate = candidates.Single() with { OriginalName = ArchiveFileName(file.LogicalPath) };
                var enriched = meta is null ? candidate : Enrich(candidate, meta);
                var provider = sourceKind switch
                {
                    SourceKind.GarminArchive => SourceProvider.Garmin,
                    SourceKind.StravaArchive => SourceProvider.Strava,
                    _ => enriched.Provider
                };
                return new(enriched with { Provider = provider, AcquisitionMethod = AcquisitionMethod.AccountExport }, 0, 0);
            }
            catch (UnsupportedActivityException)
            {
                return new(null, 1, 0);
            }
            catch (Exception exception) when (exception is InvalidDataException or System.Xml.XmlException)
            {
                return new(null, 0, 1);
            }
        }

        public async Task<ImporterDiagnostics> VisitAsync(Action<ImportCandidate> visit, CancellationToken cancellationToken)
        {
            var skipped = DiscoveryUnsupported;
            var warnings = DiscoveryWarnings;
            for (var index = 0; index < EntryCount; index++)
            {
                var entry = await ReadEntryAsync(index, cancellationToken);
                skipped += entry.Unsupported;
                warnings += entry.Warnings;
                if (entry.Candidate is { } candidate) visit(candidate);
            }
            return Diagnostics(skipped, warnings);
        }

        public ImporterDiagnostics Diagnostics(int skipped, int warnings)
        {
            var corruptCount = warnings - (HasMetadataWarning ? 1 : 0);
            var messages = new List<string>();
            if (skipped > 0) messages.Add($"Skipped {skipped} unsupported or unrecognized archive entr{(skipped == 1 ? "y" : "ies")}.");
            if (corruptCount > 0) messages.Add($"Skipped {corruptCount} corrupt activity file{(corruptCount == 1 ? string.Empty : "s")}.");
            if (HasMetadataWarning)
                messages.Add($"Ignored ambiguous activities.csv columns ({string.Join(", ", metadata.AmbiguousColumns)}) because their headers repeat.");
            return new(skipped, warnings, messages.Count == 0 ? null : string.Join(" ", messages));
        }

        public void Dispose() => cleanup();
    }

    internal sealed record ArchiveEntry(ImportCandidate? Candidate, int Unsupported, int Warnings);

    private static async Task ExpandAsync(
        string archivePath,
        string destination,
        string logicalArchivePath,
        int depth,
        ExtractionState state,
        CancellationToken cancellationToken)
    {
        if (depth > MaxDepth)
        {
            throw new UnsafeArchiveException($"Archive nesting exceeds the supported depth of {MaxDepth}.");
        }

        var extension = Path.GetExtension(archivePath);
        if (extension.Equals(".gz", StringComparison.OrdinalIgnoreCase))
        {
            var outputName = Path.GetFileNameWithoutExtension(archivePath);
            var output = SafePath(destination, outputName);
            Directory.CreateDirectory(destination);
            await using (var input = new FileStream(archivePath, FileMode.Open, FileAccess.Read, FileShare.Read, 128 * 1024, true))
            await using (var gzip = new GZipStream(input, CompressionMode.Decompress))
            await using (var target = new FileStream(output, FileMode.CreateNew, FileAccess.Write, FileShare.None, 128 * 1024, true))
            {
                await CopyLimitedAsync(gzip, target, state, cancellationToken);
            }

            var logicalOutputPath = RemoveGzipSuffix(NormalizeArchivePath(logicalArchivePath));
            if (Path.GetExtension(output).Equals(".zip", StringComparison.OrdinalIgnoreCase))
            {
                await ExpandAsync(
                    output,
                    Path.Combine(Path.GetDirectoryName(output)!, $"nested-{Guid.NewGuid():N}"),
                    logicalOutputPath,
                    depth + 1,
                    state,
                    cancellationToken);
            }
            else
            {
                state.Files.Add(new ExtractedFile(
                    output,
                    logicalOutputPath,
                    NormalizeArchivePath(logicalArchivePath)));
            }

            return;
        }

        var logicalDirectory = ArchiveDirectoryName(NormalizeArchivePath(logicalArchivePath));
        using var archive = ZipFile.OpenRead(archivePath);
        foreach (var entry in archive.Entries)
        {
            cancellationToken.ThrowIfCancellationRequested();
            state.EntryCount++;
            if (state.EntryCount > MaxEntries)
            {
                throw new UnsafeArchiveException($"Archive contains more than {MaxEntries:N0} entries.");
            }

            if (((entry.ExternalAttributes >> 16) & 0xF000) == 0xA000)
            {
                throw new UnsafeArchiveException("Archive contains a symbolic link.");
            }

            if (entry.Length > MaxEntryBytes)
            {
                throw new UnsafeArchiveException("Archive contains an oversized entry.");
            }

            var normalizedEntryPath = NormalizeArchivePath(entry.FullName);
            var logicalEntryPath = CombineArchivePath(logicalDirectory, normalizedEntryPath);
            var output = SafePath(destination, entry.FullName);
            if (string.IsNullOrEmpty(entry.Name))
            {
                Directory.CreateDirectory(output);
                continue;
            }

            var fileCheckpoint = state.Files.Count;
            string? nestedDestination = null;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(output)!);
                await using (var input = entry.Open())
                await using (var target = new FileStream(output, FileMode.CreateNew, FileAccess.Write, FileShare.None, 128 * 1024, true))
                {
                    await CopyLimitedAsync(input, target, state, cancellationToken);
                }

                var nestedExtension = Path.GetExtension(output);
                if (nestedExtension.Equals(".zip", StringComparison.OrdinalIgnoreCase)
                    || nestedExtension.Equals(".gz", StringComparison.OrdinalIgnoreCase))
                {
                    nestedDestination = Path.Combine(Path.GetDirectoryName(output)!, $"nested-{Guid.NewGuid():N}");
                    Directory.CreateDirectory(nestedDestination);
                    await ExpandAsync(
                        output,
                        nestedDestination,
                        logicalEntryPath,
                        depth + 1,
                        state,
                        cancellationToken);
                }
                else
                {
                    state.Files.Add(new ExtractedFile(output, logicalEntryPath, logicalEntryPath));
                }
            }
            catch (InvalidDataException)
            {
                state.CorruptEntries++;
                if (state.Files.Count > fileCheckpoint)
                {
                    state.Files.RemoveRange(fileCheckpoint, state.Files.Count - fileCheckpoint);
                }

                TryDeleteDirectory(nestedDestination);
                TryDeleteFile(output);
            }
        }
    }

    private static async Task CopyLimitedAsync(Stream source, Stream destination, ExtractionState state, CancellationToken cancellationToken)
    {
        var buffer = state.CopyBuffer;
        while (true)
        {
            var read = await source.ReadAsync(buffer, cancellationToken);
            if (read == 0) break;
            state.ExpandedBytes += read;
            if (state.ExpandedBytes > MaxExpandedBytes)
            {
                throw new UnsafeArchiveException("Archive expands beyond the configured safety limit.");
            }

            await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
        }
    }

    private static string SafePath(string root, string relative)
    {
        var rootFull = Path.GetFullPath(root);
        var candidate = Path.GetFullPath(Path.Combine(rootFull, relative.Replace('/', Path.DirectorySeparatorChar)));
        if (!candidate.StartsWith(rootFull + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
        {
            throw new UnsafeArchiveException("Archive entry escapes the staging directory.");
        }

        return candidate;
    }

    private static StravaMetadata ReadStravaMetadata(IReadOnlyList<ExtractedFile> files, CancellationToken cancellationToken)
    {
        var csv = files
            .Where(file => ArchiveFileName(file.LogicalPath).Equals("activities.csv", StringComparison.OrdinalIgnoreCase))
            .OrderBy(file => file.LogicalPath.Equals("activities.csv", StringComparison.OrdinalIgnoreCase) ? 0 : 1)
            .FirstOrDefault();
        if (csv is null)
        {
            return StravaMetadata.Empty;
        }

        var (rows, ambiguousColumns) = CsvTable.Read(csv.PhysicalPath, StravaColumns, cancellationToken);
        var result = new StravaMetadata(ArchiveDirectoryName(csv.LogicalPath)) { AmbiguousColumns = ambiguousColumns };
        foreach (var row in rows)
        {
            var filename = Value(row, "Filename");
            if (!string.IsNullOrWhiteSpace(filename))
            {
                result.Add(filename, row);
            }
        }

        return result;
    }

    private static ImportCandidate Enrich(ImportCandidate candidate, IReadOnlyDictionary<string, string> metadata)
    {
        var source = candidate.Parsed;
        var sport = ParseSport(Value(metadata, "Activity Type")) ?? source.Sport;
        var isIndoor = ParseIndoor(Value(metadata, "Activity Type")) ?? source.IsIndoor;
        var title = Value(metadata, "Activity Name");
        var description = Value(metadata, "Activity Description");
        var externalId = Value(metadata, "Activity ID");

        var parsed = new ParsedActivity
        {
            Sport = sport,
            IsIndoor = isIndoor,
            Title = string.IsNullOrWhiteSpace(title) ? source.Title : title,
            Description = string.IsNullOrWhiteSpace(description) ? source.Description : description,
            DeviceName = source.DeviceName,
            GearName = Value(metadata, "Activity Gear") ?? source.GearName,
            ExternalId = string.IsNullOrWhiteSpace(externalId) ? source.ExternalId : externalId,
            StartTimeUtc = source.StartTimeUtc,
            OriginalUtcOffset = source.OriginalUtcOffset,
            DistanceMeters = source.DistanceMeters,
            MovingTimeSeconds = source.MovingTimeSeconds,
            TimerTimeSeconds = source.TimerTimeSeconds,
            MovingTimeSource = source.MovingTimeSource,
            ElapsedTimeSeconds = source.ElapsedTimeSeconds,
            ElevationGainMeters = source.ElevationGainMeters,
            ElevationLossMeters = source.ElevationLossMeters,
            MinElevationMeters = source.MinElevationMeters,
            MaxElevationMeters = source.MaxElevationMeters,
            Calories = source.Calories,
            RestingCalories = source.RestingCalories,
            ActiveCalories = source.ActiveCalories,
            AverageSpeedMetersPerSecond = source.AverageSpeedMetersPerSecond,
            MaxSpeedMetersPerSecond = source.MaxSpeedMetersPerSecond,
            AverageHeartRate = source.AverageHeartRate,
            MaxHeartRate = source.MaxHeartRate,
            AverageCadence = source.AverageCadence,
            MaxCadence = source.MaxCadence,
            PedalRevolutions = source.PedalRevolutions,
            AveragePowerWatts = source.AveragePowerWatts,
            MaxPowerWatts = source.MaxPowerWatts,
            NormalizedPowerWatts = source.NormalizedPowerWatts,
            Kilojoules = source.Kilojoules,
            AverageTemperatureCelsius = source.AverageTemperatureCelsius,
            MinTemperatureCelsius = source.MinTemperatureCelsius,
            MaxTemperatureCelsius = source.MaxTemperatureCelsius,
            AverageRespirationRate = source.AverageRespirationRate,
            MinRespirationRate = source.MinRespirationRate,
            MaxRespirationRate = source.MaxRespirationRate,
            AerobicTrainingEffect = source.AerobicTrainingEffect,
            AnaerobicTrainingEffect = source.AnaerobicTrainingEffect,
            TrainingLoad = source.TrainingLoad,
            Metrics = source.Metrics,

            Points = source.Points,
            Laps = source.Laps
        };

        return candidate with { Parsed = parsed, ExternalId = parsed.ExternalId };
    }

    private static bool IsGarminUploadedFile(string path)
    {
        var normalized = path.Replace('\\', '/').Replace('_', '-').Replace(' ', '-').ToLowerInvariant();
        return normalized.Contains("connect-fitness-uploaded-files", StringComparison.Ordinal) ||
               normalized.Contains("connect-uploaded-files", StringComparison.Ordinal);
    }

    private static SportKind? ParseSport(string? value)
    {
        var normalized = value?.ToLowerInvariant();
        if (normalized?.Contains("ride") == true || normalized?.Contains("cycl") == true) return SportKind.Cycling;
        if (normalized?.Contains("run") == true) return SportKind.Running;
        if (normalized?.Contains("walk") == true || normalized?.Contains("hik") == true) return SportKind.Walking;
        if (RowingLabels.IsRowing(value)) return SportKind.Rowing;
        return null;
    }

    private static bool? ParseIndoor(string? value)
    {
        var normalized = value?.Trim().ToLowerInvariant();
        if (string.IsNullOrWhiteSpace(normalized)) return null;
        if (normalized.Contains("indoor", StringComparison.Ordinal) ||
            normalized.Contains("virtual", StringComparison.Ordinal) ||
            normalized.Contains("treadmill", StringComparison.Ordinal) ||
            normalized.Contains("trainer", StringComparison.Ordinal) ||
            normalized.Contains("spin", StringComparison.Ordinal)) return true;
        return normalized.Contains("outdoor", StringComparison.Ordinal) ? false : null;
    }

    private static string? Value(IReadOnlyDictionary<string, string> row, string key) =>
        row.TryGetValue(key, out var value) && !string.IsNullOrWhiteSpace(value) ? value : null;

    private static string NormalizeArchivePath(string path) =>
        string.Join('/', path.Trim().Replace('\\', '/').Split('/', StringSplitOptions.RemoveEmptyEntries)
            .Where(segment => segment != "."));

    private static string RemoveGzipSuffix(string path) =>
        path.EndsWith(".gz", StringComparison.OrdinalIgnoreCase) ? path[..^3] : path;

    private static string ArchiveFileName(string path)
    {
        var normalized = NormalizeArchivePath(path);
        var separator = normalized.LastIndexOf('/');
        return separator < 0 ? normalized : normalized[(separator + 1)..];
    }

    private static string ArchiveDirectoryName(string path)
    {
        var normalized = NormalizeArchivePath(path);
        var separator = normalized.LastIndexOf('/');
        return separator < 0 ? string.Empty : normalized[..separator];
    }

    private static string CombineArchivePath(string left, string right) =>
        string.IsNullOrEmpty(left)
            ? NormalizeArchivePath(right)
            : $"{NormalizeArchivePath(left)}/{NormalizeArchivePath(right)}";

    private static void TryDeleteFile(string path)
    {
        try
        {
            if (File.Exists(path)) File.Delete(path);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private static void TryDeleteDirectory(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return;
        try
        {
            if (Directory.Exists(path)) Directory.Delete(path, recursive: true);
        }
        catch (IOException)
        {
        }
        catch (UnauthorizedAccessException)
        {
        }
    }

    private sealed class ExtractionState
    {
        // Entries expand sequentially, including nested archives. Concurrent imports own separate buffers.
        public byte[] CopyBuffer { get; } = new byte[128 * 1024];
        public int EntryCount { get; set; }
        public long ExpandedBytes { get; set; }
        public int CorruptEntries { get; set; }
        public List<ExtractedFile> Files { get; } = [];
    }

    internal sealed record ExtractedFile(string PhysicalPath, string LogicalPath, string SourcePath);

    internal sealed class StravaMetadata
    {
        private readonly Dictionary<string, List<IReadOnlyDictionary<string, string>>> _byPath =
            new(StringComparer.OrdinalIgnoreCase);
        private readonly Dictionary<string, List<IReadOnlyDictionary<string, string>>> _byName =
            new(StringComparer.OrdinalIgnoreCase);

        public static StravaMetadata Empty { get; } = new(string.Empty, hasActivitiesCsv: false);

        public StravaMetadata(string rootPath) : this(rootPath, hasActivitiesCsv: true)
        {
        }

        private StravaMetadata(string rootPath, bool hasActivitiesCsv)
        {
            RootPath = rootPath;
            HasActivitiesCsv = hasActivitiesCsv;
        }

        public string RootPath { get; }
        public bool HasActivitiesCsv { get; }
        public IReadOnlyList<string> AmbiguousColumns { get; init; } = [];

        public void Add(string filename, IReadOnlyDictionary<string, string> row)
        {
            var normalized = NormalizeArchivePath(filename);
            AddAlias(_byPath, normalized, row);
            AddAlias(_byName, ArchiveFileName(normalized), row);
            if (normalized.EndsWith(".gz", StringComparison.OrdinalIgnoreCase))
            {
                var decompressed = RemoveGzipSuffix(normalized);
                AddAlias(_byPath, decompressed, row);
                AddAlias(_byName, ArchiveFileName(decompressed), row);
            }
        }

        public bool IsActivityFile(ExtractedFile file)
        {
            if (!HasActivitiesCsv) return false;
            var relative = RelativeToRoot(file.LogicalPath);
            return relative.StartsWith("activities/", StringComparison.OrdinalIgnoreCase);
        }

        public IReadOnlyDictionary<string, string>? Find(ExtractedFile file)
        {
            if (!HasActivitiesCsv) return null;
            foreach (var path in new[]
                     {
                         RelativeToRoot(file.SourcePath),
                         RelativeToRoot(file.LogicalPath)
                     }.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (_byPath.TryGetValue(path, out var rows)) return rows.Count == 1 ? rows[0] : null;
            }

            foreach (var name in new[]
                     {
                         ArchiveFileName(file.SourcePath),
                         ArchiveFileName(file.LogicalPath)
                     }.Distinct(StringComparer.OrdinalIgnoreCase))
            {
                if (_byName.TryGetValue(name, out var rows)) return rows.Count == 1 ? rows[0] : null;
            }

            return null;
        }

        private string RelativeToRoot(string path)
        {
            var normalized = NormalizeArchivePath(path);
            if (string.IsNullOrEmpty(RootPath)) return normalized;
            var prefix = RootPath + "/";
            return normalized.StartsWith(prefix, StringComparison.OrdinalIgnoreCase)
                ? normalized[prefix.Length..]
                : normalized;
        }

        private static void AddAlias(
            IDictionary<string, List<IReadOnlyDictionary<string, string>>> index,
            string alias,
            IReadOnlyDictionary<string, string> row)
        {
            if (!index.TryGetValue(alias, out var rows))
            {
                rows = [];
                index[alias] = rows;
            }

            rows.Add(row);
        }
    }
}
