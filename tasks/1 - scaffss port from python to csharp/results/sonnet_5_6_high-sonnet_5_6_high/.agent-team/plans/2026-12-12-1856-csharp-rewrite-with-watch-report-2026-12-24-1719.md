# Report: Rewrite scaffss in C# as an installable dotnet tool with watch mode

- Plan: [2026-12-12-1856-csharp-rewrite-with-watch.md](2026-12-12-1856-csharp-rewrite-with-watch.md)
- Status: done
- Finished: 2026-12-24 17:19

## Acceptance criteria
| Criterion | Result | Evidence |
|---|---|---|
| AC-1: output is byte-identical to the Python's | met | `ParityTests`; U1 recapture `diff -r` clean; final e2e with the installed tool differs only by the extra empty `empty-dir/` |
| AC-2: output folder is emptied and kept | met | `BuilderTests`; final e2e removed stale files and folders |
| AC-3: variables are replaced as specified | met | `BuilderTests`; U2 unit review found 0 mismatches in success or failure over 3200 generated sites, compared with the Python |
| AC-4: each error case exits non-zero and names the cause | met | `BuilderTests`, `CliTests`; final e2e (unknown variable exits 1, missing `-i` or `-o` exits 2, bad config and missing component exit 1) |
| AC-5: packs, installs and shows help | met | U2 run item and final e2e, using `--tool-path` |
| AC-6: watch mode rebuilds, debounces and ignores output | met | `WatchTests`; U3 real-CLI checks; final e2e (component edit visible in 0.24 s, 5-write burst gave 1 rebuild) |
| AC-7: errors don't stop the watcher, Ctrl+C exits 0 | met | `WatchTests`, including the SIGINT subprocess test; final e2e |
| AC-8: Python removed and docs updated | met | U4 run items and unit review; final review check of README commands |

## Done
- The C# tool is in `src/Scaffss/` (BCL only), with `--watch`. `src/scaffss.py` and `tests/test_config.py` are deleted, and `readme.md` and `CLAUDE.md` are updated.
- All four units passed their tests and unit review without a fix round. The final review passed first time.
- On the merged tree, `dotnet build -warnaserror` gives 0 warnings and `dotnet test` gives 107 passed, 0 failed, 0 skipped, with 5 more clean repeat runs in the final review.
- Model and effort: the governor and all 13 agents ran on `claude-sonnet-5-6` at high effort, confirmed from their transcripts. The global `~/.claude/agents` files name other settings; the repository's files override them.
- Changes made by the governor:
  - Added a `dotnet test` section to `readme.md`. U4's tester found AC-8 needed it and the unit brief had not asked for it.
  - Added one sentence to the fixture README about the platform the golden files were captured on.
  - Removed the untracked `tests/__pycache__/`.
- Differences from the plan's wording:
  - The fixture uses `123456789012345678901234567890`, because the plan's example `12345678901234567890` is not above 2^64.
  - `ParityTests` builds through `Cli.Run`, not `SiteBuilder.Build` directly.
  - The watch burst test uses the 200 ms default debounce, not 50 ms, and one watch test sleeps 300 ms to simulate a slow build. Both U3 reviewers accepted these.

## Not done
No unit or criterion is unfinished. These minor findings were left open.

Watch mode:
- If `scaffold/` or `components/` is a symlink to a folder outside the input, edits there don't trigger a rebuild.
- An output folder spelled through `/System/Volumes/Data/...` is not recognised, so the tool rebuilds in a loop.
- Deleting the whole input folder leaves the old output in place until the folder is recreated.
- With output at `input/build/site`, deleting `input/build` causes two rebuilds.
- The watcher's error handler writes to stderr from another thread and does not restart a stopped watcher.
- On a case-sensitive volume, a folder differing from the output only in case would be ignored.
- When the tool is started with `&` from a non-interactive script, it inherits an ignored SIGINT, so `kill -INT` doesn't stop it. The Ctrl+C test fails if `dotnet test` is started that way.
- The rename test still passes on macOS with the `Renamed` handler removed, so it does not protect that handler.

Parity and CLI:
- The argparse shorthands `-ipath`, `-i=path`, `--input` and `--output` now exit 2.
- A `config.json` holding `NaN`, `Infinity`, a lone surrogate or very deep nesting fails the build, even if no page uses the value.
- Floats, arrays and objects render differently from Python. The plan puts this out of scope.

Tests:
- A `.DS_Store` file in the parity fixtures makes `ParityTests` fail.

## Manual checks for you
None in the plan. After merging, update the personal-website Makefile, which still calls `python3.12 scaffss.py`, to `scaffss -i ... -o ...`.

## Decisions needed
Nothing blocks merging. One follow-up is worth deciding, because it can delete files. Both cases behave as the Python did:
- A one-shot build with a mistyped `-i` empties the output folder and exits 0. `--watch` rejects the same input.
- `-o` equal to the input folder, or a folder containing it, deletes the input.

A guard in `SiteBuilder.Build` that fails before wiping would fix both without changing the output of any valid build.

## Run statistics

_Added by agent-team from the run's live board. Times are local._

### Overview

| Measure | Value |
|---|---|
| Status | done |
| Started | 2026-12-24 16:01 |
| Finished | 2026-12-24 17:19 |
| Time | 1h17 |
| Units passed | 4 of 4, in 2 waves |
| Final review | passed, attempt 1 of 2 |
| Fix rounds | 0 |
| Issues found | 0 (none) |
| Issues still open | 0 |
| Agents | 13 finished |
| Agent time | 1h08 in total across agents |
| Tokens | 9.55M (output 267.7k, input 354, cache read 8.54M, cache write 737.6k) |
| Estimated cost | ≈ $5.55 at list prices |

### Units

| Unit | Wave | Result | Fix rounds | Issues found | Open | Tokens | Build | Test | Review |
|---|---|---|---|---|---|---|---|---|---|
| U1 Golden parity fixture captured from Python | 1 | passed | 0 | none | none | 250.2k | ✔ sonnet 5.6 1m11 | ✔ sonnet 5.6 0m41 | ✔ sonnet 5.6 0m27 |
| U2 C# tool: project, CLI and build engine | 1 | passed | 0 | none | none | 1.33M | ✔ sonnet 5.6 4m04 | ✔ sonnet 5.6 2m58 | ✔ sonnet 5.6 11m58 |
| U3 Watch mode | 2 | passed | 0 | none | none | 2.25M | ✔ sonnet 5.6 10m42 | ✔ sonnet 5.6 8m42 | ✔ sonnet 5.6 12m10 |
| U4 Parity test, remove Python, update docs | 2 | passed | 0 | none | none | 757.1k | ✔ sonnet 5.6 1m56 | ✔ sonnet 5.6 2m50 | ✔ sonnet 5.6 2m08 |

### Final review

| Attempts | Result | Issues found | Open | Model and time |
|---|---|---|---|---|
| 1 of 2 | passed | none | none | ✔ sonnet 5.6 8m25 |

### Models

| Model | Tokens | Share | Output | Input | Cache read | Cache write | Agents | Agent time | Roles |
|---|---|---|---|---|---|---|---|---|---|
| sonnet 5.6 | 9.55M | 100% | 267.7k | 354 | 8.54M | 737.6k | 13 | 1h08 | final-reviewer, governor, implementer, tester, unit-reviewer |

### Plan usage

| Limit | At start | At end | Used by this run | Resets |
|---|---|---|---|---|
| Session (5-hour) | 17.0% | 30.0% | +13.0% | 2026-12-24 19:40 |
| Week (7-day) | 7.0% | 9.0% | +2.0% | 2026-12-30 02:00 |
