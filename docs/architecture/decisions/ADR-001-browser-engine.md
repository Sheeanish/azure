# ADR-001: Browser Engine for V1

- **Status:** Proposed; proof of concept required.
- **Decision date:** 2026-12-30
- **Scope:** Windows desktop embedded website runtime for many concurrent live views.

## Context

Azure must host many independently running website instances in one workspace, including multiple separate logins for the same website. It needs persistent browser profiles, many controls alive together, and common browser capabilities.

## Candidates

| Candidate | Advantages | Risks / unknowns |
|---|---|---|
| WebView2 | Windows integration; multiple named profiles under one user-data folder; multiple controls can use one environment | Compatibility, multi-view resource use, profile sharing, background behavior, extensions, and notifications require proof |
| CEF | Broad Chromium embedding control | Larger distribution and maintenance burden; profile/process design needs validation |
| External full browser windows | Familiar full-browser behavior | Weak unified live-grid integration and less control over per-instance lifecycle |

## Decision

Use WebView2 as the **leading V1 proof-of-concept candidate only**. Candidate topology: one Azure-owned user-data folder, one consistently configured shared CoreWebView2Environment, multiple named profiles (one per distinct saved identity), and one WebView2 control/controller per live website instance.

## Evidence and constraints

- Multiple profiles can exist beneath one user-data folder. Each profile has a dedicated browsing-data folder; controls attached to the same profile share that profile folder: https://learn.microsoft.com/en-in/microsoft-edge/webview2/concepts/multi-profile-support
- Microsoft recommends reusing a consistently configured CoreWebView2Environment across controls. Each control adds browser-process/resource overhead and memory use depends on page complexity: https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/performance
- WebView2 uses a multi-process architecture; do not budget on a simplistic one-control/one-process mapping: https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/process-model
- Evergreen Runtime is Microsoft's recommended deployment mode where possible, keeping the runtime updated for security/performance fixes: https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/distribution
- The standard WPF WebView2 control uses HwndHost and can obscure overlapping WPF elements because of the airspace issue. WebView2CompositionControl is a visual-hosting alternative: https://learn.microsoft.com/en-in/microsoft-edge/webview2/platforms/wpf
- The composition-control specification documents possible lower frame rates and inability to play DRM video: https://github.com/MicrosoftEdge/WebView2Feedback/blob/main/specs/WPF_WebView2CompositionControl.md

## Required proof

1. Create at least two named profiles under one user-data folder.
2. Launch multiple live controls, including two controls attached to the same profile.
3. Prove cookie/storage separation between different profiles.
4. Prove expected shared login/storage behavior for controls attached to the same profile.
5. Keep all live controls loaded while changing tabs, grid arrangement, and focus.
6. Close/reopen the app and verify expected profile persistence.
7. Test runtime crash/restart, profile locks, and simultaneous navigation.
8. Benchmark 20 actual loaded controls on a declared Windows reference machine.
9. Test downloads, permissions, notifications, popups, media, and extension loading separately.
10. Compare both WPF hosting modes for overlays, input, resize/reflow, frame rate, and protected media.

## Limitations and revisit triggers

No universal website-compatibility guarantee, unrestricted Chrome Web Store support, guaranteed background execution, or safe concurrent cross-device use of one profile is claimed. Revisit this decision if profile isolation fails, multiple controls cannot reliably use one profile, the 20-instance benchmark fails the predeclared thresholds, or required capabilities are unsupported.
