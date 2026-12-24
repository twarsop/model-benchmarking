using System.Text;

namespace Scaffss;

public static class SiteBuilder
{
    /// <summary>
    /// Deletes the contents of <paramref name="outputFolder"/>, then builds the site in
    /// <paramref name="inputFolder"/> into it.
    /// </summary>
    /// <exception cref="BuildException">The site could not be built.</exception>
    public static void Build(string inputFolder, string outputFolder, TextWriter log)
    {
        // An empty path would otherwise resolve against the current directory.
        if (inputFolder.Length == 0 || outputFolder.Length == 0)
        {
            throw new BuildException("The input and output folders must not be empty");
        }

        try
        {
            // Loaded first, so that a bad config leaves the previous output alone.
            var variables = Variables.Load(Path.Combine(inputFolder, "config.json"));
            ClearFolder(outputFolder);
            new SiteWriter(Path.Combine(inputFolder, "components"), variables, log)
                .Run(Path.Combine(inputFolder, "scaffold"), outputFolder);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            throw new BuildException(exception.Message, exception);
        }

        log.WriteLine("Construction complete");
    }

    // Empties the folder without deleting it, creating it if it is missing. Links are removed, not followed.
    private static void ClearFolder(string folder)
    {
        Directory.CreateDirectory(folder);
        foreach (var entry in new DirectoryInfo(folder).GetFileSystemInfos())
        {
            if (entry is DirectoryInfo { LinkTarget: null } directory)
            {
                directory.Delete(recursive: true);
            }
            else
            {
                entry.Delete();
            }
        }
    }

    private sealed class SiteWriter(string componentsFolder, Variables variables, TextWriter log)
    {
        private int _counter;

        public void Run(string scaffoldFolder, string outputFolder)
        {
            if (Directory.Exists(scaffoldFolder))
            {
                BuildDirectory(scaffoldFolder, outputFolder, "");
            }
        }

        private void BuildDirectory(string inputDirectory, string outputDirectory, string relativeDirectory)
        {
            Directory.CreateDirectory(outputDirectory);
            var directory = new DirectoryInfo(inputDirectory);

            foreach (var file in directory.GetFiles().OrderBy(f => f.Name, StringComparer.Ordinal))
            {
                log.WriteLine($"Constructing [{++_counter}] {Path.Combine(relativeDirectory, file.Name)}");
                BuildFile(Path.Combine(inputDirectory, file.Name), Path.Combine(outputDirectory, file.Name));
            }

            foreach (var child in directory.GetDirectories().OrderBy(d => d.Name, StringComparer.Ordinal))
            {
                // Linked directories are not walked, and are left out of the output.
                if (child.LinkTarget is null)
                {
                    BuildDirectory(
                        Path.Combine(inputDirectory, child.Name),
                        Path.Combine(outputDirectory, child.Name),
                        Path.Combine(relativeDirectory, child.Name));
                }
            }
        }

        private void BuildFile(string inputFile, string outputFile)
        {
            if (!IsProcessed(Path.GetFileName(inputFile)))
            {
                // Copies the content only, not permissions or timestamps.
                using var source = File.OpenRead(inputFile);
                using var target = File.Create(outputFile);
                source.CopyTo(target);
                return;
            }

            var output = new StringBuilder();
            foreach (var line in TextFile.Lines(TextFile.Read(inputFile)))
            {
                if (line.Contains("{{{", StringComparison.Ordinal) && line.Contains("}}}", StringComparison.Ordinal))
                {
                    AppendComponent(output, line, inputFile);
                }
                else
                {
                    output.Append(variables.Inject(line, inputFile));
                }
            }

            TextFile.Write(outputFile, output.ToString());
        }

        private void AppendComponent(StringBuilder output, string hostLine, string page)
        {
            var name = Strip(hostLine
                .Replace("{{{", "", StringComparison.Ordinal)
                .Replace("}}}", "", StringComparison.Ordinal));
            var componentFile = Path.Combine(componentsFolder, name);
            if (!File.Exists(componentFile))
            {
                throw new BuildException($"Component '{name}' used in {page} was not found at {componentFile}");
            }

            // Counted in code points, not UTF-16 units.
            var column = hostLine[..hostLine.IndexOf('{')].EnumerateRunes().Count();
            var indent = new string(' ', column);
            foreach (var line in TextFile.Lines(TextFile.Read(componentFile)))
            {
                output.Append(variables.Inject(indent + line, componentFile));
            }
        }

        // Only these extensions, in lower case. A file named just ".css" or ".html" has no extension.
        private static bool IsProcessed(string fileName) =>
            HasExtension(fileName, ".css") || HasExtension(fileName, ".html");

        private static bool HasExtension(string fileName, string extension) =>
            fileName.Length > extension.Length && fileName.EndsWith(extension, StringComparison.Ordinal);

        // Python's str.strip(), which also treats \x1C-\x1F as whitespace.
        private static string Strip(string text)
        {
            static bool IsSpace(char c) => char.IsWhiteSpace(c) || c is >= '\x1C' and <= '\x1F';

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
    }
}
