using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Scaffss;

/// <summary>Builds a site: mirrors <c>scaffold/</c> into the output folder, injecting components and variables.</summary>
public static class SiteBuilder
{
    // {{ name }}, but not the {{{ component.html }}} include syntax
    private static readonly Regex VariablePattern =
        new(@"(?<!\{)\{\{\s*([A-Za-z_][A-Za-z0-9_]*)\s*\}\}(?!\})", RegexOptions.CultureInvariant);

    private static readonly UTF8Encoding StrictUtf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>
    /// Builds the site in <paramref name="inputFolder"/> into <paramref name="outputFolder"/>, deleting whatever
    /// the output folder held before. Throws <see cref="BuildException"/> for every expected failure.
    /// </summary>
    public static void Build(string inputFolder, string outputFolder, TextWriter log)
    {
        ArgumentNullException.ThrowIfNull(inputFolder);
        ArgumentNullException.ThrowIfNull(outputFolder);
        ArgumentNullException.ThrowIfNull(log);

        try
        {
            new Run(inputFolder, outputFolder, log).Execute();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            throw new BuildException(ex.Message, ex);
        }
    }

    private sealed class Run
    {
        private readonly string _outputFolder;
        private readonly TextWriter _log;
        private readonly string _scaffoldFolder;
        private readonly string _componentsFolder;
        private readonly string _configFile;
        private Dictionary<string, JsonElement> _config = new();
        private int _counter;

        public Run(string inputFolder, string outputFolder, TextWriter log)
        {
            _outputFolder = outputFolder;
            _log = log;
            _scaffoldFolder = Path.Combine(inputFolder, "scaffold");
            _componentsFolder = Path.Combine(inputFolder, "components");
            _configFile = Path.Combine(inputFolder, "config.json");
        }

        public void Execute()
        {
            if (!Directory.Exists(_scaffoldFolder))
            {
                throw new BuildException($"Scaffold folder not found: {_scaffoldFolder}");
            }

            LoadConfig();
            WipeOutput();
            BuildDirectory(_scaffoldFolder, _outputFolder);
            _log.WriteLine("Construction complete");
        }

        private void LoadConfig()
        {
            if (!File.Exists(_configFile))
            {
                return;
            }

            JsonDocument document;
            try
            {
                document = JsonDocument.Parse(File.ReadAllBytes(_configFile));
            }
            catch (JsonException ex)
            {
                throw new BuildException($"{_configFile} is not valid JSON: {ex.Message}", ex);
            }

            using (document)
            {
                if (document.RootElement.ValueKind != JsonValueKind.Object)
                {
                    throw new BuildException($"{_configFile} must contain a JSON object, e.g. {{\"version\": \"1.0.0\"}}");
                }

                _config = new Dictionary<string, JsonElement>();
                foreach (var property in document.RootElement.EnumerateObject())
                {
                    _config[property.Name] = property.Value.Clone();
                }
            }
        }

        private void WipeOutput()
        {
            var output = new DirectoryInfo(_outputFolder);
            if (!output.Exists)
            {
                output.Create();
                return;
            }

            foreach (var entry in output.EnumerateFileSystemInfos())
            {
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

        // Mirrors os.walk: a directory's files first, then each sub-directory in turn.
        private void BuildDirectory(string inputDir, string outputDir)
        {
            Directory.CreateDirectory(outputDir);

            var files = new List<string>();
            var directories = new List<string>();
            foreach (var entry in new DirectoryInfo(inputDir).EnumerateFileSystemInfos())
            {
                if (entry is DirectoryInfo directory)
                {
                    // Like os.walk, a symlinked directory is neither followed nor mirrored.
                    if (directory.LinkTarget == null)
                    {
                        directories.Add(entry.Name);
                    }
                }
                else
                {
                    files.Add(entry.Name);
                }
            }

            files.Sort(StringComparer.Ordinal);
            directories.Sort(StringComparer.Ordinal);

            foreach (var name in files)
            {
                BuildFile(Path.Combine(inputDir, name), Path.Combine(outputDir, name), name);
            }

            foreach (var name in directories)
            {
                BuildDirectory(Path.Combine(inputDir, name), Path.Combine(outputDir, name));
            }
        }

        private void BuildFile(string inputFile, string outputFile, string name)
        {
            _counter++;
            _log.WriteLine($"Constructing [{_counter}] {Path.GetRelativePath(_scaffoldFolder, inputFile)}");

            if (!IsProcessed(name))
            {
                File.Copy(inputFile, outputFile, overwrite: true);
                return;
            }

            var result = new StringBuilder();
            foreach (var line in ReadLines(inputFile))
            {
                if (line.Contains("{{{") && line.Contains("}}}"))
                {
                    AppendComponent(result, line, inputFile);
                }
                else
                {
                    result.Append(InjectVariables(line, inputFile));
                }
            }

            File.WriteAllBytes(outputFile, StrictUtf8.GetBytes(result.ToString()));
        }

        private void AppendComponent(StringBuilder result, string hostLine, string pageFile)
        {
            var componentName = hostLine.Replace("{{{", "").Replace("}}}", "").Trim();
            var componentFile = Path.Combine(_componentsFolder, componentName);
            if (!File.Exists(componentFile))
            {
                throw new BuildException($"Component '{componentName}' not found, used in {pageFile}");
            }

            // The column of the first '{', counted in code points (as Python does), not UTF-16 units.
            var index = hostLine.IndexOf('{');
            var column = index;
            for (var i = 0; i < index; i++)
            {
                if (char.IsLowSurrogate(hostLine[i]))
                {
                    column--;
                }
            }

            var indent = new string(' ', column);
            foreach (var componentLine in ReadLines(componentFile))
            {
                result.Append(InjectVariables(indent + componentLine, componentFile));
            }
        }

        private string InjectVariables(string line, string sourceFile) =>
            VariablePattern.Replace(line, match =>
            {
                var name = match.Groups[1].Value;
                if (!_config.TryGetValue(name, out var value))
                {
                    throw new BuildException($"Unknown variable '{name}' in {sourceFile}, add it to {_configFile}");
                }

                return PythonValue.Str(value);
            });

        // Python's universal newlines: \r\n and a lone \r both become \n. A BOM is kept, not stripped.
        private static IEnumerable<string> ReadLines(string path)
        {
            string text;
            try
            {
                text = StrictUtf8.GetString(File.ReadAllBytes(path));
            }
            catch (DecoderFallbackException)
            {
                throw new BuildException($"{path} is not valid UTF-8");
            }

            text = text.Replace("\r\n", "\n").Replace('\r', '\n');

            var lines = new List<string>();
            var start = 0;
            while (start < text.Length)
            {
                var newline = text.IndexOf('\n', start);
                var end = newline < 0 ? text.Length : newline + 1;
                lines.Add(text[start..end]);
                start = end;
            }

            return lines;
        }

        // Mirrors pathlib's suffix rule: a leading dot (".html") is not an extension.
        private static bool IsProcessed(string fileName)
        {
            var dot = fileName.LastIndexOf('.');
            if (dot <= 0 || dot >= fileName.Length - 1)
            {
                return false;
            }

            var suffix = fileName[dot..];
            return suffix is ".css" or ".html";
        }
    }
}
