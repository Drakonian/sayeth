using Sayeth.TTS.Audio;

namespace Sayeth.Core.Tests;

public class WaveOutPlaybackHostTests
{
    [Fact]
    public void BeginUtterance_SetsIsSpeaking_UntilEnded()
    {
        using var host = new WaveOutPlaybackHost();
        var token = host.BeginUtterance();

        Assert.True(host.IsSpeaking);
        Assert.False(token.IsCancellationRequested);

        host.EndUtterance(token);
        Assert.False(host.IsSpeaking);
    }

    [Fact]
    public void BeginUtterance_CancelsPreviousToken()
    {
        using var host = new WaveOutPlaybackHost();
        var first = host.BeginUtterance();
        var second = host.BeginUtterance();

        Assert.True(first.IsCancellationRequested);
        Assert.False(second.IsCancellationRequested);
    }

    [Fact]
    public void EndUtterance_StaleToken_DoesNotClearNewerUtterance()
    {
        using var host = new WaveOutPlaybackHost();
        var stale = host.BeginUtterance();
        _ = host.BeginUtterance();

        // The stale worker finishing must not clear the new utterance's
        // synthesis flag — that would let a queued Speak cancel it mid-flight
        host.EndUtterance(stale);
        Assert.True(host.IsSpeaking);
    }

    [Fact]
    public void Stop_CancelsUtterance_AndClearsIsSpeaking()
    {
        using var host = new WaveOutPlaybackHost();
        var token = host.BeginUtterance();

        host.Stop();

        Assert.True(token.IsCancellationRequested);
        Assert.False(host.IsSpeaking);
    }

    [Fact]
    public void PlayWav_AfterStop_DoesNotStartPlayback()
    {
        using var host = new WaveOutPlaybackHost();
        var token = host.BeginUtterance();
        host.Stop();

        // Cancelled token must be refused inside the play lock — this is the
        // Stop-vs-Play race guard; with a live device this would start audio
        host.PlayWav([], 100, token);

        Assert.False(host.IsSpeaking);
    }

    [Fact]
    public void Stop_IsIdempotent()
    {
        using var host = new WaveOutPlaybackHost();
        host.BeginUtterance();
        host.Stop();
        host.Stop();

        Assert.False(host.IsSpeaking);
    }
}
