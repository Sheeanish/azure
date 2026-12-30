using Azure.Domain;

namespace Azure.Application;

/// <summary>
/// Everything that can be sent to several pages at once. Keyboard and mouse input is absent on purpose:
/// it stays impossible until a dedicated security design is approved.
/// </summary>
public enum BroadcastCommand
{
    Reload,
    Mute,
    Unmute,
}

public abstract record CommandTarget
{
    private CommandTarget()
    {
    }

    public sealed record ActiveInstance : CommandTarget;

    public sealed record SelectedInstances(IReadOnlyCollection<InstanceId> Ids) : CommandTarget;

    public sealed record InCollection(CollectionId Id) : CommandTarget;

    public sealed record AllLiveInstances : CommandTarget;
}

/// <summary>Exactly which pages a command will reach, fixed at the moment it was shown.</summary>
/// <param name="Skipped">Pages in the chosen scope that are not live, so the command will not reach them.</param>
public sealed record CommandPreview(
    BroadcastCommand Command,
    CommandTarget Target,
    IReadOnlyList<InstanceId> Recipients,
    IReadOnlyList<InstanceId> Skipped);

public enum DispatchOutcome
{
    Sent,
    NoRecipients,

    /// <summary>The live pages in scope changed after the preview. Nothing was sent.</summary>
    RecipientsChanged,
}

public sealed class CommandDispatcher(Workspace workspace, LiveInstanceManager instances)
{
    public CommandPreview Preview(BroadcastCommand command, CommandTarget target)
    {
        var scope = Resolve(target);
        return new CommandPreview(
            command,
            target,
            [.. scope.Where(i => i.State.IsLive()).Select(i => i.Id)],
            [.. scope.Where(i => !i.State.IsLive() && i.State != InstanceState.Closed).Select(i => i.Id)]);
    }

    /// <summary>Sends the command only when the preview the user saw still describes the target.</summary>
    public DispatchOutcome Dispatch(CommandPreview preview)
    {
        var current = Preview(preview.Command, preview.Target);
        if (!current.Recipients.ToHashSet().SetEquals(preview.Recipients))
        {
            return DispatchOutcome.RecipientsChanged;
        }

        if (preview.Recipients.Count == 0)
        {
            return DispatchOutcome.NoRecipients;
        }

        foreach (var id in preview.Recipients)
        {
            switch (preview.Command)
            {
                case BroadcastCommand.Reload:
                    instances.Reload(id);
                    break;
                case BroadcastCommand.Mute:
                    instances.SetMuted(id, true);
                    break;
                case BroadcastCommand.Unmute:
                    instances.SetMuted(id, false);
                    break;
                default:
                    throw new ArgumentOutOfRangeException(nameof(preview), preview.Command, "Unknown command.");
            }
        }

        return DispatchOutcome.Sent;
    }

    private IEnumerable<LiveWebsiteInstance> Resolve(CommandTarget target)
    {
        IEnumerable<InstanceId> ids = target switch
        {
            CommandTarget.ActiveInstance => workspace.Layout.ActiveInstance is { } active ? [active] : [],
            CommandTarget.SelectedInstances selected => selected.Ids,
            CommandTarget.InCollection collection => workspace.GetCollection(collection.Id).Members,
            CommandTarget.AllLiveInstances => workspace.Instances.Where(i => i.State.IsLive()).Select(i => i.Id),
            _ => throw new ArgumentOutOfRangeException(nameof(target)),
        };
        var wanted = ids.ToHashSet();
        return workspace.Instances.Where(i => wanted.Contains(i.Id)).ToList();
    }
}
