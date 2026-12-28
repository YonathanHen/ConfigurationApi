using ConfigurationApi.Models;

namespace ConfigurationApi.Formats;

public interface IConfigurationFormat
{
    string Name { get; }
    string MediaType { get; }
    string FileExtension { get; }

    ObjectNode Parse(string content);
    string Serialize(ObjectNode content);
}
