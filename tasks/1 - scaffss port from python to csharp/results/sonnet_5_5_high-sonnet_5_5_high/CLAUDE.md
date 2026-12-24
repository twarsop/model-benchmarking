# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project overview

SCAFFSS (Super Cool Awesome Framework For Static Sites) is a static-site generator packaged as a C# dotnet tool (`scaffss`) on .NET 10. The implementation lives in `src/Scaffss/` and uses the BCL only, with no NuGet dependencies. It was ported from a single-file Python script that has since been deleted.

## Running

```
dotnet run --project src/Scaffss -- -i <input-folder> -o <output-folder>
```

Add `--watch` to build, then rebuild on any change until Ctrl+C. To install it as a global tool: `dotnet pack src/Scaffss -o nupkg`, then `dotnet tool install --global --add-source ./nupkg Scaffss`, after which `scaffss -i <input-folder> -o <output-folder>` works.

The `Makefile` is gitignored (per `.gitignore`) and holds personal-use targets (e.g. `make build-personal-website`), so it's not a stable interface. Invoke the tool directly when testing.

## Building and testing

```
dotnet build Scaffss.slnx -warnaserror
dotnet test Scaffss.slnx
```

Tests use NUnit and live in `tests/Scaffss.Tests/`. `SiteBuilder.Build` is called in-process against temporary input/output folders (see `TestSite.cs`).

**Parity fixtures:** `tests/Scaffss.Tests/Fixtures/parity/` holds golden output (`expected/`) for a fixture site (`input/`) as produced by the original Python implementation, and `ParityTests` checks the C# output against it byte for byte. The Python that produced it is deleted, so never regenerate or edit these files casually. If they ever must be recaptured, do it from git history (commit `85813da`) following `Fixtures/parity/README.md`.

**Watch mode** (`--watch`): builds once, then rebuilds (after a 200 ms debounce) on any change under the input folder, including `config.json` and components, until Ctrl+C (exit code 0). Build errors are printed and don't stop the watcher. Changes inside the output folder are ignored, so it is safe for the output to live inside the input.

## How the generator works

The input folder must contain two subfolders:
- `scaffold/` — the pages/assets that get walked and written to output (directory structure is mirrored)
- `components/` — snippets injected into scaffold pages

**Output is wiped first.** The tool deletes everything under the output folder before writing. Point `-o` only at a dedicated build directory.

**Component injection** is a line-level textual substitution. A line containing `{{{ component_name.html }}}` is replaced by the contents of `components/component_name.html`. Key behaviors to preserve when editing:
- Only `.css` and `.html` files are processed; all other file types are copied verbatim.
- The placeholder must be on its own line with both `{{{` and `}}}` present — multiple components per line are not supported, and partial-line substitutions aren't either.
- Each injected component line is prefixed with spaces matching the column of the opening `{` in the host line, so the component inherits the host's indentation.
- Components are not recursively expanded (a component containing `{{{ ... }}}` won't trigger a second pass).

**Variables** come from an optional `config.json` (a single JSON object) in the input folder. Any `{{ name }}` token (two braces, identifier name) in a `.html`/`.css` line, whether from a scaffold page or an injected component line, is replaced with `str(config[name])`. The regex excludes the three-brace include syntax. An unknown name fails the build with an error naming the file, so a typo never silently ships an empty value.

**Deliberate deviation from the Python version:** a missing `scaffold/` folder is now a build error.
