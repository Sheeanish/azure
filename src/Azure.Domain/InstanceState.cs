namespace Azure.Domain;

public enum InstanceState
{
    Created,
    Starting,
    Navigating,
    LiveVisible,
    LiveBackground,
    PausedByUser,
    Recovering,
    Faulted,
    Closing,
    Closed,
}

public enum FaultReason
{
    None,
    StartFailed,
    NavigationFailed,
    NavigationTimedOut,
    PageProcessExited,
    BrowserProcessExited,
}

public static class InstanceLifecycle
{
    private static readonly Dictionary<InstanceState, InstanceState[]> Allowed = new()
    {
        [InstanceState.Created] = [InstanceState.Starting, InstanceState.Closing],
        [InstanceState.Starting] = [InstanceState.Navigating, InstanceState.Faulted, InstanceState.Closing],
        [InstanceState.Navigating] =
        [
            InstanceState.LiveVisible, InstanceState.LiveBackground, InstanceState.PausedByUser,
            InstanceState.Faulted, InstanceState.Closing,
        ],
        [InstanceState.LiveVisible] =
        [
            InstanceState.LiveBackground, InstanceState.Navigating, InstanceState.PausedByUser,
            InstanceState.Faulted, InstanceState.Closing,
        ],
        [InstanceState.LiveBackground] =
        [
            InstanceState.LiveVisible, InstanceState.Navigating, InstanceState.PausedByUser,
            InstanceState.Faulted, InstanceState.Closing,
        ],
        [InstanceState.PausedByUser] = [InstanceState.Starting, InstanceState.Closing],
        [InstanceState.Recovering] =
            [InstanceState.Starting, InstanceState.Navigating, InstanceState.Faulted, InstanceState.Closing],
        // Navigating: a page whose controller survived may load something else, for example when a
        // site's own error or challenge page redirects.
        [InstanceState.Faulted] =
        [
            InstanceState.Recovering, InstanceState.Navigating, InstanceState.PausedByUser, InstanceState.Closing,
        ],
        [InstanceState.Closing] = [InstanceState.Closed],
        // Restoring keeps the ID, and with it collection membership, but always starts a new page.
        [InstanceState.Closed] = [InstanceState.Created],
    };

    /// <summary>Only a resident page that reached its readiness signal counts.</summary>
    public static bool IsLive(this InstanceState state) =>
        state is InstanceState.LiveVisible or InstanceState.LiveBackground;

    public static bool CanTransition(InstanceState from, InstanceState to) => Allowed[from].Contains(to);
}
