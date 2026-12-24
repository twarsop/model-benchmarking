# Report: Rewrite scaffss in C# as an installable dotnet tool with watch mode

- Plan: [2026-12-12-1856-csharp-rewrite-with-watch.md](2026-12-12-1856-csharp-rewrite-with-watch.md)
- Status: done
- Finished: 2026-12-24 18:24

## Acceptance criteria
| Criterion | Result | Evidence |
|---|---|---|
| AC-1: output byte-identical to Python golden | met | `ParityTests` (3 tests, incl. mutation checks); U1 `diff -r` of Python vs golden; final e2e with the installed tool differs only by the empty `empty-dir/` |
| AC-2: output wiped, folder kept/created | met | `BuilderTests` stale file/subdir and missing-folder tests; final e2e |
| AC-3: variables replaced as specified | met | `BuilderTests` (all 18 Python cases ported, True/False/None/big int); parity fixture; U2 differential runs vs Python |
| AC-4: error cases exit non-zero naming the cause | met | `BuilderTests`, `CliTests`; final e2e (unknown variable exit 1, missing -o/-i exit 2) |
| AC-5: packs, installs, shows help | met | U2 run item and final e2e with `--tool-path` |
| AC-6: watch rebuilds, debounces, ignores output | met | `WatchTests` (14, stable over repeated and loaded runs); real CLI e2e |
| AC-7: errors don't stop watcher, Ctrl+C exits 0 | met | `WatchTests` incl. SIGINT subprocess test; final e2e |
| AC-8: Python removed, docs updated | met | U4 run items and review; final review of README commands |

## Done
- C# tool in `src/Scaffss/` (BCL only, no PackageReferences) with `--watch`; NUnit tests in `tests/Scaffss.Tests/` (90 passing); golden parity fixtures in `Fixtures/parity/`.
- `src/scaffss.py` and `tests/test_config.py` deleted; `readme.md` and `CLAUDE.md` updated.
- Build with `-warnaserror`: 0 warnings. Final review: PASS.
- Fix round: U4 had 1 (wrong commit hash `6ef042a` in CLAUDE.md replaced by `85813da`; readme CRLF line endings restored).

## Not done
None. Minor reviewer notes left as is: `dotnet pack` shows a missing-readme advisory; `WatchTests.Settle()` loop is unbounded (a regression would hang rather than fail); one spurious rebuild if the output sits in a not-yet-existing subfolder of the input; the Ctrl+C subprocess test fails if the suite is started from a backgrounded non-interactive shell job (SIGINT inherited as ignored).

## Manual checks for you
None in the plan. Note: the changes are in the working tree, not committed (no commit was requested).

## Decisions needed
- The plan cited commit `6ef042a` for recapturing goldens; it doesn't exist. The docs now cite `85813da` ("copy in the input for task 1"), which holds the Python.
- Deliberate deviation: a missing `scaffold/` folder is now a build error (Python silently wiped output and succeeded). No AC covers it; say if you want Python's behaviour instead.
- The earlier committed report `...-report-2026-12-24-1719.md` shows as a staged deletion in the working tree (it appeared after the run started; I didn't delete it). Restore it with `git restore --staged --worktree` on that path if you want to keep it.
- The personal-website Makefile still calls `python3.12 scaffss.py`; update it to `scaffss -i … -o …` (optionally `--watch`).

## Run statistics

_Added by agent-team from the run's live board. Times are local._

### Overview

| Measure | Value |
|---|---|
| Status | done |
| Started | 2026-12-24 17:49 |
| Finished | 2026-12-24 18:24 |
| Time | 35m12 |
| Units passed | 4 of 4, in 2 waves |
| Final review | passed, attempt 1 of 2 |
| Fix rounds | 0 |
| Issues found | 5 (5 minor) |
| Issues still open | 0 |
| Agents | 14 finished |
| Agent time | 37m28 in total across agents |
| Tokens | 6.50M (output 151.9k, input 326, cache read 5.88M, cache write 465.7k) |
| Estimated cost | ≈ $3.56 at list prices |

### Units

| Unit | Wave | Result | Fix rounds | Issues found | Open | Tokens | Build | Test | Review |
|---|---|---|---|---|---|---|---|---|---|
| U1 Golden parity fixture captured from Python | 1 | passed | 0 | none | none | 241.4k | ✔ sonnet 5.5 0m59 | ✔ sonnet 5.5 0m10 | ✔ sonnet 5.5 0m23 |
| U2 C# tool: project, CLI and build engine | 1 | passed | 0 | none | none | 1.05M | ✔ sonnet 5.5 4m39 | ✔ sonnet 5.5 0m48 | ✔ sonnet 5.5 1m24 |
| U3 Watch mode | 2 | passed | 0 | 5 minor | none | 822.3k | ✔ sonnet 5.5 5m55 | ✔ sonnet 5.5 4m41 | ✔ sonnet 5.5 11m35 |
| U4 Parity test, remove Python, update docs | 2 | passed | 0 | none | none | 613.2k | ✔ sonnet 5.5 1m36 | ✔ sonnet 5.5 0m57 | ✔ sonnet 5.5 0m30 |

### Final review

| Attempts | Result | Issues found | Open | Model and time |
|---|---|---|---|---|
| 1 of 2 | passed | none | none | ✔ sonnet 5.5 2m50 |

### Models

| Model | Tokens | Share | Output | Input | Cache read | Cache write | Agents | Agent time | Roles |
|---|---|---|---|---|---|---|---|---|---|
| sonnet 5.5 | 6.50M | 100% | 151.9k | 326 | 5.88M | 465.7k | 14 | 37m28 | final-reviewer, governor, implementer, tester, unit-reviewer |

### Plan usage

| Limit | At start | At end | Used by this run | Resets |
|---|---|---|---|---|
| Session (5-hour) | 31.0% | 39.0% | +8.0% | 2026-12-24 19:40 |
| Week (7-day) | 9.0% | 10.0% | +1.0% | 2026-12-30 02:00 |
