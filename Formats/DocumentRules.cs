using System.Text.RegularExpressions;
using System.Xml;
using ConfigurationApi.Errors;

namespace ConfigurationApi.Formats;

// Rules shared by every format, so any saved document can be converted losslessly.
internal static partial class DocumentRules
{
    public const int MaxDepth = 32;

    [GeneratedRegex(@"^[A-Za-z_][A-Za-z0-9_.-]*\z", RegexOptions.CultureInvariant)]
    private static partial Regex KeyRegex();

    public static void ValidateKey(string key)
    {
        if (!KeyRegex().IsMatch(key))
        {
            throw ConfigurationException.Invalid(
                $"Invalid key '{key}'. Keys must start with a letter or underscore and contain only letters, digits, '_', '.', or '-'.");
        }
    }

    public static void ValidateDepth(int depth)
    {
        if (depth > MaxDepth)
        {
            throw ConfigurationException.Invalid($"Configuration nesting cannot exceed {MaxDepth} levels.");
        }
    }

    public static void ValidateText(string value)
    {
        for (var i = 0; i < value.Length; i++)
        {
            var c = value[i];
            if (char.IsHighSurrogate(c) && i + 1 < value.Length && char.IsLowSurrogate(value[i + 1]))
            {
                i++;
                continue;
            }

            if (!XmlConvert.IsXmlChar(c))
            {
                throw ConfigurationException.Invalid("Configuration contains a character that is not valid in both JSON and XML.");
            }
        }
    }

    public static bool IsValidNumber(string value)
    {
        return NumberRegex().IsMatch(value);
    }

    [GeneratedRegex(@"^-?(0|[1-9][0-9]*)(\.[0-9]+)?([eE][+-]?[0-9]+)?\z", RegexOptions.CultureInvariant)]
    private static partial Regex NumberRegex();
}
