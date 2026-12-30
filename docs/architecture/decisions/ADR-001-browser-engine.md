# ADR-001: Browser Engine for V1

- **Status:** Proposed; proof of concept required.
- **Decision date:** 2026-12-30
- **Decision owner:** Azure project
- **Scope:** Windows desktop embedded website runtime.

## Context

Azure needs multiple persistent, isolated website sessions in a Windows desktop shell. It also wants common browser functions. Websites can detect or reject embedded browsers, and embedded runtimes do not necessarily expose the full capabilities of consumer browsers.

## Candidates

| Candidate | Advantages | Risks / unknowns |
|---|---|---|
| WebView2 | Windows-native distribution path, maintained Edge runtime, profile support, .NET integration | Website compatibility varies; extension, notification, permission, and profile behavior need direct tests |
| CEF | Broad Chromium embedding control and customization | Larger deployment/maintenance burden; integration and update responsibility |
| External full browser windows | Better compatibility with mainstream browser features | Weaker unified workspace integration and less control over per-view orchestration |

## Decision

Use WebView2 as the **leading V1 proof-of-concept candidate only**. Do not freeze it as the permanent engine until M0 and M2 pass. Keep all engine-specific APIs behind the browser abstraction.

## Explicit exclusions

- Google services and Google-specific integrations are outside Azure's product scope.
- No claim of universal website compatibility.
- No claim of unrestricted Chrome Web Store extension support.
- No claim that notifications, permissions, or downloads behave identically to a full Edge/Chrome browser.

## Required evidence

1. Two or more profiles have distinct cookies and local storage.
2. Closing and reopening the application preserves each profile's session as intended.
3. A profile cannot be attached to two active views/processes in an unsafe way.
4. Navigation, downloads, permission prompts, notifications, and extension loading are tested separately on supported Windows versions.
5. Runtime installation, update, and failure behavior are documented.
6. Known website incompatibilities and unsupported capabilities are visible to users.

## Revisit triggers

Revisit this ADR if profile isolation fails, required browser capabilities cannot be delivered, runtime licensing/distribution changes, or the proof of concept reveals unacceptable compatibility or maintenance risk.
