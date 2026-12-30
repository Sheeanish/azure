# Architecture Overview

## Product boundary

Azure is a Windows desktop application that hosts multiple independent website sessions and organizes them as saved identities, tabs, grids, and collections. V1 excludes Google services and AI features.

## Proposed stack (subject to proof)

- **Desktop shell:** C# / .NET 10 LTS with WPF and MVVM.
- **Embedded web runtime:** Microsoft Edge WebView2 behind an engine-neutral adapter.
- **Local metadata:** SQLite; browser-owned profile data remains in the browser runtime's supported profile storage.
- **Local secrets:** Windows-protected secret material; never store raw credentials in ordinary settings or logs.
- **Cloud sync:** deferred until the local model and key-management design are validated; ASP.NET Core and PostgreSQL are candidates, not committed dependencies.

## Component boundaries

1. **Presentation:** dashboard, tabs, grid, collections, navigation chrome, and command targeting.
2. **Application services:** workspace orchestration, identity lifecycle, command dispatch, and policy checks.
3. **Domain:** saved identity, site binding, collection, workspace, tab, and sync-state models. Domain code must not depend on WebView2 types.
4. **Browser abstraction:** `IBrowserEngine`, `IBrowserProfile`, and `IBrowserView` contracts. A WebView2 adapter owns runtime-specific behavior.
5. **Persistence:** repositories for non-secret metadata and explicit versioned migrations.
6. **Security:** profile isolation, secret protection, permission policy, and audit-safe diagnostics.
7. **Sync boundary:** an optional encrypted transport for explicitly selected metadata/session-transfer artifacts. It must not be coupled to UI state.

## Key invariants

- Each saved identity maps to a distinct browser profile boundary unless a tested, explicit sharing relationship is selected.
- A tab cannot silently change identity/profile.
- Global commands must expose their target scope before dispatch; destructive or sensitive commands require confirmation.
- Browser profile files are not copied while in use.
- Concurrent use of the same profile across devices is unsupported until proven safe.
- Browser engine types do not leak into domain or persistence layers.
- Cloud sync is off by default until threat model, key lifecycle, conflict handling, and recovery are implemented.

## Delivery gates

**M0 — Runtime proof:** install/runtime detection, create two isolated profiles, persist and reopen them, and prove cookies/storage do not cross profiles.

**M1 — Workspace shell:** dashboard, identity registry, tab/grid/collection navigation, close/reopen behavior, and local metadata persistence.

**M2 — Browser capability proof:** validate navigation, downloads, permissions, notifications, and extension loading individually. Mark unsupported capabilities explicitly; do not emulate them deceptively.

**M3 — Session lifecycle:** profile locking, crash recovery, backup/restore, and safe shutdown.

**M4 — Optional cloud:** threat-model review, encryption/key ownership, device authorization, conflict resolution, revocation, and recovery before release.

## Architectural risk

WebView2 is a candidate, not a guarantee of universal website compatibility or full Chromium feature parity. Keep the adapter boundary so an alternate engine can be evaluated without rewriting domain logic.
