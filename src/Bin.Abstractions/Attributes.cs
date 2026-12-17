namespace Bin.Abstractions;

public enum Endianness
{
    Little,
    Big,
}

public enum StringEncoding
{
    Utf8,
    /// <summary>One byte per char; characters above 0x7F are written as '?'.</summary>
    Ascii,
}

/// <summary>Marks a partial class or struct for Serialize/Parse generation.</summary>
[AttributeUsage(AttributeTargets.Class | AttributeTargets.Struct, Inherited = false)]
public sealed class BinarySerializableAttribute : Attribute
{
    public Endianness Endianness { get; set; } = Endianness.Little;
}

/// <summary>
/// Describes how a property is laid out on the wire. Members are laid out in declaration order.
/// The wire <see cref="Primitive"/> may differ from the property type; values are cast.
/// </summary>
[AttributeUsage(AttributeTargets.Property, Inherited = false)]
public sealed class BinaryAttribute : Attribute
{
    /// <summary>For nested [BinarySerializable] objects and strings (no primitive).</summary>
    public BinaryAttribute()
    {
    }

    /// <summary>For primitives, and for fixed arrays of primitives.</summary>
    public BinaryAttribute(Primitive primitive)
    {
        Primitive = primitive;
    }

    public Primitive? Primitive { get; }

    /// <summary>Element count for arrays; byte count (UTF-8, zero padded) for strings.</summary>
    public int Length { get; set; }

    /// <summary>Encoding for string members. Defaults to UTF-8.</summary>
    public StringEncoding Encoding { get; set; }

    /// <summary>Zero bytes skipped before this member.</summary>
    public int PaddingBefore { get; set; }

    /// <summary>Zero bytes skipped after this member.</summary>
    public int PaddingAfter { get; set; }
}
