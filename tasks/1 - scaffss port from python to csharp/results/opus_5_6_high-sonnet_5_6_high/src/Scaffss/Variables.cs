using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Scaffss;

/// <summary>The values from config.json, and their substitution into {{ name }} tokens.</summary>
internal sealed partial class Variables
{
    private readonly string _configFile;
    private readonly Dictionary<string, string> _values;

    private Variables(string configFile, Dictionary<string, string> values)
    {
        _configFile = configFile;
        _values = values;
    }

    public static Variables Load(string configFile)
    {
        var values = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!File.Exists(configFile))
        {
            return new Variables(configFile, values);
        }

        // A byte order mark is left in the text, so it is rejected as invalid JSON.
        var text = TextFile.Read(configFile);
        try
        {
            using var document = JsonDocument.Parse(text, new JsonDocumentOptions { MaxDepth = 1000 });
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new BuildException($"{configFile} must contain a JSON object, e.g. {{\"version\": \"1.0.0\"}}");
            }

            // A repeated name takes its last value.
            foreach (var property in document.RootElement.EnumerateObject())
            {
                values[property.Name] = Format(property.Value);
            }
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            // InvalidOperationException: a string holding an unpaired surrogate escape.
            throw new BuildException($"{configFile} is not valid JSON: {exception.Message}", exception);
        }

        return new Variables(configFile, values);
    }

    public string Inject(string line, string sourceFile) =>
        VariablePattern().Replace(line, match =>
        {
            var name = match.Groups[1].Value;
            return _values.TryGetValue(name, out var value)
                ? value
                : throw new BuildException($"Unknown variable '{name}' in {sourceFile}, add it to {_configFile}");
        });

    // {{ name }}, but not the {{{ component.html }}} include syntax.
    // \x1C-\x1F are whitespace to Python's \s but not to .NET's.
    [GeneratedRegex(@"(?<!\{)\{\{[\s\x1C-\x1F]*([A-Za-z_][A-Za-z0-9_]*)[\s\x1C-\x1F]*\}\}(?!\})")]
    private static partial Regex VariablePattern();

    // Matches Python's str() for strings, integers, booleans and null.
    private static string Format(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString()!,
        JsonValueKind.Number => FormatNumber(value.GetRawText()),
        JsonValueKind.True => "True",
        JsonValueKind.False => "False",
        JsonValueKind.Null => "None",
        _ => value.GetRawText(),
    };

    private static string FormatNumber(string raw)
    {
        if (raw.AsSpan().IndexOfAny('.', 'e', 'E') < 0)
        {
            return BigInteger.Parse(raw, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
        }

        var text = double.Parse(raw, CultureInfo.InvariantCulture)
            .ToString("R", CultureInfo.InvariantCulture)
            .ToLowerInvariant();

        // Python keeps the ".0" on a whole-numbered float.
        return text.All(c => c == '-' || char.IsAsciiDigit(c)) ? text + ".0" : text;
    }
}
