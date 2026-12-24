# Parity fixture

Golden output captured from the original Python implementation (`src/scaffss.py`,
run with `python3.12`), so the C# port can be checked byte for byte after the
Python script is deleted.

- `input/` is the fixture site (`scaffold/`, `components/`, `config.json`).
- `expected/` is the output the Python version produced for it.

Git cannot store empty directories, so the input contains none. The Python run
that produced `expected/` had one extra, empty directory named exactly
`empty-dir` under `scaffold/`; Python mirrors it into the output, and it was
removed from the golden files. The parity test must repeat this step.

## Capture procedure

1. Copy `input/` to a temporary folder, e.g. `<tmp>/in`.
2. Create the empty directory `<tmp>/in/scaffold/empty-dir`.
3. Run `python3.12 src/scaffss.py -i <tmp>/in -o <tmp>/out` (create `<tmp>/out` first).
4. Delete `<tmp>/out/empty-dir`, then copy everything else in `<tmp>/out` into `expected/`.

The parity test does the same with the C# implementation: copy `input/` to a
temporary folder, create `scaffold/empty-dir/`, build, and expect the output to
equal `expected/` plus an empty `empty-dir/` (which is excluded from the
comparison of files). Compare file contents as bytes.

## Cases covered

- `config.json`: string, version string, small integer, integer above 2^64
  (`12345678901234567890`), `true`, `false`, `null` (rendered as `True`, `False`
  and `None`, as Python's `str()` does).
- Multi-line component using a variable (`header.html`, `footer.html`).
- `nonl.html`: component whose last line has no trailing newline, included
  mid-page so the next host line joins onto it.
- Includes indented with 4 spaces, 8 spaces and two tabs (Python indents the
  tab-indented one by 2 spaces, as it counts characters, not columns).
- Several variables on one line; `{{title}}` and `{{  title  }}` spacing (also
  tabs inside the braces).
- Invalid identifiers (`{{ 1abc }}`, `{{ not-valid }}`, `{{}}`) left unchanged.
- `style.css`: variable and component include in a `.css` page.
- Nested pages `blog/post-1.html` and `blog/2026/deep.html`.
- `crlf.html`: CRLF input; Python's text mode writes LF.
- `bom.html`: starts with a UTF-8 BOM, which is preserved.
- `unicode.html`: non-ASCII text (e, accents, an emoji, CJK).
- `nonewline.html`: last line has no newline.
- `script.js` and `notes.txt`: contain `{{ title }}` and `{{{ header.html }}}`
  and are copied verbatim.
- `img/pixel.png`: binary file with bytes that are not valid UTF-8 and `\r\n`,
  copied verbatim.

`../.gitattributes` sets `* -text` so git never rewrites line endings in these
files.
