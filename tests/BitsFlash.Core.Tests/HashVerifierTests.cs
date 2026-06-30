using System.Security.Cryptography;
using BitsFlash.Core;
using Xunit;

namespace BitsFlash.Core.Tests;

public sealed class HashVerifierTests
{
    [Fact]
    public async Task ComputeSha256Async_ReturnsExpectedHash()
    {
        var filePath = Path.GetTempFileName();
        await File.WriteAllTextAsync(filePath, "BitsFlash");

        try
        {
            var expected = Convert.ToHexString(SHA256.HashData("BitsFlash"u8.ToArray())).ToLowerInvariant();
            var verifier = new HashVerifier();

            var actual = await verifier.ComputeSha256Async(filePath);

            Assert.Equal(expected, actual);
        }
        finally
        {
            File.Delete(filePath);
        }
    }
}
