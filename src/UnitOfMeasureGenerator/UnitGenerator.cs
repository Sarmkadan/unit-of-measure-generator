using System;
using System.Collections.Generic;
using System.Linq;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Diagnostics;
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
            ctx.AddSource(AttributeSource.EmbeddedHintName, SourceText.From(AttributeSource.EmbeddedAttributeText, System.Text.Encoding.UTF8));
            ctx.AddSource(AttributeSource.HintName, SourceText.From(AttributeSource.Text, System.Text.Encoding.UTF8));
        });

        var sets = context.SyntaxProvider.ForAttributeWithMetadataName(
            AttributeSource.UnitAttributeMetadataName,
            static (node, _) => node is ClassDeclarationSyntax,
            static (ctx, ct) => UnitDeclarationParser.Parse(ctx, ct));

        var options = context.CompilationProvider
            .Combine(context.ParseOptionsProvider)
            .Combine(context.AnalyzerConfigOptionsProvider)
            .Select(static (pair, _) => CreateEmitOptions(pair.Left.Left, pair.Left.Right, pair.Right.GlobalOptions));

        context.RegisterSourceOutput(sets.Combine(options), static (spc, pair) => Emit(spc, pair.Left, pair.Right));
    }

    /// <summary>
    /// Auto-detects features from the compilation and its language version. The <c>UnitOfMeasureGenerateJson</c> and
    /// <c>UnitOfMeasureGenerateGenericMath</c> build properties set to <c>false</c> switch the matching feature off.
    /// </summary>
    private static EmitOptions CreateEmitOptions(Compilation compilation, ParseOptions parseOptions, AnalyzerConfigOptions globalOptions)
    {
        var languageVersion = parseOptions is CSharpParseOptions csharp
            ? csharp.LanguageVersion.MapSpecifiedToEffectiveVersion()
            : LanguageVersion.Default;

        // Static abstract members in System.Numerics interfaces, and the generated code, need C# 11.
        var systemTextJson = compilation.GetTypeByMetadataName("System.Text.Json.Serialization.JsonConverter`1") is not null
            && !IsDisabled(globalOptions, "UnitOfMeasureGenerateJson");
        var genericMath = compilation.GetTypeByMetadataName("System.Numerics.IAdditionOperators`3") is not null
            && languageVersion >= LanguageVersion.CSharp11
            && !IsDisabled(globalOptions, "UnitOfMeasureGenerateGenericMath");

        return new EmitOptions(systemTextJson, genericMath);
    }

    private static bool IsDisabled(AnalyzerConfigOptions globalOptions, string buildProperty) =>
        globalOptions.TryGetValue("build_property." + buildProperty, out var value)
        && string.Equals(value, "false", StringComparison.OrdinalIgnoreCase);

    private static void Emit(SourceProductionContext context, UnitSetModel set, EmitOptions options)
    {
        foreach (var diagnostic in set.Diagnostics)
        {
            context.ReportDiagnostic(diagnostic.ToDiagnostic());
        }

        var graph = UnitGraphBuilder.Build(set.Units, set.ClassName);
        foreach (var diagnostic in graph.Diagnostics)
        {
            context.ReportDiagnostic(diagnostic.ToDiagnostic());
        }

        var prefix = set.Namespace is null ? set.ClassName : set.Namespace + "." + set.ClassName;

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
            context.AddSource(Unique($"{prefix}.{unit.Name}.g.cs"), SourceText.From(StructEmitter.Emit(set, graph, unit, options), System.Text.Encoding.UTF8));
            if (options.SystemTextJson)
            {
                context.AddSource(Unique($"{prefix}.{unit.Name}JsonConverter.g.cs"), SourceText.From(JsonConverterEmitter.Emit(set, unit), System.Text.Encoding.UTF8));
            }
        }
    }
}
