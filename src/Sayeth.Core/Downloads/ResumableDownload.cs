using System.Net;
using System.Net.Http.Headers;

namespace Sayeth.Core.Downloads;

/// <summary>Downloads one large model file whose exact size is known in advance.</summary>
public static class ResumableDownload
{
    private static readonly HttpClient SharedHttp = new() { Timeout = TimeSpan.FromHours(2) };

    /// <summary>
    /// Downloads to a .part file and moves it into place once complete, so
    /// <paramref name="target"/> is never truncated. The .part file survives
    /// an interruption and the next call resumes it with a Range request.
    /// </summary>
    public static async Task DownloadAsync(string url, string target, long expectedSize,
        Action<long>? onBytes = null, CancellationToken ct = default, HttpClient? http = null)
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
        File.Move(part, target, overwrite: true);
    }
}
