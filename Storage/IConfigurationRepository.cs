namespace ConfigurationApi.Storage;

public sealed record StoredConfiguration(string Name, string Format, string Content);

public sealed record ConfigurationSummary(string Name, string Format);

public interface IConfigurationRepository
{
    Task<IReadOnlyList<ConfigurationSummary>> ListAsync(CancellationToken cancellationToken);
    Task<StoredConfiguration?> GetAsync(string name, CancellationToken cancellationToken);
    Task<bool> TryCreateAsync(StoredConfiguration configuration, CancellationToken cancellationToken);
    Task<bool> TryUpdateAsync(StoredConfiguration configuration, CancellationToken cancellationToken);
    Task<bool> TryDeleteAsync(string name, CancellationToken cancellationToken);
}
