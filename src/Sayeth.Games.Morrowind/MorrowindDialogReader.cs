using Sayeth.Core.TTS;
using static Sayeth.Games.Morrowind.MorrowindMemory;

namespace Sayeth.Games.Morrowind;

/// <param name="Element">Address of the window element; each reply gets its own, even when the text repeats.</param>
/// <param name="Text">Raw text with "@topic#" links and "%PCName" placeholders.</param>
internal sealed record DialogReply(uint Element, string Text);

/// <param name="Window">Address of the dialogue window.</param>
internal sealed record DialogContent(uint Window, IReadOnlyList<DialogReply> Replies);

/// <param name="Gender">Null for creatures, which have none.</param>
/// <param name="Placeholders">Replacement per lower-case placeholder name ("pcname").</param>
internal sealed record DialogSpeaker(VoiceType? Gender, IReadOnlyDictionary<string, string> Placeholders);

/// <summary>
/// Reads the open dialogue window: the replies listed in it, and who speaks.
/// Every game object starts with a type tag and only correctly tagged objects
/// are accepted, so an unknown build yields nothing rather than nonsense.
/// </summary>
internal sealed class MorrowindDialogReader(MorrowindMemory memory)
{
    private const string ReplyElement = "MenuDialog_hyper";

    // The window holds a few hundred elements; the limits only stop a walk
    // through memory that changes underneath it
    private const int MaxElements = 3000;
    private const int MaxProperties = 200;
    private const int MaxChain = 4;

    /// <summary>Null when no dialogue is open.</summary>
    public DialogContent? Read()
    {
        if (FindWindow() is not { } window) return null;
        var replies = new List<DialogReply>();
        foreach (var element in Elements(window))
            if (memory.TextAt(element + ElementName) == ReplyElement
                && memory.TextAt(element + ElementText) is { Length: > 0 } text)
                replies.Add(new DialogReply(element, text));
        return new DialogContent(window, replies);
    }

    public DialogSpeaker ReadSpeaker(uint window)
    {
        var npc = FindSpeaker(window);
        VoiceType? gender = npc is { } known && memory.Word(known + ActorFlags) is { } flags
            ? (flags & FemaleFlag) != 0 ? VoiceType.Female : VoiceType.Male
            : null;

        var placeholders = new Dictionary<string, string>();
        void Set(string name, string? value)
        {
            if (!string.IsNullOrWhiteSpace(value)) placeholders[name] = value;
        }

        Set("name", memory.TextAt(window + ElementText));
        if (npc is { } speaker && BaseRecord(speaker) is { } record)
        {
            Set("race", RecordNameOf(record + NpcRace, "RACE"));
            Set("class", RecordNameOf(record + NpcClass, "CLAS"));
            if (Tagged(record + NpcFaction, "FACT") is { } faction)
            {
                Set("faction", memory.InlineText(faction + RecordName));
                Set("rank", RankName(faction, (sbyte?)memory.Byte(record + NpcFactionRank)));
                var playerRank = (int?)memory.Word(faction + FactionPlayerRank);
                Set("pcrank", RankName(faction, playerRank));
                Set("nextpcrank", RankName(faction, playerRank + 1));
                Set("pcnextrank", RankName(faction, playerRank + 1));
            }
        }
        if (FindPlayer() is { } player)
        {
            Set("pcname", memory.TextAt(player + NpcName));
            Set("pcrace", RecordNameOf(player + NpcRace, "RACE"));
            Set("pcclass", RecordNameOf(player + NpcClass, "CLAS"));
        }
        return new DialogSpeaker(gender, placeholders);
    }

    private uint? FindWindow()
    {
        if (memory.Pointer(MainMenuRoot) is not { } root || memory.Short(DialogMenuId) is not { } id || id == 0) return null;
        foreach (var menu in Children(root))
            if (memory.Short(menu + ElementId) == id) return menu;
        return null;
    }

    /// <summary>The element and everything below it, in display order.</summary>
    private IEnumerable<uint> Elements(uint top)
    {
        var pending = new Stack<uint>([top]);
        for (var visited = 0; pending.Count > 0 && visited < MaxElements; visited++)
        {
            var element = pending.Pop();
            yield return element;
            foreach (var child in Enumerable.Reverse(Children(element)))
                pending.Push(child);
        }
    }

    private List<uint> Children(uint element)
    {
        var children = new List<uint>();
        if (memory.Pointer(element + ElementChildren + VectorFirst) is not { } first
            || memory.Pointer(element + ElementChildren + VectorEnd) is not { } end) return children;
        for (var address = first; address < end && children.Count < MaxElements; address += 4)
            if (memory.Pointer(address) is { } child) children.Add(child);
        return children;
    }

    private uint? FindSpeaker(uint window)
    {
        if (memory.Pointer(PropertyTreeNil) is not { } nil) return null;
        foreach (var element in Elements(window))
            foreach (var pointer in PointerProperties(element, nil))
                if (NpcOf(pointer) is { } npc) return npc;
        return null;
    }

    private IEnumerable<uint> PointerProperties(uint element, uint nil)
    {
        if (memory.Pointer(element + ElementProperties + TreeHead) is not { } head
            || memory.Pointer(head + NodeParent) is not { } root) yield break;

        var pending = new Stack<uint>([root]);
        for (var visited = 0; pending.Count > 0 && visited < MaxProperties; visited++)
        {
            var node = pending.Pop();
            if (node == nil || node == head) continue;
            if (memory.Byte(node + NodeValueType) == PointerProperty && memory.Pointer(node + NodeValue) is { } pointer)
                yield return pointer;
            if (memory.Pointer(node + NodeLeft) is { } left) pending.Push(left);
            if (memory.Pointer(node + NodeRight) is { } right) pending.Push(right);
        }
    }

    /// <summary>Follows mobile actor -> reference -> NPC. The player's own mobile has another tag and is not followed.</summary>
    private uint? NpcOf(uint address)
    {
        uint? current = address;
        for (var step = 0; step < MaxChain && current is { } obj; step++)
        {
            switch (memory.Tag(obj))
            {
                case "NPC_": return obj;
                case "MACH": current = memory.Pointer(obj + MobileReference); break;
                case "REFR": current = memory.Pointer(obj + ReferenceBaseObject); break;
                default: return null;
            }
        }
        return null;
    }

    private uint? FindPlayer() =>
        memory.Pointer(WorldController) is { } world
        && memory.Pointer(world + WorldMobManager) is { } mobs
        && memory.Pointer(mobs + MobManagerProcessManager) is { } processes
        && Tagged(processes, "MACP") is { } mobile
        && memory.Pointer(mobile + MobileReference) is { } reference
        && NpcOf(reference) is { } npc
            ? BaseRecord(npc)
            : null;

    /// <summary>A placed NPC is a copy that points at the record with its name, race and class.</summary>
    private uint? BaseRecord(uint npc) =>
        memory.Word(npc + ActorFlags) is not { } flags ? null
        : (flags & BaseRecordFlag) != 0 ? npc
        : Tagged(npc + CopyBaseNpc, "NPC_");

    private string? RankName(uint faction, int? rank) =>
        rank is >= 0 and < FactionRanks
            ? memory.InlineText(faction + FactionRankNames + (uint)rank.Value * RecordNameLength)
            : null;

    private string? RecordNameOf(uint pointerAddress, string tag) =>
        Tagged(pointerAddress, tag) is { } record ? memory.InlineText(record + RecordName) : null;

    private uint? Tagged(uint pointerAddress, string tag) =>
        memory.Pointer(pointerAddress) is { } obj && memory.Tag(obj) == tag ? obj : null;
}
