# ADR-002: Concurrent Live Website Instance Model

- **Status:** Proposed domain/architecture decision; runtime proof pending.
- **Decision date:** 2026-12-30
- **Scope:** How Azure represents, starts, displays, retains, pauses, and closes websites.

## Context

Azure must be a real-time collection of websites running together. The representative workload is five separately authenticated Instagram pages and five separately authenticated ChatGPT pages loaded in one workspace. A tab manager that unloads inactive pages does not satisfy this contract.

## Options considered

| Option | Description | Consequence |
|---|---|---|
| A — Live-instance model (selected) | Each active website has a stable live-instance record and its own browser control/controller; layout changes do not recreate other controls | Matches concurrent behavior; higher resource cost; requires runtime/resource management |
| B — Reuse one browser control | Reuse one control and navigate it between sites; inactive URLs remain as records | Lower resource use, but only one page is live at a time; rejected |
| C — External browser windows | Open sites in separate full-browser windows | May improve compatibility, but weakens integrated grid/workspace control; fallback if embedded runtime proves insufficient |

## Decision

Adopt Option A. Distinguish:

1. SavedIdentity — durable user-facing login context.
2. BrowserProfile — persistent engine-managed storage partition.
3. LiveWebsiteInstance — one actual resident browser view/controller, bound to one profile.
4. Collection/Layout — presentation and organization references, not sessions.

A saved identity can exist without a live instance. Multiple views may reference one profile when the user intentionally wants the same login state. Different accounts on the same service require distinct profiles.

## Live-state contract

- LiveVisible and LiveBackground count as live only while the browser view/controller remains resident and the primary navigation has reached its readiness signal.
- Starting, Navigating, PausedByUser, Recovering, Faulted, and Closed do not count as successfully live.
- Switching tabs/layouts must not silently close or recreate background-resident views.
- Resource pressure may prompt the user to pause or close; Azure must not silently sacrifice a live instance.
- The 20-live-pages target means 20 actual concurrent browser controls, not 20 saved URLs, thumbnails, or metadata records.

## Global controls

Commands support ActiveInstance, SelectedInstances, Collection, and AllLiveInstances. Show target set/count before dispatch. Interaction broadcasting is separately opted-in and visibly armed. Text broadcast must fail closed for sensitive or unknown editable fields.

## Risks and mitigations

| Risk | Mitigation |
|---|---|
| High memory/CPU | Benchmark 20 actual views on declared hardware; record aggregate resource use |
| WPF overlay/media regression | Compare standard WebView2 and WebView2CompositionControl on real layouts |
| Background throttling | Distinguish resident state from guaranteed continuous execution |
| Wrong identity | Stable profile binding; identity change requires an explicit lifecycle transition |
| Same-profile state interaction | Document shared semantics and test concurrent controls |
| Wrong broadcast target | Stable IDs, exact target preview, explicit interaction arming |
| Silent eviction | No automatic pause/close; explicit resource-pressure workflow |

## Revisit triggers

Revisit if the benchmark cannot meet the target on agreed reference hardware, the required websites cannot remain sufficiently responsive in background, profile isolation/sharing behaves unexpectedly, or the user changes the simultaneous-live requirement.
