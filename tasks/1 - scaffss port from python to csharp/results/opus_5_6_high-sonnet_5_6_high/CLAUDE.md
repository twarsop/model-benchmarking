# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project overview

SCAFFSS (Super Cool Awesome Framework For Static Sites) is a static-site generator, written in C# as a .NET 10 dotnet tool. The implementation lives in `src/Scaffss/` and has no dependencies beyond the .NET base class library.

## Running

From source:

```
dotnet run --project src/Scaffss -- -i <input-folder> -o <output-folder> [--watch]
```

Installed as a global tool, which provides the `scaffss` command:

```
dotnet pack src/Scaffss -o nupkg
dotnet tool install --global --add-source ./nupkg Scaffss
scaffss -i <input-folder> -o <output-folder> [--watch]
```

Options take a separate value (`--input-folder <folder>`; `--input-folder=<folder>` isn't supported).

The `Makefile` is gitignored (per `.gitignore`) and holds personal-use targets (e.g. `make build-personal-website`), so it's not a stable interface — run the tool directly when testing.

Build from the repo root (there is no linter):

```
dotnet build Scaffss.slnx -warnaserror
```

## Tests

Tests use NUnit and live in `tests/Scaffss.Tests/`. Run them from the repo root:

```
dotnet test Scaffss.slnx
```

`ParityTests.cs` compares a build of `Fixtures/parity/input` byte for byte with the golden output in `Fixtures/parity/expected`. The golden files were captured from the original implementation, so they must never be regenerated casually: a mismatch means the generator's behaviour has changed. See `Fixtures/parity/README.md`.

## How the generator works

The input folder must contain two subfolders:
- `scaffold/` — the pages/assets that get walked and written to output (directory structure is mirrored)
- `components/` — snippets injected into scaffold pages

**Output is wiped first.** The generator deletes everything under the output folder before writing. Point `-o` only at a dedicated build directory, never one that contains the input.

**Component injection** is a line-level textual substitution. A line containing `{{{ component_name.html }}}` is replaced by the contents of `components/component_name.html`. Key behaviors to preserve when editing:
- Only `.css` and `.html` files are processed; all other file types have their contents copied verbatim, byte for byte.
- The placeholder must be on its own line with both `{{{` and `}}}` present — multiple components per line are not supported, and partial-line substitutions aren't either.
- Each injected component line is prefixed with spaces matching the column of the opening `{` in the host line, so the component inherits the host's indentation.
- Components are not recursively expanded (a component containing `{{{ ... }}}` won't trigger a second pass).

**Variables** come from an optional `config.json` (a single JSON object) in the input folder. Any `{{ name }}` token (two braces, identifier name) in a `.html`/`.css` line, whether from a scaffold page or an injected component line, is replaced with the config value of that name rendered as text (booleans as `True`/`False`, null as `None`). The regex excludes the three-brace include syntax. An unknown name fails the build with an error naming the file, so a typo never silently ships an empty value.

## Watch mode

`--watch` builds once at startup, then watches the whole input folder recursively and rebuilds on changes until Ctrl+C, which exits with code 0.

- Changes are debounced for 200 ms, and every rebuild is a full rebuild.
- `Rebuild #<n>` is printed before each rebuild.
- Changes under the output folder are ignored, even if it is inside the input folder.
- Build errors are printed to stderr and watching continues.
