using System.Globalization;
using System.Numerics;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Scaffss;

/// <summary>The variables from the input folder's optional config.json.</summary>
internal sealed class SiteConfig
{
    // {{ name }}, but not the {{{ component.html }}} include syntax
    private static readonly Regex VariablePattern =
        new(@"(?<!\{)\{\{\s*([A-Za-z_][A-Za-z0-9_]*)\s*\}\}(?!\})");

    private readonly string _path;
    private readonly Dictionary<string, string> _variables = [];

    private SiteConfig(string path) => _path = path;

    public static SiteConfig Load(string path)
    {
        var config = new SiteConfig(path);
        if (!File.Exists(path))
        {
            return config;
        }

        try
        {
            using var document = JsonDocument.Parse(TextFile.Read(path));
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new BuildException($"{path} must contain a JSON object, e.g. {{\"version\": \"1.0.0\"}}");
            }

            foreach (var property in document.RootElement.EnumerateObject())
            {
                // As in Python, the last of any duplicate names wins.
                config._variables[property.Name] = Render(property.Value);
            }
        }
        // InvalidOperationException: a string holds an escaped lone surrogate, which isn't valid text.
        catch (Exception exception) when (exception is JsonException or InvalidOperationException)
        {
            throw new BuildException($"{path} is not valid JSON: {exception.Message}", exception);
        }

        return config;
    }

    /// <summary>Replaces each variable in the line. Replaced values are not expanded again.</summary>
    public string InjectVariables(string line, string sourceFile) =>
        VariablePattern.Replace(line, match =>
        {
            var name = match.Groups[1].Value;
            return _variables.TryGetValue(name, out var value)
                ? value
                : throw new BuildException($"Unknown variable '{name}' in {sourceFile}, add it to {_path}");
        });

    /// <summary>Formats a value the way Python's str() does, which sites built before the port rely on.</summary>
    private static string Render(JsonElement value) => value.ValueKind switch
    {
        JsonValueKind.String => value.GetString()!,
        JsonValueKind.True => "True",
        JsonValueKind.False => "False",
        JsonValueKind.Null => "None",
        JsonValueKind.Number when BigInteger.TryParse(
            value.GetRawText(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var integer)
            => integer.ToString(CultureInfo.InvariantCulture),
        // Floats, arrays and objects keep the form they have in config.json.
        _ => value.GetRawText(),
    };
}
