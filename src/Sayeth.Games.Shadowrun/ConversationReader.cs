namespace Sayeth.Games.Shadowrun;

/// <summary>Reads the conversation window: what is being said, and the answer the player picks.</summary>
internal sealed class ConversationReader(MonoReader mono, CharacterReader characters)
{
    // Lines that belong to nobody: narration, and prompts to type a code or a word
    private const int GmVoice = 4;
    private const int NumpadPrompt = 7;
    private const int KeyboardPrompt = 8;

    private readonly SettledText _line = new();
    private uint _answers;
    private (uint Answers, uint Link) _picked;
    private ShadowrunLine? _reply;

    public bool IsOpen { get; private set; }

    public List<ShadowrunLine> TakeNew()
    {
        var window = mono.Static("ConversationManager", "_instance");
        IsOpen = mono.IsAlive(window) && mono.Flag(window, "isOn");
        if (!IsOpen)
        {
            _line.Forget();
            return TakeReply();
        }

        var node = mono.Object(window, "currentNode");
        var answers = mono.Items(window, "responseList");
        NotePickedAnswer(window, node, answers);

        // A line can lead back to itself, but its answers are then created anew
        if (answers.Count > 0 && answers[0] != _answers)
        {
            _answers = answers[0];
            _line.Forget();
        }

        // Between two lines the window has neither answers nor a way to continue,
        // and still shows the previous text. Lines without text leave it there too.
        var isShown = answers.Count > 0 || mono.Flag(window, "waitForContinue") || mono.Object(window, "responseInput") != 0;
        if (!isShown || mono.Text(node, "_text").Length == 0) return [];

        var text = mono.Text(mono.Object(mono.Object(window, "thisAnchor"), "textLabel"), "mText");
        if (!_line.IsNew(node, text)) return [];

        var lines = TakeReply();
        lines.Add(new ShadowrunLine(ShadowrunLineKind.Dialogue, text, Speaker(window, node)));
        return lines;
    }

    // The game shows a picked answer for half a second before it goes on. The
    // reply waits for the line that answers it, which would otherwise cut it off.
    private void NotePickedAnswer(uint window, uint node, IReadOnlyList<uint> answers)
    {
        var link = mono.Object(window, "currentLink");
        if (link == 0 || answers.Count == 0 || !mono.Flag(window, "isAnimating") || _picked == (answers[0], link)) return;

        var index = mono.Items(node, "_branches").ToList().IndexOf(link);
        var answer = index < 0 ? 0 : answers.FirstOrDefault(a => mono.Number(a, "index") == index);
        if (answer == 0) return;
        _picked = (answers[0], link);
        _reply = new ShadowrunLine(ShadowrunLineKind.PlayerReply, mono.Text(mono.Object(answer, "text"), "mText"));
    }

    private List<ShadowrunLine> TakeReply()
    {
        var reply = _reply;
        _reply = null;
        return reply == null ? [] : [reply];
    }

    private ShadowrunSpeaker? Speaker(uint window, uint node)
    {
        if (mono.Number(node, "_nodeType") is GmVoice or NumpadPrompt or KeyboardPrompt) return null;
        var id = mono.Text(mono.Object(node, "_sourceInSceneRef"), "_id");
        var tag = mono.Text(node, "_sourceWithTagInScene");
        var named = id.Length + tag.Length > 0 ? characters.Find(id, tag) : 0;
        return characters.Describe(named != 0 ? named : mono.Object(window, "thisOwnerPlayer"));
    }
}
