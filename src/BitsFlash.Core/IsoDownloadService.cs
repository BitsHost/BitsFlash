namespace BitsFlash.Core;

public sealed class IsoDownloadService
{
    private readonly HttpClient _httpClient;

    public IsoDownloadService(HttpClient httpClient)
    {
        _httpClient = httpClient;
    }

    public async Task<string> DownloadAsync(
        IsoImageEntry image,
        string downloadDirectory,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        Directory.CreateDirectory(downloadDirectory);

        var destinationPath = GetDownloadPath(image, downloadDirectory);

        using var response = await _httpClient.GetAsync(
            image.Url,
            HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);

        response.EnsureSuccessStatusCode();

        var totalBytes = response.Content.Headers.ContentLength;
        await using var source = await response.Content.ReadAsStreamAsync(cancellationToken);
        await using var destination = File.Create(destinationPath);

        var buffer = new byte[1024 * 1024];
        var totalRead = 0L;
        int read;

        while ((read = await source.ReadAsync(buffer, cancellationToken)) > 0)
        {
            await destination.WriteAsync(buffer.AsMemory(0, read), cancellationToken);
            totalRead += read;

            if (totalBytes is > 0)
            {
                progress?.Report((double)totalRead / totalBytes.Value);
            }
        }

        return destinationPath;
    }

    public string GetDownloadPath(IsoImageEntry image, string downloadDirectory)
    {
        var fileName = Path.GetFileName(new Uri(image.Url).LocalPath);
        return Path.Combine(downloadDirectory, fileName);
    }
}
