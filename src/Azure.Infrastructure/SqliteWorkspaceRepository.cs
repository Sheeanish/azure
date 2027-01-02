using System.Globalization;
using Azure.Application;
using Azure.Domain;
using Microsoft.Data.Sqlite;

namespace Azure.Infrastructure;

/// <summary>Stores the whole workspace in one transaction, so a crash leaves the previous version intact.</summary>
public sealed class SqliteWorkspaceRepository(string databasePath) : IWorkspaceRepository
{
    private readonly SemaphoreSlim _gate = new(1);
    private readonly string _connectionString = new SqliteConnectionStringBuilder
    {
        DataSource = databasePath,
        ForeignKeys = true,
        Pooling = false,
    }.ToString();

    public async Task<Workspace?> LoadAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken);
        try
        {
            await using var connection = await OpenAsync(cancellationToken);
            return await ReadAsync(connection, cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    public async Task SaveAsync(Workspace workspace, CancellationToken cancellationToken = default)
    {
        // Read the model now, on the caller's thread, because the user may change it while this waits.
        var statements = Describe(workspace);
        await _gate.WaitAsync(cancellationToken);
        try
        {
            await using var connection = await OpenAsync(cancellationToken);
            await using var transaction = (SqliteTransaction)await connection.BeginTransactionAsync(cancellationToken);
            foreach (var (sql, values) in statements)
            {
                await using var command = connection.CreateCommand();
                command.Transaction = transaction;
                command.CommandText = sql;
                for (var i = 0; i < values.Length; i++)
                {
                    command.Parameters.AddWithValue($"${i + 1}", values[i] ?? DBNull.Value);
                }

                await command.ExecuteNonQueryAsync(cancellationToken);
            }

            await transaction.CommitAsync(cancellationToken);
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<SqliteConnection> OpenAsync(CancellationToken cancellationToken)
    {
        var connection = new SqliteConnection(_connectionString);
        try
        {
            await connection.OpenAsync(cancellationToken);
            await SchemaMigrator.MigrateAsync(connection, WorkspaceSchema.Migrations, cancellationToken);
            return connection;
        }
        catch
        {
            await connection.DisposeAsync();
            throw;
        }
    }

    private static List<(string Sql, object?[] Values)> Describe(Workspace workspace)
    {
        var layout = workspace.Layout;
        List<(string, object?[])> statements =
        [
            ("DELETE FROM workspace", []),
            ("DELETE FROM collection_member", []),
            ("DELETE FROM collection", []),
            ("DELETE FROM instance", []),
            ("DELETE FROM site_account_binding", []),
            ("DELETE FROM saved_identity", []),
            ("DELETE FROM browser_profile", []),
            ("INSERT INTO workspace VALUES ($1, $2, $3, $4)",
            [
                Text(workspace.Id.Value), layout.Mode.ToString(),
                layout.ActiveInstance is { } active ? Text(active.Value) : null,
                layout.ActiveCollection is { } shown ? Text(shown.Value) : null,
            ]),
        ];
        statements.AddRange(workspace.Profiles.Select(p => (
            "INSERT INTO browser_profile VALUES ($1, $2, $3)",
            new object?[] { Text(p.Id.Value), p.EngineProfileName, Text(p.CreatedAt) })));
        statements.AddRange(workspace.Identities.Select((i, position) => (
            "INSERT INTO saved_identity VALUES ($1, $2, $3, $4, $5, $6)",
            new object?[]
            {
                Text(i.Id.Value), i.DisplayName, Text(i.ProfileId.Value), Text(i.CreatedAt),
                i.LastUsedAt is { } used ? Text(used) : null, position,
            })));
        statements.AddRange(workspace.Bindings.Select(b => (
            "INSERT INTO site_account_binding VALUES ($1, $2, $3, $4)",
            new object?[] { Text(b.Id.Value), Text(b.IdentityId.Value), b.SiteOrigin, b.AccountLabel })));
        statements.AddRange(workspace.Layout.Order.Select((id, position) =>
        {
            var instance = workspace.GetInstance(id);
            return (
                "INSERT INTO instance VALUES ($1, $2, $3, $4, $5, $6)",
                new object?[]
                {
                    Text(id.Value), Text(instance.ProfileId.Value),
                    WebAddress.WithoutSecrets(instance.CurrentUri).AbsoluteUri,
                    RestoreState(instance.State), instance.IsMuted ? 1 : 0, position,
                });
        }));
        statements.AddRange(workspace.Collections.Select((c, position) => (
            "INSERT INTO collection VALUES ($1, $2, $3)",
            new object?[] { Text(c.Id.Value), c.Name, position })));
        statements.AddRange(workspace.Collections.SelectMany(c => c.Members.Select((member, position) => (
            "INSERT INTO collection_member VALUES ($1, $2, $3)",
            new object?[] { Text(c.Id.Value), Text(member.Value), position }))));
        return statements;
    }

    private static string RestoreState(InstanceState state) => state switch
    {
        InstanceState.PausedByUser => "paused",
        InstanceState.Closing or InstanceState.Closed => "closed",
        _ => "open",
    };

    private static async Task<Workspace?> ReadAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        var workspaces = await QueryAsync(
            "SELECT id, layout_mode, active_instance_id, active_collection_id FROM workspace",
            r => (
                Id: new WorkspaceId(Id(r, 0)),
                Mode: Enum.Parse<LayoutMode>(r.GetString(1)),
                Active: r.IsDBNull(2) ? (InstanceId?)null : new InstanceId(Id(r, 2)),
                Shown: r.IsDBNull(3) ? (CollectionId?)null : new CollectionId(Id(r, 3))));
        if (workspaces.Count == 0)
        {
            return null;
        }

        var profiles = await QueryAsync(
            "SELECT id, engine_profile_name, created_at FROM browser_profile",
            r => new BrowserProfile(new BrowserProfileId(Id(r, 0)), r.GetString(1), Time(r, 2)));
        var identities = await QueryAsync(
            "SELECT id, display_name, profile_id, created_at, last_used_at FROM saved_identity ORDER BY position",
            r => new SavedIdentity(
                new IdentityId(Id(r, 0)), r.GetString(1), new BrowserProfileId(Id(r, 2)), Time(r, 3),
                r.IsDBNull(4) ? null : Time(r, 4)));
        var bindings = await QueryAsync(
            "SELECT id, identity_id, site_origin, account_label FROM site_account_binding",
            r => new SiteAccountBinding(
                new SiteAccountBindingId(Id(r, 0)), new IdentityId(Id(r, 1)), r.GetString(2), r.GetString(3)));
        var instances = await QueryAsync(
            "SELECT id, profile_id, restore_uri, restore_state, is_muted FROM instance ORDER BY position",
            r => new LiveWebsiteInstance(
                new InstanceId(Id(r, 0)), new BrowserProfileId(Id(r, 1)), new Uri(r.GetString(2)), r.GetInt64(4) != 0,
                r.GetString(3) switch
                {
                    "paused" => InstanceState.PausedByUser,
                    "closed" => InstanceState.Closed,
                    _ => InstanceState.Created,
                }));
        var members = await QueryAsync(
            "SELECT collection_id, instance_id FROM collection_member ORDER BY position",
            r => (Collection: Id(r, 0), Instance: new InstanceId(Id(r, 1))));
        var collections = await QueryAsync(
            "SELECT id, name FROM collection ORDER BY position",
            r => new Collection(
                new CollectionId(Id(r, 0)), r.GetString(1),
                members.Where(m => m.Collection == Id(r, 0)).Select(m => m.Instance)));

        var saved = workspaces[0];
        return new Workspace(
            saved.Id, profiles, identities, bindings, instances, collections,
            new Layout(saved.Mode, instances.Select(i => i.Id), saved.Active, saved.Shown));

        async Task<List<T>> QueryAsync<T>(string sql, Func<SqliteDataReader, T> read)
        {
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            await using var reader = await command.ExecuteReaderAsync(cancellationToken);
            var rows = new List<T>();
            while (await reader.ReadAsync(cancellationToken))
            {
                rows.Add(read(reader));
            }

            return rows;
        }
    }

    private static string Text(Guid id) => id.ToString("D");

    private static string Text(DateTimeOffset time) =>
        time.ToUniversalTime().ToString("O", CultureInfo.InvariantCulture);

    private static Guid Id(SqliteDataReader reader, int column) => Guid.Parse(reader.GetString(column));

    private static DateTimeOffset Time(SqliteDataReader reader, int column) =>
        DateTimeOffset.Parse(reader.GetString(column), CultureInfo.InvariantCulture);
}
