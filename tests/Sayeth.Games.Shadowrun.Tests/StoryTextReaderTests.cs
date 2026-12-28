using static Sayeth.Games.Shadowrun.ShadowrunLineKind;

namespace Sayeth.Games.Shadowrun.Tests;

public class StoryTextReaderTests
{
    private readonly Game _game = new Game().Attached();
    private GameMemory Memory => _game.Memory;

    private uint Label(string text) => Memory.New("UILabel", ("mText", text));

    private (uint Loader, uint Screen) Load(string synopsis, string title, string body)
    {
        var screen = Memory.New("TempLoadScene", ("titleLabel", Label(title)), ("bodyLabel", Label(body)));
        var loader = Memory.New("SceneLoader", ("tempLoadScene", screen), ("sceneDef", Memory.New("SceneDef", ("_scene_synopsis", synopsis))));
        Memory.SetStatic("SceneLoader", "_instance", loader);
        return (loader, screen);
    }

    [Fact]
    public void LoadingScreen_IsReportedOnce_WhenItsTextIsReady()
    {
        var (_, screen) = Load("Life was good.", "THE HARFELD MANOR RUN", "Life was good.");
        Assert.Empty(_game.Look());

        Memory.Set(screen, "TempLoadScene", "requiresContinueButton", true);
        Assert.Equal(new ShadowrunLine(Narration, "THE HARFELD MANOR RUN.\nLife was good."), Assert.Single(_game.Look()));
        Assert.Empty(_game.Look());
    }

    [Fact]
    public void LoadingScreen_WithoutStory_OrAlreadyGone_IsNotReported()
    {
        var (_, plain) = Load("", "Title", "Placeholder");
        Memory.Set(plain, "TempLoadScene", "requiresContinueButton", true);
        Assert.Empty(_game.Look());

        var (_, gone) = Load("Life was good.", "Title", "Life was good.");
        Memory.Set(gone, "TempLoadScene", "requiresContinueButton", true);
        Memory.Destroy(gone, "TempLoadScene");
        Assert.Empty(_game.Look());
    }

    [Fact]
    public void TitleOverTheScene_IsReportedEachTimeItIsShown()
    {
        var titles = Memory.New("FullscreenGMText", ("activeText", Label("One hour east of Berlin.")), ("isVisible", true), ("curTime", 0.1f));
        Memory.SetStatic("HUDManager", "_instance", Memory.New("HUDManager", ("fullscreenGMText", titles)));
        Assert.Equal(new ShadowrunLine(Narration, "One hour east of Berlin."), Assert.Single(_game.Look()));

        Memory.Set(titles, "FullscreenGMText", "curTime", 4f);
        Assert.Empty(_game.Look());
        Memory.Set(titles, "FullscreenGMText", "curTime", 0.1f);
        Assert.Single(_game.Look());

        Memory.Set(titles, "FullscreenGMText", "isVisible", false);
        Assert.Empty(_game.Look());
        Memory.Set(titles, "FullscreenGMText", "isVisible", true);
        Assert.Single(_game.Look());
    }

    [Fact]
    public void RemarksUnderATitle_AreNotReported()
    {
        var titles = Memory.New("FullscreenGMText", ("activeText", Label("Berlin.")), ("isVisible", true));
        Memory.SetStatic("HUDManager", "_instance", Memory.New("HUDManager", ("fullscreenGMText", titles)));
        _game.ShowBubbles(_game.Bubble("Hoi."));

        Assert.Equal("Berlin.", Assert.Single(_game.Look()).Text);
    }

    [Fact]
    public void Ending_IsReported()
    {
        var screen = Memory.New("EpilogueScreen", ("epilogueText", Label("By the year 2065...")));
        Memory.SetStatic("PDA", "_instance", Memory.New("PDA", ("thisEpilogueScreen", screen)));
        Assert.Empty(_game.Look());

        Memory.Set(screen, "EpilogueScreen", "backCB", 1u);
        Assert.Equal(new ShadowrunLine(Narration, "By the year 2065..."), Assert.Single(_game.Look()));
    }
}
