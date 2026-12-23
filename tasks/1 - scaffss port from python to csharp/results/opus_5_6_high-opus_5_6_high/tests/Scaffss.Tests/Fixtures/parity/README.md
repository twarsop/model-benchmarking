# Parity fixture

`input/` is a small site covering the generator's behaviours. `expected/` is the
output the original Python implementation (`src/scaffss.py`) produced for it.
The C# port must match `expected/` byte for byte, so never edit `expected/` by
hand or regenerate it from the C# tool.

`../.gitattributes` sets `* -text` so git never changes line endings here. Some
files deliberately have CRLF endings, a BOM or no final newline, so watch out for
editors that "fix" those on save.

## The empty directory

Git can't store empty directories, so `scaffold/empty-dir/` isn't in `input/`.
The parity test must:

1. Copy `input/` to a temp folder.
2. Create an empty `scaffold/empty-dir/` in the copy.
3. Build the copy into an empty temp output folder.
4. Check that the output has an empty `empty-dir/`, and that every other path and
   its bytes match `expected/`.

## What each file covers

| Input | Covers |
| --- | --- |
| `config.json` | Strings, a small integer, integers above 2^63 and 2^64, `true`, `false`, `null` |
| `components/header.html`, `components/footer.html` | Multi-line components that use variables |
| `components/no-newline.html` | Component with no trailing newline |
| `components/reset.css` | CSS component that uses a variable |
| `scaffold/index.html` | Includes indented by 4 spaces, 8 spaces and two tabs (which become 2 spaces); the line after `no-newline.html` joining onto it; `{{title}}` and `{{  title  }}` |
| `scaffold/variables.html` | Several variables on one line, every config value type, and `{{ 1abc }}` left alone |
| `scaffold/style.css` | Variable and include in a CSS page |
| `scaffold/blog/post-1.html`, `scaffold/blog/2026/deep.html` | Nested directories |
| `scaffold/crlf.html` | CRLF input, written with LF |
| `scaffold/bom.html` | Leading UTF-8 BOM, kept in the output |
| `scaffold/unicode.html` | Non-ASCII text |
| `scaffold/no-final-newline.html` | Page with no final newline |
| `scaffold/app.js`, `scaffold/notes.txt` | Other text files, copied verbatim |
| `scaffold/img/pixel.png` | Binary file (invalid UTF-8, contains `\r\n`), copied verbatim |

## Capture procedure

The golden files were captured on macOS with Python 3.12 (UTF-8 locale). Once
`src/scaffss.py` is deleted, recover it from git history first.

The script deletes everything under its `-o` folder, so only point it at a temp
directory. From the folder that contains `src/` and `tests/`:

```sh
fixture=tests/Scaffss.Tests/Fixtures/parity
tmp=$(mktemp -d)
cp -R "$fixture/input" "$tmp/in"
mkdir "$tmp/in/scaffold/empty-dir"
mkdir "$tmp/out"
python3.12 src/scaffss.py -i "$tmp/in" -o "$tmp/out"
rmdir "$tmp/out/empty-dir"
```

To check the existing golden files, expect no output from:

```sh
diff -r "$tmp/out" "$fixture/expected"
```

To replace them after deliberately changing `input/`:

```sh
rm -r "$fixture/expected"
cp -R "$tmp/out" "$fixture/expected"
```
