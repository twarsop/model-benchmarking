using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Scaffss;

/// <summary>The variables from config.json, and their substitution into lines of text.</summary>
internal sealed partial class SiteConfig
{
    private readonly string _path;
    private readonly Dictionary<string, JsonElement> _values;

    private SiteConfig(string path, Dictionary<string, JsonElement> values)
    {
        _path = path;
        _values = values;
    }

    public static SiteConfig Load(string path)
    {
        var values = new Dictionary<string, JsonElement>(StringComparer.Ordinal);
        if (!File.Exists(path))
        {
            return new SiteConfig(path, values);
        }

        try
        {
            using var document = JsonDocument.Parse(TextFile.Read(path), new JsonDocumentOptions { MaxDepth = 1000 });
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new BuildException($"{path} must contain a JSON object, e.g. {{\"version\": \"1.0.0\"}}");
            }

            // As in Python, the last of any duplicate names wins
            foreach (var property in document.RootElement.EnumerateObject())
            {
                values[property.Name] = property.Value.Clone();
            }
        }
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            throw new BuildException($"{path} is not valid JSON: {exception.Message}", exception);
        }

        return new SiteConfig(path, values);
    }

    /// <summary>Replaces each {{ name }} in the line. Inserted values are not themselves expanded.</summary>
    public string InjectVariables(string line, string sourceFile) =>
        VariablePattern().Replace(line, match =>
        {
            var name = match.Groups[1].Value;
            if (!_values.TryGetValue(name, out var value))
            {
                throw new BuildException($"Unknown variable '{name}' in {sourceFile}, add it to {_path}");
            }

            return Render(name, value);
        });

    // {{ name }}, but not the {{{ component.html }}} include syntax. Python's \s also matches \x1c-\x1f.
    [GeneratedRegex(@"(?<!\{)\{\{[\s\x1c-\x1f]*([A-Za-z_][A-Za-z0-9_]*)[\s\x1c-\x1f]*\}\}(?!\})", RegexOptions.CultureInvariant)]
    private static partial Regex VariablePattern();

    /// <summary>Formats a value as Python's str() would, except that arrays and objects stay as JSON.</summary>
    private string Render(string name, JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.String:
                try
                {
                    return value.GetString()!;
                }
                catch (InvalidOperationException exception)
                {
                    // An unpaired surrogate escape such as "\ud800", which can't be written as UTF-8
                    throw new BuildException($"The value of '{name}' in {_path} is not valid text", exception);
                }

            case JsonValueKind.True:
                return "True";
            case JsonValueKind.False:
                return "False";
            case JsonValueKind.Null:
                return "None";
            case JsonValueKind.Number:
                return RenderNumber(value.GetRawText());
            default:
                return value.GetRawText();
        }
    }

    private static string RenderNumber(string json)
    {
        if (json.AsSpan().IndexOfAny('.', 'e', 'E') < 0)
        {
            return BigInteger.Parse(json, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
        }

        var number = double.Parse(json, NumberStyles.Float, CultureInfo.InvariantCulture);
        if (double.IsInfinity(number))
        {
            return number > 0 ? "inf" : "-inf";
        }

        // Both languages use the shortest round-trip digits, but Python switches to an exponent at 1e16 and .NET at 1e17
        var text = number.ToString("R", CultureInfo.InvariantCulture);
        if (Math.Abs(number) is >= 1e16 and < 1e17)
        {
            var firstDigit = text.AsSpan().IndexOfAnyInRange('1', '9');
            var otherDigits = text[(firstDigit + 1)..].TrimEnd('0');
            return text[..(firstDigit + 1)] + (otherDigits == "" ? "" : "." + otherDigits) + "e+16";
        }

        return text.AsSpan().IndexOfAny('.', 'E') < 0 ? text + ".0" : text.Replace('E', 'e');
    }
}
