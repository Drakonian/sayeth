using System.Buffers.Binary;

namespace Sayeth.Games.BGEE.Tests;

public class InfinityEngineTests
{
    private const int Code = 0x1000;
    private const int Constants = 0x3000;
    private const int VariableName = Constants + 0x40;
    private const int State = 0x5000;

    private readonly byte[] _image = new byte[0x4000];

    public InfinityEngineTests()
    {
        const int pe = 0x80;
        Write(0x3C, pe);
        "PE\0\0"u8.CopyTo(_image.AsSpan(pe));
        _image[pe + 6] = 2;
        _image[pe + 20] = 0xF0;
        Section(0, ".text", Code);
        Section(1, ".rdata", Constants);
        "\0worldMessageBoxText\0"u8.CopyTo(_image.AsSpan(VariableName - 1));

        void Section(int index, string name, int address)
        {
            var at = pe + 24 + 0xF0 + index * 40;
            System.Text.Encoding.ASCII.GetBytes(name).CopyTo(_image, at);
            Write(at + 8, 0x1000);
            Write(at + 12, address);
        }
    }

    private void Write(int at, int value) => BinaryPrimitives.WriteInt32LittleEndian(_image.AsSpan(at), value);

    private void Instruction(int at, byte[] operation, int target)
    {
        operation.CopyTo(_image, at);
        Write(at + 3, target - at - 7);
    }

    private long? Find() => InfinityEngine.FindLuaState((address, buffer, size) =>
    {
        var offset = address - InfinityEngine.ImageBase;
        if (offset < 0 || offset + size > _image.Length) return false;
        _image.AsSpan((int)offset, size).CopyTo(buffer);
        return true;
    });

    [Fact]
    public void State_IsWhatIsLoadedBeforeTheLogsName()
    {
        Instruction(Code + 0x10, [0x48, 0x8B, 0x0D], 0x7777);
        Instruction(Code + 0x17, [0x48, 0x8D, 0x15], Constants);
        Instruction(Code + 0x103, [0x48, 0x8B, 0x0D], State);
        Instruction(Code + 0x10A, [0x48, 0x8D, 0x15], VariableName);

        Assert.Equal(InfinityEngine.ImageBase + State, Find());
    }

    [Fact]
    public void UnknownProgram_GivesNull()
    {
        Assert.Null(Find());
        Instruction(Code + 0xFF9, [0x48, 0x8B, 0x0D], State);
        Assert.Null(Find());
        _image.AsSpan(0x80, 4).Clear();
        Assert.Null(Find());
        Assert.Null(InfinityEngine.FindLuaState((_, _, _) => false));
    }
}
