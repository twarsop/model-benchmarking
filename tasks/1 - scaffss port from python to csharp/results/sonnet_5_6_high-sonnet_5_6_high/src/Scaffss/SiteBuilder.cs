using System.Text;
using System.Text.RegularExpressions;

namespace Scaffss;

public static class SiteBuilder
{
    // {{ name }}, but not the {{{ component.html }}} include syntax.
    // \x1C-\x1F are whitespace to Python but not to .NET's \s.
    private static readonly Regex VariablePattern = new(
        @"(?<!\{)\{\{[\s\x1C-\x1F]*([A-Za-z_][A-Za-z0-9_]*)[\s\x1C-\x1F]*\}\}(?!\})");

    public static void Build(string inputFolder, string outputFolder, TextWriter log)
    {
        if (string.IsNullOrEmpty(outputFolder))
        {
            throw new BuildException("The output folder must not be empty");
        }

        try
        {
            new Run(inputFolder, outputFolder, log).Execute();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            throw new BuildException(e.Message, e);
        }
    }

    /// <summary>The state of a single build.</summary>
    private sealed class Run(string inputFolder, string outputFolder, TextWriter log)
    {
        private readonly string _scaffoldFolder = Path.Combine(inputFolder, "scaffold");
        private readonly string _componentsFolder = Path.Combine(inputFolder, "components");
        private readonly string _configFile = Path.Combine(inputFolder, "config.json");
        private Dictionary<string, string> _config = [];
        private int _counter;

        public void Execute()
        {
            // Loaded before wiping, so a bad config leaves the previous output alone.
            _config = SiteConfig.Load(_configFile);

            CleanOutput();

            if (Directory.Exists(_scaffoldFolder))
            {
                BuildDirectory("");
            }

            log.WriteLine("Construction complete");
        }

        private void CleanOutput()
        {
            Directory.CreateDirectory(outputFolder);

            foreach (var entry in new DirectoryInfo(outputFolder).GetFileSystemInfos())
            {
                // A link is removed itself; what it points to is left alone.
                if (entry is DirectoryInfo directory && directory.LinkTarget is null)
                {
                    directory.Delete(recursive: true);
                }
                else
                {
                    File.Delete(entry.FullName);
                }
            }
        }

        private void BuildDirectory(string relativeDirectory)
        {
            var sourceDirectory = new DirectoryInfo(Path.Combine(_scaffoldFolder, relativeDirectory));
            var entries = sourceDirectory.GetFileSystemInfos();
            Directory.CreateDirectory(Path.Combine(outputFolder, relativeDirectory));

            foreach (var file in entries.Where(entry => entry is not DirectoryInfo))
            {
                BuildFile(Path.Combine(relativeDirectory, file.Name));
            }

            // Like os.walk, linked directories are not followed (or mirrored).
            foreach (var directory in entries.OfType<DirectoryInfo>().Where(entry => entry.LinkTarget is null))
            {
                BuildDirectory(Path.Combine(relativeDirectory, directory.Name));
            }
        }

        private void BuildFile(string relativePath)
        {
            _counter++;
            var inputFile = Path.Combine(_scaffoldFolder, relativePath);
            var outputFile = Path.Combine(outputFolder, relativePath);
            log.WriteLine($"Constructing [{_counter}] {relativePath}");

            if (IsProcessed(Path.GetFileName(relativePath)))
            {
                TextFile.Write(outputFile, Render(inputFile));
            }
            else
            {
                // Copies the content only, not the permissions, like shutil.copyfile.
                using var source = File.OpenRead(inputFile);
                using var destination = File.Create(outputFile);
                source.CopyTo(destination);
            }
        }

        // Case-sensitive, and a file named just ".css" or ".html" has no extension.
        private static bool IsProcessed(string fileName) =>
            HasSuffix(fileName, ".css") || HasSuffix(fileName, ".html");

        private static bool HasSuffix(string fileName, string suffix) =>
            fileName.Length > suffix.Length && fileName.EndsWith(suffix, StringComparison.Ordinal);

        private string Render(string pageFile)
        {
            var output = new StringBuilder();
            foreach (var line in TextFile.Lines(TextFile.Read(pageFile)))
            {
                if (line.Contains("{{{", StringComparison.Ordinal) && line.Contains("}}}", StringComparison.Ordinal))
                {
                    AppendComponent(output, line, pageFile);
                }
                else
                {
                    output.Append(InjectVariables(line, pageFile));
                }
            }

            return output.ToString();
        }

        private void AppendComponent(StringBuilder output, string hostLine, string pageFile)
        {
            var name = Strip(hostLine
                .Replace("{{{", "", StringComparison.Ordinal)
                .Replace("}}}", "", StringComparison.Ordinal));
            var componentFile = Path.Combine(_componentsFolder, name);
            if (!File.Exists(componentFile))
            {
                throw new BuildException($"Component '{name}' not found at {componentFile}, included by {pageFile}");
            }

            // Python counts the column in code points, not UTF-16 code units.
            var column = hostLine[..hostLine.IndexOf('{')].EnumerateRunes().Count();
            var indent = new string(' ', column);

            foreach (var componentLine in TextFile.Lines(TextFile.Read(componentFile)))
            {
                output.Append(InjectVariables(indent + componentLine, componentFile));
            }
        }

        private string InjectVariables(string line, string sourceFile) =>
            VariablePattern.Replace(line, match =>
            {
                var name = match.Groups[1].Value;
                return _config.TryGetValue(name, out var value)
                    ? value
                    : throw new BuildException($"Unknown variable '{name}' in {sourceFile}, add it to {_configFile}");
            });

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
