using System;
using System.Collections.Generic;
using System.Linq;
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

        // The generated converter of a unit "X" is named "XJsonConverter", which is also the name a user unit can take.
        // Keep the user's unit out of the output and report it, so that the type names stay unique.
        var skipped = new HashSet<string>(StringComparer.Ordinal);
        if (options.SystemTextJson)
        {
            var byName = graph.Units.ToDictionary(u => u.Name, StringComparer.Ordinal);
            foreach (var unit in graph.Units)
            {
                var converterName = unit.Name + "JsonConverter";
                if (byName.ContainsKey(converterName) && skipped.Add(converterName))
                {
                    context.ReportDiagnostic(DiagnosticInfo.Create(Descriptors.InvalidDeclaration, unit.Model.Location, converterName, "the name collides with the generated JSON converter of '" + unit.Name + "'").ToDiagnostic());
                }
            }
        }

        // Roslyn compares hint names case-insensitively, while C# does not: "Kb" and "KB" are distinct types with clashing hints.
        var hintNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        string Unique(string hint)
        {
            if (hintNames.Add(hint))
            {
                return hint;
            }

            var stem = hint.Substring(0, hint.Length - ".g.cs".Length);
            for (var n = 2; ; n++)
            {
                var candidate = $"{stem}_{n}.g.cs";
                if (hintNames.Add(candidate))
                {
                    return candidate;
                }
            }
        }

        foreach (var unit in graph.Units)
        {
            context.CancellationToken.ThrowIfCancellationRequested();
            if (skipped.Contains(unit.Name))
            {
                continue;
            }

            context.AddSource(Unique($"{prefix}.{unit.Name}.g.cs"), SourceText.From(StructEmitter.Emit(set, graph, unit, options), System.Text.Encoding.UTF8));
            if (options.SystemTextJson)
            {
                context.AddSource(Unique($"{prefix}.{unit.Name}JsonConverter.g.cs"), SourceText.From(JsonConverterEmitter.Emit(set, unit), System.Text.Encoding.UTF8));
            }
        }
    }
}
