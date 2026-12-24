# SCAFFSS

## Super Cool Awesome Framework For Static Sites

The purpose of this project is to create a lightweight framework that can be used to generate static sites.

## Background

I've recently created a personal website [repo here](https://github.com/twarsop/personal-website), [site here](http://tomwarsop.com/) that is a static site. However, there is a lot of repeated code, e.g. the footer on each page, and all this repeated code feels bad. So I wanted to create reusable components to reduce code duplication.

I've used componentised frameworks before such as Angular. But for creating simple static sites such as my personal webiste this feels like a very heavy handed approach.

Hence, the creation of this project.

## Usage

scaffss is a .NET command line tool. You need the .NET 10 SDK to build and install it.

### Install

From the root of this project:

```
dotnet pack src/Scaffss -o nupkg
dotnet tool install --global --add-source ./nupkg Scaffss
```

### Run

scaffss requires two parameters: an input folder location and an output folder location. These are identified with the `-i` and `-o` flags (or `--input-folder` and `--output-folder` in long hand):

```
scaffss -i some/folder/location/input -o another/folder/location/output
```

Options take a separate value: write `--input-folder <folder>`, as `--input-folder=<folder>` isn't supported.

> **Warning:** everything in the output folder is deleted before each build. It must be a dedicated build folder that doesn't contain the input folder.

### Watch mode

Add `--watch` to build, then rebuild on any change under the input folder until you press Ctrl+C:

```
scaffss -i some/folder/location/input -o another/folder/location/output --watch
```

- The whole input folder is watched, including its subfolders. Changes are debounced for 200 ms, and every rebuild is a full rebuild.
- `Rebuild #<n>` is printed before each rebuild.
- Changes under the output folder are ignored, even if it is inside the input folder.
- Build errors are printed to stderr without exiting, so you can fix the problem and carry on.
- Ctrl+C exits with code 0.

### Running from source

To run without installing, pass the same options after `--`:

```
dotnet run --project src/Scaffss -- -i some/folder/location/input -o another/folder/location/output
```

### Tests

```
dotnet test Scaffss.slnx
```

### Folder structure

To keep scaffss small some conventions are used. It is expected that the input folder will contain two further folders:
- `scaffold/`: contains all of the pages for the site
- `components/`: contains all of the components that will be injected into the scaffold pages

To inject a component into a scaffold page include the component's filename surrounded by 3 pairs of braces, e.g. `{{{ component_file.html }}}`. The include must be on a line of its own.

## Variables

Values that are used in more than one place can be kept in an optional `config.json` file in the input folder (next to `scaffold/` and `components/`). It must contain a single JSON object:

```
config.json

{
    "version": "1.2.0",
    "updated": "2026/11/14"
}
```

To inject a value include its name surrounded by 2 pairs of braces, e.g. `{{ version }}`. Unlike components, variables can appear anywhere in a line, any number of times, in both scaffold pages and components (only `.html` and `.css` files are processed). If a page uses a variable that isn't in `config.json` the build stops with an error naming the file and the variable.

## Example

Scaffold file (`input-folder/scaffold/`):

```
index.html

<!DOCTYPE html>
<html lang="en">
    <body>
        <div>Hello World</div>
        {{{ component.html }}}
    </body>
</html>
```

Component file (`input-folder/components/`):

```
component.html

<div>This is a component</div>
```

Result of executing scaffss on the scaffold and components (`output-folder`):

```
index.html

<!DOCTYPE html>
<html lang="en">
    <body>
        <div>Hello World</div>
        <div>This is a component</div>
    </body>
</html>
```

For a real life and more involved example of this framework is used see the repo for my personal site [here](https://github.com/twarsop/personal-website).