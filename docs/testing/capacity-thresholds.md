# M1 capacity benchmark: thresholds declared before the first run

- **Declared:** 2026-12-30, before any 20-page result existed. The commit history shows the order.
- **Reference machine for this declaration:** the GitHub-hosted `windows-2025` runner. It has four virtual
  processors, about 16 GB of memory and no graphics card, so it draws in software. It is a repeatable
  floor, not a typical user's PC. The owner still has to name a physical reference PC.

## Workload

- 20 pages at once: 15 separate profiles, five of which also serve a second page.
- 20 separate sites (`w1.localhost` to `w20.localhost`), so the browser isolates them as different sites.
- Five page types, four of each: long image feed, streaming chat, animated canvas, live table, video stream.
- First half: all 20 pages visible in the grid. Second half: one page in front, moving through all 20.
- Readiness signal: DOMContentLoaded of the intended address with an HTTP status below 400.

## Pass conditions (all must hold)

| # | Measure | Limit |
|---|---|---|
| 1 | Pages live at the same time | 20, in every sample |
| 2 | Time from first start until all 20 are live | at most 120 s |
| 3 | Pages reloaded, recreated or faulted during the run | 0 |
| 4 | Private memory of Azure and all browser processes, highest sample | at most 8 GB |
| 5 | Growth of private memory from the first to the last third | at most 25% |
| 6 | Delay of the user-interface thread, 95th percentile | at most 100 ms |
| 7 | Tab switch until the page draws again, 95th percentile | at most 1,000 ms |

CPU use and frame rate are recorded but have no limit, because a machine without a graphics card says
nothing useful about them.

If a limit fails, the result is a failure. Changing a limit needs a new dated entry here with the reason.
