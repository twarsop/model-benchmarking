# Parity fixture

`input/` is a fixture site. `expected/` is the output the Python implementation
(`src/scaffss.py`, Python 3.12, at commit `3914c76`) produced for it. The C# tool
must produce byte-identical files.

## What it covers

- `config.json` values: strings, a small integer, an integer above 2^64, `true`,
  `false` and `null` (Python renders the last three as `True`, `False`, `None`).
- Components: multi-line with a variable; one with no trailing newline, so the next
  host line joins onto it; includes indented with 4 spaces, 8 spaces and two tabs
  (two tabs become 2 spaces).
- Variables: several on one line, `{{title}}` and `{{  title  }}` spacing, and the
  invalid identifier `{{ 1abc }}`, which is left alone.
- Pages: `.css`, nested folders, CRLF line endings (written out as LF), a UTF-8
  BOM (kept), non-ASCII text, and no newline on the last line.
- Verbatim copies: `.js`, `.txt` and a binary `img/pixel.png`.
- An empty scaffold directory, `scaffold/empty-dir/` (see below).

## The empty directory

Git can't store empty directories, so `input/scaffold/empty-dir/` is not checked
in. It has to be created in a temporary copy of `input/` before building, both when
capturing and in the parity test. The build mirrors it as an empty `empty-dir/` in
the output. `expected/` doesn't contain it, so the parity test must check for that
directory separately and leave it out of the file comparison.

## Capture procedure

Run from the project root, while `src/scaffss.py` still exists:

```
tmp=$(mktemp -d)
cp -R tests/Scaffss.Tests/Fixtures/parity/input "$tmp/in"
mkdir "$tmp/in/scaffold/empty-dir"
python3.12 src/scaffss.py -i "$tmp/in" -o "$tmp/out"
rmdir "$tmp/out/empty-dir"
rm -rf tests/Scaffss.Tests/Fixtures/parity/expected
cp -R "$tmp/out" tests/Scaffss.Tests/Fixtures/parity/expected
rm -rf "$tmp"
```

Copy the files byte for byte. Don't open and re-save anything under `input/` or
`expected/` with a tool that rewrites line endings, adds a final newline or drops
the BOM. `../.gitattributes` (`* -text`) stops git from converting line endings.

`expected/` was captured on macOS with a UTF-8 locale. The Python uses the
platform's default line endings and encoding, so any recapture must use a POSIX
system with a UTF-8 locale.

`expected/` is golden output: don't regenerate it from the C# tool.
