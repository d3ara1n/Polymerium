using System;
using System.Data.Common;
using System.Globalization;
using System.IO;
using System.Text.Json;
using System.Text.Json.Nodes;
using TridentCore.Core.Utilities;

namespace Polymerium.Avalonia.Services;

public sealed class MigrationService
{
    private const int DATABASE_FORMAT = 1;
    private const int SNAPSHOT_DATABASE_FORMAT = 1;

    private static readonly JsonMigrationHelper.Format<Configuration> ConfigurationFormat =
        new(Configuration.FORMAT, static _ => { });

    // Steps are indexed by the database's from-version.
    private static readonly Action<IFreeSql, DbTransaction>[] DatabaseSteps = [static (_, _) => { }];
    private static readonly Action<IFreeSql, DbTransaction>[] SnapshotDatabaseSteps = [MigrateSnapshotMetadata];

    public Configuration DeserializeConfiguration(string json, JsonSerializerOptions options) =>
        ConfigurationFormat.Deserialize(json, options);

    public void EnsureDatabase(IFreeSql freeSql) => EnsureDatabase(freeSql, DATABASE_FORMAT, DatabaseSteps);

    public void EnsureSnapshotDatabase(IFreeSql freeSql) =>
        EnsureDatabase(freeSql, SNAPSHOT_DATABASE_FORMAT, SnapshotDatabaseSteps);

    private static void EnsureDatabase(IFreeSql freeSql, int format, Action<IFreeSql, DbTransaction>[] steps)
    {
        if (steps.Length != format)
        {
            throw new InvalidOperationException("Every database format requires a migration step.");
        }

        freeSql.Ado.Transaction(() =>
        {
            var transaction = freeSql.Ado.TransactionCurrentThread
                           ?? throw new InvalidOperationException("Database migration requires a transaction.");
            var version = Convert.ToInt32(freeSql.Ado.CommandFluent("PRAGMA user_version")
                                               .WithTransaction(transaction)
                                               .ExecuteScalar(), CultureInfo.InvariantCulture);
            if (version < 0 || version > format)
            {
                throw new InvalidDataException($"Unsupported database format {version}; expected 0 through {format}.");
            }

            while (version < format)
            {
                steps[version](freeSql, transaction);
                version++;
                freeSql.Ado.CommandFluent($"PRAGMA user_version = {version.ToString(CultureInfo.InvariantCulture)}")
                       .WithTransaction(transaction)
                       .ExecuteNonQuery();
            }
        });
    }

    private static void MigrateSnapshotMetadata(IFreeSql freeSql, DbTransaction transaction)
    {
        var tableCount = Convert.ToInt32(freeSql.Ado.CommandFluent(
                                                   "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = 'SnapshotRecord' COLLATE NOCASE")
                                               .WithTransaction(transaction)
                                               .ExecuteScalar(), CultureInfo.InvariantCulture);
        if (tableCount == 0)
        {
            return;
        }

        // WARNING: Use raw SQL here so automatic entity schema synchronization cannot run before migration.
        var rows = freeSql.Ado.CommandFluent("SELECT Id, CAST(Metadata AS TEXT) FROM SnapshotRecord")
                          .WithTransaction(transaction)
                          .ExecuteArray();
        foreach (var row in rows)
        {
            if (row[1] is not string json || JsonNode.Parse(json) is not JsonObject metadata)
            {
                throw new InvalidDataException($"Corrupted snapshot metadata: {row[0]}");
            }

            FileFormatHelper.MigrateProfileSetup(metadata);
            freeSql.Ado.CommandFluent("UPDATE SnapshotRecord SET Metadata = @metadata WHERE Id = @id",
                        new { metadata = metadata.ToJsonString(), id = row[0] })
                   .WithTransaction(transaction)
                   .ExecuteNonQuery();
        }
    }
}
