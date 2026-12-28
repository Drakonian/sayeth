using Sayeth.Core.TTS;

namespace Sayeth.Games.Shadowrun;

/// <summary>Finds the characters in the current scene.</summary>
internal sealed class CharacterReader(MonoReader mono)
{
    private const int Male = 1;
    private const int Female = 2;
    private const string NoPortrait = "generic_static_blank";

    /// <summary>The character a conversation line names as its speaker, or 0.</summary>
    public uint Find(string id, string tag) => InScene().FirstOrDefault(character =>
        id.Length > 0
            ? mono.Text(mono.Object(mono.Object(mono.Object(character, "propInstance"), "isoProp"), "_idRef"), "_id") == id
            : mono.Items(character, "generalTags").Any(t => mono.String(t) == tag));

    /// <summary>The character a speech bubble hangs over, or 0.</summary>
    public uint Under(uint bubbleRoot) => InScene().FirstOrDefault(character =>
        mono.Object(mono.Object(character, "thisBody"), "hudRoot") == bubbleRoot);

    public ShadowrunSpeaker? Describe(uint character) =>
        character == 0 ? null : new ShadowrunSpeaker(mono.Text(character, "actorName"), VoiceOf(character));

    private VoiceType VoiceOf(uint character)
    {
        switch (mono.Number(character, "thisGender"))
        {
            case Female: return VoiceType.Female;
            case Male: return VoiceType.Male;
        }
        // Someone on a commlink has no body, only a portrait: npc_humanfemale_alicesim
        var portrait = mono.Text(character, "portraitName");
        if (portrait.Contains("female", StringComparison.OrdinalIgnoreCase)) return VoiceType.Female;
        return portrait is "" or NoPortrait ? VoiceType.Narrator : VoiceType.Male;
    }

    private IReadOnlyList<uint> InScene() =>
        mono.Items(mono.Object(mono.Static("RunManager", "instance"), "_grid"), "allPlayers");
}
