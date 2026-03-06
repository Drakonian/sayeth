namespace GameVoice.Core.GameAdapter;

public interface IGameAdapter
{
    string GameName { get; }
    bool CanAttach();
    void Start(Action<ITextEvent> onText);
    void Stop();
}
