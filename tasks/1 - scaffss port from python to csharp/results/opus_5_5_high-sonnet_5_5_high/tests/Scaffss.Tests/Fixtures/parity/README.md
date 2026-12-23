# Parity fixture

`input/` is a small site exercising the generator: nested pages, indented
includes (4/8 spaces, two tabs), a component with no trailing newline, config
variables of every JSON type (including an integer above 2^64, booleans, null),
invalid identifiers left alone, CSS with variables and includes, a CRLF page,
a BOM page, non-ASCII text, a page with no final newline, verbatim `.js`/`.txt`
copies and a binary `img/pixel.png`.

`expected/` is the golden output captured from `src/scaffss.py` (Python 3.12).
Files are stored byte-exact; `../.gitattributes` sets `* -text`.

## Capture procedure

1. Copy `input/` to a temp folder.
2. Create an empty directory `scaffold/empty-dir/` in the copy (git cannot
   store empty directories).
3. Run `PYTHONUTF8=1 python3.12 src/scaffss.py -i <copy> -o <tmp-out>`.
4. Copy everything from `<tmp-out>` except `empty-dir/` into `expected/`.

The parity test must repeat step 2 (copy the input, add `scaffold/empty-dir/`)
and then compare the output to `expected/`, ignoring `empty-dir/`.
