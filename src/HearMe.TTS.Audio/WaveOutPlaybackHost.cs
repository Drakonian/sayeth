using NAudio.Wave;

namespace HearMe.TTS.Audio;

/// <summary>
/// Shared NAudio playback and utterance-cancellation host for engines that
/// synthesize audio on a background task (Piper, Supertonic). One utterance
/// at a time: BeginUtterance cancels the previous one, the Play methods
/// refuse to start audio for a cancelled token, and Stop cancels synthesis
/// and playback together.
///
/// Typical engine flow:
///   var token = _playback.BeginUtterance();
///   Task.Run(async () => {
///       try { var audio = await Synthesize(text, token); _playback.PlayWav(audio, volume, token); }
///       catch (OperationCanceledException) { }
///       catch (Exception ex) { OnError?.Invoke(ex); }
///       finally { _playback.EndUtterance(token); }
///   });
/// </summary>
public sealed class WaveOutPlaybackHost : IDisposable
{
    private readonly object _playLock = new();
    private readonly object _ctsLock = new();
    private WaveOutEvent? _waveOut;
    private WaveStream? _reader;
    private MemoryStream? _stream;
    private CancellationTokenSource? _utteranceCts;
    // Covers the synthesis gap before playback starts; without it callers see
    // IsSpeaking == false mid-utterance and a queued follow-up Speak would
    // cancel the in-flight synthesis
    private volatile bool _synthesizing;
    private volatile bool _disposed;

    public bool IsSpeaking
    {
        get
        {
            if (_synthesizing) return true;
            lock (_playLock) return _waveOut?.PlaybackState == PlaybackState.Playing;
        }
    }

    /// <summary>Cancels any in-flight utterance and returns the token for the new one.</summary>
    public CancellationToken BeginUtterance()
    {
        lock (_ctsLock)
        {
            CancelCurrentLocked();
            _utteranceCts = new CancellationTokenSource();
            _synthesizing = true;
            return _utteranceCts.Token;
        }
    }

    /// <summary>
    /// Marks the utterance's synthesis phase as finished (success or failure).
    /// A no-op if a newer utterance has started meanwhile — its own synthesis
    /// flag must not be cleared by a stale worker.
    /// </summary>
    public void EndUtterance(CancellationToken token)
    {
        lock (_ctsLock)
        {
            if (_utteranceCts != null && _utteranceCts.Token == token)
                _synthesizing = false;
        }
    }

    /// <summary>Plays a complete WAV file (RIFF header + data).</summary>
    public void PlayWav(byte[] wavBytes, int volume, CancellationToken token)
    {
        StartPlayback(() =>
        {
            var stream = new MemoryStream(wavBytes);
            return (stream, new WaveFileReader(stream));
        }, volume, token);
    }

    /// <summary>Plays headerless 16-bit mono PCM.</summary>
    public void PlayPcm16(byte[] pcm, int sampleRate, int volume, CancellationToken token)
    {
        StartPlayback(() =>
        {
            var stream = new MemoryStream(pcm);
            return (stream, new RawSourceWaveStream(stream, new WaveFormat(sampleRate, 16, 1)));
        }, volume, token);
    }

    /// <summary>Plays mono float samples in [-1, 1], converting to 16-bit PCM.</summary>
    public void PlayPcmFloat(float[] samples, int sampleRate, int volume, CancellationToken token)
    {
        var pcm = new byte[samples.Length * 2];
        for (int i = 0; i < samples.Length; i++)
        {
            var s = (short)(Math.Clamp(samples[i], -1f, 1f) * 32767);
            pcm[i * 2] = (byte)(s & 0xFF);
            pcm[i * 2 + 1] = (byte)((s >> 8) & 0xFF);
        }
        PlayPcm16(pcm, sampleRate, volume, token);
    }

    private void StartPlayback(Func<(MemoryStream Stream, WaveStream Reader)> create, int volume, CancellationToken token)
    {
        lock (_playLock)
        {
            // Check inside the lock: a Stop that ran between synthesis
            // finishing and this call must win — Stop cancels the token before
            // acquiring _playLock, so audio can never start after Stop returns
            if (_disposed || token.IsCancellationRequested)
                return;

            StopPlaybackLocked();
            var (stream, reader) = create();
            _stream = stream;
            _reader = reader;
            _waveOut = new WaveOutEvent();
            _waveOut.Volume = Math.Clamp(volume / 100f, 0f, 1f);
            _waveOut.Init(_reader);
            _waveOut.PlaybackStopped += OnPlaybackStopped;
            _waveOut.Play();
        }
    }

    /// <summary>Cancels the current utterance's synthesis and stops audio output.</summary>
    public void Stop()
    {
        lock (_ctsLock)
        {
            CancelCurrentLocked();
        }
        lock (_playLock)
        {
            StopPlaybackLocked();
        }
    }

    private void CancelCurrentLocked()
    {
        if (_utteranceCts != null)
        {
            try { _utteranceCts.Cancel(); } catch { }
            _utteranceCts.Dispose();
            _utteranceCts = null;
        }
        _synthesizing = false;
    }

    private void StopPlaybackLocked()
    {
        if (_waveOut != null)
        {
            try
            {
                _waveOut.PlaybackStopped -= OnPlaybackStopped;
                _waveOut.Stop();
                _waveOut.Dispose();
            }
            catch { /* already stopped/disposed */ }
            _waveOut = null;
        }
        CleanupStreamsLocked();
    }

    private void CleanupStreamsLocked()
    {
        try { _reader?.Dispose(); } catch { }
        try { _stream?.Dispose(); } catch { }
        _reader = null;
        _stream = null;
    }

    private void OnPlaybackStopped(object? sender, StoppedEventArgs e)
    {
        lock (_playLock)
        {
            CleanupStreamsLocked();
        }
    }

    public void Dispose()
    {
        _disposed = true;
        Stop();
    }
}
