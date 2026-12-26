namespace Sayeth.Core.GameData;

/// <summary>
/// BioWare's KEY/BIF resource archives: a KEY file lists named resources and
/// the BIF file each is stored in. Infinity Engine (8-character names) and
/// Neverwinter Nights (16) differ only in field sizes.
/// </summary>
public static class KeyArchive
{
    /// <param name="openBif">Opens a BIF by the path in the KEY; null skips its resources.</param>
    public static IEnumerable<(string Name, byte[] Data)> ReadAll(
        byte[] key, int nameLength, ushort resourceType, Func<string, Stream?> openBif)
    {
        if (!key.HasSignature("KEY V1  ")) yield break;

        var bifTable = key.Int32(16);
        var resourceTable = key.Int32(20);
        var entrySize = nameLength + 6;
        var indexMask = nameLength == 8 ? 0x3FFF : 0xFFFFF;

        var byBif = Enumerable.Range(0, key.Int32(12))
            .Select(i => (long)resourceTable + (long)i * entrySize)
            .Where(o => key.UInt16(o + nameLength) == resourceType)
            .Select(o => (Name: key.FixedString(o, nameLength), Id: (uint)key.Int32(o + nameLength + 2)))
            .GroupBy(r => r.Id >> 20);

        foreach (var group in byBif)
        {
            var bif = bifTable + (long)group.Key * 12;
            var path = key.FixedString(key.Int32(bif + 4), key.UInt16(bif + 8));
            using var stream = openBif(path.Replace('\\', '/').TrimStart('/'));
            if (stream == null) continue;

            var header = stream.ReadAt(0, 20);
            if (!header.HasSignature("BIFFV1  ")) continue;
            var entries = stream.ReadAt(header.Int32(16), checked(header.Int32(8) * 16));

            foreach (var (name, id) in group)
            {
                var entry = (id & indexMask) * 16;
                yield return (name, stream.ReadAt((uint)entries.Int32(entry + 4), entries.Int32(entry + 8)));
            }
        }
    }
}
