# V1 Acceptance Criteria and Verification Plan

The [M0 and M1 report](m0-report.md) holds the evidence so far. Every criterion without evidence there is **not yet verified**, and none is accepted on a physical reference PC. Implementation must attach evidence before claiming completion. Use disposable profiles and synthetic/test accounts unless an approved manual compatibility test explicitly requires otherwise.

| ID | Requirement | Acceptance evidence |
|---|---|---|
| AZ-001 | Windows desktop app starts reliably | Clean install/start/upgrade tests on declared Windows versions |
| AZ-002 | 20 saved identities can be stored | Persistence test with 20 distinct identity/profile records; this does not count as live capacity |
| AZ-003 | 20 website instances run concurrently | 20 actual browser controls resident at once; each reaches a predeclared primary-navigation readiness signal at its intended URL; no thumbnails, failed navigations, or auto-unloaded views |
| AZ-004 | Grid presents real websites simultaneously | UI test proves the grid hosts actual live browser surfaces and multiple panes remain interactive |
| AZ-005 | Separate profiles remain isolated | Cross-profile tests for cookies, local storage, IndexedDB, cache, and permissions |
| AZ-006 | Same-profile multi-view behavior is intentional | Two controls on one profile share expected login/storage state without accidental controller destruction |
| AZ-007 | Switching views preserves live pages | Switch tabs, reorder grid, change collection and focus; verify no hidden page is silently navigated, closed, or recreated |
| AZ-008 | Sessions persist across restart | Close/reopen test per profile with expected auth state and explicit handling of runtime limitations |
| AZ-009 | Cross-site and per-site identity mappings work | Model/UI tests for one profile across several site bindings and separate profiles for multiple accounts on one site |
| AZ-010 | Individual/global commands work safely | Dispatch tests for active, selected, collection, and all-live scopes; show target count; sensitive broadcast blocked/confirmed |
| AZ-011 | Background and paused states are honest | Background-resident page remains loaded; user-paused pages are not counted as live and visibly show paused state |
| AZ-012 | 20-instance performance is characterized | Benchmark on declared reference machine: total memory, CPU, startup, navigation, view-switch latency, stability, and background behavior |
| AZ-013 | Browser essentials are supported | Separate tests for navigation, bookmarks, history, downloads, permissions, notifications, popups, media, and extensions |
| AZ-014 | WPF grid hosting is viable | Compare standard WebView2 and WebView2CompositionControl for overlays/z-order, input, resize/reflow, frame rate, and protected media |
| AZ-015 | Local data survives expected failures | Crash/restart, interrupted writes, profile lock, and controlled recovery tests using disposable data |
| AZ-016 | Cloud transfer is safe, if enabled | Separate security review plus encryption, authorization, revocation, conflict, and recovery tests |
| AZ-017 | No Google-specific product integration exists | Dependency, navigation/feature, and documentation review for explicit Google-specific integrations |

## Required concurrent workload

- **Minimum proof workload:** at least two different profiles and multiple live controls per profile, proving isolation and intentional shared-profile behavior.
- **Capacity workload:** 20 simultaneously resident actual website views on a declared reference machine. Use realistic pages with varied origins, scripts, media, and network activity; record workload and page versions.
- **Representative scenario:** five separately authenticated Instagram website sessions plus five separately authenticated ChatGPT website sessions in one workspace, where the websites/accounts permit the test. This is a compatibility scenario, not a guarantee either service supports every embedded-browser or background behavior.
- A page counts as live only if its control remains resident and primary navigation reaches the predeclared readiness signal. DOMContentLoaded is a default signal, not proof that a dynamic site has finished all background work. A screenshot, cached thumbnail, stored URL, failed/incomplete navigation, or silently unloaded page does not count.

## Performance protocol

Record reference PC CPU, RAM, GPU, storage type, Windows build, WebView2 Runtime version, network conditions, and workload composition. Capture cold start, warm restore, time-to-interactive, aggregate CPU/working set, memory trend, grid responsiveness, navigation latency, and crashes over a fixed observation window. Set thresholds before candidate runs; do not invent thresholds after observing results.

## Negative and failure-path tests

- Wrong profile requested for an instance.
- Missing/damaged profile data or runtime.
- Browser process crash while several pages are active.
- Denied permission, notification, popup, interrupted download, and navigation failure.
- Resource pressure at 20 instances; Azure must not silently pause/close views.
- Broadcast target set changes between preview and dispatch.
- Focused sensitive/unknown editable field while broadcast is armed.
- Cloud sync conflict/device revocation, only if cloud sync is implemented.

## Release gates

1. M0 profile/runtime proof passes before identity workflows depend on WebView2.
2. M1 benchmark has a declared workload, reference machine, and predeclared thresholds.
3. No Critical/High security finding remains unresolved in release scope.
4. Browser capability support is explicit; unsupported features are not represented as complete.
5. Cloud sync remains disabled unless its independent security gate passes.
