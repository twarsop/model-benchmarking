using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;

namespace Scaffss;

/// <summary>Renders JSON values the way Python's <c>str()</c> does, so output matches the original tool.</summary>
internal static class PythonValue
{
    public static string Str(JsonElement value) =>
        value.ValueKind == JsonValueKind.String ? value.GetString()! : Repr(value);

    private static string Repr(JsonElement value)
    {
        switch (value.ValueKind)
        {
            case JsonValueKind.String:
                return QuoteString(value.GetString()!);
            case JsonValueKind.Number:
                return FormatNumber(value.GetRawText());
            case JsonValueKind.True:
                return "True";
            case JsonValueKind.False:
                return "False";
            case JsonValueKind.Array:
                return "[" + string.Join(", ", value.EnumerateArray().Select(Repr)) + "]";
            case JsonValueKind.Object:
                // Like Python's dict, a repeated key keeps its first position and its last value.
                var members = new Dictionary<string, JsonElement>();
                var order = new List<string>();
                foreach (var property in value.EnumerateObject())
                {
                    if (!members.ContainsKey(property.Name))
                    {
                        order.Add(property.Name);
                    }

                    members[property.Name] = property.Value;
                }

                return "{" + string.Join(", ", order.Select(k => QuoteString(k) + ": " + Repr(members[k]))) + "}";
            default:
                return "None";
        }
    }

    private static string FormatNumber(string raw)
    {
        if (raw.AsSpan().IndexOfAny('.', 'e', 'E') < 0)
        {
            return BigInteger.Parse(raw, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture).ToString(CultureInfo.InvariantCulture);
        }

        return FormatFloat(double.Parse(raw, NumberStyles.Float, CultureInfo.InvariantCulture));
    }

    private static string FormatFloat(double d)
    {
        if (double.IsPositiveInfinity(d))
        {
            return "inf";
        }

        if (double.IsNegativeInfinity(d))
        {
            return "-inf";
        }

        var sign = double.IsNegative(d) ? "-" : "";
        var shortest = Math.Abs(d).ToString("E16", CultureInfo.InvariantCulture);
        // Find the shortest digit string that round-trips.
        for (var precision = 0; precision <= 16; precision++)
        {
            var candidate = Math.Abs(d).ToString("E" + precision, CultureInfo.InvariantCulture);
            if (double.Parse(candidate, CultureInfo.InvariantCulture) == Math.Abs(d))
            {
                shortest = candidate;
                break;
            }
        }

        var parts = shortest.Split('E');
        var digits = parts[0].Replace(".", "");
        var exponent = int.Parse(parts[1], CultureInfo.InvariantCulture);
        if (d == 0)
        {
            return sign + "0.0";
        }

        if (exponent < -4 || exponent >= 16)
        {
            var mantissa = digits.Length > 1 ? digits[0] + "." + digits[1..] : digits;
            var expSign = exponent < 0 ? "-" : "+";
            return sign + mantissa + "e" + expSign + Math.Abs(exponent).ToString("00", CultureInfo.InvariantCulture);
        }

        string text;
        if (exponent < 0)
        {
            text = "0." + new string('0', -exponent - 1) + digits;
        }
        else if (digits.Length <= exponent + 1)
        {
            text = digits + new string('0', exponent + 1 - digits.Length) + ".0";
        }
        else
        {
            text = digits[..(exponent + 1)] + "." + digits[(exponent + 1)..];
        }

        return sign + text;
    }

    private static string QuoteString(string s)
    {
        var quote = s.Contains('\'') && !s.Contains('"') ? '"' : '\'';
        var sb = new StringBuilder();
        sb.Append(quote);
        foreach (var c in s)
        {
            switch (c)
            {
                case '\\':
                    sb.Append("\\\\");
                    break;
                case '\n':
                    sb.Append("\\n");
                    break;
                case '\r':
                    sb.Append("\\r");
                    break;
                case '\t':
                    sb.Append("\\t");
                    break;
                default:
                    if (c == quote)
                    {
                        sb.Append('\\').Append(c);
                    }
                    else if (c < ' ' || c == '\x7f')
                    {
                        sb.Append("\\x").Append(((int)c).ToString("x2", CultureInfo.InvariantCulture));
                    }
                    else
                    {
                        sb.Append(c);
                    }

                    break;
            }
        }

        sb.Append(quote);
        return sb.ToString();
    }
}
