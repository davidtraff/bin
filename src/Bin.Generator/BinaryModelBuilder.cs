using System.Linq;
using Microsoft.CodeAnalysis;

namespace Bin.Generator;

#pragma warning disable RS2008 // Diagnostic release tracking is maintained outside this source file.
/// <summary>Validates the target type and dispatches to the class/struct or ref struct flow.</summary>
internal static class BinaryModelBuilder
{
    internal static readonly DiagnosticDescriptor NotPartial = new(
        "BIN001", "Type must be partial", "'{0}' must be declared partial to be [BinarySerializable]",
        "Bin", DiagnosticSeverity.Error, true);

    internal static readonly DiagnosticDescriptor BadMember = new(
        "BIN002", "Invalid [Binary] member", "Property '{0}': {1}",
        "Bin", DiagnosticSeverity.Error, true);

    public static BinaryGenerationResult Build(
        GeneratorAttributeSyntaxContext ctx,
        System.Threading.CancellationToken ct)
    {
        var type = (INamedTypeSymbol)ctx.TargetSymbol;
        var decl = (Microsoft.CodeAnalysis.CSharp.Syntax.TypeDeclarationSyntax)ctx.TargetNode;

        if (!decl.Modifiers.Any(m => m.Text == "partial"))
        {
            var result = new BinaryGenerationResult();
            result.Diagnostics.Add(Diagnostic.Create(NotPartial, decl.Identifier.GetLocation(), type.Name));
            return result;
        }

        var big = false;
        foreach (var arg in ctx.Attributes[0].NamedArguments)
            if (arg.Key == "Endianness") big = (int)arg.Value.Value! == 1;

        return type.IsRefLikeType
            ? RefStructModelBuilder.Build(type, big, ct)
            : StandardModelBuilder.Build(type, big, ct);
    }

    internal static string HintNameFor(INamedTypeSymbol type) =>
        type.ToDisplayString(SymbolDisplayFormat.FullyQualifiedFormat)
            .Replace("global::", "").Replace('<', '{').Replace('>', '}') + ".Binary.g.cs";
}
#pragma warning restore RS2008
