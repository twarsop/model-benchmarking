using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Scaffss;

public static class SiteBuilder
{
    // {{ name }}, but not the {{{ component.html }}} include syntax
    private static readonly Regex VariablePattern = new(
        @"(?<!\{)\{\{\s*([A-Za-z_][A-Za-z0-9_]*)\s*\}\}(?!\})",
        RegexOptions.CultureInvariant);

    private static readonly UTF8Encoding Utf8NoBom = new(false);

    public static void Build(string inputFolder, string outputFolder, TextWriter log)
    {
        if (!Directory.Exists(inputFolder))
        {
            throw new BuildException($"Input folder not found: {inputFolder}");
        }

        var scaffoldFolder = Path.Combine(inputFolder, "scaffold");
        var componentsFolder = Path.Combine(inputFolder, "components");
        var configFile = Path.Combine(inputFolder, "config.json");

        var config = LoadConfig(configFile);

        try
        {
            PrepareOutput(outputFolder);

            var counter = 0;
            if (Directory.Exists(scaffoldFolder))
            {
                Walk(scaffoldFolder, outputFolder);
            }

            void Walk(string dir, string outDir)
            {
                Directory.CreateDirectory(outDir);

                foreach (var file in SortedEntries(Directory.GetFiles(dir)))
                {
                    counter++;
                    var name = Path.GetFileName(file);
                    var relative = Path.GetRelativePath(scaffoldFolder, file);
                    log.WriteLine($"Constructing [{counter}] {relative}");

                    var outFile = Path.Combine(outDir, name);
                    if (HasProcessedSuffix(name))
                    {
                        var text = ProcessPage(file, componentsFolder, config, configFile);
                        File.WriteAllBytes(outFile, Utf8NoBom.GetBytes(text));
                    }
                    else
                    {
                        File.Copy(file, outFile, true);
                    }
                }

                foreach (var sub in SortedEntries(Directory.GetDirectories(dir)))
                {
                    Walk(sub, Path.Combine(outDir, Path.GetFileName(sub)));
                }
            }
        }
        catch (IOException ex)
        {
            throw new BuildException(ex.Message);
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new BuildException(ex.Message);
        }

        log.WriteLine("Construction complete");
    }

    private static string[] SortedEntries(string[] entries)
    {
        Array.Sort(entries, StringComparer.Ordinal);
        return entries;
    }

    private static bool HasProcessedSuffix(string fileName)
    {
        // Mirrors pathlib.Path.suffix: a leading dot alone is not a suffix.
        var idx = fileName.LastIndexOf('.');
        if (idx <= 0 || idx == fileName.Length - 1)
        {
            return false;
        }
        var suffix = fileName[idx..];
        return suffix == ".css" || suffix == ".html";
    }

    private static void PrepareOutput(string outputFolder)
    {
        if (!Directory.Exists(outputFolder))
        {
            Directory.CreateDirectory(outputFolder);
            return;
        }
        foreach (var file in Directory.GetFiles(outputFolder))
        {
            File.Delete(file);
        }
        foreach (var dir in Directory.GetDirectories(outputFolder))
        {
            var info = new DirectoryInfo(dir);
            if (info.LinkTarget is not null)
            {
                info.Delete();
            }
            else
            {
                info.Delete(true);
            }
        }
    }

    private static Dictionary<string, string> LoadConfig(string configFile)
    {
        var config = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!File.Exists(configFile))
        {
            return config;
        }

        try
        {
            using var doc = JsonDocument.Parse(File.ReadAllBytes(configFile));
            if (doc.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new BuildException($"{configFile} must contain a JSON object, e.g. {{\"version\": \"1.0.0\"}}");
            }
            foreach (var property in doc.RootElement.EnumerateObject())
            {
                config[property.Name] = PythonStr(property.Value);
            }
        }
        catch (JsonException ex)
        {
            throw new BuildException($"{configFile} is not valid JSON: {ex.Message}");
        }
        catch (IOException ex)
        {
            throw new BuildException(ex.Message);
        }
        catch (UnauthorizedAccessException ex)
        {
            throw new BuildException(ex.Message);
        }
        return config;
    }

    private static string PythonStr(JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.String:
                return value.GetString() ?? "";
            case JsonValueKind.True:
                return "True";
            case JsonValueKind.False:
                return "False";
            case JsonValueKind.Null:
                return "None";
            case JsonValueKind.Number:
                var raw = value.GetRawText();
                if (raw.AsSpan().IndexOfAny('.', 'e', 'E') < 0)
                {
                    return BigInteger.Parse(raw, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
                }
                var d = value.GetDouble();
                var s = d.ToString("R", CultureInfo.InvariantCulture);
                if (double.IsFinite(d) && s.IndexOfAny(['.', 'E']) < 0)
                {
                    s += ".0";
                }
                return s;
            default:
                return value.GetRawText();
        }
    }

    private static string ReadText(string path)
    {
        // Decode manually so a BOM is kept (as Python does), then apply universal newlines.
        var text = Utf8NoBom.GetString(File.ReadAllBytes(path));
        return text.Replace("\r\n", "\n").Replace('\r', '\n');
    }

    private static IEnumerable<string> SplitLines(string text)
    {
        var start = 0;
        while (start < text.Length)
        {
            var nl = text.IndexOf('\n', start);
            if (nl < 0)
            {
                yield return text[start..];
                yield break;
            }
            yield return text[start..(nl + 1)];
            start = nl + 1;
        }
    }

    private static string InjectVariables(string line, string sourceFile, Dictionary<string, string> config, string configFile)
    {
        return VariablePattern.Replace(line, match =>
        {
            var name = match.Groups[1].Value;
            if (!config.TryGetValue(name, out var value))
            {
                throw new BuildException($"Unknown variable '{name}' in {sourceFile}, add it to {configFile}");
            }
            return value;
        });
    }

    private static string ProcessPage(string inputFile, string componentsFolder, Dictionary<string, string> config, string configFile)
    {
        var result = new StringBuilder();
        foreach (var line in SplitLines(ReadText(inputFile)))
        {
            if (line.Contains("{{{", StringComparison.Ordinal) && line.Contains("}}}", StringComparison.Ordinal))
            {
                var component = line.Replace("{{{", "").Replace("}}}", "").Trim();
                var componentFile = Path.Combine(componentsFolder, component);
                if (!File.Exists(componentFile))
                {
                    throw new BuildException($"Component '{component}' not found for {inputFile} (looked for {componentFile})");
                }

                var indent = new string(' ', line.IndexOf('{'));
                foreach (var componentLine in SplitLines(ReadText(componentFile)))
                {
                    result.Append(InjectVariables(indent + componentLine, componentFile, config, configFile));
                }
            }
            else
            {
                result.Append(InjectVariables(line, inputFile, config, configFile));
            }
        }
        return result.ToString();
    }
}
