# Report: Rewrite scaffss in C# as an installable dotnet tool with watch mode

- Plan: [2026-12-12-1856-csharp-rewrite-with-watch.md](2026-12-12-1856-csharp-rewrite-with-watch.md)
- Status: done
- Finished: 2026-12-23 19:14

## Acceptance criteria
| Criterion | Result | Evidence |
|---|---|---|
| AC-1: output is byte-identical to the golden output captured from Python | met | `ParityTests`; final e2e `diff -r` with the installed tool; golden files re-checked against the original script |
| AC-2: the output folder is wiped first, and kept or created | met | `BuilderTests`; final e2e with a stale file and folder |
| AC-3: variables are replaced from `config.json`, with Python-style values | met | `BuilderTests` (every `test_config.py` case ported); parity fixture |
| AC-4: failures exit non-zero and name the cause; success exits 0 | met | `BuilderTests`, `CliTests`; final e2e of every listed case |
| AC-5: packs and installs as a dotnet tool, and `--help` lists the options | met | pack, `--tool-path` install and `--help` run in unit and final reviews; `--global` was not run, as the plan requires |
| AC-6: `--watch` rebuilds within 2 s, once per burst, never because of its own output | met | `WatchTests`; final e2e saw changes in the output in 0.22-0.24 s, with the output outside and inside the input |
| AC-7: errors don't stop `--watch`, and Ctrl+C exits 0 | met | `WatchTests` (including a SIGINT subprocess test); final e2e |
| AC-8: Python files deleted, docs updated | met | file and grep checks; U4 and final reviews |

## Done
- U1: golden parity fixture captured from the Python version. Passed first time.
- U2: C# tool, CLI and build engine. Passed its first unit review; one fix round after the first final review.
- U3: watch mode. One fix round after its first unit review.
- U4: parity test, Python removal and docs. Passed its first unit review; one fix round after the first final review.
- The combined build has 0 warnings, and all 116 tests pass with none skipped.

Problems found and fixed:
- U3 review: a file changing more often than every 200 ms blocked rebuilds indefinitely. Three minor watch-mode findings were handled in the same round, one of them by documenting the limit.
- Final review 1 (FAIL): the build recursed without end when the output was inside `scaffold/`, and the readme didn't say how to run the tests.
- Final review 2 (PASS): no blockers or majors, two minors (see Decisions needed and Known limits).

Departures from the plan's wording:
- The debounce wait is capped at about 1 second. The U3 brief waits for a quiet gap with no limit, which can't meet AC-6's 2 seconds in a busy folder.
- `--watch` exits 1 without touching the output if the input folder doesn't exist at startup. The plan doesn't cover this case.
- The burst and continuous-write tests use the real 200 ms debounce instead of 50 ms.
- The governor made small edits to `CLAUDE.md` and `readme.md` after wave 2, to match the finished watcher. The final reviews covered them.

Known limits:
- With the output inside `scaffold/`, the output also holds one nested copy of site files, as in Python. Variables in that copy are expanded a second time, which can fail the build if a config value contains `{{ name }}`. If `scaffold/build` doesn't exist yet, Python's first run has no nested copy but the C# version's does; later runs match.
- Arrays and objects in `config.json` are inserted as raw JSON, not Python's `str()` form (out of scope in the plan).
- An edit that keeps both a file's size and modified time isn't noticed by `--watch`.
- While a file changes constantly, the site rebuilds about once a second, and any build error is repeated each time.
- A site that takes more than about a second to build can go past 2 seconds. No test covers slow builds.
- Not covered by tests: recovery after a `FileSystemWatcher` error, files deleted during a build, and the loss of only the rename handler.

Correction to the Run statistics below: the board recorded no issues, but the reviews found 3 majors and 10 minors.
- Unit reviews: U2 had 1 minor, U3 had 1 major and 3 minors, U4 had 2 minors, and the U2 fix had 1 minor.
- Final reviews: the first had 2 majors and 1 minor, the second had 2 minors. The missing-input minor is counted in both.
- The board counts 4 fix rounds. By unit there were 3: one each for U2, U3 and U4, with U2's and U4's run in parallel after the first final review.

## Not done
None.

## Manual checks for you
None in the plan. After merging, the personal-website Makefile (outside this repository) needs to call `scaffss -i … -o …` instead of the Python script.

## Decisions needed
Neither of these blocks the work. Both behaviours were carried over from Python and kept because the plan doesn't ask for guards.
- Should a one-shot build with a missing input folder fail instead of wiping the output and exiting 0? `--watch` already refuses.
- Should the tool refuse an output folder that is, or contains, the input folder? At the moment that deletes the source files.

## Run statistics

_Added by agent-team from the run's live board. Times are local._

### Overview

| Measure | Value |
|---|---|
| Status | done |
| Started | 2026-12-23 17:29 |
| Finished | 2026-12-23 19:14 |
| Time | 1h44 |
| Units passed | 4 of 4, in 2 waves |
| Final review | passed, attempt 2 of 2 |
| Fix rounds | 4 |
| Issues found | 0 (none) |
| Issues still open | 0 |
| Agents | 23 finished |
| Agent time | 1h49 in total across agents |
| Tokens | 12.02M (output 264.4k, input 394, cache read 10.69M, cache write 1.07M) |
| Estimated cost | ≈ $13.50 at list prices |

### Units

| Unit | Wave | Result | Fix rounds | Issues found | Open | Tokens | Build | Test | Review |
|---|---|---|---|---|---|---|---|---|---|
| U1 Golden parity fixture captured from Python | 1 | passed | 0 | none | none | 155.3k | ✔ opus 5.6 0m58 | ✔ opus 5.6 0m16 | ✔ opus 5.6 0m27 |
| U2 C# tool: project, CLI and build engine | 1 | passed | 1 | none | none | 1.55M | ✔ opus 5.6 4m23 | ✔ opus 5.6 8m33 | ✔ opus 5.6 4m21 |
| U3 Watch mode | 2 | passed | 1 | none | none | 1.69M | ✔ opus 5.6 7m50 | ✔ opus 5.6 11m37 | ✔ opus 5.6 5m03 |
| U4 Parity test, remove Python, update docs | 2 | passed | 1 | none | none | 642.8k | ✔ opus 5.6 1m13 | ✔ opus 5.6 1m05 | ✔ opus 5.6 1m17 |

### Final review

| Attempts | Result | Issues found | Open | Model and time |
|---|---|---|---|---|
| 2 of 2 | passed | none | none | ✔ opus 5.6 3m19 |

### Models

| Model | Tokens | Share | Output | Input | Cache read | Cache write | Agents | Agent time | Roles |
|---|---|---|---|---|---|---|---|---|---|
| opus 5.6 | 12.02M | 100% | 264.4k | 394 | 10.69M | 1.07M | 23 | 1h49 | final-reviewer, governor, implementer, tester, unit-reviewer |

### Plan usage

| Limit | At start | At end | Used by this run | Resets |
|---|---|---|---|---|
| Session (5-hour) | 2.0% | 26.0% | +24.0% | 2026-12-23 22:20 |
| Week (7-day) | 0.0% | 4.0% | +4.0% | 2026-12-30 02:00 |
