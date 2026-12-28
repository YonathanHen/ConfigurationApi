using System.Text.RegularExpressions;
using ConfigurationApi.Errors;

namespace ConfigurationApi.Models;

public static partial class ConfigurationName
{
    private static readonly HashSet<string> ReservedNames = new(StringComparer.Ordinal)
    {
        "con", "prn", "aux", "nul",
        "com0", "com1", "com2", "com3", "com4", "com5", "com6", "com7", "com8", "com9",
        "lpt0", "lpt1", "lpt2", "lpt3", "lpt4", "lpt5", "lpt6", "lpt7", "lpt8", "lpt9"
    };

    [GeneratedRegex(@"^[a-z0-9][a-z0-9_-]{0,63}\z", RegexOptions.CultureInvariant)]
    private static partial Regex NameRegex();

    public static bool IsValid(string? name) =>
        !string.IsNullOrEmpty(name) && NameRegex().IsMatch(name) && !ReservedNames.Contains(name);

    public static string Validate(string? name)
    {
        if (!IsValid(name))
        {
            throw ConfigurationException.Invalid(
                "Invalid configuration name. Use 1-64 lowercase letters, digits, '_' or '-', starting with a letter or digit. Reserved system file names are not allowed.");
        }

        return name!;
    }
}
