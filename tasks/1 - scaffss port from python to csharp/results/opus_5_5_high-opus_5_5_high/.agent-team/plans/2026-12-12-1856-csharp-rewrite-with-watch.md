# Plan: Rewrite scaffss in C# as an installable dotnet tool with watch mode

Status: ready
Format: agent-team-plan/1

## Goal
Re-implement the scaffss static-site generator (currently `src/scaffss.py`) in C# on .NET 10, packaged as a dotnet tool with the command name `scaffss`. For the same input folder, it must produce byte-identical output files to the Python version. It adds an opt-in `--watch` mode that rebuilds the output automatically whenever anything in the input folder changes, so sites such as personal-website (input `src/`, output `build/`) no longer need a manual rebuild command. The Python implementation and its tests are then removed, and the docs are updated.

## Out of scope
- Publishing the package to nuget.org; the tool is packed and installed from a local folder only
- Incremental rebuilds; every rebuild wipes the output and rebuilds everything
- A preview HTTP server or live-reload in the browser
- New templating features, such as multiple components per line, recursive component expansion or partial-line includes
- Fixing Python quirks that affect output, such as indentation taken from the first `{` on the line, or a component without a trailing newline joining onto the next line; these are kept for parity
- Rendering floats, arrays or nested objects from config.json the way Python's `str()` would; only strings, integers, booleans and null need to match
- Keeping console and error messages word-for-word identical to Python's; only their meaning, and the exit codes, need to match
- Changes to the personal-website repo or the gitignored Makefile

## Acceptance criteria
- AC-1: Running `scaffss -i <input> -o <output>` (or `--input-folder`/`--output-folder`) on a fixture input folder produces an output tree whose files are byte-identical to golden output captured from `src/scaffss.py` before it's deleted. The fixture covers nested scaffold directories, an empty subdirectory, binary/non-html/css files copied verbatim, indented component includes, a component without a trailing newline, and variables in both pages and components.
- AC-2: Before building, every existing file and subdirectory under the output folder is deleted, and the output folder itself is kept (or created if it doesn't exist). A stale file left in the output from an earlier build is gone afterwards.
- AC-3: `{{ name }}` tokens in `.html`/`.css` lines, in pages and injected components, are replaced from `config.json`. A string is inserted as-is, an integer in decimal, `true`/`false` as `True`/`False`, and `null` as `None`. `{{{ x }}}` is never treated as a variable. A missing `config.json` means there are no variables.
- AC-4: A one-shot build exits with a non-zero code and a stderr message naming the cause in each of these cases: an unknown variable (the message names the variable and the file), a `config.json` that isn't a JSON object, a referenced component file that doesn't exist, and a missing `-i` or `-o`. A successful build exits 0.
- AC-5: `dotnet pack` produces a nupkg that installs with `dotnet tool install --global --add-source <dir> Scaffss` (or `--tool-path`), after which `scaffss --help` lists `-i`, `-o` and `--watch`.
- AC-6: With `--watch`, the tool does one build at startup. Then, within 2 seconds of a file under the input folder (scaffold, components or config.json) being created, modified, deleted or renamed, it rebuilds and the output reflects the change. A burst of 5 writes within 100 ms causes exactly one rebuild. Changes under the output folder never trigger a rebuild, even when the output folder is inside the input folder.
- AC-7: In `--watch` mode, a failing build (for example an unknown variable) prints the error and the tool keeps running. After the input is fixed, the next change rebuilds successfully. Ctrl+C (SIGINT) stops the watcher with exit code 0.
- AC-8: `src/scaffss.py` and `tests/test_config.py` are deleted, and `readme.md` and `CLAUDE.md` describe installing and running the dotnet tool, the `--watch` flag, and running the NUnit tests with `dotnet test`.

## Repo facts
- build: `dotnet build Scaffss.slnx -warnaserror` (new; the repo has no C# yet. Today's Python needs no build step)
- test: `dotnet test Scaffss.slnx` (new NUnit project). Current baseline: `python3.12 -m unittest discover -s tests` gives 18 passed
- lint: none (no linter configured; `dotnet format` isn't adopted)
- typecheck: none separately; the C# compiler checks types during `dotnet build -warnaserror`
- conventions: Python today: a single file, `src/scaffss.py`, with stdlib only and tests in `tests/` that run the tool as a subprocess against a temp input/output folder (copy the cases in `tests/test_config.py`). New C# layout: solution `Scaffss.slnx` at the repo root; tool project `src/Scaffss/Scaffss.csproj` (net10.0, `PackAsTool`, `ToolCommandName` `scaffss`, `PackageId` `Scaffss`, nullable enabled); test project `tests/Scaffss.Tests/Scaffss.Tests.csproj` (NUnit 4 as produced by `dotnet new nunit -f net10.0`, referencing the tool project); fixtures under `tests/Scaffss.Tests/Fixtures/`. Use only the BCL (System.Text.Json, System.CommandLine is NOT allowed — parse args by hand; FileSystemWatcher for watch). No CI config exists. The `Makefile` is gitignored and personal, so don't rely on it.

## Verification approach
- levels: NUnit tests calling `SiteBuilder.Build`, `Cli.Run` and `Watcher.Run` in-process; a golden-file parity test against output captured from the Python version; a subprocess test only for Ctrl+C (SIGINT); a final e2e that packs, installs to a temp `--tool-path` and runs the installed `scaffss`
- tools: `dotnet test Scaffss.slnx` with NUnit 4, Microsoft.NET.Test.Sdk and NUnit3TestAdapter, as produced by `dotnet new nunit -f net10.0`; no other test dependencies, and the tool itself uses only the BCL
- environment: macOS with the .NET 10 SDK and NuGet network access; tests use temp folders only; the tool is never installed with `--global`, only with `--tool-path` into a temp dir
- hard-to-test: watch timing uses a 50 ms debounce in tests; each test polls for its condition for up to 5 s, then asserts, and measured times are checked against the AC limits (rebuild within 2 s); no fixed sleeps except to confirm that no further rebuild happens; flaky tests count as failures (no retries)
- manual: none
- strictness: `dotnet build Scaffss.slnx -warnaserror` and the full `dotnet test Scaffss.slnx` must pass; there are no excluded failures and no lint
- coverage: a test for every acceptance criterion, including each error case in AC-4 and the error-recovery and Ctrl+C cases in AC-7

## Execution diagram
<!-- Generated from the Units section by validate_plan.py --write-diagram. Don't edit by hand. -->

```mermaid
flowchart LR
    subgraph W1["Wave 1"]
        U1["<b>U1</b> Golden parity fixture captured from Python<br/>AC-1"]
        U2["<b>U2</b> C# tool: project, CLI and build engine<br/>AC-2, AC-3, AC-4, AC-5"]
    end
    subgraph W2["Wave 2"]
        U3["<b>U3</b> Watch mode<br/>AC-6, AC-7"]
        U4["<b>U4</b> Parity test, remove Python, update docs<br/>AC-1, AC-8"]
    end
    FINAL(["Final review"])
    U2 --> U3
    U1 --> U4
    U2 --> U4
    W2 --> FINAL
    classDef unit fill:#E1F5EE,stroke:#0F6E56,color:#04342C
    classDef final fill:#EEEDFE,stroke:#534AB7,color:#26215C
    class U1,U2,U3,U4 unit
    class FINAL final
```

## Units

### U1: Golden parity fixture captured from Python
- Wave: 1
- Owns: `tests/Scaffss.Tests/Fixtures/`
- Reads: `src/scaffss.py`, `tests/test_config.py`
- Depends on: none
- Covers: AC-1
- Brief: Create a fixture input site and capture the Python implementation's output for it as golden files, so the C# port can be checked byte for byte after the Python is deleted. Write `tests/Scaffss.Tests/Fixtures/parity/input/` (with `scaffold/`, `components/` and `config.json`) and `tests/Scaffss.Tests/Fixtures/parity/expected/`. Use only cases that build successfully. The input must include:
  - `config.json` with a string, a version string, a small integer, an integer above 2^64 (e.g. `12345678901234567890`), `true`, `false` and `null`
  - a multi-line component that uses a variable
  - a component whose last line has no trailing newline, included mid-page so the next host line joins onto it
  - includes indented with 4 and 8 spaces, and one indented with two tabs (Python indents it with 2 spaces)
  - several variables on one line, and both `{{title}}` and `{{  title  }}` spacing
  - an invalid identifier such as `{{ 1abc }}`, which is left alone
  - a `.css` page with a variable and an include
  - nested pages at `blog/post-1.html` and `blog/2026/deep.html`
  - a page with CRLF line endings (Python's text mode writes LF)
  - a page starting with a UTF-8 BOM
  - a page with non-ASCII text (é, an emoji)
  - a page whose last line has no newline
  - a `.js` and a `.txt` file containing `{{ title }}` and `{{{ header.html }}}`, which are copied verbatim
  - a small binary `img/pixel.png` containing bytes that aren't valid UTF-8, plus `\r\n`
  
  To capture the golden files, copy `input/` to a temp folder, create an empty directory `scaffold/empty-dir/` in the copy (git can't store empty dirs), and run `python3.12 src/scaffss.py -i <copy> -o <tmp-out>`. Copy everything from `<tmp-out>` except `empty-dir/` into `expected/`. Add `tests/Scaffss.Tests/Fixtures/.gitattributes` containing `* -text` so git never rewrites line endings, and `tests/Scaffss.Tests/Fixtures/parity/README.md` describing the fixture and this capture procedure, including the empty-dir step that the parity test must repeat. Don't create any C# files.
- Verify:
  - run: `find tests/Scaffss.Tests/Fixtures/parity/expected -type f | wc -l` → equals the number of files under `tests/Scaffss.Tests/Fixtures/parity/input/scaffold`
  - run: `cp -R tests/Scaffss.Tests/Fixtures/parity/input <tmp>/in && mkdir <tmp>/in/scaffold/empty-dir && python3.12 src/scaffss.py -i <tmp>/in -o <tmp>/out && rm -r <tmp>/out/empty-dir && diff -r <tmp>/out tests/Scaffss.Tests/Fixtures/parity/expected` → no differences (the golden files really are Python's output)
  - run: `git check-attr text -- tests/Scaffss.Tests/Fixtures/parity/input/scaffold/crlf.html` → reports `text: unset`
  - check: [AC-1] the input contains every case listed in the brief: big integer, true/false/null, a component with no trailing newline, tab-indented include, CRLF page, BOM page, non-ASCII, a page with no final newline, verbatim .js/.txt with brace tokens, and a binary png with non-UTF-8 bytes
  - check: [AC-1] `expected/` contains no `empty-dir`, and the README documents the capture procedure including the empty-dir step

### U2: C# tool: project, CLI and build engine
- Wave: 1
- Owns: `Scaffss.slnx`, `.gitignore`, `src/Scaffss/`, `tests/Scaffss.Tests/Scaffss.Tests.csproj`, `tests/Scaffss.Tests/BuilderTests.cs`, `tests/Scaffss.Tests/CliTests.cs`, `tests/Scaffss.Tests/TestSite.cs`
- Reads: `src/scaffss.py`, `tests/test_config.py`, `CLAUDE.md`, `readme.md`
- Depends on: none
- Covers: AC-2, AC-3, AC-4, AC-5
- Brief: Port `src/scaffss.py` to C# on .NET 10 as a dotnet tool, using only the BCL (no System.CommandLine; parse args by hand). It runs alongside the Python until U4 deletes it.
  - **Projects.** Create `src/Scaffss/Scaffss.csproj` (net10.0, Exe, nullable, `PackAsTool` true, `ToolCommandName` `scaffss`, `PackageId` `Scaffss`, `Version` `1.0.0`, `RootNamespace` `Scaffss`) and `tests/Scaffss.Tests/Scaffss.Tests.csproj` (from `dotnet new nunit -f net10.0`, with a ProjectReference to the tool and `<None Include="Fixtures/**" CopyToOutputDirectory="PreserveNewest" />`). Add both to `Scaffss.slnx` at the repo root, and add `bin/`, `obj/` and `nupkg/` to `.gitignore`.
  - **Public API in `namespace Scaffss`**, which other units rely on exactly:
    - `public sealed record BuildOptions(string InputFolder, string OutputFolder, bool Watch);`
    - `public sealed class BuildException : Exception` (its message is shown to the user)
    - `public static class SiteBuilder { public static void Build(string inputFolder, string outputFolder, TextWriter log); }`, which throws `BuildException` for every expected failure
    - `public static class Cli { public static int Run(string[] args, TextWriter stdout, TextWriter stderr); }`
    - `Program.Main` just returns `Cli.Run(args, Console.Out, Console.Error)`
    - `public static class Watcher { public static int Run(BuildOptions options, TextWriter stdout, TextWriter stderr, CancellationToken token); }` as a stub that writes "watch mode not implemented" to stderr and returns 1. U3 replaces it.
  - **CLI.** Accepts `-i`/`--input-folder`, `-o`/`--output-folder`, `--watch` and `-h`/`--help`. Help goes to stdout, lists all of them, and returns 0. A missing `-i`/`-o` or an unknown argument prints usage to stderr and returns 2. Without `--watch`, call `SiteBuilder.Build`: return 0 on success, or print the message to stderr and return 1 on `BuildException`. With `--watch`, create a CancellationTokenSource, cancel it from `Console.CancelKeyPress` (setting `e.Cancel = true`), and return `Watcher.Run(...)`.
  - **Build semantics.** These match the Python exactly, because output must be byte-identical (U4 checks this against U1's golden files).
    - Delete every file and subdirectory under the output folder but keep the folder, creating it if it's missing.
    - Mirror every directory under `scaffold/`, including empty ones.
    - Process only `.css` and `.html` files; copy every other file byte for byte.
    - Read processed files as UTF-8 without stripping a BOM (decode the bytes yourself; `StreamReader` strips it). Normalise `\r\n` and a lone `\r` to `\n`, split into lines keeping `\n`, and write UTF-8 without adding a BOM.
    - A line containing both `{{{` and `}}}` is an include. The component name is the line with `{{{` and `}}}` removed, then trimmed. Each component line is prefixed with N spaces, where N is the index of the first `{` in the host line, and then has variables injected. A missing component throws `BuildException` naming the component and page.
    - Every other line has variables injected using the regex `(?<!\{)\{\{\s*([A-Za-z_][A-Za-z0-9_]*)\s*\}\}(?!\})`.
    - Values follow Python's `str()`: strings as-is, integers as decimal (use `BigInteger`), `True`/`False`, and `None` for null. Floats, arrays and objects can use any reasonable form.
    - An unknown name throws `BuildException` naming the variable and the file: the component's path for component lines, otherwise the page's path.
    - A missing `config.json` means no variables. Invalid JSON, or JSON that isn't an object, throws `BuildException`.
    - Log `Constructing [n] <relative path>` per file and `Construction complete` at the end, to `log`.
  - **Tests.** `TestSite.cs` is a helper that creates a temp input folder (`scaffold/`, `components/`, optional `config.json`) and output folder, with methods to write files and read output; U3 reuses it. Port every case in `tests/test_config.py` to NUnit in `BuilderTests.cs`, calling `SiteBuilder.Build` directly. Add tests for output wiping and the error cases. Put CLI parsing, help and exit codes in `CliTests.cs`, calling `Cli.Run` with `StringWriter`s.
- Verify:
  - run: `dotnet build Scaffss.slnx -warnaserror` → exits 0 with 0 warnings
  - run: `dotnet test Scaffss.slnx --filter "FullyQualifiedName~BuilderTests|FullyQualifiedName~CliTests"` → all tests pass
  - run: `python3.12 -m unittest discover -s tests` → 18 passed (the Python version still works; U2 didn't break it)
  - run: `dotnet pack src/Scaffss -o <tmp>/nupkg && dotnet tool install --tool-path <tmp>/tools --add-source <tmp>/nupkg Scaffss && <tmp>/tools/scaffss --help` → install succeeds; help exits 0 and lists `-i`, `-o` and `--watch`
  - test: [AC-2] a stale file and a stale subdirectory in the output are gone after a build; the output folder still exists; a missing output folder is created
  - test: [AC-3] every case from `tests/test_config.py` is ported, including whitespace variants, several variables per line, variables in components keeping indentation, nested folders, include not treated as a variable, invalid identifiers left alone, no recursive expansion, and non-html/css files copied verbatim
  - test: [AC-3] `true`/`false`/`null`/`42`/`12345678901234567890` render as `True`/`False`/`None`/`42`/`12345678901234567890`
  - test: [AC-3] no `config.json` builds pages unchanged
  - test: [AC-4] unknown variable in a page throws `BuildException` naming the variable and the page; in a component, naming the component file
  - test: [AC-4] `config.json` that's an array or invalid JSON throws `BuildException`; a missing component throws `BuildException` naming it
  - test: [AC-4] `Cli.Run` returns 1 with the message on stderr for a build error, 2 with usage on stderr for a missing `-i`, a missing `-o` or an unknown argument, and 0 for `--help` and for a successful build
  - test: [AC-5] `Cli.Run(["--help"], …)` output contains `-i`, `--input-folder`, `-o`, `--output-folder` and `--watch`
  - check: [AC-5] `Scaffss.csproj` has `PackAsTool`, `ToolCommandName` `scaffss` and `PackageId` `Scaffss`, targets net10.0, and has no PackageReferences
  - check: [AC-3] processed files are read without stripping a BOM, CRLF/CR are normalised to LF, and output is written as UTF-8 without an added BOM

### U3: Watch mode
- Wave: 2
- Owns: `src/Scaffss/Watcher.cs`, `tests/Scaffss.Tests/WatchTests.cs`
- Reads: `src/Scaffss/`, `tests/Scaffss.Tests/TestSite.cs`, `tests/Scaffss.Tests/Scaffss.Tests.csproj`
- Depends on: U2
- Covers: AC-6, AC-7
- Brief: Replace the stub `Watcher.Run(BuildOptions options, TextWriter stdout, TextWriter stderr, CancellationToken token)` in `src/Scaffss/Watcher.cs` with a real watcher. Keep that signature, plus an overload adding a `TimeSpan debounce` parameter; the default is 200 ms. Don't change other files in `src/Scaffss/`; `Cli` already wires Ctrl+C to the token.
  - **Startup.** Run `SiteBuilder.Build` once, then watch the whole input folder recursively with `FileSystemWatcher` (Created, Changed, Deleted and Renamed, plus file and directory names).
  - **Ignore output changes.** Ignore events whose full path is the output folder or under it, comparing normalised full paths, so an output folder inside the input never triggers rebuilds.
  - **Debounce.** Collapse events into one rebuild once `debounce` passes with no new event. Never run two builds at once; an event during a build schedules exactly one more build afterwards.
  - **Logging.** Before each rebuild after the initial one, write the line `Rebuild #<n>` to stdout, with n starting at 1. Tests count these lines.
  - **Errors.** If any build throws `BuildException` (or an IOException), write the message to stderr and keep watching.
  - **Exit.** When `token` is cancelled, dispose the watcher and return 0.
  
  `WatchTests.cs` runs `Watcher.Run` on a background task with a short debounce, a `CancellationTokenSource` and `TextWriter.Synchronized(new StringWriter())`, and polls with a timeout instead of fixed sleeps. Write the Ctrl+C test as a subprocess: run `dotnet <test-bin>/Scaffss.dll -i … -o … --watch`, wait for the first `Construction complete`, send `kill -INT <pid>`, and assert exit code 0 within 5 s. Mark it `[Platform(Exclude = "Win")]`.
- Verify:
  - run: `dotnet build Scaffss.slnx -warnaserror` → exits 0 with 0 warnings
  - run: `dotnet test Scaffss.slnx --filter "FullyQualifiedName~WatchTests"` → all tests pass
  - run: `for n in 1 2 3; do dotnet test Scaffss.slnx --filter "FullyQualifiedName~WatchTests" || exit 1; done` → passes all 3 times (not flaky)
  - test: [AC-6] the initial build runs at startup, before any change
  - test: [AC-6] modifying a scaffold page, modifying a component, editing `config.json`, creating a new page, deleting a page, and renaming a page each produce a rebuild within 2 s whose output reflects the change (a deleted page is gone from the output)
  - test: [AC-6] 5 writes to a page 20 ms apart produce exactly one `Rebuild #` line, still one after waiting a further 1 s
  - test: [AC-6] with the output folder inside the input folder, a build doesn't trigger another rebuild: no `Rebuild #` line appears within 1 s of the initial build, and writing a file directly into the output triggers none
  - test: [AC-7] introducing an unknown variable while watching writes the error to stderr and `Run` keeps running; fixing it triggers a successful rebuild with correct output
  - test: [AC-7] cancelling the token makes `Run` return 0 within 2 s
  - test: [AC-7] subprocess `--watch`, after `kill -INT`, exits with code 0 within 5 s
  - check: [AC-6] builds never overlap (they're serialised by a lock or a single worker), and an event during a build schedules exactly one follow-up build
  - check: [AC-6, AC-7] `Watcher.Run` keeps the signature from the U2 stub, and no file in `src/Scaffss/` other than `Watcher.cs` changed

### U4: Parity test, remove Python, update docs
- Wave: 2
- Owns: `tests/Scaffss.Tests/ParityTests.cs`, `src/scaffss.py`, `tests/test_config.py`, `readme.md`, `CLAUDE.md`
- Reads: `tests/Scaffss.Tests/Fixtures/parity/README.md`, `src/Scaffss/`, `tests/Scaffss.Tests/TestSite.cs`
- Depends on: U1, U2
- Covers: AC-1, AC-8
- Brief: Write `ParityTests.cs` (NUnit).
  - Copy `Fixtures/parity/input` from `TestContext.CurrentContext.TestDirectory` to a temp folder, and create the empty `scaffold/empty-dir/` described in the fixture README.
  - Run `SiteBuilder.Build`, then assert that the output's relative file set equals `Fixtures/parity/expected`'s, that each file is byte-identical, and that `empty-dir/` exists and is empty.
  - Report the first differing byte offset and path on failure.
  
  Once it passes, delete `src/scaffss.py` and `tests/test_config.py`, and any `tests/__pycache__/` if present (it's untracked).
  
  Then update both docs.
  - **`readme.md`:** keep the explanation of components, variables and the example. Replace the usage section with:
    - install: `dotnet pack src/Scaffss -o nupkg`, then `dotnet tool install --global --add-source ./nupkg Scaffss`
    - run: `scaffss -i <input> -o <output>`
    - `scaffss -i <input> -o <output> --watch`, which builds, then rebuilds on any change under the input until Ctrl+C, and reports build errors without exiting
    - running from source: `dotnet run --project src/Scaffss -- …`
  - **`CLAUDE.md`:** update the overview (a C# dotnet tool on .NET 10 in `src/Scaffss/`, BCL only), Running (as above), Tests (`dotnet test Scaffss.slnx`, NUnit, in `tests/Scaffss.Tests/`, with golden parity fixtures in `Fixtures/parity/` that must never be regenerated casually), and add a note on watch mode. Keep the existing behaviour rules, which still hold. Remove the statement that the script does its work at import time.
- Verify:
  - run: `dotnet test Scaffss.slnx --filter "FullyQualifiedName~ParityTests"` → all tests pass
  - run: `test ! -e src/scaffss.py && test ! -e tests/test_config.py` → exits 0
  - run: `grep -rn "scaffss.py\|python3\|unittest" readme.md CLAUDE.md` → no matches
  - test: [AC-1] the fixture build output equals `Fixtures/parity/expected` exactly: the same relative paths, byte-identical content, and `empty-dir/` present and empty
  - test: [AC-1] a mutated copy of an expected file makes the comparison helper fail with the path and the first differing byte offset (proving the test can fail)
  - check: [AC-8] `readme.md` documents pack and install, `scaffss -i … -o …`, `--watch` (rebuild on change, errors don't stop it, Ctrl+C exits), and running from source; the components, variables and example sections are kept
  - check: [AC-8] `CLAUDE.md` describes the C# layout, `dotnet test Scaffss.slnx` with NUnit, the parity fixtures and watch mode, and keeps the existing behaviour rules

## Final verification
- run: `dotnet build Scaffss.slnx -warnaserror` → exits 0 with 0 warnings
- run: `dotnet test Scaffss.slnx` → all tests pass, 0 failed, 0 skipped on macOS
- run: `git ls-files | grep -E "\.py$"` → no output
- e2e: [AC-5, AC-1] `dotnet pack src/Scaffss -o <tmp>/nupkg`, `dotnet tool install --tool-path <tmp>/tools --add-source <tmp>/nupkg Scaffss`, copy the parity input with `scaffold/empty-dir/` added, run `<tmp>/tools/scaffss -i <copy> -o <tmp>/out` → exits 0 and `diff -r` against `Fixtures/parity/expected` shows no differences except the extra empty `empty-dir/`
- e2e: [AC-2, AC-4] with the installed tool, a stale file in the output is removed by the build; then adding `{{ nope }}` to a page makes it exit non-zero with stderr naming `nope` and the page; omitting `-o` exits 2 with usage
- e2e: [AC-6, AC-7] start `<tmp>/tools/scaffss -i <copy> -o <tmp>/out --watch` in the background; edit a component → the output page changes within 2 s; add an unknown variable → an error on stderr and the process is still alive; fix it → the output updates; `kill -INT` → exits 0
- check: [AC-8] the README's install and run commands match what the e2e above actually ran
- check: `Watcher` calls `SiteBuilder.Build` rather than duplicating build logic; `BuildException` is the only exception type used for user-facing build errors; the public API matches U2's brief exactly
- check: no third-party PackageReferences in `src/Scaffss/Scaffss.csproj`

## Risks and open questions
- FileSystemWatcher on macOS (FSEvents) can deliver events late or coalesce them; the 200 ms debounce and generous test polling are meant to absorb this, but the watch tests are the most likely place for flakes.
- Golden files are only as complete as the U1 fixture. Behaviour not in the fixture (e.g. float rendering, a missing `scaffold/` folder) isn't parity-checked and is out of scope or best effort.
- Python's file walk order differs from C#'s, so the `Constructing [n]` log numbering may differ; that's allowed, since console text isn't part of parity.
- Empty directories can't be stored in git, so the parity test creates `scaffold/empty-dir/` at runtime. U1's README and U4's test must agree on that name.
- Once U4 deletes `src/scaffss.py`, the golden files can't be regenerated from this branch; they'd have to be recaptured from git history (commit `6ef042a`).
- The personal-website Makefile (gitignored, outside this repo) still calls `python3.12 scaffss.py`; you'll need to update it to `scaffss -i … -o …` (optionally with `--watch`) after merging.
