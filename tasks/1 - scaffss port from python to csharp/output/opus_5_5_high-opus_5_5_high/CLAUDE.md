# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project overview

SCAFFSS (Super Cool Awesome Framework For Static Sites) is a static-site generator, written in C# as a dotnet tool on .NET 10. The implementation lives in `src/Scaffss/` and uses only the .NET base class library, with no package dependencies. It was ported from Python, and its output must stay byte-identical to the Python version's.

- `Cli.cs` — argument parsing and exit codes: 0 success, 1 build error, 2 usage error
- `SiteBuilder.cs` — the build: wipes the output, walks the scaffold, injects components
- `SiteConfig.cs` — loads `config.json` and injects variables
- `TextFile.cs` — reads and writes text: strict UTF-8, newlines normalised to `\n`, any BOM kept
- `Watcher.cs` — watch mode

## Running

From source:

```
dotnet run --project src/Scaffss -- -i <input-folder> -o <output-folder> [--watch]
```

As an installed tool:

```
dotnet pack src/Scaffss -o nupkg
dotnet tool install --global --add-source ./nupkg Scaffss
scaffss -i <input-folder> -o <output-folder> [--watch]
```

The `Makefile` is gitignored (per `.gitignore`) and holds personal-use targets (e.g. `make build-personal-website`), so it's not a stable interface — run the tool from source when testing.

## Tests

Tests use NUnit and live in `tests/Scaffss.Tests/`. Run them from the repo root:

```
dotnet test Scaffss.slnx
```

`ParityTests.cs` builds `Fixtures/parity/input` and compares the result, byte for byte, with `Fixtures/parity/expected`, which was captured from the Python version before it was deleted. Never regenerate or hand-edit `expected/` to make a test pass: a difference means the generator's behaviour changed. See `Fixtures/parity/README.md`.

## How the generator works

The input folder must contain two subfolders:
- `scaffold/` — the pages/assets that get walked and written to output (directory structure is mirrored)
- `components/` — snippets injected into scaffold pages

**Output is wiped first.** Each build deletes everything under the output folder before writing. (`config.json` is loaded first, so an invalid one leaves the last build in place.) Point `-o` only at a dedicated build directory.

**Component injection** is a line-level textual substitution. A line containing `{{{ component_name.html }}}` is replaced by the contents of `components/component_name.html`. Key behaviors to preserve when editing:
- Only `.css` and `.html` files are processed; all other file types are copied verbatim, byte for byte.
- The placeholder must be on its own line with both `{{{` and `}}}` present — multiple components per line are not supported, and partial-line substitutions aren't either.
- Each injected component line is prefixed with spaces matching the column of the opening `{` in the host line, so the component inherits the host's indentation.
- Components are not recursively expanded (a component containing `{{{ ... }}}` won't trigger a second pass).

**Variables** come from an optional `config.json` (a single JSON object) in the input folder. Any `{{ name }}` token (two braces, identifier name) in a `.html`/`.css` line, whether from a scaffold page or an injected component line, is replaced with that name's value. Strings are inserted as they are; `true`, `false` and `null` become `True`, `False` and `None`, as they did in the Python version. Floats, arrays and nested objects keep their `config.json` form and aren't covered by parity. The regex excludes the three-brace include syntax. An unknown name fails the build with an error naming the file, so a typo never silently ships an empty value.

**Watch mode** (`--watch`, in `src/Scaffss/Watcher.cs`) builds once at startup, then watches the whole input folder (`scaffold/`, `components/` and `config.json`):
- Changes are debounced (200 ms) into one full rebuild once the input has settled; there are no incremental builds. A change waits about 1 s at most, so steady saving can't hold off rebuilds.
- Changes under the output folder are ignored, even when it's inside the input folder, so a build never triggers itself.
- A failing build prints its error to stderr and keeps watching.
- Ctrl+C exits with code 0.
