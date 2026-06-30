using System.Security.Cryptography;

namespace BitsFlash.Core;

public sealed class HashVerifier
{
    public async Task<string> ComputeSha256Async(
        string filePath,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        await using var stream = File.OpenRead(filePath);
        using var sha256 = SHA256.Create();

        var buffer = new byte[1024 * 1024];
        var totalRead = 0L;
        int read;

        while ((read = await stream.ReadAsync(buffer, cancellationToken)) > 0)
        {
            sha256.TransformBlock(buffer, 0, read, null, 0);
            totalRead += read;

            if (stream.Length > 0)
            {
                progress?.Report((double)totalRead / stream.Length);
            }
        }

        sha256.TransformFinalBlock(Array.Empty<byte>(), 0, 0);
        return Convert.ToHexString(sha256.Hash!).ToLowerInvariant();
    }

    public async Task VerifySha256Async(
        string filePath,
        string expectedSha256,
        IProgress<double>? progress = null,
        CancellationToken cancellationToken = default)
    {
        var actualSha256 = await ComputeSha256Async(filePath, progress, cancellationToken);

        if (!string.Equals(actualSha256, expectedSha256, StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidDataException($"SHA256 mismatch. Expected {expectedSha256}, got {actualSha256}.");
        }
    }
}
