using System.Linq;
using Microsoft.CodeAnalysis;

namespace Bin.Generator;

/// <summary>Flow for classes, structs and records: implements IBinarySerializable and parses from ReadOnlySpan.</summary>
internal static class StandardModelBuilder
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
            writer.Add(prop, attr, allowSpans: false);
        }

        if (!writer.Ok) return result;

        result.HintName = BinaryModelBuilder.HintNameFor(type);
        result.Source = BinarySourceEmitter.EmitStandard(type, writer);
        return result;
    }
}
