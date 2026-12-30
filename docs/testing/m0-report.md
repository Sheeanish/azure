# M0 and M1 report

- **Date:** 2026-12-30
- **Result:** every M0 item passes, and 20 pages ran together within all declared limits, **on a GitHub-hosted
  Windows machine with local test pages**. Not yet tested: a physical PC, real websites, real accounts,
  protected video.

## Where it ran

| | |
|---|---|
| Machine | GitHub-hosted `windows-2025`: 4 virtual processors (AMD EPYC), 16 GB of memory, Hyper-V video, no graphics card |
| Windows | Windows Server 2025, build 26100 |
| WebView2 Runtime | 158.0.4370.61 (Evergreen) |
| .NET SDK | 10.0.405 |
| Websites | local pages at separate `*.localhost` addresses, with disposable profiles |

## M0 results

| # | Item | Result | Evidence |
|---|---|---|---|
| 1 | Solution builds | Pass | CI, warnings are errors |
| 2 | App launches | Pass | `DesktopAppTests` starts the real `Azure.Desktop.exe` |
| 3 | Several profiles initialize | Pass | three profiles in one folder under one browser process |
| 4 | Several live controls initialize | Pass | 5 in the isolation test, 20 in the benchmark |
| 5 | Same-profile sharing | Pass | cookie, local storage, IndexedDB and Cache Storage shared |
| 6 | Different-profile isolation | Pass | the same four stores stay separate, a third profile sees none |
| 7 | Layout and focus changes keep pages | Pass | same controllers, same page memory, half-typed text kept, no request sent |
| 8 | Profiles persist | Pass | all four stores after an engine restart, and logins after restarting the app |
| 9 | Resource use measured | Done | below |
| 10 | Hosting modes compared | Done | below |

Items 5 to 8 pass in both hosting modes. Also tested: HTTP errors, refused connections and unfinished pages
are never live, a download keeps the page live, a page crash affects only its page, an engine crash is
reported on every page and each recovers, and no browser process remains after exit.

Runs: [browser tests, 15 of 15 passed, and 81 of 81 unit tests](https://github.com/Sheeanish/azure/actions/runs/52774424950) and
[benchmarks](https://github.com/Sheeanish/azure/actions/runs/52772260322). Raw numbers and pictures are in [evidence](evidence).

![Azure after a restart: five live pages, and both pages of Account 1 show the same visitor](evidence/app-after-restart.png)

*After a restart, both pages of Account 1 show the same visitor number, and every other account shows its own.*

## Hosting modes, six pages

| | Standard | Composition |
|---|---|---|
| Time until six pages were live | 20.2 s, 17.8 s in the first run | 7.6 s, 11.4 s in the first run |
| CPU of Azure's processes | 5% | 13% |
| Private memory | 320 MB | 346 MB |
| Resize until the page had its new width, median | 33 ms | 23 ms |
| Frames counted by the pages | 64 per second | 64 per second |
| Mouse click reaches the page | yes | yes |
| WPF content can cover the page | **no** | **yes** |

Standard always ran first and paid for the first browser start on that machine, so the start times are not a
fair comparison.

Both kept all pages alive when the whole panel moved to another parent, which the app never does. Frame rates
are the pages' own counts, so they do not prove that each frame reached the screen. Protected video was not
tested. Standard is the default: see [ADR-003](../architecture/decisions/ADR-003-foundation.md).

## M1 results, 20 pages

The limits were [declared before the first run](capacity-thresholds.md). Each run observed 20 pages with 15
profiles for two minutes.

| Measure | Limit | Standard | Composition |
|---|---|---|---|
| Pages live in every sample | 20 | 20 | 20 |
| Time until all 20 were live | 120 s | 31.4 s | 42.9 s |
| Pages reloaded, recreated or faulted | 0 | 0 | 0 |
| Highest private memory | 8,192 MB | 885 MB | 969 MB |
| Memory growth | 25% | 2.5% | 2.2% |
| UI thread delay, 95th percentile | 100 ms | 0.4 ms | 22.9 ms |
| Tab switch, 95th percentile | 1,000 ms | 31 ms | 33 ms |
| **Result** | | **Pass** | **Pass** |

This is the second of three runs. All three passed in both modes. The other two reached all 20 pages after 33.4 s
and 30.6 s (Standard) and 29.2 s and 33.3 s (Composition).

Recorded without a limit:

| Measure | Standard | Composition |
|---|---|---|
| Browser processes | 24 | 25 |
| Sum of working sets (counts shared memory more than once) | 2,099 MB | 2,304 MB |
| CPU of Azure's processes, average | 6% | 15% |
| CPU of the whole computer while all 20 were visible | 15% | 37% |
| Longest single UI thread delay | 776 ms | 3,877 ms |
| Frames per second in the 19 hidden pages | 0 | 0 |
| Slowest one-second timer in a hidden page | 0.54 per second | 0.99 per second |

- The CPU of Azure's own processes is less than half of the whole computer's. Windows' own drawing and the
  test machine's other work are outside Azure's figure, so the CPU figure in the app's status bar understates
  Azure's real cost.
- Hidden pages stayed loaded and kept running timers, but stopped drawing, and some timers ran at half speed.
  This is why Azure says "Live in the background" and promises no more.
- Composition froze the window once for almost four seconds, in one of three runs. The cause is not known. The
  longest delay in the other two was 0.5 s and 0.6 s.

## What this does not show

- **Real sites are heavier.** Instagram or ChatGPT can need several times the memory of these pages. Do not
  quote the memory figures for real use.
- **Two minutes is short.** It shows no slow leak and does not reach the stronger limits that browsers put on
  pages hidden for longer than about five minutes.
- **A server is not a user's PC.** The owner needs to name a reference PC, and the benchmark must run there
  before the 20-page target is accepted.

## Known limitations

- Some sites refuse embedded browsers. No real site has been tried.
- Cookies that a site marks for the session only are lost when Azure closes, as in any browser.
- After an engine crash, a cookie set in the last seconds may be lost. This was not measured.
- Pages in the background may be slowed by the browser, Windows or the site.
- Sign-in popups open as plain browser windows and do not count as pages.
- An identity cannot be deleted yet, because its data needs a deletion design first.
- Permissions, notifications, history, bookmarks and extensions are M3 work. WebView2's own behaviour applies.
- Restoring a page whose address held a credential opens the address without it.
- Closing Windows without closing Azure can lose the last second of layout changes.

## Open defects

- Composition hosting can freeze the window for several seconds (seen once, cause unknown). Standard is the default.

The shell has had no accessibility review and no test at high display scaling.

## Repeat it

See [developer setup](../development/setup.md). CI repeats the browser tests on every change.
