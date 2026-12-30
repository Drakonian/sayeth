using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;

namespace Sayeth.Core.Downloads;

/// <summary>Downloads one large model file whose exact size and hash are known in advance.</summary>
public static class ResumableDownload
{
    private static readonly HttpClient SharedHttp = new() { Timeout = TimeSpan.FromHours(2) };

    /// <summary>
    /// Downloads to a .part file and moves it into place once complete, so
    /// <paramref name="target"/> is never truncated. The .part file survives
    /// an interruption and the next call resumes it with a Range request.
    /// </summary>
    /// <param name="expectedHash">In lowercase hex; SHA-256 unless <paramref name="hashAlgorithm"/> says otherwise.</param>
    public static async Task DownloadAsync(string url, string target, long expectedSize, string expectedHash,
        Action<long>? onBytes = null, CancellationToken ct = default, HttpClient? http = null,
        HashAlgorithmName? hashAlgorithm = null)
    {
        var part = target + ".part";
        long existing = File.Exists(part) ? new FileInfo(part).Length : 0;
        if (existing > expectedSize)
        {
            File.Delete(part);
            existing = 0;
        }

        if (existing < expectedSize)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, url);
            if (existing > 0) request.Headers.Range = new RangeHeaderValue(existing, null);
            using var response = await (http ?? SharedHttp).SendAsync(request, HttpCompletionOption.ResponseHeadersRead, ct);
            response.EnsureSuccessStatusCode();
            if (existing > 0 && response.StatusCode != HttpStatusCode.PartialContent)
                existing = 0; // server ignored the range: start over

            await using var source = await response.Content.ReadAsStreamAsync(ct);
            await using var dest = new FileStream(part, existing > 0 ? FileMode.Append : FileMode.Create,
                FileAccess.Write, FileShare.None, 1 << 16, useAsync: true);
            var buffer = new byte[1 << 16];
            long written = existing, lastReport = 0;
            int read;
            while ((read = await source.ReadAsync(buffer, ct)) > 0)
            {
                await dest.WriteAsync(buffer.AsMemory(0, read), ct);
                written += read;
                if (written - lastReport > 4_000_000)
                {
                    lastReport = written;
                    onBytes?.Invoke(written);
                }
            }
        }

        var actual = new FileInfo(part).Length;
        if (actual != expectedSize)
            throw new IOException($"Download of {Path.GetFileName(target)} is incomplete ({actual} of {expectedSize} bytes) — retry to resume it");
        if (await HashAsync(part, hashAlgorithm ?? HashAlgorithmName.SHA256, ct) != expectedHash)
        {
            File.Delete(part);
            throw new IOException($"The downloaded {Path.GetFileName(target)} is damaged or was changed by its publisher, " +
                                  "so it was deleted. Try again; if that doesn't help, please report it.");
        }
        File.Move(part, target, overwrite: true);
    }

    /// <summary>A file's hash in lowercase hex.</summary>
    public static async Task<string> HashAsync(string path, HashAlgorithmName algorithm, CancellationToken ct = default)
    {
        await using var file = File.OpenRead(path);
        return Convert.ToHexStringLower(await CryptographicOperations.HashDataAsync(algorithm, file, ct));
    }
}
