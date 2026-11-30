using System.Diagnostics;

namespace Sayeth.TTS.Audio;

/// <summary>
/// Sink for one streamed utterance, from <see cref="WaveOutPlaybackHost.OpenStream"/>.
/// Playback starts once a little audio is buffered and the synthesizer has
/// proven faster than real time; a synthesizer slower than that (a weak
/// CPU) would underrun into choppy audio, so its utterance plays only when
/// complete. Thread-safe: chunks may arrive on a native worker thread.
/// </summary>
public sealed class PcmStreamWriter
{
    private const double StartBufferSeconds = 0.3;
    private const double MinSpeedForEarlyStart = 1.1;

    private readonly WaveOutPlaybackHost _host;
    private readonly StreamingWaveProvider _provider;
    private readonly int _volume;
    private readonly CancellationToken _token;
    private readonly Stopwatch _clock = Stopwatch.StartNew();
    private readonly object _lock = new();
    private long _samples;
    private bool _started;

    internal PcmStreamWriter(WaveOutPlaybackHost host, int sampleRate, int volume, CancellationToken token)
    {
        _host = host;
        _provider = new StreamingWaveProvider(sampleRate);
        _volume = volume;
        _token = token;
    }

    public void Write(ReadOnlySpan<float> samples)
    {
        if (samples.IsEmpty || _token.IsCancellationRequested) return;
        _provider.Add(Pcm16.FromFloat(samples));

        lock (_lock)
        {
            _samples += samples.Length;
            if (_started) return;
            var audioSeconds = _samples / (double)_provider.WaveFormat.SampleRate;
            if (audioSeconds >= StartBufferSeconds
                && audioSeconds / Math.Max(_clock.Elapsed.TotalSeconds, 1e-3) >= MinSpeedForEarlyStart)
                Start();
        }
    }

    /// <summary>Marks the end of the utterance; plays it now if it has not started yet. Safe to call more than once.</summary>
    public void Complete()
    {
        _provider.Complete();
        lock (_lock)
        {
            if (!_started) Start();
        }
    }

    private void Start()
    {
        _started = true;
        _host.StartPlayback(_provider, _volume, _token);
    }
}
