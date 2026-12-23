using ActivityExplorer.Core.Models;

namespace ActivityExplorer.Core.Contracts;

public interface IRecapService
{
    Task<RecapArchive> OpenAsync(Guid ownerId, int? year = null, bool includeCovers = false, CancellationToken cancellationToken = default);
    Task<long> GetRevisionAsync(CancellationToken cancellationToken = default);
}
