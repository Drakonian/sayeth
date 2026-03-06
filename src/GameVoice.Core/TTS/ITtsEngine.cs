namespace GameVoice.Core.TTS;

public interface ITtsEngine
{
    string Name { get; }
    bool IsAvailable { get; }
    string[] GetVoices();
    void Speak(string text, VoiceProfile profile);
    void Stop();
    bool IsSpeaking { get; }
}
