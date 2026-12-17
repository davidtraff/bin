namespace Bin.Abstractions;

public static class IBinarySerializableExtensions
{
    extension<TSelf>(TSelf instance) where TSelf : IBinarySerializable<TSelf>
    {
        public int Serialize(Span<byte> destination) => TSelf.Serialize(instance, destination);
    } 
}
