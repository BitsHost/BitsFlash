using System.Text.Json;

namespace BitsFlash.Core;

public sealed class CatalogRefreshService
{
    private static readonly JsonSerializerOptions Options = new()
    {
        PropertyNameCaseInsensitive = true,
        WriteIndented = true
    };

    private readonly HttpClient _httpClient;

    public CatalogRefreshService(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<CatalogRefreshResult> LoadBestCatalogAsync(
        string bundledCatalogPath,
        string cacheCatalogPath,
        string remoteCatalogUrl,
        CancellationToken cancellationToken = default)
    {
        var bundledCatalog = await LoadFromFileAsync(bundledCatalogPath, cancellationToken);
        var bestCatalog = bundledCatalog;
        var source = CatalogSource.Bundled;
        var message = "Loaded bundled catalog.";

        if (File.Exists(cacheCatalogPath))
        {
            var cachedCatalog = await LoadFromFileAsync(cacheCatalogPath, cancellationToken);
            if (CountImages(cachedCatalog) >= CountImages(bestCatalog))
            {
                bestCatalog = cachedCatalog;
                source = CatalogSource.Cache;
                message = "Loaded cached catalog.";
            }
        }

        try
        {
            var remoteCatalog = await LoadFromRemoteAsync(remoteCatalogUrl, cancellationToken);
            if (CountImages(remoteCatalog) >= CountImages(bestCatalog))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(cacheCatalogPath)!);
                await using var cacheStream = File.Create(cacheCatalogPath);
                await JsonSerializer.SerializeAsync(cacheStream, remoteCatalog, Options, cancellationToken);

                return new CatalogRefreshResult(remoteCatalog, CatalogSource.Remote, "Catalog refreshed from remote source.");
            }

            message = "Remote catalog was available, but local catalog had at least as many images.";
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or InvalidDataException or IOException)
        {
            var detail = ex.Message;
            if (detail.Contains("404", StringComparison.OrdinalIgnoreCase))
            {
                detail += " If the BitsFlash GitHub repository is private, raw catalog URLs return 404 and Refresh Catalog cannot update remotely.";
            }

            message = $"{message} Remote refresh skipped: {detail}";
        }

        return new CatalogRefreshResult(bestCatalog, source, message);
    }

    private static async Task<IsoCatalog> LoadFromFileAsync(string path, CancellationToken cancellationToken)
    {
        await using var stream = File.OpenRead(path);
        return await DeserializeCatalogAsync(stream, $"file '{path}'", cancellationToken);
    }

    private async Task<IsoCatalog> LoadFromRemoteAsync(string url, CancellationToken cancellationToken)
    {
        using var response = await _httpClient.GetAsync(url, cancellationToken);
        response.EnsureSuccessStatusCode();

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        return await DeserializeCatalogAsync(stream, $"remote catalog '{url}'", cancellationToken);
    }

    private static async Task<IsoCatalog> DeserializeCatalogAsync(
        Stream stream,
        string sourceDescription,
        CancellationToken cancellationToken)
    {
        try
        {
            var catalog = await JsonSerializer.DeserializeAsync<IsoCatalog>(stream, Options, cancellationToken);
            return Validate(catalog);
        }
        catch (JsonException ex)
        {
            throw new InvalidDataException(
                $"Invalid catalog JSON from {sourceDescription}. Expected 'images' to be a JSON array. {ex.Message}",
                ex);
        }
    }

    private static IsoCatalog Validate(IsoCatalog? catalog)
    {
        if (catalog is null || catalog.OperatingSystems is null || catalog.OperatingSystems.Count == 0)
        {
            throw new InvalidDataException("Catalog is empty.");
        }

        foreach (var os in catalog.OperatingSystems)
        {
            if (string.IsNullOrWhiteSpace(os.Id) || string.IsNullOrWhiteSpace(os.Name) || os.Images is null || os.Images.Count == 0)
            {
                throw new InvalidDataException($"Catalog contains an invalid operating system entry: '{os.Id ?? "unknown"}'.");
            }

            foreach (var image in os.Images)
            {
                if (!Uri.TryCreate(image.Url, UriKind.Absolute, out var uri) || uri.Scheme != Uri.UriSchemeHttps)
                {
                    throw new InvalidDataException($"Catalog image '{image.Id}' does not use a valid HTTPS URL.");
                }

                if (image.Sha256.Length != 64 || image.Sha256.Any(character => !Uri.IsHexDigit(character)))
                {
                    throw new InvalidDataException($"Catalog image '{image.Id}' has an invalid SHA256 hash.");
                }
            }
        }

        return catalog;
    }

    private static int CountImages(IsoCatalog catalog)
    {
        return catalog.OperatingSystems.Sum(os => os.Images.Count);
    }
}

public sealed record CatalogRefreshResult(IsoCatalog Catalog, CatalogSource Source, string Message);

public enum CatalogSource
{
    Bundled,
    Cache,
    Remote
}
