# Architecture Overview

- **Status:** Proposed architecture; implementation and runtime proof pending.
- **Product boundary:** Windows desktop application hosting multiple independent, simultaneously resident website instances in one coordinated workspace.

## 1. Product behavior

Azure hosts real website pages through embedded browser controls. A live grid must show actual web content, not static previews. The representative scenario is five separately authenticated Instagram instances plus five separately authenticated ChatGPT website instances in one workspace.

A live instance is independently navigable and retains its own view-level state. Its browser profile determines which cookies, local storage, cache, permissions, and authentication state it uses. Two views attached to the same profile intentionally share that profile's site data; different accounts on the same site require different profiles.

## 2. Proposed stack (subject to proof)

- **Desktop shell:** C# / .NET 10 LTS with WPF and MVVM. Microsoft lists .NET 10 as an active LTS release through November 14, 2028 (checked 2026-12-30); pin the servicing SDK/runtime in the repository and CI when implementation begins. Source: https://dotnet.microsoft.com/en-us/platform/support/policy.
- **Embedded runtime:** Microsoft Edge WebView2 behind an engine-neutral adapter.
- **WPF hosting caveat:** the standard WPF WebView2 control uses HwndHost and has airspace/z-order limitations for overlapping WPF elements. WebView2CompositionControl is a visual-hosting alternative, but its specification warns of potentially lower frame rates and inability to play DRM video. M0 must compare both modes with the actual Azure grid, overlays, input, resizing, and media workload.
- **Runtime topology candidate:** one Azure-owned user-data folder, one consistently configured CoreWebView2Environment, multiple named profiles for distinct login contexts, and one WebView2 control/controller per live website instance.
- **Local metadata:** SQLite for workspace metadata and references, not raw browser session databases.
- **Secrets:** Windows-protected secret material only where Azure itself requires secrets. Website authentication stays inside browser profiles.
- **Cloud:** deferred; ASP.NET Core and PostgreSQL remain candidates, not committed dependencies.

Microsoft documents separate profile folders beneath one user-data folder and recommends reusing one consistently configured WebView2 environment across controls. Each control adds browser-process overhead; resource use also depends on content complexity and process/site-isolation behavior. Do not assume a simple one-process-per-page mapping. See ADR-001.

## 3. Component boundaries

1. **Presentation:** dashboard, actual live-page grid, tabs, collections, per-instance chrome, global toolbar, and runtime-state indicators.
2. **Workspace coordinator:** owns live-instance records, placement, startup/restore order, and close/restore operations.
3. **Identity/profile service:** maps saved identities to persistent browser profiles and optional site-account labels.
4. **Live-instance manager:** creates, tracks, navigates, retains, recovers, and closes browser views without confusing them with saved identities.
5. **Resource manager:** observes aggregate resource use, enforces evidence-based limits, and requests user action before pausing a live page.
6. **Command dispatcher:** targets active, selected, collection, or all live instances; previews targets before dispatch.
7. **Domain:** workspace, saved identity, browser profile, site-account binding, live website instance, collection, layout, and stable command target. Domain types do not depend on WebView2 APIs.
8. **Browser abstraction:** IBrowserRuntime, IBrowserProfile, and ILiveBrowserView; the WebView2 adapter owns runtime-specific details.
9. **Persistence:** versioned repositories for non-secret metadata, restore records, and layout state.
10. **Security/diagnostics:** profile-boundary enforcement, permission policy, safe crash recovery, and redacted telemetry.
11. **Sync boundary:** future optional encrypted synchronization. Never copy a live profile folder as a sync shortcut.

## 4. Core invariants

- A saved identity can exist without any running page.
- A live website instance is an actual resident browser view/controller, not a URL, bookmark, tile, or screenshot.
- Each live instance binds to exactly one browser profile for its lifetime.
- One profile may serve multiple live instances when the user intentionally wants the same login context.
- Different accounts on the same site use different identities/profiles.
- Changing tabs or layouts does not close or recreate other resident instances.
- Starting/Navigating, PausedByUser, Faulted, and Closed are not counted as successfully live.
- Resource pressure produces a warning and explicit choices; no silent eviction or profile reassignment.
- Global actions disclose the exact target set. Interaction broadcasting is separately armed and subject to sensitive-input protection.
- Browser engine types do not leak into domain/persistence layers.
- No built-in AI integration in V1; AI websites are ordinary websites.

## 5. Runtime and UI model

The workspace owns live instances independently of the currently visible layout. A view can be visible or background-resident while keeping the same browser control and profile association. The grid hosts multiple live views simultaneously; tabs provide focus, not a reason to unload hidden views.

The leading candidate is one shared WebView2 environment and distinct named profiles for distinct login contexts. Profile reuse, multiple controls, process lifetime, and performance must be validated before finalizing.

## 6. Resource policy

Twenty concurrent websites is a target to measure, not a hardware-independent guarantee. WebView2 is multi-process, and many complex pages can strain memory, CPU, GPU, and network resources.

- Create browser controls only for actual live instances; do not create duplicate hidden controls for thumbnails.
- Reuse a consistently configured environment where supported.
- Keep profile data on local storage, not a network share.
- Measure aggregate app/browser memory, CPU, startup time, navigation latency, view-switch latency, responsiveness, and crash/recovery behavior.
- Establish a reference machine and predeclared thresholds before claiming the 20-instance target.
- Do not automatically suspend background pages. Any later resource-saving mode must be opt-in, clearly labelled, and excluded from the live-instance count.

## 7. Global command model

Supported scopes: ActiveInstance, SelectedInstances, Collection, and AllLiveInstances.

- All-instance control is a first-class scope.
- Show the exact target set before broadcast.
- Low-risk commands such as mute or refresh may be dispatched according to user settings.
- Keyboard/mouse broadcasting must be explicitly armed and visibly indicated. Text input must fail closed for sensitive or unknown editable fields.
- Use stable instance IDs, never transient grid positions.

## 8. Delivery gates

- **M0 — Profile/runtime proof:** one environment, multiple named profiles, multiple controls, isolation and intentional sharing; compare WPF hosting modes; test persistence, profile locks, and crash behavior.
- **M1 — Concurrent capacity proof:** 20 actual, loaded WebView2 controls resident concurrently on a declared reference machine; realistic mixed content; record CPU/memory, responsiveness, navigation, switching, stability, and background behavior.
- **M2 — Workspace shell:** dashboard, identity registry, collections, real live grid, tabs, layout persistence, restore behavior, and visible lifecycle.
- **M3 — Browser capability proof:** navigation, downloads, permissions, notifications, extensions, popups, and media tested individually.
- **M4 — Reliability and command safety:** crash recovery, profile locking, target preview, broadcast protection, resource pressure, and explicit pause.
- **M5 — Optional cloud:** separate security decision for metadata/session transfer, key ownership, device authorization, revocation, conflict handling, and recovery.

## 9. Known limitations

Websites can reject embedded browsers or throttle background execution. Twenty live pages may exceed some PCs' resources. Same-profile multi-view behavior must be tested. Extension API availability does not imply compatibility with every browser extension.
