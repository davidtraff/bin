using System.Runtime.CompilerServices;
using System.Runtime.InteropServices;
using Bin.Abstractions;

namespace Bin.Tests;

[BinarySerializable]
public partial class Inner
{
    [Binary(Primitive.U16)]
    public int Id { get; set; }
}

[BinarySerializable(Endianness = Endianness.Big)]
public partial class Packet
{
    [Binary(Primitive.U16)]
    public int Version { get; set; }

    [Binary(Primitive.F32, PaddingBefore = 2, PaddingAfter = 1)]
    public float Value { get; set; }

    [Binary(Length = 8)]
    public string Name { get; set; } = "";

    [Binary(Length = 4, Encoding = StringEncoding.Ascii)]
    public string Tag { get; set; } = "";

    [Binary(Primitive.I16, Length = 3)]
    public int[] Items { get; set; } = new int[3];

    [Binary]
    public Inner Inner { get; set; } = new();

    [Binary(Length = 2)]
    public Inner[] Inners { get; set; } = new Inner[2];
}

[BinarySerializable(Endianness = Endianness.Big)]
public ref partial struct SpanFrame
{
    [Binary(Primitive.U16)]
    public int Id { get; set; }

    [Binary(Length = 4)]
    public ReadOnlySpan<byte> Payload { get; set; }
}

[BinarySerializable]
public ref partial struct MutableFrame
{
    [Binary(Primitive.U8, Length = 3)]
    public Span<byte> Data { get; set; }
}

public class BinaryTests
{
    [Fact]
    public void ReadOnlySpanMemberSlicesSourceWithoutCopy()
    {
        byte[] buf = [0x01, 0x02, 9, 8, 7, 6];
        var frame = SpanFrame.Parse(buf);
        Assert.Equal(0x0102, frame.Id);
        Assert.Equal(new byte[] { 9, 8, 7, 6 }, frame.Payload.ToArray());
        Assert.True(Unsafe.AreSame(ref buf[2], ref MemoryMarshal.GetReference(frame.Payload)));

        var output = new byte[SpanFrame.Size];
        Assert.Equal(SpanFrame.Size, new SpanFrame { Id = 0x0102, Payload = new byte[] { 1, 2 } }.Serialize(output));
        Assert.Equal(new byte[] { 1, 2, 1, 2, 0, 0 }, output);
    }

    [Fact]
    public void SpanMemberRejectsOversizedValue()
    {
        var oversized = new byte[5];
        var ex = Record.Exception(() => new SpanFrame { Payload = oversized }.Serialize(new byte[SpanFrame.Size]));
        Assert.IsType<ArgumentException>(ex);
    }

    [Fact]
    public void MutableSpanAliasesSource()
    {
        byte[] buf = [1, 2, 3];
        var frame = MutableFrame.Parse(buf.AsSpan());
        frame.Data[0] = 42;
        Assert.Equal(42, buf[0]);
    }

    private static int SizeOf<T>() where T : IBinarySerializable<T> => T.Size;

    [Fact]
    public void RoundTripsAndUsesWireSizes()
    {
        Assert.Equal(Packet.Size, SizeOf<Packet>());

        var p = new Packet
        {
            Version = 0x0102, Value = 1.5f, Name = "héy", Tag = "ab", Items = [1, -2, 3],
            Inner = new Inner { Id = 7 },
            Inners = [new Inner { Id = 1 }, new Inner { Id = 2 }],
        };
        Assert.Equal(2 + 2 + 4 + 1 + 8 + 4 + 6 + 2 + 4, Packet.Size);
        var buf = new byte[Packet.Size];
        Assert.Equal(Packet.Size, p.Serialize(buf));
        Assert.Equal(new byte[] { 1, 2, 0, 0 }, buf[..4]);

        var q = Packet.Parse(buf);
        Assert.Equal(0x0102, q.Version);
        Assert.Equal(1.5f, q.Value);
        Assert.Equal("héy", q.Name);
        Assert.Equal("ab", q.Tag);
        Assert.Equal([1, -2, 3], q.Items);
        Assert.Equal(7, q.Inner.Id);
        Assert.Equal(2, q.Inners[1].Id);
    }
}
