# Report: Rewrite scaffss in C# as an installable dotnet tool with watch mode

- Plan: [2026-12-12-1856-csharp-rewrite-with-watch.md](2026-12-12-1856-csharp-rewrite-with-watch.md)
- Status: done
- Finished: 2026-12-23 20:03

## Acceptance criteria
| Criterion | Result | Evidence |
|---|---|---|
| AC-1: output byte-identical to golden output captured from `src/scaffss.py` | met | U1 run items (fixture re-captured from Python, `diff -r` clean); `ParityTests` (3 tests incl. mutation test); final e2e with installed tool: `diff -r` shows only the extra `empty-dir/`; final reviewer re-ran the original Python and got identical output |
| AC-2: output folder contents wiped, folder kept/created | met | `StaleOutputFilesAndFoldersAreWiped`, `MissingOutputFolderIsCreated`; final e2e stale file/folder removed |
| AC-3: `{{ name }}` substitution with Python `str()` values; `{{{ }}}` never a variable; no config = no variables | met | `NonStringValuesUsePythonStr`, `LargeIntegersAreRenderedInFull`, `ComponentIncludeIsNotTreatedAsVariable`, `NoConfigFileBuildsAndLeavesPagesUnchanged`, all ported `test_config.py` cases; parity fixture |
| AC-4: non-zero exit + stderr cause for unknown variable, non-object config, missing component, missing `-i`/`-o`; 0 on success | met | `UnknownVariable*`, `NonObjectConfigIsRejected`, `InvalidJsonFailsTheBuild`, `MissingComponent*`, CliTests exit codes 1/2/0; final e2e with installed tool |
| AC-5: `dotnet pack` + `dotnet tool install` works; `--help` lists `-i`, `-o`, `--watch` | met | U2 run item; final e2e pack + `--tool-path` install + `--help` |
| AC-6: watch builds at startup, rebuilds within 2 s, burst = 1 rebuild, output changes ignored | met | 13 `WatchTests` (passed 3× in a row in each crew and in the final review); final e2e rebuilds in ~0.24 s, burst gave exactly 1 rebuild, writes into output gave 0 |
| AC-7: failing build in watch keeps running; recovers after fix; Ctrl+C exits 0 | met | `FailingBuildReportsErrorAndKeepsWatching`, `CancellingReturnsZero`, `SigintExitsWithZero` (subprocess); final e2e |
| AC-8: Python removed; readme and CLAUDE.md describe install, run, `--watch`, `dotnet test` | met | U4 run items; U4-fix1 run items (`dotnet test` documented in both); final review round 2 check |

## Done
- **U1** Golden parity fixture (12 scaffold files, 4 components, config.json, golden `expected/`, `.gitattributes` `* -text`, README with capture procedure). Tester and reviewer PASS.
- **U2** C# tool `src/Scaffss/` (net10.0, BCL only, `PackAsTool`, command `scaffss`), hand-parsed CLI, `SiteBuilder`, `BuildException`, NUnit project with `BuilderTests`, `CliTests`, `TestSite`. Tester (renamed test classes so the plan's filter matched them) and reviewer PASS.
- **U3** Watch mode (`FileSystemWatcher`, debounce, single build loop, output-folder filtering, `Rebuild #n`, error recovery, cancel → 0) with 12 `WatchTests` incl. SIGINT subprocess test. Tester and reviewer PASS.
- **U3-fix1** (added): removed `CliTests.WatchInvokesWatcherStub`, which expected U2's stub and hung once the real watcher existed. Reviewed with U3.
- **U4** `ParityTests`, deleted `src/scaffss.py` and `tests/test_config.py`, rewrote readme usage and CLAUDE.md. Tester and reviewer PASS.
- **Final review round 1: FAIL**, because readme.md didn't document `dotnet test` (AC-8). It also raised minors: Python wording in CLAUDE.md, a public debounce overload beyond the exact API, and `--watch` crashing on a missing input folder.
- **U4-fix1** (fix round 1): readme "Running the tests" section and `--tool-path` install option; C# wording in CLAUDE.md. I also gave the readme's input-folder conventions their own heading while merging. Tester and reviewer PASS.
- **U3-fix2** (fix round 1): debounce overload made `internal` (+ `InternalsVisibleTo`); missing input folder → one-line error, exit 1, in both watch and one-shot modes, checked before the output is wiped. 2 new tests. Tester and reviewer PASS.
- **Final review round 2: PASS.** Build has 0 warnings; `dotnet test Scaffss.slnx` passes 60/60 (4 runs, no flakes); all e2e checks pass.
- Run housekeeping: I committed the staged removal of stale `bin/`/`obj/` output from an earlier run (`3b8ab48`) so worktrees started clean. Crew worktrees were created from `main`, so each wave-2 and fix crew fast-forwarded to the working branch first. The U2 merge hit spurious rename conflicts between stale build copies and U1's fixtures, which I resolved by keeping U1's files (verified identical).

## Not done
None. Remaining minor, non-blocking notes from the reviews:
- Floats in exponent form render as `1E+20` rather than Python's `1e+20`, and nested objects/arrays render as raw JSON. AC-3 and the plan's out-of-scope list exclude these.
- `SigintExitsWithZero` has a fixed 300 ms sleep before sending the signal (passed every run).
- `Watcher` also catches `IOException`/`UnauthorizedAccessException` as a safety net, even though `SiteBuilder` already wraps them in `BuildException`.
- Invalid UTF-8 in `.html`/`.css` is replaced silently, where Python would raise an error.

## Manual checks for you
None. The plan has no `manual:` checks.

## Decisions needed
None for this plan. From the plan's risks: the personal-website Makefile (gitignored, outside this repo) still calls the Python script. Update it to `scaffss -i … -o …` (optionally `--watch`) after merging.

## Run statistics

_Added by agent-team from the run's live board. Times are local._

### Overview

| Measure | Value |
|---|---|
| Status | done |
| Started | 2026-12-23 19:32 |
| Finished | 2026-12-23 20:04 |
| Time | 32m13 |
| Units passed | 4 of 4, in 2 waves |
| Final review | passed, attempt 2 of 2 |
| Fix rounds | 3 |
| Issues found | 3 (3 minor) |
| Issues still open | 0 |
| Agents | 20 finished |
| Agent time | 28m56 in total across agents |
| Tokens | 10.62M (output 144.0k, input 374, cache read 9.99M, cache write 487.1k) |
| Estimated cost | ≈ $6.58 at list prices |

### Units

| Unit | Wave | Result | Fix rounds | Issues found | Open | Tokens | Build | Test | Review |
|---|---|---|---|---|---|---|---|---|---|
| U1 Golden parity fixture captured from Python | 1 | passed | 0 | 1 minor | none | 128.0k | ✔ sonnet 5.5 0m28 | ✔ sonnet 5.5 0m13 | ✔ sonnet 5.5 0m14 |
| U2 C# tool: project, CLI and build engine | 1 | passed | 0 | none | none | 332.3k | ✔ sonnet 5.5 2m13 | ✔ sonnet 5.5 0m45 | ✔ sonnet 5.5 0m32 |
| U3 Watch mode | 2 | passed | 1 | none | none | 687.7k | ✔ sonnet 5.5 1m39 | ✔ sonnet 5.5 1m27 | ✔ sonnet 5.5 0m26 |
| U4 Parity test, remove Python, update docs | 2 | passed | 1 | 2 minor | none | 283.0k | ✔ sonnet 5.5 0m29 | ✔ sonnet 5.5 0m34 | ✔ sonnet 5.5 0m10 |

### Final review

| Attempts | Result | Issues found | Open | Model and time |
|---|---|---|---|---|
| 2 of 2 | passed | none | none | ✔ opus 5.5 2m20 |

### Models

| Model | Tokens | Share | Output | Input | Cache read | Cache write | Agents | Agent time | Roles |
|---|---|---|---|---|---|---|---|---|---|
| opus 5.5 | 9.19M | 87% | 79.1k | 202 | 8.91M | 206.4k | 2 | 6m32 | final-reviewer, governor |
| sonnet 5.5 | 1.43M | 13% | 64.9k | 172 | 1.09M | 280.7k | 18 | 22m24 | implementer, tester, unit-reviewer |

### Plan usage

| Limit | At start | At end | Used by this run | Resets |
|---|---|---|---|---|
| Session (5-hour) | 28.0% | 38.0% | +10.0% | 2026-12-23 22:20 |
| Week (7-day) | 4.0% | 5.0% | +1.0% | 2026-12-30 02:00 |
