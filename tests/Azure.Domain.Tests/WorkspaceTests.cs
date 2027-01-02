namespace Azure.Domain.Tests;

public sealed class WorkspaceTests
{
    private static readonly DateTimeOffset Now = new(2026, 12, 30, 0, 0, 0, TimeSpan.Zero);
    private static readonly Uri Site = new("https://social.example/");
    private readonly Workspace _workspace = Workspace.CreateNew();

    [Fact]
    public void Twenty_identities_have_twenty_profiles_and_no_running_page()
    {
        for (var i = 1; i <= 20; i++)
        {
            _workspace.AddIdentity($"Account {i}", Now);
        }

        Assert.Equal(20, _workspace.Identities.Select(i => i.ProfileId).Distinct().Count());
        Assert.Equal(20, _workspace.Profiles.Select(p => p.EngineProfileName).Distinct().Count());
        Assert.Empty(_workspace.Instances);
        Assert.Equal(0, _workspace.LiveCount);
    }

    [Fact]
    public void Two_pages_of_one_identity_share_its_profile()
    {
        var identity = _workspace.AddIdentity("Personal", Now);
        var first = _workspace.AddInstance(identity.Id, Site, Now);
        var second = _workspace.AddInstance(identity.Id, Site, Now);

        Assert.NotEqual(first.Id, second.Id);
        Assert.Equal(first.ProfileId, second.ProfileId);
    }

    [Fact]
    public void Two_accounts_on_one_site_cannot_share_an_identity()
    {
        var identity = _workspace.AddIdentity("Personal", Now);
        _workspace.BindSiteAccount(identity.Id, Site, "alice");

        Assert.Throws<DomainException>(() => _workspace.BindSiteAccount(identity.Id, new Uri(Site, "/other"), "bob"));

        var other = _workspace.AddIdentity("Work", Now);
        _workspace.BindSiteAccount(other.Id, Site, "bob");
        Assert.NotEqual(identity.ProfileId, other.ProfileId);
    }

    [Fact]
    public void One_identity_can_hold_accounts_on_several_sites()
    {
        var identity = _workspace.AddIdentity("Personal", Now);
        _workspace.BindSiteAccount(identity.Id, Site, "alice");
        _workspace.BindSiteAccount(identity.Id, new Uri("https://chat.example/"), "alice@chat");
        Assert.Equal(2, _workspace.Bindings.Count);
    }

    [Fact]
    public void Renaming_an_identity_keeps_its_profile()
    {
        var identity = _workspace.AddIdentity("Personal", Now);
        var before = _workspace.GetProfile(identity.ProfileId).EngineProfileName;
        _workspace.RenameIdentity(identity.Id, "Renamed");
        Assert.Equal(before, _workspace.GetProfile(identity.ProfileId).EngineProfileName);
    }

    [Fact]
    public void Removing_a_collection_keeps_its_pages()
    {
        var instance = AddPage();
        var collection = _workspace.AddCollection("Social");
        _workspace.AddToCollection(collection.Id, instance.Id);
        _workspace.ShowCollection(collection.Id);

        _workspace.RemoveCollection(collection.Id);

        Assert.Same(instance, _workspace.GetInstance(instance.Id));
        Assert.Null(_workspace.Layout.ActiveCollection);
    }

    [Fact]
    public void Grid_shows_the_scope_and_tabs_show_only_the_active_page()
    {
        var a = AddPage();
        var b = AddPage();
        var c = AddPage();
        Assert.Equal([a.Id, b.Id, c.Id], _workspace.VisibleInstances());

        _workspace.MoveInstance(c.Id, 0);
        Assert.Equal([c.Id, a.Id, b.Id], _workspace.VisibleInstances());

        _workspace.SetLayoutMode(LayoutMode.Tabs);
        _workspace.Activate(b.Id);
        Assert.Equal([b.Id], _workspace.VisibleInstances());

        var collection = _workspace.AddCollection("Only A");
        _workspace.AddToCollection(collection.Id, a.Id);
        _workspace.ShowCollection(collection.Id);
        Assert.Equal([a.Id], _workspace.VisibleInstances());
        Assert.Equal(b.Id, _workspace.Layout.ActiveInstance);
    }

    [Fact]
    public void Only_a_closed_page_can_be_forgotten()
    {
        var instance = AddPage();
        var collection = _workspace.AddCollection("Social");
        _workspace.AddToCollection(collection.Id, instance.Id);
        Assert.Throws<DomainException>(() => _workspace.ForgetInstance(instance.Id));

        instance.TransitionTo(InstanceState.Closing);
        instance.TransitionTo(InstanceState.Closed);
        _workspace.ForgetInstance(instance.Id);

        Assert.Empty(_workspace.Instances);
        Assert.Empty(collection.Members);
        Assert.Empty(_workspace.Layout.Order);
        Assert.Single(_workspace.Identities);
    }

    [Fact]
    public void A_page_with_an_unknown_profile_is_refused()
    {
        var stray = new LiveWebsiteInstance(InstanceId.New(), BrowserProfileId.New(), Site);
        Assert.Throws<DomainException>(() =>
            new Workspace(WorkspaceId.New(), instances: [stray], layout: new Layout(order: [stray.Id])));
    }

    private LiveWebsiteInstance AddPage() =>
        _workspace.AddInstance(_workspace.AddIdentity(Guid.NewGuid().ToString(), Now).Id, Site, Now);
}
