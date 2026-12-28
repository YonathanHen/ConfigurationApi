using ConfigurationApi.Errors;

namespace ConfigurationApi.Formats;

public sealed class ConfigurationFormats(IEnumerable<IConfigurationFormat> formats)
{
    public IReadOnlyList<IConfigurationFormat> All { get; } = formats.ToList();

    public IConfigurationFormat Default => All[0];

    public IConfigurationFormat? FindByName(string name) =>
        All.FirstOrDefault(format => string.Equals(format.Name, name, StringComparison.OrdinalIgnoreCase));

    public IConfigurationFormat? FindByMediaType(string mediaType) =>
        All.FirstOrDefault(format => string.Equals(format.MediaType, mediaType, StringComparison.OrdinalIgnoreCase));

    public IConfigurationFormat GetByName(string name) =>
        FindByName(name) ?? throw ConfigurationException.Invalid(
            $"Unsupported format '{name}'. Supported formats: {string.Join(", ", All.Select(format => format.Name))}.");
}
