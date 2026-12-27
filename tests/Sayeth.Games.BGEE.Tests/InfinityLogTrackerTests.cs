namespace Sayeth.Games.BGEE.Tests;

public class InfinityLogTrackerTests
{
    private readonly InfinityLogTracker _tracker = new();

    private long[] TakeNew(params IEnumerable<long> log) => _tracker.TakeNew([.. log]).ToArray();

    [Fact]
    public void LinesAlreadyThereAtFirst_AreNotNew()
    {
        Assert.Empty(TakeNew(1, 2));
        Assert.Equal([3], TakeNew(1, 2, 3));
        Assert.Empty(TakeNew(1, 2, 3));
    }

    [Fact]
    public void RepeatedLine_IsNewEachTime()
    {
        TakeNew();
        Assert.Equal([7], TakeNew(7));
        Assert.Equal([7], TakeNew(7, 7));
        Assert.Equal([7, 7], TakeNew(7, 7, 7, 7));
    }

    [Fact]
    public void FullLog_WhichDropsItsEleventhLine_IsFollowedByItsEnd()
    {
        var log = Enumerable.Range(1, 267).Select(i => (long)i).ToList();
        TakeNew(log);

        for (var i = 0; i < 300; i++)
        {
            var added = i % 3 == 0 ? 9000L : 1000 + i;
            log.Add(added);
            log.RemoveAt(10);
            Assert.Equal([added], TakeNew(log));
            Assert.Empty(TakeNew(log));
        }
    }

    [Fact]
    public void ClearedLog_StartsOver()
    {
        TakeNew(1, 2, 3);
        Assert.Empty(TakeNew());
        Assert.Equal([4], TakeNew(4));
        Assert.Equal([5, 6], TakeNew(5, 6));
    }
}
