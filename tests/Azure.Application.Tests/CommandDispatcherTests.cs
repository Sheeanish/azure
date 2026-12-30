using Azure.Domain;
using Microsoft.Extensions.Logging.Abstractions;

namespace Azure.Application.Tests;

public sealed class CommandDispatcherTests
{
    private readonly Workspace _workspace = Workspace.CreateNew();
    private readonly FakeBrowserRuntime _runtime = new();
    private readonly List<LiveWebsiteInstance> _pages = [];

    [Fact]
    public void Each_scope_reaches_exactly_its_live_pages() => Run(async (manager, dispatcher) =>
    {
        var collection = _workspace.AddCollection("Social");
        _workspace.AddToCollection(collection.Id, _pages[1].Id);
        _workspace.AddToCollection(collection.Id, _pages[2].Id);
        await manager.PauseAsync(_pages[2].Id);
        _workspace.Activate(_pages[3].Id);

        CommandPreview Preview(CommandTarget target) => dispatcher.Preview(BroadcastCommand.Mute, target);

        Assert.Equal([_pages[3].Id], Preview(new CommandTarget.ActiveInstance()).Recipients);
        Assert.Equal([_pages[0].Id], Preview(new CommandTarget.SelectedInstances([_pages[0].Id])).Recipients);
        Assert.Equal(
            [_pages[0].Id, _pages[1].Id, _pages[3].Id], Preview(new CommandTarget.AllLiveInstances()).Recipients);

        var inCollection = Preview(new CommandTarget.InCollection(collection.Id));
        Assert.Equal([_pages[1].Id], inCollection.Recipients);
        Assert.Equal([_pages[2].Id], inCollection.Skipped);

        Assert.Equal(DispatchOutcome.Sent, dispatcher.Dispatch(inCollection));
        Assert.Equal([_pages[1].Id], _pages.Where(p => p.IsMuted).Select(p => p.Id));
    });

    [Fact]
    public void Nothing_is_sent_when_the_targets_changed_after_the_preview() => Run(async (manager, dispatcher) =>
    {
        var preview = dispatcher.Preview(BroadcastCommand.Reload, new CommandTarget.AllLiveInstances());
        await manager.PauseAsync(_pages[0].Id);
        Assert.Equal(DispatchOutcome.RecipientsChanged, dispatcher.Dispatch(preview));
        Assert.DoesNotContain(_runtime.Created, v => v.Calls.Contains("reload"));
    });

    [Fact]
    public void Reordering_after_the_preview_does_not_change_the_targets() => Run((_, dispatcher) =>
    {
        var preview = dispatcher.Preview(
            BroadcastCommand.Mute, new CommandTarget.SelectedInstances([_pages[0].Id]));
        _workspace.MoveInstance(_pages[0].Id, 3);
        Assert.Equal(DispatchOutcome.Sent, dispatcher.Dispatch(preview));
        Assert.True(_pages[0].IsMuted);
        Assert.Single(_pages, p => p.IsMuted);
        return Task.CompletedTask;
    });

    [Fact]
    public void An_empty_target_sends_nothing() => Run((_, dispatcher) =>
    {
        var preview = dispatcher.Preview(BroadcastCommand.Reload, new CommandTarget.SelectedInstances([]));
        Assert.Equal(DispatchOutcome.NoRecipients, dispatcher.Dispatch(preview));
        return Task.CompletedTask;
    });

    [Fact]
    public void Input_cannot_be_broadcast() =>
        Assert.Equal(["Reload", "Mute", "Unmute"], Enum.GetNames<BroadcastCommand>());

    private void Run(Func<LiveInstanceManager, CommandDispatcher, Task> test) => UiThread.Run(async () =>
    {
        for (var i = 0; i < 4; i++)
        {
            var identity = _workspace.AddIdentity($"Account {i}", DateTimeOffset.UtcNow);
            _pages.Add(_workspace.AddInstance(identity.Id, new Uri("https://site.example/"), DateTimeOffset.UtcNow));
        }

        await using var manager = new LiveInstanceManager(
            _workspace, _runtime, NullLogger<LiveInstanceManager>.Instance);
        await manager.StartAllAsync();
        await test(manager, new CommandDispatcher(_workspace, manager));
    });
}
