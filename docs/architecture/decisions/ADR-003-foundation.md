# ADR-003: Foundation choices proved in M0

- **Status:** Proposed, for the owner to accept with the foundation pull request.
- **Decision date:** 2026-12-30
- **Evidence:** [M0 and M1 report](../../testing/m0-report.md)
- **Relation to earlier decisions:** follows [ADR-001](ADR-001-browser-engine.md) and
  [ADR-002](ADR-002-live-website-instances.md) and does not replace them.

## 1. Host pages with the standard WebView2 control

Both hosting modes work in the Azure grid. Standard is the default because it uses less CPU and memory, and
the control specification warns that composition cannot play protected video. The price is that WPF cannot draw
over a page, so page messages have their own row, and menus and dialogs are separate windows.

`AZURE_HOSTING_MODE=Composition` switches the whole app, and the browser tests run both. Revisit this if a
design needs content on top of a page.

## 2. Keep every tile in one panel

`LiveSurfacePanel` never removes, recycles or re-parents a tile on a layout change. Standard WPF containers
such as `TabControl` and virtualizing lists do, and that can destroy a browser control.

## 3. Pause by releasing the page

WebView2 can also suspend a page. Azure releases it instead, because the state is then unambiguous and the
memory is really freed. The user is told that the page loads again.

## 4. Never recover by itself

After a crash the page shows what happened and offers "Try again". Automatic recovery would show a fresh page
as if nothing was lost.

## 5. Save the workspace as a whole

The metadata is small, so each save replaces it in one transaction. This is simpler than tracking changes and
leaves no half-saved state. Revisit it if the workspace grows beyond a few hundred pages.

## 6. No `IBrowserProfile` interface yet

The overview names one. So far the application needs only a profile name, so the interface would be empty. Add it
with the first profile operation, such as deleting a profile's data.

## 7. Compile everywhere, prove on Windows

The Windows projects also compile on Linux and macOS. Only a Windows run with the WebView2 Runtime counts as
evidence, and CI does that for every change.
