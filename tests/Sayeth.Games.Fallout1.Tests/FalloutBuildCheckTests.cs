using System.Buffers.Binary;
using System.Diagnostics;
using Sayeth.Games.Fallout1;

namespace Sayeth.Games.Fallout1.Tests;

public class FalloutBuildCheckTests
{
    private static byte[] Image(uint timestamp, int peOffset = 0x80)
    {
        var image = new byte[1024];
        "MZ"u8.CopyTo(image);
        BinaryPrimitives.WriteInt32LittleEndian(image.AsSpan(0x3C), peOffset);
        "PE\0\0"u8.CopyTo(image.AsSpan(0x80));
        BinaryPrimitives.WriteUInt32LittleEndian(image.AsSpan(0x88), timestamp);
        return image;
    }

    [Fact]
    public void ParseBuildTimestamp_ReadsPeHeader() =>
        Assert.Equal(0x3505F1DCu, FalloutMemoryReader.ParseBuildTimestamp(Image(0x3505F1DC)));

    [Theory]
    [InlineData(-1)]
    [InlineData(1020)]
    [InlineData(int.MaxValue)]
    [InlineData(0x100)]
    public void ParseBuildTimestamp_BadHeaderOffset_ReturnsNull(int peOffset) =>
        Assert.Null(FalloutMemoryReader.ParseBuildTimestamp(Image(1, peOffset)));

    [Fact]
    public void ParseBuildTimestamp_NotAnImage_ReturnsNull()
    {
        Assert.Null(FalloutMemoryReader.ParseBuildTimestamp([]));
        Assert.Null(FalloutMemoryReader.ParseBuildTimestamp(new byte[1024]));
    }

    [Fact]
    public void Reader_OtherBuild_IsRefusedAndReportedOnce()
    {
        using var self = Process.GetCurrentProcess();
        var messages = new List<string>();
        using var reader = new FalloutMemoryReader([self.ProcessName], 0, buildTimestamp: 1) { OnStatus = messages.Add };

        Assert.Null(reader.ReadCurrentReply());
        Assert.Null(reader.ReadCurrentReply());

        Assert.Equal(0, reader.AttachId);
        Assert.Contains("Unsupported Fallout build", Assert.Single(messages));
    }
}
