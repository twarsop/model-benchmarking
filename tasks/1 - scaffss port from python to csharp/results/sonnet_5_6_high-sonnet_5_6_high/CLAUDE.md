# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project overview

SCAFFSS (Super Cool Awesome Framework For Static Sites) is a static-site generator, written in C# as a dotnet tool on .NET 10. The tool lives in `src/Scaffss/` and uses only the .NET base class library (no NuGet packages).

- `Program.cs` / `Cli.cs` — entry point, hand-written argument parsing and exit codes (0 success, 1 build error, 2 usage error)
- `SiteBuilder.cs` — the build itself (`SiteBuilder.Build(inputFolder, outputFolder, log)`)
- `SiteConfig.cs` — loads `config.json`
- `TextFile.cs` — UTF-8, BOM and newline handling
- `Watcher.cs` — watch mode
- `BuildException.cs` — an expected build failure, whose message is shown to the user

## Running

Install as a global tool from a locally packed nupkg:

```
dotnet pack src/Scaffss -o nupkg
dotnet tool install --global --add-source ./nupkg Scaffss
scaffss -i <input-folder> -o <output-folder> [--watch]
```

Or run from source:

```
dotnet run --project src/Scaffss -- -i <input-folder> -o <output-folder> [--watch]
```

The `Makefile` is gitignored (per `.gitignore`) and holds personal-use targets (e.g. `make build-personal-website`), so it's not a stable interface — invoke the tool directly when testing.

## Tests

Tests use NUnit and live in `tests/Scaffss.Tests/`. Run them from the repo root:

```
dotnet test Scaffss.slnx
```

The build must be warning-free (`dotnet build Scaffss.slnx -warnaserror`). There is no linter.

`ParityTests.cs` compares the build output byte for byte with the golden files in `tests/Scaffss.Tests/Fixtures/parity/`. They were captured from the original Python generator, which is no longer in the tree, so **never regenerate them casually** (and never from this tool's own output). A parity failure means the tool's output changed; see the fixture's `README.md`.

## How the generator works

The input folder must contain two subfolders:
- `scaffold/` — the pages/assets that get walked and written to output (directory structure is mirrored)
- `components/` — snippets injected into scaffold pages

**Output is wiped first.** The tool deletes everything under the output folder before writing. Point `-o` only at a dedicated build directory.

**Component injection** is a line-level textual substitution. A line containing `{{{ component_name.html }}}` is replaced by the contents of `components/component_name.html`. Key behaviors to preserve when editing:
- Only `.css` and `.html` files are processed; all other file types are copied byte for byte.
- The placeholder must be on its own line with both `{{{` and `}}}` present — multiple components per line are not supported, and partial-line substitutions aren't either.
- Each injected component line is prefixed with spaces matching the column of the opening `{` in the host line, so the component inherits the host's indentation.
- Components are not recursively expanded (a component containing `{{{ ... }}}` won't trigger a second pass).

**Variables** come from an optional `config.json` (a single JSON object) in the input folder. Any `{{ name }}` token (two braces, identifier name) in a `.html`/`.css` line, whether from a scaffold page or an injected component line, is replaced with the value of `name`: strings as they are, integers in decimal, `true`/`false` as `True`/`False` and `null` as `None`. The regex excludes the three-brace include syntax. An unknown name fails the build with an error naming the variable and the file, so a typo never silently ships an empty value.

**Text handling** in processed files: CRLF and CR line endings are written as LF, a UTF-8 BOM is kept, no BOM or final newline is added, and a component without a trailing newline joins onto the next host line.

## Watch mode

`--watch` builds once, then rebuilds on any change under the input folder until Ctrl+C. Every rebuild is a full one (wipe and build again, through `SiteBuilder.Build`). A build error is reported without stopping the watcher, and changes inside the output folder are ignored, even when it is inside the input folder.
