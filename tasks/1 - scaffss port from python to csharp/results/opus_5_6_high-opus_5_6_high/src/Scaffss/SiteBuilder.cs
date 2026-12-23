using System.Text;

namespace Scaffss;

public static class SiteBuilder
{
    /// <summary>
    /// Builds the site in <paramref name="inputFolder"/> into <paramref name="outputFolder"/>, deleting everything
    /// already in the output folder first.
    /// </summary>
    /// <exception cref="BuildException">The site can't be built. The message says why.</exception>
    public static void Build(string inputFolder, string outputFolder, TextWriter log)
    {
        try
        {
            // Loaded before anything is deleted, so a broken config leaves the last build in place
            var config = SiteConfig.Load(Path.Combine(inputFolder, "config.json"));
            new SiteBuild(inputFolder, outputFolder, config, log).Run();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            throw new BuildException(exception.Message, exception);
        }
    }

    private sealed class SiteBuild(string inputFolder, string outputFolder, SiteConfig config, TextWriter log)
    {
        private readonly string _scaffoldFolder = Path.Combine(inputFolder, "scaffold");
        private readonly string _componentsFolder = Path.Combine(inputFolder, "components");
        private int _counter;

        public void Run()
        {
            ClearOutput();

            // As in the Python version, a missing scaffold folder is an empty site rather than an error
            if (Directory.Exists(_scaffoldFolder))
            {
                BuildScaffold();
            }

            log.WriteLine("Construction complete");
        }

        private void ClearOutput()
        {
            var output = Directory.CreateDirectory(outputFolder);
            foreach (var entry in output.GetFileSystemInfos())
            {
                // Neither branch follows symbolic links: only the link itself is deleted
                if (entry is DirectoryInfo directory)
                {
                    directory.Delete(recursive: true);
                }
                else
                {
                    entry.Delete();
                }
            }
        }

        /// <remarks>
        /// The output folder can be inside the scaffold folder, so a build can add to what it's still walking. As with
        /// os.walk, each folder is listed before its output is created. That isn't enough if the output is deeper than
        /// directly in the scaffold folder (the Python version never finishes then), so each top-level folder is listed
        /// in full before any of it is built.
        /// </remarks>
        private void BuildScaffold()
        {
            var (files, folders) = ListFolder("");
            BuildFolder("", files);
            foreach (var folder in folders)
            {
                foreach (var (relativeFolder, folderFiles) in ListTree(folder).ToList())
                {
                    BuildFolder(relativeFolder, folderFiles);
                }
            }
        }

        private void BuildFolder(string relativeFolder, List<string> files)
        {
            Directory.CreateDirectory(Path.Combine(outputFolder, relativeFolder));
            foreach (var file in files)
            {
                BuildFile(file);
            }
        }

        /// <summary>A scaffold folder and every folder below it, parents first, each with the files in it.</summary>
        private IEnumerable<(string Folder, List<string> Files)> ListTree(string relativeFolder)
        {
            var (files, folders) = ListFolder(relativeFolder);
            return folders.SelectMany(ListTree).Prepend((relativeFolder, files));
        }

        /// <summary>The files and subfolders in a scaffold folder. Leaves out linked folders, as os.walk does.</summary>
        private (List<string> Files, List<string> Folders) ListFolder(string relativeFolder)
        {
            var entries = new DirectoryInfo(Path.Combine(_scaffoldFolder, relativeFolder)).GetFileSystemInfos();
            var files = entries.Where(entry => entry is not DirectoryInfo);
            var folders = entries.Where(entry => entry is DirectoryInfo && entry.LinkTarget is null);
            return (Paths(files), Paths(folders));

            List<string> Paths(IEnumerable<FileSystemInfo> infos) =>
                infos.Select(info => Path.Combine(relativeFolder, info.Name)).ToList();
        }

        private void BuildFile(string relativePath)
        {
            _counter++;
            log.WriteLine($"Constructing [{_counter}] {relativePath}");

            var inputFile = Path.Combine(_scaffoldFolder, relativePath);
            var outputFile = Path.Combine(outputFolder, relativePath);
            if (IsProcessed(relativePath))
            {
                TextFile.Write(outputFile, BuildPage(inputFile));
            }
            else
            {
                CopyContents(inputFile, outputFile);
            }
        }

        private string BuildPage(string pageFile)
        {
            var page = new StringBuilder();
            foreach (var line in TextFile.SplitLines(TextFile.Read(pageFile)))
            {
                if (line.Contains("{{{") && line.Contains("}}}"))
                {
                    AppendComponent(page, line, pageFile);
                }
                else
                {
                    page.Append(config.InjectVariables(line, pageFile));
                }
            }

            return page.ToString();
        }

        private void AppendComponent(StringBuilder page, string hostLine, string pageFile)
        {
            var component = Strip(hostLine.Replace("{{{", "").Replace("}}}", ""));
            var componentFile = Path.Combine(_componentsFolder, component);
            if (!File.Exists(componentFile))
            {
                throw new BuildException($"Component '{component}' in {pageFile} doesn't exist, expected it at {componentFile}");
            }

            var indent = new string(' ', IndentWidth(hostLine));
            foreach (var line in TextFile.SplitLines(TextFile.Read(componentFile)))
            {
                page.Append(config.InjectVariables(indent + line, componentFile));
            }
        }
    }

    /// <summary>
    /// Whether this is a .css or .html file. Unlike Path.GetExtension, a name that is only an extension (".html")
    /// doesn't count, because Python's pathlib gives it no suffix.
    /// </summary>
    private static bool IsProcessed(string path)
    {
        var name = Path.GetFileName(path);
        return name.LastIndexOf('.') > 0 && Path.GetExtension(name) is (".css" or ".html");
    }

    /// <summary>The column of the first brace, counted in code points as Python does, not UTF-16 units.</summary>
    private static int IndentWidth(string line) =>
        line[..line.IndexOf('{')].EnumerateRunes().Count();

    /// <summary>Python's str.strip(), which also removes the \x1c-\x1f separators that Trim() leaves.</summary>
    private static string Strip(string text)
    {
        static bool IsSpace(char c) => char.IsWhiteSpace(c) || c is >= '\x1c' and <= '\x1f';

        var start = 0;
        var end = text.Length;
        while (start < end && IsSpace(text[start]))
        {
            start++;
        }

        while (end > start && IsSpace(text[end - 1]))
        {
            end--;
        }

        return text[start..end];
    }

    /// <summary>Copies only the bytes, as shutil.copyfile does. File.Copy would copy permissions too.</summary>
    private static void CopyContents(string source, string destination)
    {
        using var input = File.OpenRead(source);
        using var output = File.Create(destination);
        input.CopyTo(output);
    }
}
