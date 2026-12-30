# Azure Security Threat Model — Concurrent Website Workspace

- **Status:** Initial design baseline; security implementation and independent review pending.
- **Scope:** Windows desktop host, concurrent embedded browser controls, profiles, local metadata, global commands, and future cloud sync.

## Assets

- Website authentication state: cookies, tokens, local storage, IndexedDB, cache, and profile databases.
- Saved identity labels and site-account bindings.
- Live-instance URLs, titles, history, downloads metadata, and permission decisions.
- Workspace metadata and any future cloud encryption keys/payloads.
- User input directed to one or more website instances.

## Trust boundaries

1. Website origins and their scripts are untrusted.
2. A browser profile is a storage boundary. Controls intentionally attached to the same profile share browser-managed state.
3. Different profiles must not share authentication state.
4. The desktop process and local Windows account are trusted only to the extent protected by OS controls.
5. Extensions are privileged code and require provenance/permission decisions.
6. Cloud services, networks, and other devices are separate trust domains.

## Threats and controls

| Threat | Potential impact | Required control / proof |
|---|---|---|
| Wrong profile attached to a live view | Account mix-up/session exposure | Stable instance-to-profile binding; explicit identity transition; isolation tests |
| Cross-profile data leakage | Session takeover/account confusion | Separate profile storage; test cookies, local storage, IndexedDB, cache, and permissions |
| Same-profile views behave inconsistently | Conflicting login/session state | Document shared-storage semantics; test concurrent controls on one profile |
| Local profile theft | Account takeover | OS access controls; never plaintext-export profile state; encrypted backup design if added |
| Profile copied while active | Corruption/inconsistent auth state | Quiescence/lock protocol; no live file-copy backup or sync |
| Malicious page abuses host bridge | Local data disclosure or host actions | No privileged host bridge by default; strict origin allowlist and minimum API if ever required |
| Malicious/overprivileged extension | Profile compromise | Explicit extension trust, user consent, and constrained permissions |
| Broadcast input reaches wrong page | Data entered into wrong account/site | Stable target IDs, visible preview, explicit arming, and fail-closed sensitive/unknown-field handling |
| Background page throttled or silently paused | Missed updates/misleading live status | Distinguish background-resident from paused; visible state and runtime tests |
| Resource exhaustion | Freeze, crash, or data loss | Measured capacity limits, explicit pause/close choices, controlled recovery; no silent eviction |
| Logs/crash reports contain tokens | Credential exposure | Redaction; never log cookies, auth headers, passwords, or raw profile databases |
| Cloud/device compromise | Session exposure | Defer session sync; device authorization, revocation, end-to-end encryption, and recovery design |

## Security invariants

- Never log cookies, authorization headers, tokens, passwords, or raw profile database contents.
- Never collect website passwords in Azure; authentication remains inside the website runtime.
- Never silently merge or switch profile storage for a live instance.
- Same-profile multi-view relationships are intentional and visible; separate logins require separate profiles.
- Never copy an active profile as a backup or sync mechanism.
- Keyboard/mouse broadcast is opt-in, visibly armed, and target-previewed. Text broadcasting fails closed for sensitive or unknown editable fields; do not rely on fragile DOM heuristics as the only safety control.
- Treat downloads, extension packages, page metadata, and site-provided titles as untrusted.
- Cloud session synchronization is not part of initial implementation until separately designed and reviewed.

## Open questions

- Supported Windows versions and local-account configurations.
- Whether a shared WebView2 user-data folder with named profiles meets the required isolation level.
- Backup/recovery after device failure.
- Extension provenance and updates.
- How broadcast interaction can safely distinguish editable and sensitive fields across unrelated origins.
