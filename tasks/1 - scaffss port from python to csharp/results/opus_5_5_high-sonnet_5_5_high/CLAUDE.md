# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project overview

SCAFFSS (Super Cool Awesome Framework For Static Sites) is a static-site generator written as a C# dotnet tool on .NET 10. The implementation lives in `src/Scaffss/` and uses only the BCL, with no third-party packages.

## Running

```
dotnet run --project src/Scaffss -- -i <input-folder> -o <output-folder>
```

Installed as a global tool (`dotnet pack src/Scaffss -o nupkg`, then `dotnet tool install --global --add-source ./nupkg Scaffss`) the command is `scaffss -i <input-folder> -o <output-folder>`.

The `Makefile` is gitignored (per `.gitignore`) and holds personal-use targets (e.g. `make build-personal-website`), so it's not a stable interface — invoke the tool directly when testing.

**Watch mode:** adding `--watch` builds once, then rebuilds on any change under the input folder until Ctrl+C. Build errors are reported without exiting the watcher. The watcher lives in `src/Scaffss/Watcher.cs`.

## Tests

Tests use NUnit and live in `tests/Scaffss.Tests/`. Run them from the repo root:

```
dotnet test Scaffss.slnx
```

Build with `dotnet build Scaffss.slnx -warnaserror`; the build must have no warnings.

Golden parity fixtures live in `tests/Scaffss.Tests/Fixtures/parity/` (`input/` and `expected/`, byte-exact, `* -text` in `.gitattributes`). `ParityTests` builds `input/` and compares the result to `expected/`. Never regenerate or edit the fixtures casually: they are the reference output the tool must match.

## How the generator works

The input folder must contain two subfolders:
- `scaffold/` — the pages/assets that get walked and written to output (directory structure is mirrored)
- `components/` — snippets injected into scaffold pages

**Output is wiped first.** The tool deletes everything under the output folder before writing. Point `-o` only at a dedicated build directory.

**Component injection** is a line-level textual substitution. A line containing `{{{ component_name.html }}}` is replaced by the contents of `components/component_name.html`. Key behaviors to preserve when editing:
- Only `.css` and `.html` files are processed; all other file types are copied byte for byte (via `File.Copy`).
- The placeholder must be on its own line with both `{{{` and `}}}` present — multiple components per line are not supported, and partial-line substitutions aren't either.
- Each injected component line is prefixed with spaces matching the column of the opening `{` in the host line, so the component inherits the host's indentation.
- Components are not recursively expanded (a component containing `{{{ ... }}}` won't trigger a second pass).

**Variables** come from an optional `config.json` (a single JSON object) in the input folder. Any `{{ name }}` token (two braces, identifier name) in a `.html`/`.css` line, whether from a scaffold page or an injected component line, is replaced with the config value rendered the way Python's `str()` would, for parity (strings as-is, integers in decimal, `true`/`false` as `True`/`False`, `null` as `None`). The regex excludes the three-brace include syntax. An unknown name exits with an error naming the file, so a typo never silently ships an empty value.
