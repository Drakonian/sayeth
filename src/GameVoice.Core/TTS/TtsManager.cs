using System.Collections.Concurrent;
using GameVoice.Core.GameAdapter;

namespace GameVoice.Core.TTS;

public enum SpeakMode
{
    Queue,
    Interrupt
}

public class TtsManager
{
    private readonly ITtsEngine _engine;
    private readonly ConcurrentQueue<(string Text, VoiceProfile Profile)> _queue = new();
    private readonly ConcurrentDictionary<VoiceType, VoiceProfile> _voiceProfiles = new();
    private readonly object _lock = new();
    private bool _processing;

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
            Clear();
            _engine.Stop();
            _engine.Speak(text, profile);
        }
        else
        {
            _queue.Enqueue((text, profile));
            ProcessQueue();
        }
    }

    /// <summary>
    /// Speaks multiple segments sequentially as one logical utterance.
    /// In interrupt mode, stops current speech first, then plays all segments in order.
    /// </summary>
    public void SpeakSequence(IReadOnlyList<GameAdapter.TextSegment> segments)
    {
        if (segments.Count == 0) return;

        Clear();
        _engine.Stop();

        // Enqueue all segments and process them sequentially
        foreach (var segment in segments)
        {
            _queue.Enqueue((segment.Text, ResolveProfile(segment.VoiceType)));
        }
        ProcessQueue();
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
        Clear();
        _engine.Stop();
    }

    public bool IsSpeaking => _engine.IsSpeaking || !_queue.IsEmpty;

    private void Clear()
    {
        while (_queue.TryDequeue(out _)) { }
    }

    private void ProcessQueue()
    {
        lock (_lock)
        {
            if (_processing) return;
            _processing = true;
        }

        Task.Run(async () =>
        {
            try
            {
                while (_queue.TryDequeue(out var item))
                {
                    _engine.Speak(item.Text, item.Profile);
                    while (_engine.IsSpeaking)
                        await Task.Delay(50);
                }
            }
            finally
            {
                lock (_lock) { _processing = false; }
            }
        });
    }
}
