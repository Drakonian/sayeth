namespace Sayeth.Core.TTS;

public interface ITtsEngine
{
    string Name { get; }

    /// <summary>Whether the engine is ready to speak (voices installed, executable present, ...).</summary>
    bool IsAvailable { get; }

    string[] GetVoices();

    /// <summary>
    /// Starts speaking the given text and returns immediately.
    /// Implementations must not block until playback completes: TtsManager
    /// invokes this under its internal lock and relies on it returning fast;
    /// a blocking implementation would freeze Speak/Stop/IsSpeaking for the
    /// duration of the utterance and defeat Interrupt mode.
    /// Failures must be reported via <see cref="OnError"/>, not thrown.
    /// </summary>
    void Speak(string text, VoiceProfile profile);

    /// <summary>
    /// Cancels the current utterance and any engine-internal queue. Must not
    /// throw, and must return fast: TtsManager calls it under its lock.
    /// </summary>
    void Stop();

    /// <summary>True while synthesis or audio playback is in progress.</summary>
    bool IsSpeaking { get; }

    /// <summary>
    /// Invoked when synthesis or playback fails. May be called from a
    /// background thread — UI subscribers must marshal to their dispatcher.
    /// </summary>
    Action<Exception>? OnError { get; set; }

    /// <summary>
    /// Optional human-readable progress messages (e.g. first-use model
    /// download). May be called from a background thread.
    /// </summary>
    Action<string>? OnProgress { get; set; }
}
