# Azure Implementation Milestones

The first milestone tests the riskiest assumption: whether the embedded browser runtime can keep multiple actual pages resident with the required profile boundaries.

Progress: see the [M0 and M1 report](../testing/m0-report.md). M1 still needs a run on a physical reference PC.

## M0 — Browser profile and multi-view proof

**Deliverable:** Disposable WPF/WebView2 proof of concept, not a production UI.

- Create one Azure-owned user-data folder and one consistently configured environment.
- Create at least two named profiles.
- Create multiple live controls, including two controls attached to one profile and others attached to separate profiles.
- Verify profile isolation and intentional same-profile sharing.
- Verify controls remain resident during tab/layout switching and app restart preserves profile data.
- Compare standard WPF WebView2 with WebView2CompositionControl for overlays, input, resize/reflow, frame rate, and protected media.
- Record runtime version, Windows build, resource use, and background behavior.

**Exit:** Profile isolation, same-profile sharing, lifecycle, and multi-control behavior demonstrated with raw evidence. If not, revise ADR-001 before expanding implementation.

## M1 — 20-instance capacity proof

**Deliverable:** Instrumented prototype with 20 real browser controls loaded concurrently.

- Use a controlled set of realistic pages across multiple origins and workload shapes.
- Test both unique profiles and selected shared profiles.
- Keep all 20 controls resident while switching focus/layouts.
- Measure startup, navigation, view switching, aggregate memory/CPU, stability, and background behavior.
- Agree reference hardware and thresholds before interpreting results.

**Exit:** Evidence-backed decision: accept the target on reference hardware, adjust the minimum hardware requirement, or revise runtime architecture. Static analysis alone cannot pass this milestone.

## M2 — Workspace shell

Dark Windows dashboard, live grid, tabs, collections, identity/profile manager, layout persistence, restore-on-start, and clear LiveVisible/LiveBackground/Paused states.

## M3 — Browser capability proof

Capability-tested navigation, history, bookmarks, downloads, permissions, notifications, popups, media, and extension handling. Document per-feature limits.

## M4 — Reliability, resources, and command controls

Resource observation, explicit pause/close workflows, crash recovery, per-instance controls, all-instance command targeting, previews, and sensitive-input protections.

## M5 — Optional cloud capabilities

Only after separate authorization and security architecture: device authorization, key ownership, encryption, revocation, conflict resolution, and recovery. Metadata sync and browser-session transfer are separate features.
