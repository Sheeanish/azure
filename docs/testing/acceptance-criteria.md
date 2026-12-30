# V1 Acceptance Criteria and Verification Plan

Each criterion is **not yet verified**. The implementation must attach test evidence before claiming completion.

| ID | Requirement | Acceptance evidence |
|---|---|---|
| AZ-001 | Windows desktop app starts reliably | Clean install/start/upgrade tests on declared Windows versions |
| AZ-002 | 20 saved identities can be stored | Automated persistence test with 20 distinct records |
| AZ-003 | 20 live webpages can be managed | Runtime stress test with 20 views; record memory, responsiveness, and failures |
| AZ-004 | Identity sessions remain isolated | Cross-profile cookie/local-storage isolation tests |
| AZ-005 | Sessions persist across restart | Close/reopen test per profile with expected authentication state |
| AZ-006 | Tabs, grid, and collections work | UI tests for create, move, reorder, close, restore, and collection membership |
| AZ-007 | Per-site and reusable identity mapping work | Domain model and UI tests for both mapping modes |
| AZ-008 | Individual and global commands work safely | Dispatch tests for active, selected, collection, and all scopes; sensitive action confirmation |
| AZ-009 | Browser essentials are supported | Separate capability tests for address/navigation, bookmarks, history, downloads, permissions, notifications, and extensions |
| AZ-010 | Local data survives expected failures | Crash/restart and interrupted-write tests using disposable data |
| AZ-011 | Cloud transfer is safe, if enabled | Security review plus encryption, authorization, revocation, conflict, and recovery tests |
| AZ-012 | No Google integration is included | Dependency, navigation, feature, and documentation review for explicit Google integrations |

## Test strategy

- Derive expected outcomes from the requirements and browser/runtime documentation, not from the implementation itself.
- Use disposable test profiles and synthetic accounts; never test against the user's live sessions.
- Keep unit, integration, UI, and runtime compatibility results separate.
- Test negative cases: profile mismatch, missing runtime, denied permission, interrupted download, locked profile, corrupt metadata, and sync conflict.
- Do not copy a browser profile while it is active.
- Record exact OS/runtime versions, commands, outcomes, and limitations.

## Release gates

1. M0 profile-isolation proof must pass before account-management implementation depends on the selected engine.
2. No Critical/High security finding may remain unresolved in the release scope.
3. All supported browser capabilities must have test evidence; unsupported capabilities must be clearly disclosed.
4. Cloud sync remains disabled unless its independent security gate passes.
5. The 20-identity and 20-live-view targets must be measured on a declared reference machine, not inferred from design.
