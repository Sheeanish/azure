# Azure Security Threat Model — Initial

- **Status:** Baseline; must be refined before session sync or release.
- **Scope:** Local Windows desktop app, embedded browser profiles, local metadata, and proposed future cloud sync.

## Assets

- Website authentication state: cookies, tokens, local storage, and profile databases.
- Saved identity labels and site associations.
- Browser history, bookmarks, downloads metadata, and permission decisions.
- Cloud sync keys and encrypted transfer payloads, if introduced.
- User workspace configuration.

## Trust boundaries

1. Website content and scripts are untrusted.
2. Each browser profile is a separate identity boundary.
3. The desktop process and local user account are trusted only to the extent protected by OS controls.
4. Cloud services, networks, and other devices are separate trust domains.
5. Extensions are privileged code and must not be treated as harmless content.

## Threats and required controls

| Threat | Potential impact | Required control / proof |
|---|---|---|
| Cross-profile data leakage | Account/session mix-up | Separate profile storage; isolation tests for cookies, local storage, cache, and permissions |
| Local profile theft | Account takeover | OS access controls; avoid plaintext exports; encrypted backup design |
| Session copied during active use | Corruption or inconsistent authentication | Profile lock and quiescent export protocol; reject unsafe concurrent access |
| Malicious website content | Data exfiltration or abuse of app bridge | No privileged host bridge by default; strict origin allowlist if a bridge is ever required |
| Malicious or overprivileged extension | Profile compromise | Explicit extension trust model, user consent, and constrained permissions |
| Cloud account/device compromise | Session exposure | Defer session sync; device authorization, revocation, end-to-end encryption, and recovery design |
| Logs or crash dumps leak tokens | Credential exposure | Redaction, no raw storage values, safe crash diagnostics |
| Broadcast command targets wrong page | Unintended actions across accounts | Visible target scope, preview, and confirmation for sensitive actions |

## Security invariants

- Never log cookies, authorization headers, tokens, passwords, or raw profile database contents.
- Never collect website passwords in Azure; authentication remains within the website runtime.
- Never silently merge profile stores.
- Never export a live profile without a safe lock/quiescence protocol.
- Encrypt sensitive local secrets using OS-backed protection and keep key material out of source control.
- Treat downloaded files and extension packages as untrusted.
- Cloud session synchronization is not part of the initial implementation until a separate security design and review is approved.

## Open questions

- Which Windows versions are supported?
- What exact data is eligible for cloud sync: metadata only, or session transfer?
- What is the recovery and revocation policy after a device is lost?
- How will extension provenance and updates be controlled?
