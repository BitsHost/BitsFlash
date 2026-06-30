using System.Text.Json;

namespace BitsFlash.Core;

public sealed class CatalogLoader
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public async Task<IsoCatalog> LoadAsync(string catalogPath, CancellationToken cancellationToken = default)
    {
        await using var stream = File.OpenRead(catalogPath);
        var catalog = await JsonSerializer.DeserializeAsync<IsoCatalog>(stream, Options, cancellationToken);

        if (catalog is null)
        {
            throw new InvalidDataException("The ISO catalog could not be loaded.");
        }

        return catalog;
    }
}
