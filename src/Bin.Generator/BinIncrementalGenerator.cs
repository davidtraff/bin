using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace Bin.Generator;

[Generator]
public sealed class BinIncrementalGenerator : IIncrementalGenerator
{
    private const string SerializableAttr = "Bin.Abstractions.BinarySerializableAttribute";

    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        var results = context.SyntaxProvider.ForAttributeWithMetadataName(
            SerializableAttr,
            static (node, _) => node is TypeDeclarationSyntax,
            static (ctx, ct) => BinaryModelBuilder.Build(ctx, ct));

        context.RegisterSourceOutput(results, static (spc, result) =>
        {
            foreach (var diagnostic in result.Diagnostics)
                spc.ReportDiagnostic(diagnostic);

            if (result.Source is not null)
                spc.AddSource(result.HintName!, result.Source);
        });
    }
}
