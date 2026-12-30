using Microsoft.Data.Sqlite;

namespace Azure.Infrastructure;

public sealed record Migration(int Version, string Sql);

/// <summary>The database was written by a newer Azure. It is left untouched.</summary>
public sealed class NewerSchemaException(int found, int supported)
    : Exception($"This workspace was saved by a newer version of Azure (format {found}, this version reads up to {supported}).");

/// <summary>
/// Applies numbered migrations in order. SQLite's user_version holds the current version, and each step
/// commits together with its version number, so an interrupted upgrade continues where it stopped.
/// </summary>
public static class SchemaMigrator
{
    public static async Task MigrateAsync(
        SqliteConnection connection, IReadOnlyList<Migration> migrations, CancellationToken cancellationToken = default)
    {
        var current = await GetVersionAsync(connection, cancellationToken);
        var latest = migrations.Count == 0 ? 0 : migrations.Max(m => m.Version);
        if (current > latest)
        {
            throw new NewerSchemaException(current, latest);
        }

        foreach (var migration in migrations.Where(m => m.Version > current).OrderBy(m => m.Version))
        {
            await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);
            await using var command = connection.CreateCommand();
            command.Transaction = transaction;
            command.CommandText = $"{migration.Sql};\nPRAGMA user_version = {migration.Version};";
            await command.ExecuteNonQueryAsync(cancellationToken);
            await transaction.CommitAsync(cancellationToken);
        }
    }

    public static async Task<int> GetVersionAsync(
        SqliteConnection connection, CancellationToken cancellationToken = default)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = "PRAGMA user_version;";
        return Convert.ToInt32(await command.ExecuteScalarAsync(cancellationToken));
    }
}
