using System.Linq;
using Microsoft.CodeAnalysis;

namespace Bin.Generator;

/// <summary>
/// Flow for ref structs: allows Span/ReadOnlySpan members that slice the parse source without copying,
/// and does not implement IBinarySerializable.
/// </summary>
internal static class RefStructModelBuilder
{
    public static BinaryGenerationResult Build(INamedTypeSymbol type, bool bigEndian, System.Threading.CancellationToken ct)
    {
        var result = new BinaryGenerationResult();
        var writer = new BinaryMemberWriter(bigEndian, result);

        foreach (var prop in type.GetMembers().OfType<IPropertySymbol>())
        {
            ct.ThrowIfCancellationRequested();
            var attr = BinaryMemberWriter.FindBinaryAttribute(prop);
            if (attr is null) continue;
            writer.Add(prop, attr, allowSpans: true);
        }

        if (!writer.Ok) return result;

        result.HintName = BinaryModelBuilder.HintNameFor(type);
        result.Source = BinarySourceEmitter.EmitRefStruct(type, writer);
        return result;
    }
}
