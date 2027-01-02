namespace Azure.Domain.Tests;

public sealed class InstanceLifecycleTests
{
    [Fact]
    public void Only_the_two_live_states_count_as_live()
    {
        var live = Enum.GetValues<InstanceState>().Where(s => s.IsLive());
        Assert.Equal([InstanceState.LiveVisible, InstanceState.LiveBackground], live);
    }

    [Fact]
    public void Live_is_reachable_only_from_navigating_or_the_other_live_state()
    {
        foreach (var from in Enum.GetValues<InstanceState>())
        {
            Assert.Equal(
                from is InstanceState.Navigating or InstanceState.LiveBackground,
                InstanceLifecycle.CanTransition(from, InstanceState.LiveVisible));
            Assert.Equal(
                from is InstanceState.Navigating or InstanceState.LiveVisible,
                InstanceLifecycle.CanTransition(from, InstanceState.LiveBackground));
        }
    }

    [Fact]
    public void Every_state_except_closing_and_closed_can_begin_closing()
    {
        foreach (var from in Enum.GetValues<InstanceState>())
        {
            Assert.Equal(
                from is not (InstanceState.Closing or InstanceState.Closed),
                InstanceLifecycle.CanTransition(from, InstanceState.Closing));
        }
    }

    [Theory]
    [InlineData(InstanceState.LiveVisible)]
    [InlineData(InstanceState.LiveBackground)]
    [InlineData(InstanceState.Navigating)]
    [InlineData(InstanceState.Faulted)]
    public void A_stored_page_cannot_begin_as_running(InstanceState state) =>
        Assert.Throws<DomainException>(() => Create(state));

    [Fact]
    public void A_refused_transition_leaves_the_state_unchanged()
    {
        var page = Create();
        Assert.Throws<DomainException>(() => page.TransitionTo(InstanceState.LiveVisible));
        Assert.Equal(InstanceState.Created, page.State);
    }

    [Fact]
    public void A_fault_keeps_its_reason_until_the_page_moves_on()
    {
        var page = Create();
        page.TransitionTo(InstanceState.Starting);
        page.Fail(FaultReason.StartFailed);
        Assert.Equal((InstanceState.Faulted, FaultReason.StartFailed), (page.State, page.Fault));

        page.TransitionTo(InstanceState.Recovering);
        Assert.Equal(FaultReason.None, page.Fault);
        Assert.Throws<ArgumentException>(() => page.TransitionTo(InstanceState.Faulted));
    }

    private static LiveWebsiteInstance Create(InstanceState state = InstanceState.Created) =>
        new(InstanceId.New(), BrowserProfileId.New(), new Uri("https://site.example/"), initialState: state);
}
