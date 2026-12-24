# Parity fixture

`expected/` holds the output of the original Python generator (`src/scaffss.py`,
Python 3.12 on macOS, UTF-8 locale) for the site in `input/`. The C# port must
reproduce it byte for byte. These are golden files captured from Python: do not
regenerate them from the C# output, which would make the comparison meaningless.

The fixtures are stored with `-text` (see `../.gitattributes`), so git never
rewrites line endings, BOMs or trailing newlines. Keep editors from doing so too.

## Running the comparison (the parity test must do this)

git cannot store empty directories, so the empty scaffold subdirectory is not
in `input/` and has to be recreated each time:

1. Copy `input/` to a temporary folder.
2. Create the empty directory `scaffold/empty-dir/` in the copy.
3. Build the copy into another temporary folder.
4. Check that the output contains an empty `empty-dir/` directory.
5. Ignoring `empty-dir/`, check that the output and `expected/` contain the same
   relative paths and that every file is byte-identical.

## How the golden files were captured

The Python generator has since been deleted, so these commands no longer run on
the current tree. To repeat them, first check out a commit that still has
`src/scaffss.py`, such as `85813da`, and use this fixture's `input/`. From the
project root:

```
tmp="$(mktemp -d)"
cp -R tests/Scaffss.Tests/Fixtures/parity/input "$tmp/in"
mkdir "$tmp/in/scaffold/empty-dir"
python3.12 src/scaffss.py -i "$tmp/in" -o "$tmp/out"
rmdir "$tmp/out/empty-dir"
rm -rf tests/Scaffss.Tests/Fixtures/parity/expected
mkdir -p tests/Scaffss.Tests/Fixtures/parity/expected
cp -R "$tmp/out/." tests/Scaffss.Tests/Fixtures/parity/expected/
```

## What the fixture covers

| Case | Where |
| --- | --- |
| String, version string, small integer, integers above 2^63 and above 2^64, `true`, `false`, `null` (rendered as Python's `True`, `False`, `None`) | `config.json`, `index.html`, `blog/2026/deep.html` |
| Multi-line component using a variable; its blank line still receives the indent | `components/header.html` |
| Component without a trailing newline, so the next host line joins onto it | `components/snippet.html`, `index.html`, `unicode.html` |
| Includes indented by 4 and 8 spaces, and by two tabs (output is indented by 2 spaces) | `index.html` |
| Components are not expanded recursively | `components/nested.html` |
| Several variables on one line; `{{title}}`, `{{  title  }}` spacing | `index.html` |
| Invalid identifiers left alone | `index.html` |
| `.css` page with a variable and an include | `style.css` |
| Nested pages | `blog/post-1.html`, `blog/2026/deep.html` |
| CRLF input, LF output | `crlf.html` |
| UTF-8 BOM preserved | `bom.html` |
| Non-ASCII text, including emoji | `unicode.html` |
| Last line without a newline | `no-newline.html` |
| Other file types copied verbatim | `app.js`, `notes.txt`, `img/pixel.png` |
| Empty subdirectory | `scaffold/empty-dir/`, created at run time |
