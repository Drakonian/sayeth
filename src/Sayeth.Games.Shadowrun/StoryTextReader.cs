namespace Sayeth.Games.Shadowrun;

/// <summary>Reads the story told between scenes: loading screens, titles over the scene, and the ending.</summary>
internal sealed class StoryTextReader(MonoReader mono)
{
    private readonly SettledText _loading = new();
    private readonly SettledText _title = new();
    private readonly SettledText _ending = new();
    private float _titleTime;

    /// <summary>True while any of these texts is on the screen.</summary>
    public bool IsShowing { get; private set; }

    public List<ShadowrunLine> TakeNew()
    {
        IsShowing = false;
        var lines = new List<ShadowrunLine>();
        AddLoadingScreen(lines);
        AddTitle(lines);
        AddEnding(lines);
        return lines;
    }

    private void AddLoadingScreen(List<ShadowrunLine> lines)
    {
        var loader = mono.Static("SceneLoader", "_instance");
        var screen = mono.Object(loader, "tempLoadScene");
        // The story is in place once the screen asks for the Continue button
        if (!mono.IsAlive(screen)
            || !mono.Flag(screen, "requiresContinueButton")
            || mono.Text(mono.Object(loader, "sceneDef"), "_scene_synopsis").Length == 0) return;

        IsShowing = true;
        Add(lines, _loading, screen, $"{LabelText(screen, "titleLabel")}.\n{LabelText(screen, "bodyLabel")}");
    }

    private void AddTitle(List<ShadowrunLine> lines)
    {
        var titles = mono.Object(mono.Static("HUDManager", "_instance"), "fullscreenGMText");
        if (!mono.IsAlive(titles) || !mono.Flag(titles, "isVisible"))
        {
            _title.Forget();
            _titleTime = 0;
            return;
        }

        IsShowing = true;
        var time = mono.Fraction(titles, "curTime");
        if (time < _titleTime) _title.Forget();
        _titleTime = time;
        Add(lines, _title, titles, LabelText(titles, "activeText"));
    }

    private void AddEnding(List<ShadowrunLine> lines)
    {
        var screen = mono.Object(mono.Static("PDA", "_instance"), "thisEpilogueScreen");
        // The screen gets its text right after this callback
        if (!mono.IsAlive(screen) || mono.Object(screen, "backCB") == 0) return;

        IsShowing = true;
        Add(lines, _ending, screen, LabelText(screen, "epilogueText"));
    }

    private static void Add(List<ShadowrunLine> lines, SettledText settled, uint source, string text)
    {
        if (settled.IsNew(source, text)) lines.Add(new ShadowrunLine(ShadowrunLineKind.Narration, text));
    }

    private string LabelText(uint screen, string label) => mono.Text(mono.Object(screen, label), "mText");
}
