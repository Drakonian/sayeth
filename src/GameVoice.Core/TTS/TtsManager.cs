using System.Collections.Concurrent;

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
    private readonly Dictionary<VoiceType, VoiceProfile> _voiceProfiles = new();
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
        return _voiceProfiles.GetValueOrDefault(type);
    }

    public void Speak(string text, VoiceType voiceType = VoiceType.Narrator)
    {
        var profile = _voiceProfiles.GetValueOrDefault(voiceType)
            ?? _voiceProfiles.GetValueOrDefault(VoiceType.Narrator)
            ?? new VoiceProfile { VoiceName = "" };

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
