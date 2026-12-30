# Implementation guide

How the foundation puts the [overview](overview.md) and the [runtime instance model](runtime-instance-model.md)
into code. Those two documents still define what Azure must do.

## Projects

```mermaid
flowchart TD
    Desktop[Azure.Desktop<br>WPF shell] --> Application
    Desktop --> Infrastructure[Azure.Infrastructure<br>SQLite, logs]
    Desktop --> WebView2[Azure.Browser.WebView2<br>engine adapter]
    Infrastructure --> Application[Azure.Application<br>live instances, commands]
    Application --> Domain[Azure.Domain<br>model and rules]
    Application --> Abstractions[Azure.Browser.Abstractions]
    WebView2 --> Abstractions
```

Only the adapter refers to WebView2 types.

## Who owns what

| Thing | Owner | Released when |
|---|---|---|
| Identity, profile reference, page record, collection, layout | `Workspace` | the user removes it |
| Browser controller | `LiveInstanceManager` | the user pauses or closes the page, the engine exits, or Azure exits |
| Tile and its place on screen | `LiveSurfacePanel` | the closed page is forgotten |
| Cookies and site storage | the browser engine, in `BrowserData` | never by Azure in this version |

A layout change follows one path: `Workspace.VisibleInstances()` decides what is on screen,
`LiveSurfacePanel.Show` moves and hides tiles, and `LiveInstanceManager.SetVisible` switches states between
LiveVisible and LiveBackground. No step can release a controller. Tiles are never moved to another parent.

## Lifecycle

```mermaid
stateDiagram-v2
    [*] --> Created
    Created --> Starting
    Starting --> Navigating
    Navigating --> LiveVisible
    Navigating --> LiveBackground
    LiveVisible --> LiveBackground
    LiveBackground --> LiveVisible
    LiveVisible --> Navigating
    LiveBackground --> Navigating
    LiveVisible --> PausedByUser
    LiveBackground --> PausedByUser
    PausedByUser --> Starting
    Navigating --> Faulted
    Starting --> Faulted
    LiveVisible --> Faulted
    LiveBackground --> Faulted
    Faulted --> Recovering
    Faulted --> Navigating
    Recovering --> Starting
    Recovering --> Navigating
    Closing --> Closed
    Closed --> Created
```

Every state except Closing and Closed can also go to Closing, and Navigating and Faulted can go to
PausedByUser. `InstanceLifecycle` holds the complete table.

- **Readiness signal:** DOMContentLoaded of the current navigation, not the engine's error page, with an
  HTTP status below 400. Events of an earlier navigation are ignored.
- **A page slower than 60 seconds** becomes Faulted but keeps loading, and becomes live if it arrives.
- **A page process crash** faults that page. **An engine crash** faults every page. Azure never recovers a
  page by itself: the user chooses "Try again", because the page loses what was typed in it.
- **Pausing** releases the controller. Resuming loads the last address again.
- **Closing** keeps the record, so "Open again" works and collection membership stays.

`LiveInstanceManager` runs on the UI thread only and checks that. One lock per page keeps start, pause,
close and recovery from overlapping. Closing cancels a start in progress.

## Storage

`workspace.db` is saved as a whole in one transaction, one second after a change and at exit. `user_version`
holds the schema version. Azure refuses to open, and does not touch, a file from a newer version.

Stored addresses lose user info and every query value or fragment whose name looks like a credential
(`WebAddress.WithoutSecrets`). A site that needs such a value reopens at a simpler address.

## Commands for several pages

A command goes to the active page, the selected pages, a collection or all live pages. Azure lists the exact
recipients first. If the set of live recipients changes before the user confirms, nothing is sent. The only
commands are Reload, Mute and Unmute. No code path sends keyboard or mouse input to pages.

## Page security

Pages get no host objects and no message channel. Password saving and form filling are off. A link that
opens a new tab becomes a new page in the same profile. A window with its own size, such as a sign-in popup,
stays a browser popup because it needs its opener. Permission prompts are WebView2's own.
