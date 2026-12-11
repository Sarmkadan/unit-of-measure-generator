using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace UnitOfMeasureGenerator;

/// <summary>
/// Incremental generator: turns <c>[Unit]</c>/<c>[DerivedUnit]</c> declarations on a partial static class into
/// strongly typed quantity structs and their JSON converters.
/// </summary>
[Generator(LanguageNames.CSharp)]
public sealed class UnitGenerator : IIncrementalGenerator
{
    /// <inheritdoc />
    public void Initialize(IncrementalGeneratorInitializationContext context)
    {
        context.RegisterPostInitializationOutput(static ctx =>
        {
            ctx.AddEmbeddedAttributeDefinition();
            ctx.AddSource(AttributeSource.HintName, SourceText.From(AttributeSource.Text, System.Text.Encoding.UTF8));
        });

        var sets = context.SyntaxProvider.ForAttributeWithMetadataName(
            AttributeSource.UnitAttributeMetadataName,
            static (node, _) => node is ClassDeclarationSyntax,
            static (ctx, ct) => UnitDeclarationParser.Parse(ctx, ct));

        var options = context.CompilationProvider.Select(static (compilation, _) => new EmitOptions(
            compilation.GetTypeByMetadataName("System.Text.Json.Serialization.JsonConverter`1") is not null,
            compilation.GetTypeByMetadataName("System.Numerics.IAdditionOperators`3") is not null));

        context.RegisterSourceOutput(sets.Combine(options), static (spc, pair) => Emit(spc, pair.Left, pair.Right));
    }

    private static void Emit(SourceProductionContext context, UnitSetModel set, EmitOptions options)
    {
        foreach (var diagnostic in set.Diagnostics)
        {
            context.ReportDiagnostic(diagnostic.ToDiagnostic());
        }

        var graph = UnitGraphBuilder.Build(set.Units);
        foreach (var diagnostic in graph.Diagnostics)
        {
            context.ReportDiagnostic(diagnostic.ToDiagnostic());
        }

        var prefix = set.Namespace is null ? set.ClassName : set.Namespace + "." + set.ClassName;
        foreach (var unit in graph.Units)
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            context.AddSource($"{prefix}.{unit.Name}.g.cs", SourceText.From(StructEmitter.Emit(set, graph, unit, options), System.Text.Encoding.UTF8));
            if (options.SystemTextJson)
            {
                context.AddSource($"{prefix}.{unit.Name}JsonConverter.g.cs", SourceText.From(JsonConverterEmitter.Emit(set, unit), System.Text.Encoding.UTF8));
            }
        }
    }
}
