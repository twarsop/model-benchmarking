# Parity fixture

`input/` is a small site, and `expected/` is the output the original Python implementation (`src/scaffss.py`) produced for it. The C# port must produce the same files, byte for byte.

Treat `expected/` as golden data: don't edit it by hand, and don't regenerate it from the C# port.

## The empty directory

Scaffss mirrors empty scaffold directories, but git can't store them, so `scaffold/empty-dir/` is missing from both `input/` and `expected/`. A parity test must:

1. Copy `input/` to a temporary folder.
2. Create an empty `scaffold/empty-dir/` in the copy.
3. Build the copy into a temporary output folder.
4. Check that `empty-dir/` exists in the output and is empty.
5. Compare every other file with `expected/` as bytes, and check that neither side has extra files.

## What it covers

| File in `input/` | Case |
| --- | --- |
| `config.json` | Strings, a small integer, integers above 2^63 and above 2^64, `true`, `false` and `null` |
| `scaffold/index.html` | Includes indented with 4 and 8 spaces, and with two tabs (which become 2 spaces); `{{title}}` and `{{  title  }}` spacing; several variables on one line |
| `scaffold/variables.html` | Every config value type (`True`, `False` and `None` in the output); invalid identifiers such as `{{ 1abc }}` left alone |
| `scaffold/join.html` | A component with no trailing newline, so the next host line joins onto it |
| `scaffold/style.css` | A variable and includes in CSS |
| `scaffold/blog/` | Nested pages |
| `scaffold/crlf.html` | CRLF line endings, written as LF |
| `scaffold/bom.html` | A leading UTF-8 BOM, which is kept |
| `scaffold/unicode.html` | Non-ASCII text, including an emoji |
| `scaffold/no-final-newline.html` | A last line with no newline, which stays that way |
| `scaffold/app.js`, `scaffold/notes.txt` | Placeholders in other file types, copied verbatim |
| `scaffold/img/pixel.png` | Binary data that isn't valid UTF-8 and contains `\r\n`, copied verbatim |

`../.gitattributes` sets `* -text` so git never changes line endings here. Check that your editor doesn't either.

## How `expected/` was captured

It was captured on macOS with Python 3.12, from the repo root, before the Python implementation was deleted:

```
tmp=$(mktemp -d)
cp -R tests/Scaffss.Tests/Fixtures/parity/input "$tmp/in"
mkdir "$tmp/in/scaffold/empty-dir"
python3.12 src/scaffss.py -i "$tmp/in" -o "$tmp/out"
rmdir "$tmp/out/empty-dir"
cp -R "$tmp/out/." tests/Scaffss.Tests/Fixtures/parity/expected/
```
