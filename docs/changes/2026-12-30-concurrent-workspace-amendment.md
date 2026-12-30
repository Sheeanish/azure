# Concurrent Website Workspace — Architecture Amendment

- **Date:** 2026-12-30
- **Scope:** Product-contract and architecture documentation correction. No application source code is implemented by this amendment.
- **Baseline:** Initial Azure documentation commit 60539729708eb9c9c8b5e3e0e3af0cad96cd53de.
- **Verified GitHub head:** main at 22cc4bdeafa79fbac0813257af3d43bdc0b35fda when the tree was inspected.

## Requirement clarified

Azure is a real-time workspace of actual, concurrently resident website views. It is not just an account list, bookmarks launcher, or conventional tab browser that unloads inactive pages. The representative workload is five separately authenticated Instagram instances and five separately authenticated ChatGPT website instances in one workspace, subject to each site's embedded-browser and background behavior.

## Architectural correction

The domain separates SavedIdentity, BrowserProfile, LiveWebsiteInstance, Collection, and Layout. Saved-identity count and live-instance count are independent. A profile may intentionally be shared by multiple views; views using different profiles must remain isolated. Layout changes must not silently close or recreate resident views. Starting, navigating, paused, faulted, closed, and not-ready views do not count as successfully live.

## Important constraints

- Twenty saved identities and twenty concurrently loaded live views are separate acceptance targets.
- Background-resident does not guarantee uninterrupted website execution; browser, OS, and site throttling remain possible.
- WebView2 is a proof-of-concept candidate. Shared environment/profile behavior, simultaneous controls, resource use, and website compatibility require runtime evidence.
- WPF WebView2CompositionControl addresses the airspace/overlay issue, but its specification documents potential lower frame rates and DRM playback limitations. Both WPF hosting modes must be tested against Azure's grid workload.
- Cloud/session synchronization remains deferred pending a separate security design.
- Global interaction broadcasting requires explicit arming and visible target scope; sensitive/unknown editable fields must fail closed.

## Validation status

- Static document checks: passed locally (17 unique acceptance IDs; README documentation paths resolve).
- GitHub tree inspection: passed; README, revised architecture/security/testing documents, runtime model, ADR-002, roadmap, and this change record are present on main.
- .NET compilation and browser runtime tests: not run; this is a documentation amendment and the available execution environment lacks the .NET SDK.
- M0 runtime proof and M1 20-live-instance benchmark: pending.
- Independent reviewer: unavailable; local review is self-review only.

## Primary technical references

- WebView2 multiple profiles: https://learn.microsoft.com/en-in/microsoft-edge/webview2/concepts/multi-profile-support
- WebView2 performance and environment reuse: https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/performance
- WebView2 process model: https://learn.microsoft.com/en-us/microsoft-edge/webview2/concepts/process-model
- WebView2 WPF hosting: https://learn.microsoft.com/en-in/microsoft-edge/webview2/platforms/wpf
- WPF composition-control specification: https://github.com/MicrosoftEdge/WebView2Feedback/blob/main/specs/WPF_WebView2CompositionControl.md
- .NET support policy: https://dotnet.microsoft.com/en-us/platform/support/policy
