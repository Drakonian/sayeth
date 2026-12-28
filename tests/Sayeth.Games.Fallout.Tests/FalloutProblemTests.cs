using System.Collections.Concurrent;
using System.Diagnostics;
using Sayeth.Core.GameAdapter;

namespace Sayeth.Games.Fallout.Tests;

public class FalloutProblemTests
{
    private static string? FirstProblem(FalloutConfig config)
    {
        var problems = new BlockingCollection<string?>();
        using var adapter = new FalloutAdapter(config) { OnProblem = problems.Add };
        adapter.Start(_ => { });
        Assert.True(problems.TryTake(out var problem, TimeSpan.FromSeconds(10)), "no problem was reported");
        Assert.False(problems.TryTake(out _, TimeSpan.FromMilliseconds(500)), "the problem was reported again");
        return problem;
    }

    [Fact]
    public void UnsupportedBuild_IsAProblem()
    {
        using var self = Process.GetCurrentProcess();

        Assert.Contains("not supported", FirstProblem(new FalloutConfig
        {
            ProcessNames = [self.ProcessName],
            Builds = [new FalloutBuild("other", 1, 0, 0, 0, 0)]
        }));
    }

    // Windows protects csrss from every program, as it does a game run by an administrator
    [Fact]
    public void GameThatCannotBeOpened_IsAProblem() =>
        Assert.Equal(GameProcess.AccessDenied, FirstProblem(new FalloutConfig { ProcessNames = ["csrss"] }));
}
