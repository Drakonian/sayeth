using System.Collections.Concurrent;
using Sayeth.Core.GameAdapter;

namespace Sayeth.Games.BGEE.Tests;

public class BgeeProblemTests
{
    // Windows protects csrss from every program, as it does a game run by an administrator
    [Fact]
    public void GameThatCannotBeOpened_IsReportedOnce()
    {
        var problems = new BlockingCollection<string?>();
        using var adapter = new BgeeAdapter(new BgeeConfig { ProcessName = "csrss" }) { OnProblem = problems.Add };

        adapter.Start(_ => { });

        Assert.True(problems.TryTake(out var problem, TimeSpan.FromSeconds(10)), "no problem was reported");
        Assert.Equal(GameProcess.AccessDenied, problem);
        Assert.False(problems.TryTake(out _, TimeSpan.FromMilliseconds(500)), "the problem was reported again");
    }
}
