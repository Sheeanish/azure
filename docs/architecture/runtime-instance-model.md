# Runtime Instance and Identity Model

- **Status:** Proposed domain contract for V1.
- **Purpose:** Keep accounts, browser storage, and running websites as separate concepts.

## 1. Entities

### Workspace
The top-level desktop environment. It owns saved identities, live instance records, collections, layouts, runtime configuration, and restore policy.

### SavedIdentity
A durable user-facing login context, such as Instagram — Personal or ChatGPT — Account 2. It can exist while no website is running.

Conceptual fields: IdentityId, DisplayName, BrowserProfileId, CreatedAt, LastUsedAt, IsArchived.

### BrowserProfile
A persistent browser storage partition managed by the selected engine. It owns cookies, local storage, cache, preferences, and related browser-managed data. In V1, one SavedIdentity maps to one BrowserProfile.

Several site-account labels may be associated with one identity when they intentionally share a browsing persona. Different accounts on the same site require separate identities/profiles.

### SiteAccountBinding
Optional user-facing metadata associating an identity with a site origin and account label. It is not a second cookie jar; the BrowserProfile is the storage boundary.

### LiveWebsiteInstance
One actual, independently managed browser view/controller rendering a website. It has a stable InstanceId, exactly one BrowserProfileId, current URI, view-level navigation state, layout position, lifecycle state, and diagnostics.

Multiple live instances may reference one profile when the user intentionally wants multiple pages using the same login. They then share profile storage and authentication state.

### Collection and Layout
A Collection groups stable instance references. A Layout places current views as a grid, focused view, or tab-oriented view. Layout changes presentation only; they must not destroy browser instances.

## 2. Relationship rules

- One Workspace owns many SavedIdentities.
- One SavedIdentity maps to one BrowserProfile in V1.
- One BrowserProfile may be referenced by zero or many LiveWebsiteInstances.
- One LiveWebsiteInstance references exactly one BrowserProfile at a time.
- Collections organize references; they do not own or duplicate browser runtimes.
- Deleting a SavedIdentity/profile is separate from closing a live instance and requires explicit confirmation and a data-retention decision.

## 3. Lifecycle state machine

| State | Meaning | Counted as successfully live? |
|---|---|---:|
| Created | Metadata exists; no browser view initialized | No |
| Starting | Control/profile attachment is initializing | No |
| Navigating | Browser control exists; primary navigation is in progress | No |
| LiveVisible | Control is resident, loaded, displayed, and interactive | Yes |
| LiveBackground | Control remains resident and loaded but is not foregrounded | Yes |
| PausedByUser | Runtime explicitly suspended/released by user choice | No |
| Recovering | Runtime/process failure recovery is in progress | No |
| Faulted | Runtime failed and requires recovery | No |
| Closing | User requested closure; browser resources are releasing | No |
| Closed | No live browser view remains; identity/profile may persist | No |

For capacity acceptance, a page becomes live only when its control is resident and its primary navigation reaches the test-defined readiness signal (normally DOMContentLoaded, or a documented site-specific equivalent). Navigation timeout or failed load is not a successful live instance.

LiveBackground does not mean guaranteed continuous execution. Timers, media, service workers, network activity, and notifications may be throttled by WebView2, Windows, or the website. Azure must retain the view and disclose that limitation rather than promise uninterrupted background work.

A paused page must never be presented as live. Restoring a paused page may require reload/reinitialization, and the UI must disclose that transition.

## 4. WebView2 topology candidate

1. Compare standard WPF WebView2 with WebView2CompositionControl for the live grid and overlays.
2. Create one Azure-owned user-data folder in local app data.
3. Reuse one consistently configured CoreWebView2Environment for that folder.
4. Create one named WebView2 profile per distinct SavedIdentity.
5. Create a distinct WebView2 control/controller per LiveWebsiteInstance and attach it to the instance profile.
6. Keep controllers alive when changing between LiveVisible and LiveBackground.
7. Close a controller only when the user closes/pauses the instance; retain profile data while the identity remains.

This is a candidate topology, not verified implementation. A profile is a storage partition, not a process-per-account promise. WebView2 process placement depends on runtime and site-isolation behavior.

## 5. Resource and failure behavior

- Track live-view count independently from saved-identity count.
- Track lifecycle state per instance; avoid hidden auto-close paths.
- Set capacity limits only after benchmark evidence.
- Under resource pressure, show measurements and offer explicit choices: keep running, pause selected instances, or close selected instances.
- Preserve restore metadata, but do not copy live profile data as a generic persistence shortcut.
- If a browser process crashes, mark impacted views Recovering/Faulted; do not silently create a blank view and claim session restoration.
- Profile deletion is separate from instance closure.

## 6. Acceptance invariants

- Switching from instance A to B does not navigate, close, or recreate A.
- Different profiles do not share cookies or local storage.
- Intentionally shared profiles expose the expected shared login/session state.
- A paused instance is not counted as live.
- Collection/layout changes cannot duplicate or orphan browser controllers.
- Commands target stable instance IDs, not transient UI positions.
