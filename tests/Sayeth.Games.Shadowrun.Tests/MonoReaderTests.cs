namespace Sayeth.Games.Shadowrun.Tests;

public class MonoReaderTests
{
    private readonly GameMemory _memory = new();
    private readonly MonoReader _mono;

    public MonoReaderTests() => _mono = new MonoReader(_memory.Read);

    [Fact]
    public void IsKnownRuntime_ChecksTheBuild()
    {
        Assert.True(MonoReader.IsKnownRuntime(_memory.Read));
        _memory.Write(MonoReader.ImageBase + 0x100 + MonoReader.PeTimestamp, 0x12345678u);
        Assert.False(MonoReader.IsKnownRuntime(_memory.Read));
        Assert.False(MonoReader.IsKnownRuntime((_, _, _) => false));
    }

    [Fact]
    public void Fields_AreFoundByName_InParentClassesToo()
    {
        var player = _memory.New("Player", ("actorName", "Glory"), ("thisGender", 2), ("generalTags", new[] { _memory.String("isCrew") }));

        Assert.Equal("Glory", _mono.Text(player, "actorName"));
        Assert.Equal(2, _mono.Number(player, "thisGender"));
        Assert.Equal("isCrew", _mono.String(Assert.Single(_mono.Items(player, "generalTags"))));
    }

    [Fact]
    public void Flag_ReadsOneByte()
    {
        var window = _memory.New("ConversationManager", ("isOn", false), ("waitForContinue", true));
        Assert.False(_mono.Flag(window, "isOn"));
        Assert.True(_mono.Flag(window, "waitForContinue"));
    }

    [Fact]
    public void ClassFirstUsedLater_IsFoundThen()
    {
        Assert.Equal(0u, _mono.Static("Later", "instance"));

        _memory.Class("Later", "Object", "", "instance");
        _memory.SetStatic("Later", "instance", 0x1234);
        Assert.Equal(0x1234u, _mono.Static("Later", "instance"));
    }

    [Fact]
    public void ClassNotSetUpYet_IsReadOnceItIs()
    {
        var label = _memory.New("UILabel", ("mText", "Hoi."));
        var fields = _memory.SwapFields("UILabel", 0);
        Assert.Equal("", _mono.Text(label, "mText"));

        _memory.SwapFields("UILabel", fields);
        Assert.Equal("Hoi.", _mono.Text(label, "mText"));
    }

    [Fact]
    public void ClassOfALibraryWithTheSameName_IsNotMistakenForTheGames()
    {
        _memory.Class("Hidden", null, "", "instance", nameSpace: "Some.Library");
        _memory.SetStatic("Hidden", "instance", 0x1234);
        Assert.Equal(0u, _mono.Static("Hidden", "instance"));
    }

    [Fact]
    public void UnknownNamesAndBadPointers_ReadAsNothing()
    {
        var label = _memory.New("UILabel", ("mText", 0x7FFF0000u));

        Assert.Equal("", _mono.Text(label, "mText"));
        Assert.Equal(0u, _mono.Object(label, "noSuchField"));
        Assert.Equal("", _mono.Text(0, "mText"));
        Assert.Empty(_mono.Items(0x7FFF0000u, "generalTags"));
        Assert.Equal(0u, _mono.Static("NoSuchClass", "_instance"));
        Assert.Equal(0u, new MonoReader((_, _, _) => false).Static("PDA", "_instance"));
    }

    [Fact]
    public void DestroyedObject_IsNotAlive()
    {
        var label = _memory.New("UILabel");
        Assert.True(_mono.IsAlive(label));
        _memory.Destroy(label, "UILabel");
        Assert.False(_mono.IsAlive(label));
        Assert.False(_mono.IsAlive(0));
    }
}
