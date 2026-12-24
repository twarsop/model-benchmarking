using System.Globalization;
using System.Numerics;
using System.Text.Json;

namespace Scaffss;

/// <summary>Loads config.json into name/value pairs, rendering each value as Python's str() would.</summary>
internal static class SiteConfig
{
    public static Dictionary<string, string> Load(string configFile)
    {
        var config = new Dictionary<string, string>(StringComparer.Ordinal);
        if (!File.Exists(configFile))
        {
            return config;
        }

        var json = TextFile.Read(configFile);
        try
        {
            // A BOM is rejected here, as it is by Python's json module.
            using var document = JsonDocument.Parse(json, new JsonDocumentOptions { MaxDepth = 1000 });
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                throw new BuildException($"{configFile} must contain a JSON object, e.g. {{\"version\": \"1.0.0\"}}");
            }

            // Assigning by index means the last of any duplicate keys wins.
            foreach (var property in document.RootElement.EnumerateObject())
            {
                config[property.Name] = Format(property.Value);
            }
        }
        catch (Exception e) when (e is JsonException or InvalidOperationException)
        {
            throw new BuildException($"{configFile} is not valid JSON: {e.Message}", e);
        }

        return config;
    }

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

        var number = double.Parse(raw, CultureInfo.InvariantCulture);
        if (double.IsInfinity(number))
        {
            return number > 0 ? "inf" : "-inf";
        }

        var text = number.ToString("R", CultureInfo.InvariantCulture);
        return text.AsSpan().IndexOfAny('.', 'E') < 0 ? text + ".0" : text;
    }
}
