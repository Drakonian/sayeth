namespace Sayeth.Games.Fallout;

/// <summary>
/// Where one build of the game keeps its dialogue state. Addresses are
/// module RVAs (image base 0x400000) and differ between builds, so a build is
/// recognised by its PE header's TimeDateStamp.
/// </summary>
/// <param name="ReplyBufferRva">Text of the NPC line on screen, null-terminated.</param>
/// <param name="DialogTargetRva">Pointer to the object being talked to.</param>
/// <param name="ReplyCountRva">Replies so far in this conversation; the game's own dialogue review uses it.</param>
/// <param name="ReplyWindowRva">Handle of the reply window, -1 outside conversations. It stays open while bartering.</param>
public sealed record FalloutBuild(
    string Name, uint Timestamp, long ReplyBufferRva, long DialogTargetRva, long ReplyCountRva, long ReplyWindowRva)
{
    public static readonly FalloutBuild HiResPatch = new("Fallout with Hi-Res Patch 4.1.8", 0x3505F1DC, 0x18DAF8, 0x105108, 0x105288, 0x105290);

    /// <summary>
    /// The FALLOUTW.EXE that Steam ships. Addresses come from the
    /// fallout1-re project, which was made from this executable.
    /// </summary>
    public static readonly FalloutBuild Original = new("Fallout, original", 0x3468E402, 0x18DAD8, 0x105014, 0x105194, 0x10519C);

    /// <summary>
    /// The US version 1.02d, which the Hi-Res Patch changes without moving
    /// anything. Addresses come from the fallout2-re project.
    /// </summary>
    public static readonly FalloutBuild Fallout2 = new("Fallout 2 1.02d", 0x3671BF22, 0x18F4E4, 0x118848, 0x1186DC, 0x1186E4);

    public static readonly IReadOnlyList<FalloutBuild> Known = [HiResPatch, Original, Fallout2];
}
