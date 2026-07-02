using System.Collections.Concurrent;
using HearMe.Core.GameAdapter;

namespace HearMe.Core.TTS;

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
    private readonly Queue<(string Text, VoiceProfile Profile)> _queue = new();
    private readonly object _lock = new();
    private readonly CancellationTokenSource _cts = new();
    private bool _processing;
    private bool _disposed;

    private const int SpeakingPollMs = 50;
    // Generous cap so a stuck engine IsSpeaking can never wedge the worker;
    // it exceeds any realistic single utterance
    private const int MaxUtteranceWaitMs = 120_000;

    public SpeakMode Mode { get; set; } = SpeakMode.Interrupt;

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

        if (Mode == SpeakMode.Interrupt)
        {
            lock (_lock)
            {
                if (_disposed) return;
                _queue.Clear();
                _queue.Enqueue((text, profile));
            }
            _engine.Stop();
        }
        else
        {
            lock (_lock)
            {
                if (_disposed) return;
                _queue.Enqueue((text, profile));
            }
        }
        EnsureWorker();
    }

    /// <summary>
    /// Speaks multiple segments sequentially as one logical utterance.
    /// Stops current speech first, then plays all segments in order.
    /// </summary>
    public void SpeakSequence(IReadOnlyList<TextSegment> segments)
    {
        if (segments.Count == 0) return;

        lock (_lock)
        {
            if (_disposed) return;
            _queue.Clear();
            foreach (var segment in segments)
                _queue.Enqueue((segment.Text, ResolveProfile(segment.VoiceType)));
        }
        _engine.Stop();
        EnsureWorker();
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
        lock (_lock)
        {
            _queue.Clear();
        }
        _engine.Stop();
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
                    return;
                }
                var item = _queue.Dequeue();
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
        }
        _cts.Cancel();
        try { _engine.Stop(); } catch { }
        _cts.Dispose();
        GC.SuppressFinalize(this);
    }
}
