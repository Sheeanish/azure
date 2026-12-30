# Developer setup

## What you need

| To do this | You need |
|---|---|
| Build everything, run domain and application tests | .NET SDK 10.0.4xx (pinned in `global.json`), on Windows, Linux or macOS |
| Run the app or the browser tests | Windows 10 version 2004 or later, or Windows 11, with a signed-in desktop |
| The same | Microsoft Edge WebView2 Runtime (Evergreen). Windows 11 includes it. For Windows 10, see [Microsoft's download page](https://developer.microsoft.com/microsoft-edge/webview2/) |

Browser tests open real windows. They do not work in a session without a desktop, such as a Windows service
or a container.

## Build and test

```powershell
dotnet build Azure.slnx
dotnet test tests/Azure.Domain.Tests
dotnet test tests/Azure.Application.Tests
dotnet test tests/Azure.Browser.Tests        # Windows only
dotnet run --project src/Azure.Desktop       # Windows only
```

Print the facts about your machine that belong next to any result:

```powershell
./tools/describe-machine.ps1
```

## Benchmarks (Windows only)

Close other programs first. Results go to `artifacts/benchmark`, which Git ignores.

```powershell
dotnet run --project tools/Azure.CapacityBenchmark -c Release -- capacity --mode Standard --seconds 120
dotnet run --project tools/Azure.CapacityBenchmark -c Release -- capacity --mode Composition --seconds 120
dotnet run --project tools/Azure.CapacityBenchmark -c Release -- compare
```

The exit code is 1 when a limit in [capacity-thresholds.md](../testing/capacity-thresholds.md) fails.

## Local data

Everything lives in `%LOCALAPPDATA%\AzureWorkspace`:

- `workspace.db` holds names, addresses, collections and layout. It holds no password, cookie or token.
- `BrowserData` belongs to the browser engine and holds your logins. Never copy, sync or commit it.
- `Logs` holds one redacted JSON file per day, for seven days.

| Variable | Effect |
|---|---|
| `AZURE_DATA_DIR` | Uses another folder. Tests set it to a temporary one. |
| `AZURE_HOSTING_MODE` | `Standard` (default) or `Composition`. See [ADR-003](../architecture/decisions/ADR-003-foundation.md). |

## Where things go

- `Azure.Domain` and `Azure.Application` never reference WebView2 or WPF.
- `Azure.Browser.WebView2` is the only project that calls WebView2.
- Browser controls live in `LiveSurfacePanel` and nowhere else. Never put them in an `ItemsControl`, a
  `TabControl` or anything that virtualizes, because those remove controls from the window.
- A schema change is a new entry in `WorkspaceSchema.Migrations`. Never edit one that has been released.
