using GameVoice.Core.GameAdapter;
using GameVoice.Core.TTS;
using GameVoice.Games.NWN1;

namespace GameVoice.Games.NWN1.Tests;

public class Nwn1TextParserTests
{
    private readonly Nwn1Config _config = new();
    private Nwn1TextParser Parser => new(_config);

    [Fact]
    public void Parse_NpcDialog_WithTimestamp()
    {
        var result = Parser.Parse(
            "[CHAT WINDOW TEXT] [Sun 03/06/2026 12:00:00] Aribeth: Welcome to Neverwinter, adventurer.");

        Assert.NotNull(result);
        Assert.Equal("Welcome to Neverwinter, adventurer.", result.Text);
        Assert.Equal(TextEventType.Dialog, result.Type);
    }

    [Fact]
    public void Parse_NpcDialog_WithoutTimestamp()
    {
        var result = Parser.Parse("Aribeth: Welcome to Neverwinter, adventurer.");

        Assert.NotNull(result);
        Assert.Equal("Welcome to Neverwinter, adventurer.", result.Text);
        Assert.Equal(TextEventType.Dialog, result.Type);
    }

    [Fact]
    public void Parse_PlayerChoice_Ignored_ByDefault()
    {
        var result = Parser.Parse(
            "[CHAT WINDOW TEXT] [Sun 03/06/2026 12:00:05] You chose: I'm here to help.");

        Assert.Null(result);
    }

    [Fact]
    public void Parse_PlayerChoice_WhenEnabled()
    {
        _config.ReadPlayerChoices = true;
        var result = Parser.Parse(
            "[CHAT WINDOW TEXT] [Sun 03/06/2026 12:00:05] You chose: I'm here to help.");

        Assert.NotNull(result);
        Assert.Equal("I'm here to help.", result.Text);
        Assert.Equal(TextEventType.Dialog, result.Type);
        Assert.Equal(VoiceType.Protagonist, result.SuggestedVoice);
    }

    [Fact]
    public void Parse_DmNarration()
    {
        var result = Parser.Parse("[DM] The door creaks open slowly.");

        Assert.NotNull(result);
        Assert.Equal("The door creaks open slowly.", result.Text);
        Assert.Equal(TextEventType.Narration, result.Type);
        Assert.Equal(VoiceType.Narrator, result.SuggestedVoice);
    }

    [Fact]
    public void Parse_EmoteText()
    {
        var result = Parser.Parse("*The guard looks at you suspiciously*");

        Assert.NotNull(result);
        Assert.Equal("The guard looks at you suspiciously", result.Text);
        Assert.Equal(TextEventType.Bark, result.Type);
    }

    [Fact]
    public void Parse_IgnoredPrefix_Server()
    {
        var result = Parser.Parse("[Server] Player joined the game.");
        Assert.Null(result);
    }

    [Fact]
    public void Parse_IgnoredPrefix_Error()
    {
        var result = Parser.Parse("[Error] Something went wrong.");
        Assert.Null(result);
    }

    [Fact]
    public void Parse_SystemMessage_Ignored_ByDefault()
    {
        var result = Parser.Parse("Resting...");
        Assert.Null(result);
    }

    [Fact]
    public void Parse_SystemMessage_WhenEnabled()
    {
        _config.ReadSystemMessages = true;
        var result = Parser.Parse("Resting...");

        Assert.NotNull(result);
        Assert.Equal("Resting...", result.Text);
        Assert.Equal(TextEventType.System, result.Type);
    }

    [Fact]
    public void Parse_EmptyLine_ReturnsNull()
    {
        Assert.Null(Parser.Parse(""));
        Assert.Null(Parser.Parse("   "));
        Assert.Null(Parser.Parse(null!));
    }

    [Fact]
    public void Parse_DialogWithColonInText()
    {
        var result = Parser.Parse("Nasher: Listen: the city needs your help.");

        Assert.NotNull(result);
        Assert.Equal("Listen: the city needs your help.", result.Text);
    }
}
