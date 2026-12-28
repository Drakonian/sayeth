namespace Sayeth.Runtime.Tests;

public sealed class VisualCppRuntimeTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("sayeth_vcrt_").FullName;

    public void Dispose() => Directory.Delete(_dir, true);

    [Fact]
    public void MissingRuntime_IsNoticed() => Assert.False(VisualCppRuntime.IsInstalled(_dir));

    [Theory]
    [InlineData("msvcp_win.dll")] // Part of Windows, version 10.0
    [InlineData("msvcp60.dll")]   // Part of Windows, version 7.0
    public void OlderRuntime_IsNotEnough(string olderLibrary)
    {
        File.Copy(Path.Combine(Environment.SystemDirectory, olderLibrary), Path.Combine(_dir, "msvcp140.dll"));

        Assert.False(VisualCppRuntime.IsInstalled(_dir));
    }
}
