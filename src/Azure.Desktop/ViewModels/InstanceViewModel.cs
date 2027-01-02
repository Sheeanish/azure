using System.Windows.Media;
using Azure.Application;
using Azure.Domain;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace Azure.Desktop.ViewModels;

public sealed record CollectionChoice(string Name, bool IsMember, Action Toggle);

/// <summary>What the shell shows for one page. The page itself belongs to the live-instance manager.</summary>
public sealed partial class InstanceViewModel(LiveWebsiteInstance instance, MainViewModel shell) : ObservableObject
{
    public InstanceId Id => instance.Id;

    public string Key => Id.Value.ToString("N");

    public InstanceState State => instance.State;

    public string IdentityName => shell.Workspace.GetIdentityOf(instance.ProfileId).DisplayName;

    public string Host => instance.CurrentUri.Host;

    public string Title => shell.Instances.GetView(Id)?.Title is { Length: > 0 } title ? title : Host;

    public string Label => $"{IdentityName}, {Host}, {StateText}";

    public string Tooltip => $"{Title}\n{instance.CurrentUri.Host}\nLogin: {IdentityName}";

    [ObservableProperty]
    public partial bool IsActive { get; set; }

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    public string StateText => State switch
    {
        InstanceState.Created => "Waiting to start",
        InstanceState.Starting => "Starting",
        InstanceState.Navigating => "Loading",
        InstanceState.LiveVisible => "Live",
        InstanceState.LiveBackground => "Live in the background",
        InstanceState.PausedByUser => "Paused by you",
        InstanceState.Recovering => "Recovering",
        InstanceState.Faulted => "Not working",
        InstanceState.Closing => "Closing",
        _ => "Closed",
    };

    public Brush StateBrush => (Brush)System.Windows.Application.Current.FindResource(State switch
    {
        InstanceState.LiveVisible => "LiveBrush",
        InstanceState.LiveBackground => "BackgroundLiveBrush",
        InstanceState.PausedByUser or InstanceState.Closing or InstanceState.Closed => "PausedBrush",
        InstanceState.Faulted => "FaultBrush",
        _ => "BusyBrush",
    });

    public string MuteText => instance.IsMuted ? "Unmute" : "Mute";

    public string MuteGlyph => instance.IsMuted ? "\uE74F" : "\uE767";

    public string PauseText => State == InstanceState.PausedByUser
        ? "Resume (loads the page again)"
        : "Pause (releases the page and anything typed in it)";

    public string PauseGlyph => State == InstanceState.PausedByUser ? "\uE768" : "\uE769";

    public string Notice => State switch
    {
        InstanceState.Faulted => shell.Instances.GetFaultDetail(Id) ?? "The page is not working.",
        InstanceState.PausedByUser => "Paused by you. Resuming loads the page again.",
        _ when shell.Instances.IsUnresponsive(Id) => "The page is not responding. It may recover by itself.",
        _ => "",
    };

    public bool HasNotice => Notice.Length > 0;

    public string NoticeAction => State == InstanceState.PausedByUser ? "Resume" : "Try again";

    public bool HasNoticeAction => State is InstanceState.Faulted or InstanceState.PausedByUser;

    public void Refresh() => OnPropertyChanged(string.Empty);

    public IReadOnlyList<CollectionChoice> GetCollectionChoices() =>
        [.. shell.Workspace.Collections.Select(c => new CollectionChoice(
            c.Name, c.Members.Contains(Id), () => shell.ToggleInCollection(c.Id, Id)))];

    [RelayCommand]
    private void Activate() => shell.Activate(Id);

    [RelayCommand]
    private void GoBack() => shell.Instances.GoBack(Id);

    [RelayCommand]
    private void GoForward() => shell.Instances.GoForward(Id);

    [RelayCommand]
    private void Reload() => shell.Instances.Reload(Id);

    [RelayCommand]
    private void ToggleMute() => shell.Instances.SetMuted(Id, !instance.IsMuted);

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task PauseOrResume() => shell.Guard(() =>
        State == InstanceState.PausedByUser ? shell.Instances.StartAsync(Id) : shell.Instances.PauseAsync(Id));

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task NoticeActionAsync() => shell.Guard(() =>
        State == InstanceState.PausedByUser ? shell.Instances.StartAsync(Id) : shell.Instances.RecoverAsync(Id));

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task Close() => shell.Guard(() => shell.Instances.CloseAsync(Id));

    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task Duplicate() => shell.OpenPageAsync(
        shell.Workspace.GetIdentityOf(instance.ProfileId).Id, instance.CurrentUri);

    [RelayCommand]
    private void MoveEarlier() => shell.Move(Id, -1);

    [RelayCommand]
    private void MoveLater() => shell.Move(Id, 1);
}
