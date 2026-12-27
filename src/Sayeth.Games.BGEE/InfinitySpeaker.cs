using System.Buffers.Binary;
using System.Text;
using Sayeth.Core.TTS;

namespace Sayeth.Games.BGEE;

/// <summary>
/// Reads the gender of the character who is speaking in the dialogue, so that
/// one of many characters called "Commoner" gets the right voice. The
/// character must carry the id it was looked up by and the name on screen, so
/// another version yields null rather than a wrong answer.
/// </summary>
internal sealed class InfinitySpeaker(ReadMemory read, long luaStateAddress, InfinitySpeaker.Layout layout)
{
    /// <summary>Where a game keeps its state. Fields the games share are constants below.</summary>
    /// <param name="Engine">Distance from the Lua state's address, which is the same in every game of a version.</param>
    /// <param name="Objects">Likewise.</param>
    internal sealed record Layout(int Engine, int WorldScreen, int CurrentDialog, int Objects, int CreatureName)
    {
        /// <summary>
        /// Both Baldur's Gates and Icewind Dale, version 2.7.3. The EEex
        /// project documents the structures.
        /// </summary>
        public static readonly Layout BaldursGate = new(-0x3C8, 0x1110, 0x7E8, 0x28000, 0x3928);

        /// <summary>The 64-bit update of October 2026.</summary>
        public static readonly Layout Torment = new(-0x650, 0x1148, 0x898, 0xF98, 0x3620);
    }

    private const int DialogTalker = 0x4C;
    private const int ObjectEntrySize = 16;
    private const int ObjectEntryPointer = 8;
    private const int ObjectType = 0x08;
    private const byte CreatureType = 0x31;
    private const int ObjectGender = 0x46;
    private const int ObjectId = 0x48;
    private const byte Male = 1;
    private const byte Female = 2;

    private readonly byte[] _word = new byte[8];

    public VoiceType? Gender(string name)
    {
        if (Pointer(luaStateAddress + layout.Engine) is not { } engine
            || Pointer(engine + layout.WorldScreen) is not { } screen
            || Pointer(screen + layout.CurrentDialog) is not { } dialog
            || Int32(dialog + DialogTalker) is not { } id
            || Creature(id) is not { } creature
            || Pointer(creature + layout.CreatureName) is not { } text || !IsText(text, name)
            || !read(creature + ObjectGender, _word, 1)) return null;

        return _word[0] switch
        {
            Male => VoiceType.Male,
            Female => VoiceType.Female,
            _ => null
        };
    }

    private long? Creature(int id)
    {
        var entry = luaStateAddress + layout.Objects + ((id >> 16) & 0x7FFF) * ObjectEntrySize;
        return Pointer(entry + ObjectEntryPointer) is { } creature
            && Int32(creature + ObjectId) == id
            && read(creature + ObjectType, _word, 1) && _word[0] == CreatureType
                ? creature
                : null;
    }

    private bool IsText(long address, string expected)
    {
        var bytes = Encoding.UTF8.GetBytes(expected + "\0");
        var actual = new byte[bytes.Length];
        return read(address, actual, actual.Length) && actual.AsSpan().SequenceEqual(bytes);
    }

    private long? Pointer(long address) =>
        read(address, _word, 8) && BinaryPrimitives.ReadInt64LittleEndian(_word) is var value and not 0 ? value : null;

    private int? Int32(long address) =>
        read(address, _word, 4) ? BinaryPrimitives.ReadInt32LittleEndian(_word) : null;
}
