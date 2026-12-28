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
        // Under a name of its own: this test's process shares its name with those of the
        // test projects running beside it
        var dir = Directory.CreateTempSubdirectory("sayeth_fallout_").FullName;
        var name = $"sayeth-{Guid.NewGuid():N}";
        var exe = Path.Combine(dir, name + ".exe");
        File.Copy(Path.Combine(Environment.SystemDirectory, "cmd.exe"), exe);
        using var game = Process.Start(new ProcessStartInfo(exe) { RedirectStandardInput = true, CreateNoWindow = true })!;
        try
        {
            Assert.Contains("not supported", FirstProblem(new FalloutConfig
            {
                ProcessNames = [name],
                Builds = [new FalloutBuild("other", 1, 0, 0, 0, 0)]
            }));
        }
        finally
        {
            game.Kill();
            game.WaitForExit();
            try { Directory.Delete(dir, true); } catch { }
        }
    }

    // Windows protects csrss from every program, as it does a game run by an administrator
    [Fact]
    public void GameThatCannotBeOpened_IsAProblem() =>
        Assert.Equal(GameProcess.AccessDenied, FirstProblem(new FalloutConfig { ProcessNames = ["csrss"] }));
}
