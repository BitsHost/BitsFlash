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
        var partPath = destinationPath + ".part";

        try
        {
            using var response = await _httpClient.GetAsync(
                image.Url,
                HttpCompletionOption.ResponseHeadersRead,
                cancellationToken);

            response.EnsureSuccessStatusCode();

            var totalBytes = response.Content.Headers.ContentLength;
            await using var source = await response.Content.ReadAsStreamAsync(cancellationToken);
            await using (var destination = new FileStream(
                             partPath,
                             FileMode.Create,
                             FileAccess.Write,
                             FileShare.None,
                             bufferSize: 1024 * 1024,
                             FileOptions.Asynchronous | FileOptions.SequentialScan))
            {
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
            }

            File.Move(partPath, destinationPath, overwrite: true);
            return destinationPath;
        }
        catch
        {
            TryDelete(partPath);
            throw;
        }
    }

    public string GetDownloadPath(IsoImageEntry image, string downloadDirectory)
    {
        var fileName = Path.GetFileName(new Uri(image.Url).LocalPath);
        return Path.Combine(downloadDirectory, fileName);
    }

    private static void TryDelete(string path)
    {
        try
        {
            if (File.Exists(path))
            {
                File.Delete(path);
            }
        }
        catch
        {
            // Best-effort cleanup of incomplete downloads.
        }
    }
}
