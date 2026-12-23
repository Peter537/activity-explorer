using Microsoft.EntityFrameworkCore;

namespace ActivityExplorer.Infrastructure.Storage;

// A disposable story plan must never be a dependency of an activity write. Keep
// the source version on Activities and reconstruct display paths only when viewed.
internal static class RecapStorage
{
    internal static async Task InitializeAsync(ExplorerDbContext db, CancellationToken token)
    {
        await using var tx = await db.Database.BeginTransactionAsync(token);
        await db.Database.ExecuteSqlRawAsync("""
            DROP TRIGGER IF EXISTS "Recap_ForgetRemovedTrack";
            DROP TRIGGER IF EXISTS "Recap_ForgetEditedTrack";
            DROP TRIGGER IF EXISTS "Recap_GeometryInserted";
            DROP TRIGGER IF EXISTS "Recap_GeometryChanged";
            """, token);
        var version = await db.Database.SqlQueryRaw<int>("""
            SELECT COUNT(*) AS Value FROM pragma_table_info('Activities') WHERE name = 'RecapGeometryVersion'
            """).SingleAsync(token);
        if (version == 0)
            await db.Database.ExecuteSqlRawAsync("ALTER TABLE Activities ADD COLUMN RecapGeometryVersion TEXT", token);
        // Earlier plans contained recognizable paths. The new format contains
        // only indexes. A fresh token on insert also covers a reused activity ID.
        await db.Database.ExecuteSqlRawAsync("""
            DROP TABLE IF EXISTS "RecapGeometryVersions";
            CREATE INDEX IF NOT EXISTS "IX_Activities_RecapGeometryVersion"
              ON Activities (OwnerId, Id, RecapGeometryVersion) WHERE RecapGeometryVersion IS NOT NULL;
            CREATE TRIGGER IF NOT EXISTS "Recap_SourceGeometryInserted" AFTER INSERT ON "Activities"
            WHEN NEW."GeometryWkb" IS NOT NULL BEGIN
                UPDATE Activities SET RecapGeometryVersion = hex(randomblob(16)) WHERE Id = NEW.Id;
            END;
            CREATE TRIGGER IF NOT EXISTS "Recap_SourceGeometryChanged" AFTER UPDATE OF "GeometryWkb" ON "Activities"
            WHEN OLD."GeometryWkb" IS NOT NEW."GeometryWkb" BEGIN
                UPDATE Activities SET RecapGeometryVersion = hex(randomblob(16)) WHERE Id = NEW.Id;
            END;
            """, token);
        await EnsureTableAsync(db, token);
        await tx.CommitAsync(token);
    }

    internal static async Task RepairAsync(ExplorerDbContext db, CancellationToken token)
    {
        await using var tx = await db.Database.BeginTransactionAsync(token);
        await EnsureTableAsync(db, token);
        await tx.CommitAsync(token);
    }

    private static async Task EnsureTableAsync(ExplorerDbContext db, CancellationToken token)
    {
        // Check under the writer lock. Another reader may already have repaired it.
        var valid = await db.Database.SqlQueryRaw<int>("""
            SELECT CASE WHEN (SELECT count(*) FROM pragma_table_info('YearlyRecaps')) = 6
              AND EXISTS (SELECT 1 FROM pragma_foreign_key_list('YearlyRecaps')
                          WHERE "from"='OwnerId' AND "table"='Owners' AND "to"='Id' AND on_delete='CASCADE')
              THEN count(*) ELSE 0 END AS Value FROM pragma_table_info('YearlyRecaps')
            WHERE ("notnull" = 1 AND (
              (name = 'OwnerId' AND type = 'TEXT' AND pk = 1) OR
              (name = 'Year' AND type = 'INTEGER' AND pk = 2) OR
              (name IN ('Fingerprint','Plan','Checksum') AND type = 'TEXT' AND pk = 0) OR
              (name = 'Format' AND type = 'INTEGER' AND pk = 0 AND dflt_value = '2')))
            """).SingleAsync(token);
        if (valid == 6) return;
        await db.Database.ExecuteSqlRawAsync("""
            DROP TABLE IF EXISTS "YearlyRecaps";
            CREATE TABLE "YearlyRecaps" (
                "OwnerId" TEXT NOT NULL REFERENCES "Owners" ("Id") ON DELETE CASCADE,
                "Year" INTEGER NOT NULL, "Fingerprint" TEXT NOT NULL,
                "Plan" TEXT NOT NULL, "Checksum" TEXT NOT NULL, "Format" INTEGER NOT NULL DEFAULT 2,
                PRIMARY KEY ("OwnerId", "Year"));
            """, token);
    }
}
