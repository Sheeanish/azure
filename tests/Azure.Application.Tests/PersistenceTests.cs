using Azure.Domain;
using Azure.Infrastructure;
using Microsoft.Data.Sqlite;

namespace Azure.Application.Tests;

public sealed class PersistenceTests : IDisposable
{
    private static readonly DateTimeOffset Now = new(2026, 12, 30, 10, 0, 0, TimeSpan.Zero);
    private readonly string _folder = Directory.CreateTempSubdirectory("azure-test-").FullName;

    private string Database => Path.Combine(_folder, "workspace.db");

    public void Dispose() => Directory.Delete(_folder, recursive: true);

    [Fact]
    public async Task A_new_database_has_no_workspace() =>
        Assert.Null(await new SqliteWorkspaceRepository(Database).LoadAsync());

    [Fact]
    public async Task The_whole_workspace_survives_a_restart()
    {
        var saved = Workspace.CreateNew();
        for (var i = 1; i <= 20; i++)
        {
            saved.AddIdentity($"Account {i}", Now);
        }

        var identity = saved.Identities[0];
        saved.BindSiteAccount(identity.Id, new Uri("https://social.example/"), "alice");
        var open = saved.AddInstance(identity.Id, new Uri("https://social.example/feed?tab=2"), Now);
        var paused = saved.AddInstance(identity.Id, new Uri("https://social.example/b"), Now);
        var closed = saved.AddInstance(saved.Identities[1].Id, new Uri("https://social.example/c"), Now);
        open.IsMuted = true;
        Move(open, InstanceState.Starting, InstanceState.Navigating, InstanceState.LiveVisible);
        Move(paused, InstanceState.Starting, InstanceState.Navigating, InstanceState.PausedByUser);
        Move(closed, InstanceState.Closing, InstanceState.Closed);
        var collection = saved.AddCollection("Social");
        saved.AddToCollection(collection.Id, paused.Id);
        saved.AddToCollection(collection.Id, open.Id);
        saved.ShowCollection(collection.Id);
        saved.SetLayoutMode(LayoutMode.Tabs);
        saved.MoveInstance(paused.Id, 0);
        saved.Activate(paused.Id);

        await new SqliteWorkspaceRepository(Database).SaveAsync(saved);
        var loaded = await new SqliteWorkspaceRepository(Database).LoadAsync();

        Assert.NotNull(loaded);
        Assert.Equal(saved.Id, loaded.Id);
        Assert.Equal(saved.Profiles, loaded.Profiles.OrderBy(p => saved.Profiles.ToList().IndexOf(p)));
        Assert.Equal(
            saved.Identities.Select(i => (i.Id, i.DisplayName, i.ProfileId, i.CreatedAt, i.LastUsedAt)),
            loaded.Identities.Select(i => (i.Id, i.DisplayName, i.ProfileId, i.CreatedAt, i.LastUsedAt)));
        Assert.Equal(saved.Bindings, loaded.Bindings);
        Assert.Equal(saved.Layout.Order, loaded.Layout.Order);
        Assert.Equal(
            (LayoutMode.Tabs, (InstanceId?)paused.Id, (CollectionId?)collection.Id),
            (loaded.Layout.Mode, loaded.Layout.ActiveInstance, loaded.Layout.ActiveCollection));
        Assert.Equal([paused.Id, open.Id], loaded.GetCollection(collection.Id).Members);
        Assert.True(loaded.GetInstance(open.Id).IsMuted);
        Assert.Equal(open.CurrentUri, loaded.GetInstance(open.Id).CurrentUri);

        // Nothing is live until a controller exists again.
        Assert.Equal(InstanceState.Created, loaded.GetInstance(open.Id).State);
        Assert.Equal(InstanceState.PausedByUser, loaded.GetInstance(paused.Id).State);
        Assert.Equal(InstanceState.Closed, loaded.GetInstance(closed.Id).State);
        Assert.Equal(0, loaded.LiveCount);
    }

    [Fact]
    public async Task Tokens_in_an_address_never_reach_the_database_file()
    {
        var workspace = Workspace.CreateNew();
        var identity = workspace.AddIdentity("A", Now);
        workspace.AddInstance(
            identity.Id, new Uri("https://u:hunter2@a.example/cb?access_token=SECRET1&page=3#id_token=SECRET2"), Now);
        await new SqliteWorkspaceRepository(Database).SaveAsync(workspace);

        var bytes = System.Text.Encoding.Latin1.GetString(await File.ReadAllBytesAsync(Database));
        Assert.Contains("https://a.example/cb?page=3", bytes);
        Assert.DoesNotContain("SECRET", bytes);
        Assert.DoesNotContain("hunter2", bytes);
    }

    [Fact]
    public async Task A_save_that_fails_keeps_the_previous_workspace()
    {
        var repository = new SqliteWorkspaceRepository(Database);
        var workspace = Workspace.CreateNew();
        workspace.AddIdentity("Kept", Now);
        await repository.SaveAsync(workspace);
        await ExecuteAsync("CREATE TRIGGER stop BEFORE INSERT ON collection BEGIN SELECT RAISE(ABORT, 'disk full'); END");

        workspace.AddIdentity("Lost", Now);
        workspace.AddCollection("C");
        await Assert.ThrowsAsync<SqliteException>(() => repository.SaveAsync(workspace));

        Assert.Equal(["Kept"], (await repository.LoadAsync())!.Identities.Select(i => i.DisplayName));
    }

    [Fact]
    public async Task Migrations_run_once_in_order_and_keep_data()
    {
        Migration[] first = [new(1, "CREATE TABLE t (a TEXT); INSERT INTO t VALUES ('kept')")];
        Migration[] both = [new(2, "ALTER TABLE t ADD COLUMN b TEXT DEFAULT 'new'"), .. first];
        await using var connection = Open();
        await SchemaMigrator.MigrateAsync(connection, first);
        await SchemaMigrator.MigrateAsync(connection, both);
        await SchemaMigrator.MigrateAsync(connection, both);

        await using var command = connection.CreateCommand();
        command.CommandText = "SELECT group_concat(a || b) FROM t";
        Assert.Equal("keptnew", await command.ExecuteScalarAsync());
        Assert.Equal(2, await SchemaMigrator.GetVersionAsync(connection));
    }

    [Fact]
    public async Task A_failed_migration_rolls_back_and_can_be_repeated()
    {
        await using var connection = Open();
        await Assert.ThrowsAsync<SqliteException>(() =>
            SchemaMigrator.MigrateAsync(connection, [new(1, "CREATE TABLE t (a TEXT); INSERT INTO missing VALUES (1)")]));
        Assert.Equal(0, await SchemaMigrator.GetVersionAsync(connection));
        await SchemaMigrator.MigrateAsync(connection, [new(1, "CREATE TABLE t (a TEXT)")]);
        Assert.Equal(1, await SchemaMigrator.GetVersionAsync(connection));
    }

    [Fact]
    public async Task A_database_from_a_newer_version_is_refused_and_left_alone()
    {
        await ExecuteAsync("PRAGMA user_version = 99");
        await Assert.ThrowsAsync<NewerSchemaException>(() => new SqliteWorkspaceRepository(Database).LoadAsync());
        await using var connection = Open();
        Assert.Equal(99, await SchemaMigrator.GetVersionAsync(connection));
    }

    private static void Move(LiveWebsiteInstance instance, params InstanceState[] states)
    {
        foreach (var state in states)
        {
            instance.TransitionTo(state);
        }
    }

    private SqliteConnection Open()
    {
        var connection = new SqliteConnection($"Data Source={Database};Pooling=False");
        connection.Open();
        return connection;
    }

    private async Task ExecuteAsync(string sql)
    {
        await using var connection = Open();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }
}
