using System.Linq;
using System.Text;
using Microsoft.CodeAnalysis;

namespace Bin.Generator;

/// <summary>
/// Shared layout engine: turns [Binary] properties into offset constants and serialize/parse fragments.
/// The model builders decide which members are allowed and how the result is emitted.
/// </summary>
internal sealed class BinaryMemberWriter
{
    private const string BinaryAttr = "Bin.Abstractions.BinaryAttribute";
    private const string SerializableAttr = "Bin.Abstractions.BinarySerializableAttribute";

    // Order matches Bin.Abstractions.Primitive.
    private static readonly (string Cs, string Bp, int Size)[] Prims =
    {
        ("byte", "Byte", 1), ("sbyte", "SByte", 1),
        ("ushort", "UInt16", 2), ("short", "Int16", 2),
        ("uint", "UInt32", 4), ("int", "Int32", 4),
        ("ulong", "UInt64", 8), ("long", "Int64", 8),
        ("float", "Single", 4), ("double", "Double", 8),
    };

    private readonly string _endian;
    private readonly BinaryGenerationResult _result;

    public BinaryMemberWriter(bool bigEndian, BinaryGenerationResult result)
    {
        _endian = bigEndian ? "BigEndian" : "LittleEndian";
        _result = result;
    }

    public StringBuilder Consts { get; } = new();
    public StringBuilder Ser { get; } = new();
    public StringBuilder Parse { get; } = new();
    public StringBuilder Init { get; } = new();
    public string Offset { get; private set; } = "0";
    public bool Ok { get; private set; } = true;

    /// <summary>True when a writable Span member requires Parse to take a Span&lt;byte&gt; source.</summary>
    public bool RequiresMutableSource { get; private set; }

    public static AttributeData? FindBinaryAttribute(IPropertySymbol prop) =>
        prop.GetAttributes().FirstOrDefault(a => a.AttributeClass?.ToDisplayString() == BinaryAttr);

    public void Add(IPropertySymbol prop, AttributeData attr, bool allowSpans)
    {
        void Fail(string msg)
        {
            Ok = false;
            _result.Diagnostics.Add(Diagnostic.Create(BinaryModelBuilder.BadMember,
                prop.Locations.FirstOrDefault() ?? Location.None, prop.Name, msg));
        }

        if (prop.IsStatic || prop.IsIndexer || prop.GetMethod is null || prop.SetMethod is null)
        {
            Fail("must be an instance property with a getter and a setter/init");
            return;
        }

        int? prim = null;
        if (attr.ConstructorArguments.Length == 1) prim = (int)attr.ConstructorArguments[0].Value!;
        int length = 0, before = 0, after = 0, encoding = 0;
        foreach (var na in attr.NamedArguments)
        {
            var v = (int)na.Value.Value!;
            if (na.Key == "Length") length = v;
            else if (na.Key == "Encoding") encoding = v;
            else if (na.Key == "PaddingBefore") before = v;
            else if (na.Key == "PaddingAfter") after = v;
        }

        if (before < 0 || after < 0 || length < 0) { Fail("Length and padding must not be negative"); return; }

        var name = prop.Name;
        var off = $"__{name}_Offset";
        var start = before > 0 ? $"{Offset} + {before}" : Offset;
        Consts.AppendLine($"    private static readonly int {off} = {start};");

        var propType = prop.Type;
        var typeName = propType.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
        string size;

        if (TryGetSpan(propType, out var spanElement, out var spanIsReadOnly))
        {
            if (!allowSpans) { Fail("Span members require the containing type to be a ref struct"); return; }
            if (spanElement.SpecialType != SpecialType.System_Byte) { Fail("only Span<byte> and ReadOnlySpan<byte> are supported"); return; }
            if (prim is not null && prim != 0) { Fail("byte spans use [Binary(Length = n)] or [Binary(Primitive.U8, Length = n)]"); return; }
            if (length <= 0) { Fail("spans require Length > 0"); return; }

            size = length.ToString();
            if (!spanIsReadOnly) RequiresMutableSource = true;
            Ser.AppendLine($"        if (value.{name}.Length > {length}) throw new global::System.ArgumentException(\"{name} has more than {length} bytes.\");");
            Ser.AppendLine($"        value.{name}.CopyTo(destination.Slice({off}, value.{name}.Length));");
            Init.AppendLine($"            {name} = source.Slice({off}, {length}),");
        }
        else if (propType is IArrayTypeSymbol arr)
        {
            if (length <= 0) { Fail("arrays require Length > 0"); return; }
            var el = arr.ElementType;
            var elName = el.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat);
            string elSize, write, read;
            if (prim is int p)
            {
                elSize = Prims[p].Size.ToString();
                write = Write(p, $"destination.Slice({off} + i * {elSize})", $"{name}[i]");
                read = $"({elName})({Read(p, $"source.Slice({off} + i * {elSize})")})";
            }
            else if (IsSerializable(el))
            {
                elSize = $"{elName}.Size";
                write = $"{elName}.Serialize({name}[i], destination.Slice({off} + i * {elSize}));";
                read = $"{elName}.Parse(source.Slice({off} + i * {elSize}, {elSize}))";
            }
            else { Fail("array elements must be primitives (with a [Binary(Primitive)]) or [BinarySerializable] types"); return; }

            size = $"{elSize} * {length}";
            Ser.AppendLine($"        if (value.{name} is {{ }} __{name}Arr)");
            Ser.AppendLine("        {");
            Ser.AppendLine($"            if (__{name}Arr.Length > {length}) throw new global::System.ArgumentException(\"{name} has more than {length} elements.\");");
            Ser.AppendLine($"            for (int i = 0; i < __{name}Arr.Length; i++) {write.Replace(name + "[i]", "__" + name + "Arr[i]")}");
            Ser.AppendLine("        }");
            Parse.AppendLine($"        var __{name} = new {elName}[{length}];");
            Parse.AppendLine($"        for (int i = 0; i < {length}; i++) __{name}[i] = {read};");
            Init.AppendLine($"            {name} = __{name},");
        }
        else if (propType.SpecialType == SpecialType.System_String)
        {
            if (prim is not null || length <= 0) { Fail("strings use [Binary(Length = n)] without a primitive"); return; }
            size = length.ToString();
            var enc = encoding == 1 ? "ASCII" : "UTF8";
            Ser.AppendLine("        {");
            Ser.AppendLine($"            var __s = value.{name} ?? string.Empty;");
            Ser.AppendLine($"            if (global::System.Text.Encoding.{enc}.GetByteCount(__s) > {length}) throw new global::System.ArgumentException(\"{name} exceeds {length} bytes.\");");
            Ser.AppendLine($"            global::System.Text.Encoding.{enc}.GetBytes(__s, destination.Slice({off}, {length}));");
            Ser.AppendLine("        }");
            Parse.AppendLine($"        var __{name} = global::System.Text.Encoding.{enc}.GetString(source.Slice({off}, {length}).TrimEnd((byte)0));");
            Init.AppendLine($"            {name} = __{name},");
        }
        else if (prim is int p)
        {
            if (!IsNumeric(propType)) { Fail("type cannot be cast to a numeric primitive"); return; }
            size = Prims[p].Size.ToString();
            Ser.AppendLine("        " + Write(p, $"destination.Slice({off})", $"value.{name}"));
            Init.AppendLine($"            {name} = ({typeName})({Read(p, $"source.Slice({off})")}),");
        }
        else if (IsSerializable(propType))
        {
            size = $"{typeName}.Size";
            Ser.AppendLine($"        {typeName}.Serialize(value.{name}, destination.Slice({off}, {size}));");
            Init.AppendLine($"            {name} = {typeName}.Parse(source.Slice({off}, {size})),");
        }
        else { Fail("unsupported type; use a primitive, string, array, byte span (ref struct only) or [BinarySerializable] type"); return; }

        Offset = after > 0 ? $"{off} + {size} + {after}" : $"{off} + {size}";
        Consts.AppendLine($"    private static readonly int __{name}_End = {Offset};");
        Offset = $"__{name}_End";
    }

    private static bool TryGetSpan(ITypeSymbol t, out ITypeSymbol element, out bool isReadOnly)
    {
        element = t;
        isReadOnly = false;
        if (t is INamedTypeSymbol { IsGenericType: true, TypeArguments.Length: 1 } named
            && named.ContainingNamespace.ToDisplayString() == "System"
            && named.Name is "Span" or "ReadOnlySpan")
        {
            element = named.TypeArguments[0];
            isReadOnly = named.Name == "ReadOnlySpan";
            return true;
        }

        return false;
    }

    private static bool IsSerializable(ITypeSymbol t) =>
        t is INamedTypeSymbol && t.GetAttributes().Any(a => a.AttributeClass?.ToDisplayString() == SerializableAttr);

    private static bool IsNumeric(ITypeSymbol t)
    {
        if (t.TypeKind == TypeKind.Enum) return true;
        return t.SpecialType is SpecialType.System_Byte or SpecialType.System_SByte
            or SpecialType.System_UInt16 or SpecialType.System_Int16
            or SpecialType.System_UInt32 or SpecialType.System_Int32
            or SpecialType.System_UInt64 or SpecialType.System_Int64
            or SpecialType.System_Single or SpecialType.System_Double;
    }

    private string Write(int p, string span, string value)
    {
        var (cs, bp, _) = Prims[p];
        if (p <= 1) return $"{span}[0] = (byte)({cs})({value});";
        return $"global::System.Buffers.Binary.BinaryPrimitives.Write{bp}{_endian}({span}, ({cs})({value}));";
    }

    private string Read(int p, string span)
    {
        var (_, bp, _) = Prims[p];
        if (p == 0) return $"{span}[0]";
        if (p == 1) return $"(sbyte){span}[0]";
        return $"global::System.Buffers.Binary.BinaryPrimitives.Read{bp}{_endian}({span})";
    }
}
