using System.Text;
using ConfigurationApi.Formats;
using ConfigurationApi.Models;
using Microsoft.Extensions.Options;

namespace ConfigurationApi.Storage;

public sealed class FileConfigurationRepository : IConfigurationRepository
{
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    private readonly string _directory;
    private readonly ConfigurationFormats _formats;
    private readonly SemaphoreSlim _lock = new(1, 1);

    public FileConfigurationRepository(
        IOptions<StorageOptions> options,
        IWebHostEnvironment environment,
        ConfigurationFormats formats)
    {
        var directory = options.Value.Directory;
        if (string.IsNullOrWhiteSpace(directory))
        {
            throw new InvalidOperationException("Storage:Directory must be configured.");
        }

        _directory = Path.GetFullPath(directory, environment.ContentRootPath);
        _formats = formats;
        Directory.CreateDirectory(_directory);
    }

    public Task<IReadOnlyList<ConfigurationSummary>> ListAsync(CancellationToken cancellationToken) =>
        WithLockAsync<IReadOnlyList<ConfigurationSummary>>(_ =>
        {
            var result = new List<ConfigurationSummary>();

            foreach (var path in Directory.EnumerateFiles(_directory))
            {
                var name = Path.GetFileNameWithoutExtension(path);
                var extension = Path.GetExtension(path);
                var format = _formats.All.FirstOrDefault(f => f.FileExtension == extension);

                if (format is not null && ConfigurationName.IsValid(name))
                {
                    result.Add(new ConfigurationSummary(name, format.Name));
                }
            }

            IReadOnlyList<ConfigurationSummary> sorted = result
                .OrderBy(item => item.Name, StringComparer.Ordinal)
                .ToList();
            return Task.FromResult(sorted);
        }, cancellationToken);

    public Task<StoredConfiguration?> GetAsync(string name, CancellationToken cancellationToken) =>
        WithLockAsync<StoredConfiguration?>(async ct =>
        {
            ConfigurationName.Validate(name);
            var existing = Find(name);
            if (existing is null)
            {
                return null;
            }

            var bytes = await File.ReadAllBytesAsync(existing.Value.Path, ct);
            var content = Utf8.GetString(bytes).TrimStart('\uFEFF');
            return new StoredConfiguration(name, existing.Value.Format.Name, content);
        }, cancellationToken);

    public Task<bool> TryCreateAsync(StoredConfiguration configuration, CancellationToken cancellationToken) =>
        WithLockAsync(async _ =>
        {
            ConfigurationName.Validate(configuration.Name);
            if (Find(configuration.Name) is not null)
            {
                return false;
            }

            await WriteAtomicAsync(PathFor(configuration), configuration.Content, overwrite: false);
            return true;
        }, cancellationToken);

    public Task<bool> TryUpdateAsync(StoredConfiguration configuration, CancellationToken cancellationToken) =>
        WithLockAsync(async _ =>
        {
            ConfigurationName.Validate(configuration.Name);
            var existing = Find(configuration.Name);
            if (existing is null)
            {
                return false;
            }

            var target = PathFor(configuration);
            if (existing.Value.Path == target)
            {
                await WriteAtomicAsync(target, configuration.Content, overwrite: true);
                return true;
            }

            // Changing the stored format: create the new file, then remove the old one.
            await WriteAtomicAsync(target, configuration.Content, overwrite: false);
            try
            {
                File.Delete(existing.Value.Path);
            }
            catch
            {
                File.Delete(target);
                throw;
            }

            return true;
        }, cancellationToken);

    public Task<bool> TryDeleteAsync(string name, CancellationToken cancellationToken) =>
        WithLockAsync(_ =>
        {
            ConfigurationName.Validate(name);
            var existing = Find(name);
            if (existing is null)
            {
                return Task.FromResult(false);
            }

            File.Delete(existing.Value.Path);
            return Task.FromResult(true);
        }, cancellationToken);

    private (string Path, IConfigurationFormat Format)? Find(string name)
    {
        (string Path, IConfigurationFormat Format)? found = null;

        foreach (var format in _formats.All)
        {
            var path = Path.Combine(_directory, name + format.FileExtension);
            if (!File.Exists(path))
            {
                continue;
            }

            if (found is not null)
            {
                throw new IOException($"Multiple files exist for configuration '{name}'.");
            }

            found = (path, format);
        }

        return found;
    }

    private string PathFor(StoredConfiguration configuration)
    {
        var format = _formats.GetByName(configuration.Format);
        return Path.Combine(_directory, configuration.Name + format.FileExtension);
    }

    private async Task WriteAtomicAsync(string target, string content, bool overwrite)
    {
        var temporary = Path.Combine(_directory, $".{Guid.NewGuid():N}.tmp");
        try
        {
            await File.WriteAllTextAsync(temporary, content, Utf8);
            File.Move(temporary, target, overwrite);
        }
        finally
        {
            File.Delete(temporary);
        }
    }

    private async Task<T> WithLockAsync<T>(
        Func<CancellationToken, Task<T>> action,
        CancellationToken cancellationToken)
    {
        await _lock.WaitAsync(cancellationToken);
        try
        {
            return await action(cancellationToken);
        }
        finally
        {
            _lock.Release();
        }
    }
}
