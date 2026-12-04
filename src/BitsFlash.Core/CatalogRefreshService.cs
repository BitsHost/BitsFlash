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
        IsoCatalog? bestCatalog = null;
        var source = CatalogSource.Bundled;
        var message = "No local catalog loaded yet.";

        if (File.Exists(bundledCatalogPath))
        {
            bestCatalog = await LoadFromFileAsync(bundledCatalogPath, cancellationToken);
            source = CatalogSource.Bundled;
            message = "Loaded bundled catalog.";
        }

        if (File.Exists(cacheCatalogPath))
        {
            var cachedCatalog = await LoadFromFileAsync(cacheCatalogPath, cancellationToken);
            if (bestCatalog is null || CountImages(cachedCatalog) >= CountImages(bestCatalog))
            {
                bestCatalog = cachedCatalog;
                source = CatalogSource.Cache;
                message = "Loaded cached catalog.";
            }
        }

        try
        {
            // Always prefer a successfully fetched remote catalog over bundled/cache.
            // Image-count comparison blocked content updates when OS count stayed the same.
            var remoteCatalog = await LoadFromRemoteAsync(remoteCatalogUrl, cancellationToken);
            Directory.CreateDirectory(Path.GetDirectoryName(cacheCatalogPath)!);
            await using (var cacheStream = File.Create(cacheCatalogPath))
            {
                await JsonSerializer.SerializeAsync(cacheStream, remoteCatalog, Options, cancellationToken);
            }

            return new CatalogRefreshResult(
                remoteCatalog,
                CatalogSource.Remote,
                $"Catalog refreshed from remote source ({CountImages(remoteCatalog)} images).");
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException or JsonException or InvalidDataException or IOException)
        {
            var detail = ex.Message;
            if (detail.Contains("404", StringComparison.OrdinalIgnoreCase))
            {
                detail += " Raw catalog URL returned 404. Confirm the GitHub repository is public and the file exists on the default branch.";
            }

            message = $"{message} Remote refresh skipped: {detail}";
        }

        if (bestCatalog is null)
        {
            throw new FileNotFoundException(
                $"No catalog available (bundled missing, cache missing, remote failed). Expected bundled file: {bundledCatalogPath}");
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
