namespace Azure.Domain;

/// <summary>One website page, bound to exactly one browser profile for its whole life.</summary>
public sealed class LiveWebsiteInstance
{
    public LiveWebsiteInstance(
        InstanceId id,
        BrowserProfileId profileId,
        Uri currentUri,
        bool isMuted = false,
        InstanceState initialState = InstanceState.Created)
    {
        if (initialState is not (InstanceState.Created or InstanceState.PausedByUser or InstanceState.Closed))
        {
            // A stored record has no controller, so it can never begin as live.
            throw new DomainException($"A page cannot begin in the {initialState} state.");
        }

        Id = id;
        ProfileId = profileId;
        CurrentUri = WebAddress.Require(currentUri);
        IsMuted = isMuted;
        State = initialState;
    }

    public InstanceId Id { get; }

    public BrowserProfileId ProfileId { get; }

    public Uri CurrentUri { get; private set; }

    public bool IsMuted { get; set; }

    public InstanceState State { get; private set; }

    public FaultReason Fault { get; private set; }

    public void TransitionTo(InstanceState next)
    {
        if (next == InstanceState.Faulted)
        {
            throw new ArgumentException("Use Fail so that the reason is recorded.", nameof(next));
        }

        Apply(next);
        Fault = FaultReason.None;
    }

    public void Fail(FaultReason reason)
    {
        if (reason == FaultReason.None)
        {
            throw new ArgumentException("A fault needs a reason.", nameof(reason));
        }

        if (State != InstanceState.Faulted)
        {
            Apply(InstanceState.Faulted);
        }

        Fault = reason;
    }

    /// <summary>Records where the page is now. Ignored for addresses that are not websites.</summary>
    public void RecordAddress(Uri uri)
    {
        if (WebAddress.IsWebsite(uri))
        {
            CurrentUri = uri;
        }
    }

    private void Apply(InstanceState next)
    {
        if (!InstanceLifecycle.CanTransition(State, next))
        {
            throw new DomainException($"A page cannot go from {State} to {next}.");
        }

        State = next;
    }
}
