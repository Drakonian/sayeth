namespace Sayeth.Games.Fallout1;

/// <summary>
/// Where one build of the game keeps its dialogue state. Addresses are
/// module RVAs (image base 0x400000) and differ between builds, so a build is
/// recognised by its PE header's TimeDateStamp.
/// </summary>
/// <param name="ReplyBufferRva">Text of the NPC line on screen, null-terminated.</param>
/// <param name="DialogTargetRva">Pointer to the object being talked to.</param>
public sealed record FalloutBuild(string Name, uint Timestamp, long ReplyBufferRva, long DialogTargetRva)
{
    public static readonly FalloutBuild HiResPatch = new("Hi-Res Patch 4.1.8", 0x3505F1DC, 0x18DAF8, 0x105108);

    /// <summary>
    /// The FALLOUTW.EXE that Steam ships. Addresses come from the
    /// fallout1-re project, which was made from this executable.
    /// </summary>
    public static readonly FalloutBuild Original = new("original", 0x3468E402, 0x18DAD8, 0x105014);

    public static readonly IReadOnlyList<FalloutBuild> Known = [HiResPatch, Original];
}
