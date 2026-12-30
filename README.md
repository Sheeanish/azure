# Azure

Azure is a **real-time, multi-website workspace for Windows**. It keeps multiple independent websites open and running together inside one desktop application. It is not merely a bookmarks manager, account launcher, or conventional tab strip.

## Product definition

A workspace can contain many simultaneously resident website instances, arranged as tabs, a live grid, and collections. Every live-grid tile is an actual embedded browser surface rendering a real website, not a screenshot or preview.

Representative workload: five separately authenticated Instagram website instances alongside five separately authenticated ChatGPT website instances, all open in one Azure workspace. These are ordinary website sessions hosted by Azure; Azure does not call the websites' private APIs or provide its own integrations. Compatibility and background behavior remain subject to each website's policies and runtime behavior.

## Product contract

- Windows desktop application with a dark workspace UI.
- Initial targets: 20 saved identities and 20 concurrently live website instances. These are independent counts.
- Separate persistent browser profiles for distinct login contexts.
- Multiple live views may intentionally share one profile and therefore share its website storage and login state.
- Tabs, a real live grid, and collections.
- Per-instance and global controls with explicit target preview.
- Local-first storage; cloud metadata/session transfer is deferred pending a separate security design.
- Navigation, bookmarks, history, downloads, permissions, notifications, and extension capabilities are each subject to verification.
- No Google-specific product integration or dependency.
- No built-in AI feature in V1. AI services may be opened as ordinary websites where their own access rules permit.

## Live-state semantics

- **LiveVisible:** resident browser view, loaded and visible.
- **LiveBackground:** resident browser view, loaded, but not foregrounded.
- **PausedByUser:** explicitly suspended/released; not counted as live.
- **Starting/Navigating:** not counted as a successfully live page until the primary navigation reaches its predeclared readiness signal.
- Azure must not silently unload, pause, or recreate another instance when the user changes tabs or layouts.
- Background-resident does not guarantee continuous execution. Websites, WebView2, and Windows can throttle background work.

## Proposed technology direction

- C# / .NET 10 LTS with WPF and MVVM as the proposed desktop baseline.
- Microsoft Edge WebView2 behind an engine-neutral browser abstraction.
- One consistently configured WebView2 environment and named profiles are the leading runtime topology to prove.
- SQLite for non-secret workspace metadata.
- Website authentication remains in browser-managed profile storage; Azure must not collect website passwords.
- Cloud synchronization is deferred.

## Non-goals and constraints

- No guarantee that every website accepts embedded browser runtimes.
- No claim of full consumer-browser or unrestricted Chrome Web Store parity.
- No screenshots, cached thumbnails, or saved URLs counted as live website instances.
- No silent unloading or resource-driven eviction of live instances.
- No copying an active browser profile as a backup/sync shortcut.
- No plaintext passwords, cookies, tokens, or authorization headers in Azure metadata or logs.

## Repository map

- docs/architecture/overview.md — system boundaries, topology, resource policy, and milestones.
- docs/architecture/runtime-instance-model.md — identity/profile/instance entities and lifecycle.
- docs/architecture/decisions/ADR-001-browser-engine.md — browser runtime decision and proof gates.
- docs/architecture/decisions/ADR-002-live-website-instances.md — concurrent-instance decision.
- docs/security/threat-model.md — assets, trust boundaries, and controls.
- docs/testing/acceptance-criteria.md — measurable V1 requirements.
- docs/roadmap/milestones.md — risk-first implementation sequence.
- docs/changes/2026-12-30-concurrent-workspace-amendment.md — record of the corrected product definition.
- docs/architecture/decisions/ADR-003-foundation.md — foundation choices proved in M0.
- docs/architecture/implementation.md — how the code is organized.
- docs/development/setup.md — build, run, test and benchmark.
- docs/testing/m0-report.md — measured M0 and M1 results, limitations and open defects.
- docs/testing/capacity-thresholds.md — limits declared before the capacity benchmark.

## Implementation status

The foundation exists: a dark WPF shell with a live grid, tabs, collections, identities, saved workspaces and
per-page controls, on real WebView2 profiles. It is a foundation, not a finished product. See
[the M0 report](docs/testing/m0-report.md) for what has been measured and what has not, and
[developer setup](docs/development/setup.md) to run it.
