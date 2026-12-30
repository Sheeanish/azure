# Azure

Azure is a Windows desktop workspace for managing multiple persistent, isolated website sessions in one interface. It is intended to organize saved identities and live webpages without merging their authentication state.

## Product direction

- Windows desktop application.
- Dark dashboard with tabs, grid views, and collections.
- Initial target: 20 saved website identities and 20 live webpages.
- Persistent, separately isolated sessions for each saved identity.
- Per-site identities and reusable cross-site identity groupings.
- Local-first storage with an optional encrypted cloud synchronization layer.
- Individual and global controls; broadcast actions must have explicit target scope.
- Browser essentials: address/navigation, bookmarks, history, downloads, permissions, notifications, and extensions, subject to engine capability validation.
- No Google services or Google-specific integration in Azure's supported product scope.
- No AI features in V1.

## Engineering status

This repository begins with requirements and architecture documentation. The browser engine is a candidate, not a validated product capability. WebView2 is the leading V1 evaluation candidate; compatibility, session isolation, permissions, notifications, and extension behavior must be proven before implementation claims are made.

## Non-goals and constraints

- Do not promise compatibility with every website. Sites may reject embedded browser environments or require unsupported browser capabilities.
- Do not promise unrestricted Chrome Web Store compatibility.
- Do not store plaintext credentials or expose session tokens in logs.
- Do not assume that a browser profile can be safely used concurrently by multiple processes or devices.
- Do not treat cloud synchronization as safe until its encryption, key management, conflict handling, and recovery model are designed and tested.

## Repository map

- `docs/architecture/overview.md` — system boundaries and proposed components.
- `docs/architecture/decisions/ADR-001-browser-engine.md` — browser-engine decision record and proof gates.
- `docs/security/threat-model.md` — assets, trust boundaries, threats, and controls.
- `docs/testing/acceptance-criteria.md` — measurable V1 acceptance criteria and validation gates.

## Current verification boundary

The initial repository contains documentation only. No desktop application has been implemented or built. Build/runtime verification is pending a supported Windows/.NET development environment and the browser-engine proof of concept.
