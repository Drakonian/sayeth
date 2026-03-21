using System.Speech.Synthesis;
using GameVoice.Core.TTS;

namespace GameVoice.TTS.Sapi;

public class SapiEngine : ITtsEngine, IDisposable
{
    private readonly SpeechSynthesizer _synth;
    private string[]? _cachedVoices;

    public string Name => "SAPI";

    public bool IsAvailable => GetVoices().Length > 0;
    public Action<Exception>? OnError { get; set; }

    public bool IsSpeaking => _synth.State == SynthesizerState.Speaking;

    public SapiEngine()
    {
        _synth = new SpeechSynthesizer();
        _synth.SetOutputToDefaultAudioDevice();
    }

    public string[] GetVoices()
    {
        return _cachedVoices ??= _synth.GetInstalledVoices()
            .Where(v => v.Enabled)
            .Select(v => v.VoiceInfo.Name)
            .ToArray();
    }

    public void Speak(string text, VoiceProfile profile)
    {
        if (string.IsNullOrWhiteSpace(text) || _disposed) return;

        if (!string.IsNullOrEmpty(profile.VoiceName))
        {
            try { _synth.SelectVoice(profile.VoiceName); }
            catch (Exception ex) { OnError?.Invoke(new InvalidOperationException($"Voice '{profile.VoiceName}' not found, using default", ex)); }
        }

        _synth.Rate = Math.Clamp(profile.Rate, -10, 10);
        _synth.Volume = Math.Clamp(profile.Volume, 0, 100);

        var builder = new PromptBuilder();
        builder.StartVoice(_synth.Voice);
        builder.StartStyle(new PromptStyle
        {
            Rate = profile.Rate switch
            {
                < -5 => PromptRate.ExtraSlow,
                < -2 => PromptRate.Slow,
                < 3 => PromptRate.Medium,
                < 6 => PromptRate.Fast,
                _ => PromptRate.ExtraFast
            },
            Volume = profile.Volume switch
            {
                < 20 => PromptVolume.ExtraSoft,
                < 40 => PromptVolume.Soft,
                < 70 => PromptVolume.Medium,
                < 90 => PromptVolume.Loud,
                _ => PromptVolume.ExtraLoud
            }
        });
        builder.AppendText(text);
        builder.EndStyle();
        builder.EndVoice();

        _synth.SpeakAsync(builder);
    }

    private bool _disposed;

    public void Stop()
    {
        if (_disposed) return;
        try { _synth.SpeakAsyncCancelAll(); }
        catch (ObjectDisposedException) { }
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        try { _synth.SpeakAsyncCancelAll(); } catch { }
        _synth.Dispose();
        GC.SuppressFinalize(this);
    }
}
