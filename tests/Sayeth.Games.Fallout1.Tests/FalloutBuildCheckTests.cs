using System.Buffers.Binary;
using System.Diagnostics;
using System.Runtime.InteropServices;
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
        var messages = new List<string>();
        using var reader = new FalloutMemoryReader(Process.GetCurrentProcess, [new FalloutBuild("other", 1, 0, 0)]) { OnStatus = messages.Add };

        Assert.Null(reader.ReadCurrentReply());
        Assert.Null(reader.ReadCurrentReply());

        Assert.Equal(0, reader.AttachId);
        Assert.Contains("Unsupported Fallout build", Assert.Single(messages));
    }

    /// <summary>
    /// Plays the game with this test process: its own build is "supported",
    /// and the dialogue state lives in memory the test allocates.
    /// </summary>
    [Fact]
    public void Reader_FollowsTheDialogTargetToItsPrototype()
    {
        using var self = Process.GetCurrentProcess();
        var module = self.MainModule!;
        var header = new byte[1024];
        Marshal.Copy(module.BaseAddress, header, 0, header.Length);

        // The game is 32-bit, so its pointers must fit in 4 bytes
        var memory = VirtualAlloc(0x20000000, 4096, 0x3000, 0x04);
        Assert.NotEqual(0, memory);
        try
        {
            var target = memory + 0x100;
            Marshal.WriteInt32(target + 0x64, 0x0100002A);
            Marshal.Copy("Hello, stranger.\0"u8.ToArray(), 0, memory + 0x10, 17);
            var build = new FalloutBuild("test", FalloutMemoryReader.ParseBuildTimestamp(header)!.Value,
                memory + 0x10 - module.BaseAddress, memory - module.BaseAddress);
            using var reader = new FalloutMemoryReader(Process.GetCurrentProcess, [build]);

            Assert.Equal("Hello, stranger.", reader.ReadCurrentReply());
            Assert.Null(reader.ReadSpeakerPrototype());

            Marshal.WriteInt32(memory, (int)target);
            Assert.Equal(0x0100002A, reader.ReadSpeakerPrototype());
        }
        finally
        {
            VirtualFree(memory, 0, 0x8000);
        }
    }

    [DllImport("kernel32.dll")]
    private static extern nint VirtualAlloc(nint address, nint size, uint type, uint protect);

    [DllImport("kernel32.dll")]
    private static extern bool VirtualFree(nint address, nint size, uint type);
}
