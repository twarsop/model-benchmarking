# Report: Rewrite scaffss in C# as an installable dotnet tool with watch mode

- Plan: [2026-12-12-1856-csharp-rewrite-with-watch.md](2026-12-12-1856-csharp-rewrite-with-watch.md)
- Status: done
- Finished: 2026-12-20 14:30

## Acceptance criteria
| Criterion | Result | Evidence |
|---|---|---|
| AC-1: output is byte-identical to the Python golden files | met | `ParityTests`; installed tool's output compared with `expected/` by `diff -r`; golden files re-checked against the original Python |
| AC-2: output is wiped before a build, and the folder is kept or created | met | `BuilderTests`; stale file and folder removed by the installed tool |
| AC-3: variables are replaced from `config.json`, matching Python's rendering | met | `BuilderTests`, `ParityTests` |
| AC-4: errors exit non-zero and name the cause; success exits 0 | met | `CliTests`, `BuilderTests`; every case run with the installed tool |
| AC-5: packs and installs as a dotnet tool; `--help` lists the options | met | pack, `--tool-path` install and `--help` in the final review; `CliTests` |
| AC-6: watch mode rebuilds within 2 s, once per burst, ignoring the output | met | `WatchTests`; installed tool rebuilt in 0.42-0.45 s, with one rebuild for a 5-write burst |
| AC-7: watch mode survives failed builds; Ctrl+C exits 0 | met | `WatchTests` (including a subprocess SIGINT test); same scenario with the installed tool |
| AC-8: Python removed and docs updated | met | file checks; `readme.md` and `CLAUDE.md` reviewed |

## Done
- U1: parity fixture with 13 pages and assets, and golden output captured from the Python version. Passed first time.
- U2: C# tool on .NET 10 with no package dependencies: command line, build engine and packaging. Passed first time.
- U3: watch mode. Passed after 2 fix rounds:
  - Round 1: a burst of writes starting about 200 ms after a build caused two rebuilds.
  - Round 2: the first fix let steady saving (every 300-350 ms) hold off rebuilds. An unbuilt change now waits about 1 s at most.
- U4: parity test, Python files removed, `readme.md` and `CLAUDE.md` rewritten. Passed first time.
- The governor made two wording edits to `CLAUDE.md` while merging: the 1 s wait limit, and that floats, arrays and nested objects aren't covered by parity.
- Final review: PASS on the first attempt. Build has 0 warnings; 99 tests passed, 0 failed, 0 skipped, three times in a row.

## Not done
No acceptance criteria are outstanding. These minor review findings were left as they are:
- Watch mode misses a file replaced by another with exactly the same size and modified time (for example with `mv` or `cp -p`). Ordinary edits are picked up.
- The control characters U+001C to U+001F inside braces count as whitespace in Python but not in the C#.
- `config.json` with an escaped lone surrogate, or nested more than 64 levels deep, is rejected; Python accepted both.
- The recapture steps in `Fixtures/parity/README.md` don't clear `expected/` first, so a recapture could leave stale golden files.
- One cancellation test uses fixed delays to choose when to cancel, which departs from the plan's testing approach.

## Manual checks for you
None. The plan has no `manual:` checks. The install was tested with `--tool-path` only, not `--global`, as the plan requires.

After merging, update the personal-website Makefile (outside this repo), which the plan says still calls the Python script.

## Decisions needed
Neither of these blocks the work. Both are inherited from the Python version, and the plan doesn't cover them:
1. Should an output folder that is the input folder, or contains it, be refused? Today the build deletes the site's source files and exits 0.
2. Should a one-shot build with a missing input folder fail? Today a mistyped `-i` empties the output folder and exits 0. Watch mode already refuses a missing input folder.

## Run statistics

_Added by agent-team from the run's live board. Times are local._

### Overview

| Measure | Value |
|---|---|
| Status | done |
| Started | 2026-12-20 12:51 |
| Finished | 2026-12-20 14:30 |
| Time | 1h38 |
| Units passed | 4 of 4, in 2 waves |
| Final review | passed, attempt 1 of 2 |
| Fix rounds | 2 |
| Issues found | 0 (none) |
| Issues still open | 0 |
| Agents | 17 finished |
| Agent time | 1h41 in total across agents |
| Tokens | 9.02M (output 215.6k, input 300, cache read 8.02M, cache write 785.4k) |
| Estimated cost | ≈ $10.57 at list prices |

### Units

| Unit | Wave | Result | Fix rounds | Issues found | Open | Tokens | Build | Test | Review |
|---|---|---|---|---|---|---|---|---|---|
| U1 Golden parity fixture captured from Python | 1 | passed | 0 | none | none | 180.8k | ✔ opus 1m16 | ✔ opus 0m22 | ✔ opus 0m26 |
| U2 C# tool: project, CLI and build engine | 1 | passed | 0 | none | none | 683.5k | ✔ opus 4m09 | ✔ opus 3m16 | ✔ opus 2m03 |
| U3 Watch mode | 2 | passed | 2 | none | none | 2.13M | ✔ opus 8m06 | ✔ opus 27m17 | ✔ opus 7m21 |
| U4 Parity test, remove Python, update docs | 2 | passed | 0 | none | none | 433.9k | ✔ opus 1m52 | ✔ opus 2m19 | ✔ opus 1m50 |

### Final review

| Attempts | Result | Issues found | Open | Model and time |
|---|---|---|---|---|
| 1 of 2 | passed | none | none | ✔ opus 7m26 |

### Models

| Model | Tokens | Share | Output | Input | Cache read | Cache write | Agents | Agent time | Roles |
|---|---|---|---|---|---|---|---|---|---|
| opus | 9.02M | 100% | 215.6k | 300 | 8.02M | 785.4k | 17 | 1h41 | final-reviewer, governor, implementer, tester, unit-reviewer |

### Plan usage

| Limit | At start | At end | Used by this run | Resets |
|---|---|---|---|---|
| Session (5-hour) | 4.0% | 38.0% | +34.0% | 2026-12-20 17:40 |
| Week (7-day) | 18.0% | 22.0% | +4.0% | 2026-12-23 02:00 |
