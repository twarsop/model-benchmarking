# Report: Rewrite scaffss in C# as an installable dotnet tool with watch mode

- Plan: [2026-12-12-1856-csharp-rewrite-with-watch.md](2026-12-12-1856-csharp-rewrite-with-watch.md)
- Status: done
- Finished: 2026-12-24 15:51

## Acceptance criteria
| Criterion | Result | Evidence |
|---|---|---|
| AC-1: output is byte-identical to the Python version's golden output | met | `ParityTests` (7 tests); final e2e `diff -r` with the installed tool; the C# and Python versions also agreed on 1,500 random sites (U2 review) and 150 more (final review) |
| AC-2: output folder emptied before each build, but kept or created | met | `BuilderTests`; final e2e with a stale file and folder |
| AC-3: variables replaced from `config.json` | met | `BuilderTests`, golden files, random comparison |
| AC-4: non-zero exit and a clear message for each error case | met | `BuilderTests`, `CliTests`; every case run with the installed tool |
| AC-5: packs and installs as a dotnet tool, and `--help` lists the options | met | Pack, `--tool-path` install and `--help`, run by the U2 crew and the final reviewer. `--global` was not run, as the plan requires |
| AC-6: `--watch` rebuilds within 2 s, once per burst, and ignores the output | met, with edge-case exceptions | `WatchTests`; final e2e (changes appeared in about 0.25 s). See the watch-mode items under Not done |
| AC-7: watch mode survives failed builds, and Ctrl+C exits 0 | met | `WatchTests`, including a subprocess SIGINT test; final e2e |
| AC-8: Python deleted and docs updated | met | Files absent, no matches for the old names in either doc, U4 and final reviews |

## Done
- U1: golden parity fixture captured from the Python version.
- U2: C# tool (`src/Scaffss/`): project, CLI and build engine.
- U3: watch mode.
- U4: parity test, Python removed, `readme.md` and `CLAUDE.md` rewritten.
- All four units passed testing and review with no fix rounds, and the final review passed first time.
- On the merged tree, `dotnet build Scaffss.slnx -warnaserror` gives 0 warnings and `dotnet test Scaffss.slnx` passes 85 of 85.
- The governor made one small edit while merging: the fixture README now says which commit still has the Python source and clears `expected/` before a recapture.

## Not done
No unit or criterion failed. The reviewers left these minor findings, which were not fixed.

Watch mode:
- **Constant writes delay the rebuild.** If something under the input is written more often than every 200 ms, the rebuild waits until the writes stop. Reproduced: 4 s of writes gave no rebuild until they ended. Fix: cap the total wait.
- **An edit that keeps both size and modified time is missed.** Reproduced, but it needs a tool that restores the old timestamp. Volumes with coarse timestamps might also be affected. Fix: compare file contents.
- **The output could be wiped if the input folder vanishes just after an edit** (within about 200 ms). Found by reading the code, not reproduced. Deleting the input folder on its own leaves the output alone. Fix: skip the build when the input folder is missing.
- **Edits aren't noticed when `scaffold/` links to a folder outside the input.** Reproduced; the build itself does follow the link.
- **Large sites can't meet 2 s.** A 3,000-page test site took about 4.6 s per build, because every rebuild is a full one, as planned.

Building:
- **A mistyped `-i` empties the output and exits 0**, as in Python. `--watch` reports an error instead.
- **`-o` through a symlinked folder and `..` can empty the wrong folder** (for example `-o link/../build`). Reproduced; Python resolves this path correctly.

Tests:
- The mid-build edit test doesn't assert that there is exactly one follow-up build.
- No test covers the event-level output filter on its own.
- The Ctrl+C test fails if the test run itself was started with SIGINT ignored, as in some CI wrappers and background shell jobs.

## Manual checks for you
None in the plan. Its risks section has one follow-up for you: the personal-website Makefile still calls `python3.12 scaffss.py`, so change it to `scaffss -i … -o …` (optionally with `--watch`) after merging.

## Decisions needed
None block this work. Two things to consider:
- **Guard the output folder?** An output folder that contains the input deletes the source, as the Python version did. The docs warn about it, but the tool doesn't stop it. A guard would be a deliberate change from the Python behaviour, as would rejecting a mistyped `-i`.
- **Error in the plan:** it says the Python source can be recovered from commit `6ef042a`, which isn't in this repository. Use `85813da`.

## Run statistics

_Added by agent-team from the run's live board. Times are local._

### Overview

| Measure | Value |
|---|---|
| Status | done |
| Started | 2026-12-24 14:57 |
| Finished | 2026-12-24 15:51 |
| Time | 54m27 |
| Units passed | 4 of 4, in 2 waves |
| Final review | passed, attempt 1 of 2 |
| Fix rounds | 0 |
| Issues found | 0 (none) |
| Issues still open | 0 |
| Agents | 13 finished |
| Agent time | 57m07 in total across agents |
| Tokens | 6.47M (output 221.4k, input 258, cache read 5.60M, cache write 654.1k) |
| Estimated cost | ≈ $6.07 at list prices |

### Units

| Unit | Wave | Result | Fix rounds | Issues found | Open | Tokens | Build | Test | Review |
|---|---|---|---|---|---|---|---|---|---|
| U1 Golden parity fixture captured from Python | 1 | passed | 0 | none | none | 256.5k | ✔ sonnet 5.6 1m38 | ✔ sonnet 5.6 0m29 | ✔ sonnet 5.6 0m30 |
| U2 C# tool: project, CLI and build engine | 1 | passed | 0 | none | none | 769.1k | ✔ sonnet 5.6 3m46 | ✔ sonnet 5.6 1m26 | ✔ sonnet 5.6 6m26 |
| U3 Watch mode | 2 | passed | 0 | none | none | 1.30M | ✔ sonnet 5.6 10m56 | ✔ sonnet 5.6 11m06 | ✔ sonnet 5.6 12m14 |
| U4 Parity test, remove Python, update docs | 2 | passed | 0 | none | none | 639.7k | ✔ sonnet 5.6 1m49 | ✔ sonnet 5.6 1m22 | ✔ sonnet 5.6 1m04 |

### Final review

| Attempts | Result | Issues found | Open | Model and time |
|---|---|---|---|---|
| 1 of 2 | passed | none | none | ✔ opus 5.6 4m16 |

### Models

| Model | Tokens | Share | Output | Input | Cache read | Cache write | Agents | Agent time | Roles |
|---|---|---|---|---|---|---|---|---|---|
| opus 5.6 | 3.50M | 54% | 53.0k | 86 | 3.29M | 157.3k | 1 | 4m16 | final-reviewer, governor |
| sonnet 5.6 | 2.97M | 46% | 168.3k | 172 | 2.31M | 496.7k | 12 | 52m51 | implementer, tester, unit-reviewer |

### Plan usage

| Limit | At start | At end | Used by this run | Resets |
|---|---|---|---|---|
| Session (5-hour) | 4.0% | 16.0% | +12.0% | 2026-12-24 19:40 |
| Week (7-day) | 6.0% | 7.0% | +1.0% | 2026-12-30 02:00 |
