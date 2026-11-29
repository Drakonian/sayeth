using System.Speech.Synthesis;
using Sayeth.Core.TTS;

namespace Sayeth.TTS.Sapi;

public class SapiEngine : ITtsEngine, IDisposable
{
    private readonly SpeechSynthesizer _synth;
    private string[]? _cachedVoices;
    private int _pendingUtterances;
    private bool _disposed;

    public string Name => "SAPI";

    public bool IsAvailable => GetVoices().Length > 0;
    public Action<Exception>? OnError { get; set; }
    public Action<string>? OnProgress { get; set; }   // SAPI has nothing to download; never invoked

    // SpeakAsync sets SynthesizerState.Speaking asynchronously, so a counter is
    // needed to cover the gap between SpeakAsync and playback actually starting
    public bool IsSpeaking => !_disposed
        && (Volatile.Read(ref _pendingUtterances) > 0 || _synth.State == SynthesizerState.Speaking);

    public SapiEngine()
    {
        _synth = new SpeechSynthesizer();
        _synth.SetOutputToDefaultAudioDevice();
        // Fires for cancelled prompts too, so the counter always drains
        _synth.SpeakCompleted += (_, _) => Interlocked.Decrement(ref _pendingUtterances);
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

        Interlocked.Increment(ref _pendingUtterances);
        try
        {
            _synth.SpeakAsync(text);
        }
        catch (Exception ex)
        {
            Interlocked.Decrement(ref _pendingUtterances);
            OnError?.Invoke(ex);
        }
    }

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
