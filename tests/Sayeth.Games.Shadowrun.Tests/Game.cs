using Sayeth.Core.TTS;

namespace Sayeth.Games.Shadowrun.Tests;

/// <summary>Plays out what the game does on the screen, in a simulated memory.</summary>
internal sealed class Game
{
    public const int Simple = 1;
    public const int GmVoice = 4;
    public const int GmSpeakerVoice = 6;

    private readonly uint _window;
    private readonly uint _label;
    private readonly uint _grid;
    private readonly List<uint> _characters = [];
    private readonly ShadowrunDialogReader _reader;

    public Game()
    {
        _label = Memory.New("UILabel", ("mText", ""));
        _window = Memory.New("ConversationManager",
            ("thisAnchor", Memory.New("ConversationAnchor", ("textLabel", _label))), ("responseList", Array.Empty<uint>()));
        Memory.SetStatic("ConversationManager", "_instance", _window);
        Popups = Memory.New("PopupManager");
        Memory.SetStatic("PopupManager", "_instance", Popups);
        _grid = Memory.New("TileGrid");
        Memory.SetStatic("RunManager", "instance", Memory.New("RunManager", ("_grid", _grid)));
        _reader = new ShadowrunDialogReader(Memory.Read);
    }

    public GameMemory Memory { get; } = new();
    public uint Popups { get; }

    /// <summary>Attaches Sayeth; what is on the screen by then is old.</summary>
    public Game Attached()
    {
        Look();
        return this;
    }

    public IReadOnlyList<ShadowrunLine> LookOnce() => _reader.TakeNew();

    /// <summary>What two looks in a row find, enough for any text to settle.</summary>
    public List<ShadowrunLine> Look() => [.. _reader.TakeNew(), .. _reader.TakeNew()];

    public uint Character(string name, int gender = 0, string portrait = "generic_static_blank", string id = "", string tag = "")
    {
        var character = Memory.New("Player",
            ("actorName", name), ("thisGender", gender), ("portraitName", portrait), ("generalTags", new[] { Memory.String("isCrew"), Memory.String(tag) }),
            ("thisBody", Memory.New("PlayerBody", ("hudRoot", Memory.New("Object")))),
            ("propInstance", Memory.New("PropInstance", ("isoProp", Memory.New("IsoProp", ("_idRef", Memory.New("IDRef", ("_id", id))))))));
        _characters.Add(character);
        Memory.Set(_grid, "TileGrid", "allPlayers", _characters.ToArray());
        return character;
    }

    public void Open(uint owner = 0)
    {
        SetWindow("thisOwnerPlayer", owner);
        SetWindow("isOn", true);
    }

    public void Close()
    {
        SetWindow("isOn", false);
        SetWindow("currentNode", 0u);
        SetWindow("currentLink", 0u);
    }

    public uint Node(string text, int type = Simple, string sourceId = "", string sourceTag = "", int answers = 0) =>
        Memory.New("ConversationNode", ("_text", text), ("_nodeType", type), ("_sourceWithTagInScene", sourceTag),
            ("_sourceInSceneRef", sourceId.Length == 0 ? 0u : Memory.New("IDRef", ("_id", sourceId))),
            ("_branches", Enumerable.Range(0, answers).Select(_ => Memory.New("ConversationLink")).ToArray()));

    /// <summary>Goes to a line: with answers to pick from, or with the button to continue.</summary>
    public void Show(uint node, string displayed, params string[] answers)
    {
        SetWindow("isAnimating", false);
        SetWindow("currentNode", node);
        Memory.Set(_label, "UILabel", "mText", displayed);
        SetWindow("waitForContinue", answers.Length == 0);
        SetWindow("responseList", answers.Select((text, i) =>
            Memory.New("ConversationResponse", ("index", i), ("text", Memory.New("UILabel", ("mText", text))))).ToArray());
    }

    public void Say(string text, params string[] answers) => Show(Node(text, answers: answers.Length), text, answers);

    /// <summary>The player clicks an answer, which stays on the screen for a moment.</summary>
    public void Pick(uint link)
    {
        SetWindow("currentLink", link);
        SetWindow("isAnimating", true);
    }

    public void SetWindow(string field, object value) => Memory.Set(_window, "ConversationManager", field, value);

    public uint Bubble(string text, uint character = 0, float lifetime = 5)
    {
        var bubble = Memory.New("FloatingText", ("label", Memory.New("UILabel", ("mText", text))), ("lifetime", lifetime));
        if (character != 0)
        {
            var mono = new MonoReader(Memory.Read);
            SetBubble(bubble, "rootTransform", mono.Object(mono.Object(character, "thisBody"), "hudRoot"));
        }
        return bubble;
    }

    public void SetBubble(uint bubble, string field, object value) => Memory.Set(bubble, "FloatingText", field, value);
    public void ShowBubbles(params uint[] bubbles) => Memory.Set(Popups, "PopupManager", "SpeechBubbleList", bubbles);
    public void ShowDescriptions(params uint[] texts) => Memory.Set(Popups, "PopupManager", "GMTextList", texts);
}
