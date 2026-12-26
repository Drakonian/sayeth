using System.Net;
using Sayeth.Core.Downloads;

namespace Sayeth.Core.Tests;

public class ResumableDownloadTests : IDisposable
{
    private static readonly byte[] Content = Enumerable.Range(0, 1000).Select(i => (byte)i).ToArray();

    private readonly string _dir = Directory.CreateTempSubdirectory("sayeth_download_").FullName;
    private string Target => Path.Combine(_dir, "model.bin");

    public void Dispose() => Directory.Delete(_dir, true);

    private sealed class Server(bool supportsRange, int? cutAt = null) : HttpMessageHandler
    {
        public long? RequestedFrom { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken ct)
        {
            RequestedFrom = request.Headers.Range?.Ranges.Single().From;
            var from = supportsRange ? (int)(RequestedFrom ?? 0) : 0;
            return Task.FromResult(new HttpResponseMessage(from > 0 ? HttpStatusCode.PartialContent : HttpStatusCode.OK)
            {
                Content = new ByteArrayContent(Content[from..(cutAt ?? Content.Length)])
            });
        }
    }

    private Task Download(Server server) =>
        ResumableDownload.DownloadAsync("http://test/model.bin", Target, Content.Length, http: new HttpClient(server));

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task Interrupted_ThenRetried_ProducesTheWholeFile(bool supportsRange)
    {
        await Assert.ThrowsAsync<IOException>(() => Download(new Server(supportsRange, cutAt: 400)));
        Assert.False(File.Exists(Target));

        var server = new Server(supportsRange);
        await Download(server);

        Assert.Equal(400, server.RequestedFrom);
        Assert.Equal(Content, File.ReadAllBytes(Target));
        Assert.False(File.Exists(Target + ".part"));
    }
}
