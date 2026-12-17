using System.Collections.Generic;
using Microsoft.CodeAnalysis;

namespace Bin.Generator;

internal sealed class BinaryGenerationResult
{
    public string? HintName;
    public string? Source;
    public List<Diagnostic> Diagnostics = new();
}
