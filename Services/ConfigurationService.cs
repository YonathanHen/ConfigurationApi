using ConfigurationApi.Errors;
using ConfigurationApi.Formats;
using ConfigurationApi.Models;
using ConfigurationApi.Storage;

namespace ConfigurationApi.Services;

public sealed record ConfigurationDocument(string Name, IConfigurationFormat Format, ObjectNode Content);

public interface IConfigurationService
{
    Task<IReadOnlyList<ConfigurationSummary>> ListAsync(CancellationToken cancellationToken);
    Task<ConfigurationDocument> GetAsync(string name, CancellationToken cancellationToken);
    Task<ConfigurationDocument> CreateAsync(string? name, IConfigurationFormat format, string content, CancellationToken cancellationToken);
    Task<ConfigurationDocument> UpdateAsync(string name, IConfigurationFormat format, string content, CancellationToken cancellationToken);
    Task DeleteAsync(string name, CancellationToken cancellationToken);
}

public sealed class ConfigurationService(IConfigurationRepository repository, ConfigurationFormats formats)
    : IConfigurationService
{
    public Task<IReadOnlyList<ConfigurationSummary>> ListAsync(CancellationToken cancellationToken) =>
        repository.ListAsync(cancellationToken);

    public async Task<ConfigurationDocument> GetAsync(string name, CancellationToken cancellationToken)
    {
        ConfigurationName.Validate(name);
        var stored = await repository.GetAsync(name, cancellationToken) ?? throw NotFound(name);
        var format = formats.GetByName(stored.Format);

        try
        {
            return new ConfigurationDocument(name, format, format.Parse(stored.Content));
        }
        catch (ConfigurationException ex)
        {
            throw new InvalidDataException($"Stored configuration '{name}' is invalid.", ex);
        }
    }

    public async Task<ConfigurationDocument> CreateAsync(
        string? name, IConfigurationFormat format, string content, CancellationToken cancellationToken)
    {
        var validName = ConfigurationName.Validate(name);
        var document = Parse(validName, format, content);

        if (!await repository.TryCreateAsync(ToStored(document), cancellationToken))
        {
            throw new ConfigurationException(ErrorKind.Conflict, $"Configuration '{validName}' already exists.");
        }

        return document;
    }

    public async Task<ConfigurationDocument> UpdateAsync(
        string name, IConfigurationFormat format, string content, CancellationToken cancellationToken)
    {
        ConfigurationName.Validate(name);
        var document = Parse(name, format, content);

        if (!await repository.TryUpdateAsync(ToStored(document), cancellationToken))
        {
            throw NotFound(name);
        }

        return document;
    }

    public async Task DeleteAsync(string name, CancellationToken cancellationToken)
    {
        ConfigurationName.Validate(name);
        if (!await repository.TryDeleteAsync(name, cancellationToken))
        {
            throw NotFound(name);
        }
    }

    private static ConfigurationDocument Parse(string name, IConfigurationFormat format, string content)
    {
        if (string.IsNullOrWhiteSpace(content))
        {
            throw ConfigurationException.Invalid("The request body is empty.");
        }

        return new ConfigurationDocument(name, format, format.Parse(content));
    }

    private static StoredConfiguration ToStored(ConfigurationDocument document) =>
        new(document.Name, document.Format.Name, document.Format.Serialize(document.Content));

    private static ConfigurationException NotFound(string name) =>
        new(ErrorKind.NotFound, $"Configuration '{name}' was not found.");
}
