# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project overview

SCAFFSS (Super Cool Awesome Framework For Static Sites) is a static-site generator written in C# and packaged as a dotnet tool with the command name `scaffss`. It targets .NET 10 and uses only the BCL, so don't add package references to it.

The tool lives in `src/Scaffss/`:
- `Cli.cs` — argument parsing (by hand), help and exit codes; `Program.cs` only calls it
- `SiteBuilder.cs` — the build: wiping the output, walking the scaffold and injecting components
- `SiteConfig.cs` — loading `config.json` and injecting variables
- `TextFile.cs` — reading and writing page text
- `Watcher.cs` — watch mode
- `BuildException.cs` — an expected build failure, whose message is shown to the user as-is

## Running

From source:

```
dotnet run --project src/Scaffss -- -i <input-folder> -o <output-folder> [--watch]
```

To install it as the `scaffss` command:

```
dotnet pack src/Scaffss -o nupkg
dotnet tool install --global --add-source ./nupkg Scaffss
scaffss -i <input-folder> -o <output-folder> [--watch]
```

To check packaging without changing the user's installed tools, install with `--tool-path <temp-folder>` instead of `--global`.

Exit codes: 0 for success, 1 for a failed build and 2 for bad arguments. Errors go to stderr.

The `Makefile` is gitignored (per `.gitignore`) and holds personal-use targets (e.g. `make build-personal-website`), so it's not a stable interface — invoke the tool directly when testing.

## Tests

Tests use NUnit and live in `tests/Scaffss.Tests/`. Run them from the repo root:

```
dotnet test Scaffss.slnx
```

Most tests call the tool's classes in-process, using `TestSite.cs` to create a temporary input and output folder. There is no linter; check for warnings with `dotnet build Scaffss.slnx -warnaserror`.

`ParityTests.cs` builds `Fixtures/parity/input/` and compares the result byte for byte with `Fixtures/parity/expected/`, which was captured from the original Python implementation. If it fails, fix the code: never edit the expected files by hand or regenerate them from the C# tool. `Fixtures/parity/README.md` explains what each file covers and how they were captured.

## How the generator works

The input folder must contain two subfolders:
- `scaffold/` — the pages/assets that get walked and written to output (directory structure is mirrored, including empty directories)
- `components/` — snippets injected into scaffold pages

**Output is wiped first.** The tool deletes everything under the output folder before writing. Point `-o` only at a dedicated build directory. `config.json` is loaded before the wipe, so a broken config leaves the last build in place, but any later error leaves a partial build.

**Component injection** is a line-level textual substitution. A line containing `{{{ component_name.html }}}` is replaced by the contents of `components/component_name.html`. A missing component fails the build. Key behaviors to preserve when editing:
- Only `.css` and `.html` files are processed; all other file types are copied byte for byte.
- The placeholder must be on its own line with both `{{{` and `}}}` present — multiple components per line are not supported, and partial-line substitutions aren't either.
- Each injected component line is prefixed with spaces matching the column of the opening `{` in the host line, so the component inherits the host's indentation.
- Components are not recursively expanded (a component containing `{{{ ... }}}` won't trigger a second pass).
- A component's last line is injected as it is, so if it has no trailing newline the next page line joins onto it.
- Processed files are read as UTF-8 and written with `\n` line endings. A byte order mark is kept if present, and never added.

**Variables** come from an optional `config.json` (a single JSON object) in the input folder. Any `{{ name }}` token (two braces, identifier name) in a `.html`/`.css` line, whether from a scaffold page or an injected component line, is replaced with the value of `name`. Strings are inserted as they are, and numbers, booleans and null are formatted as Python would (`True`, `False`, `None`), to match the original implementation. Arrays and objects are inserted as their raw JSON. The regex excludes the three-brace include syntax. An unknown name fails the build with an error naming the file, so a typo never silently ships an empty value.

**Watch mode** (`--watch`) builds once at startup, then watches the whole input folder recursively with `FileSystemWatcher`. Key behaviors to preserve when editing:
- Every rebuild is a full build, and logs `Rebuild #<n>` first.
- Events are debounced (200 ms), so a burst of changes causes one rebuild. The wait is capped at about 1 second, so a file that changes constantly can't hold up rebuilds. Builds never overlap.
- An event only prompts a check: it rebuilds if the input's paths, sizes or times differ from just before the last build, because macOS can deliver events late or more than once.
- Changes under the output folder are ignored, even when it's inside the input folder. Otherwise each build would trigger another.
- Build errors go to stderr and the tool keeps watching. The exception is an input folder that doesn't exist at startup, which exits with code 1 without touching the output.
- Ctrl+C stops it with exit code 0.
