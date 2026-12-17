using System.Buffers;

namespace Bin.Abstractions;

/// <summary>Defines a contract for serializing and parsing values in a binary format.</summary>
public interface IBinarySerializable<TSelf>
    where TSelf : IBinarySerializable<TSelf>
{
    /// <summary>Serialized size in bytes.</summary>
    static abstract int Size { get; }

    /// <summary>Writes <paramref name="value"/> to <paramref name="destination"/> and returns the bytes written.</summary>
    static abstract int Serialize(TSelf value, Span<byte> destination);

    /// <summary>Reads a value from the start of <paramref name="source"/>.</summary>
    static abstract TSelf Parse(ReadOnlySpan<byte> source);

    static bool TryRead(ref SequenceReader<byte> reader, out TSelf? output)
    {
        if (!reader.TryReadExact(TSelf.Size, out var sequence))
        {
            output = default;
            return false;
        }

        if (sequence.IsSingleSegment)
        {
            output = TSelf.Parse(sequence.FirstSpan);
            return true;
        }

        var size = TSelf.Size;
        if (size <= 256)
        {
            Span<byte> buffer = stackalloc byte[size];
            sequence.CopyTo(buffer);
            
            output = TSelf.Parse(buffer);
            return true;
        }

        var rented = ArrayPool<byte>.Shared.Rent(size);
        try
        {
            sequence.CopyTo(rented);
            
            output = TSelf.Parse(rented.AsSpan(0, size));
            return true;
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(rented);
        }
    }
}
