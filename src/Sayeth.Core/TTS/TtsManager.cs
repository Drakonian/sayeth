using System.Collections.Concurrent;
using Sayeth.Core.GameAdapter;

namespace Sayeth.Core.TTS;

public enum SpeakMode
{
    Queue,
    Interrupt
}

/// <summary>
/// Routes text to voice profiles and drives the engine from a single
/// background worker. Does not own the engine — the creator is responsible
/// for disposing it after disposing the manager.
/// </summary>
public class TtsManager : IDisposable
{
    private readonly ITtsEngine _engine;
    private readonly ConcurrentDictionary<VoiceType, VoiceProfile> _voiceProfiles = new();
    private readonly Queue<(string Text, VoiceType Voice, VoiceProfile Profile, int Line)> _queue = new();
    private readonly object _lock = new();
    private readonly CancellationTokenSource _cts = new();
    private bool _processing;
    private bool _disposed;
    private VoiceType? _speakingVoice;
    private int _lastLine;
    private int _speakingLine;

    private const int SpeakingPollMs = 50;
    // Generous cap so a stuck engine IsSpeaking can never wedge the worker;
    // it exceeds any realistic single utterance
    private const int MaxUtteranceWaitMs = 120_000;

    public SpeakMode Mode { get; set; } = SpeakMode.Interrupt;

    /// <summary>
    /// Role of the utterance the worker is currently voicing, or null when idle.
    /// Includes the synthesis gap before audio starts, so a UI polling it shows
    /// whose line is up as soon as it is dequeued.
    /// </summary>
    public VoiceType? SpeakingVoice
    {
        get { lock (_lock) return _speakingVoice; }
    }

    public TtsManager(ITtsEngine engine)
    {
        _engine = engine;
    }

    public void SetVoiceProfile(VoiceType type, VoiceProfile profile)
    {
        _voiceProfiles[type] = profile;
    }

    public VoiceProfile? GetVoiceProfile(VoiceType type)
    {
        return _voiceProfiles.TryGetValue(type, out var p) ? p : null;
    }

    public void Speak(string text, VoiceType voiceType = VoiceType.Narrator)
    {
        var profile = ResolveProfile(voiceType);

        lock (_lock)
        {
            if (_disposed) return;
            if (Mode == SpeakMode.Interrupt) CancelCurrentLocked();
            _queue.Enqueue((text, voiceType, profile, ++_lastLine));
        }
        EnsureWorker();
    }

    /// <summary>
    /// Speaks multiple segments sequentially as one logical utterance. In
    /// Interrupt mode current speech is stopped first; in Queue mode the
    /// segments wait their turn.
    /// </summary>
    public void SpeakSequence(IReadOnlyList<TextSegment> segments)
    {
        if (segments.Count == 0) return;

        lock (_lock)
        {
            if (_disposed) return;
            if (Mode == SpeakMode.Interrupt) CancelCurrentLocked();
            _lastLine++;
            foreach (var segment in segments)
                _queue.Enqueue((segment.Text, segment.VoiceType, ResolveProfile(segment.VoiceType), _lastLine));
        }
        EnsureWorker();
    }

    // The engine is stopped under the lock, before the new line is enqueued:
    // stopping after releasing it could cancel the new line, if the worker
    // had already picked that up
    private void CancelCurrentLocked()
    {
        _queue.Clear();
        _engine.Stop();
    }

    private VoiceProfile ResolveProfile(VoiceType voiceType)
    {
        if (_voiceProfiles.TryGetValue(voiceType, out var profile))
            return profile;
        if (_voiceProfiles.TryGetValue(VoiceType.Narrator, out var narrator))
            return narrator;
        return new VoiceProfile { VoiceName = "" };
    }

    public void Stop()
    {
        lock (_lock) CancelCurrentLocked();
    }

    /// <summary>
    /// Ends the current line, including its segments that are still to come.
    /// Lines queued after it are spoken as usual.
    /// </summary>
    public void SkipLine()
    {
        lock (_lock)
        {
            while (_queue.TryPeek(out var next) && next.Line == _speakingLine) _queue.Dequeue();
            _engine.Stop();
        }
    }

    public bool IsSpeaking
    {
        get
        {
            lock (_lock)
            {
                if (_queue.Count > 0) return true;
            }
            return _engine.IsSpeaking;
        }
    }

    private void EnsureWorker()
    {
        lock (_lock)
        {
            if (_processing || _disposed) return;
            _processing = true;
        }
        Task.Run(ProcessLoopAsync);
    }

    private async Task ProcessLoopAsync()
    {
        var token = _cts.Token;
        while (!token.IsCancellationRequested)
        {
            // The dequeue-or-exit decision and the _processing reset happen under
            // the same lock as Enqueue, so an item added concurrently is either
            // seen by this loop or triggers a fresh worker — never stranded.
            // _engine.Speak runs inside the lock (it only starts playback) so an
            // interrupting Speak/Stop can't slip between dequeue and engine call:
            // its Clear+Stop always runs after the stale item has been handed to
            // the engine, and the Stop cancels it.
            lock (_lock)
            {
                if (_queue.Count == 0)
                {
                    _processing = false;
                    _speakingVoice = null;
                    return;
                }
                var item = _queue.Dequeue();
                _speakingVoice = item.Voice;
                _speakingLine = item.Line;
                try { _engine.Speak(item.Text, item.Profile); }
                catch { /* engine errors surface via its own OnError callback */ }
            }

            try
            {
                var waitedMs = 0;
                while (_engine.IsSpeaking && waitedMs < MaxUtteranceWaitMs && !token.IsCancellationRequested)
                {
                    await Task.Delay(SpeakingPollMs);
                    waitedMs += SpeakingPollMs;
                }
            }
            catch { }
        }
    }

    public void Dispose()
    {
        lock (_lock)
        {
            if (_disposed) return;
            _disposed = true;
            _queue.Clear();
            _speakingVoice = null;
        }
        _cts.Cancel();
        try { _engine.Stop(); } catch { }
        _cts.Dispose();
        GC.SuppressFinalize(this);
    }
}
