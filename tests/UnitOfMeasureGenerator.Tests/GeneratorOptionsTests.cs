using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace UnitOfMeasureGenerator.Tests;

public class GeneratorOptionsTests
{
    private const string Program = """
        namespace Demo;

        public static class Program
        {
            public static Seconds Sum() => Seconds.From(1) + Seconds.From(2);
        }
        """;

    [Fact]
    public void LangVersion10_EmitsNoGenericMathAndCompiles()
    {
        var result = Run(LanguageVersion.CSharp10);

        result.AssertNoCompileErrors();
        Assert.DoesNotContain("IAdditionOperators", AllSources(result));
    }

    [Fact]
    public void LangVersion11_EmitsGenericMath()
    {
        var result = Run(LanguageVersion.CSharp11);

        result.AssertNoCompileErrors();
        Assert.Contains("IAdditionOperators", AllSources(result));
    }

    [Fact]
    public void GenerateJsonFalse_EmitsNoConverterFiles()
    {
        var result = Run(LanguageVersion.Latest, new() { ["UnitOfMeasureGenerateJson"] = "false" });

        result.AssertNoCompileErrors();
        Assert.DoesNotContain(result.Driver.GetRunResult().Results.Single().GeneratedSources, s => s.HintName.Contains("JsonConverter", StringComparison.Ordinal));
    }

    [Fact]
    public void GenerateGenericMathFalse_EmitsPlainStruct()
    {
        var result = Run(LanguageVersion.Latest, new() { ["UnitOfMeasureGenerateGenericMath"] = "FALSE" });

        result.AssertNoCompileErrors();
        var source = result.GeneratedSource(".Seconds.g.cs");
        Assert.Contains("global::System.ISpanFormattable", source);
        Assert.DoesNotContain("IAdditionOperators", source);
        Assert.DoesNotContain("ISpanParsable", source);
    }

    private static GeneratorResult Run(LanguageVersion languageVersion, Dictionary<string, string>? buildProperties = null)
    {
        var parseOptions = new CSharpParseOptions(languageVersion);
        var trees = new[]
        {
            CSharpSyntaxTree.ParseText(TestSources.Audio, parseOptions, path: "Input.cs"),
            CSharpSyntaxTree.ParseText(Program, parseOptions, path: "Program.cs"),
        };
        var compilation = CSharpCompilation.Create(
            "Generated" + Guid.NewGuid().ToString("N"),
            trees,
            GeneratorHarness.References.Value,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

        var driver = CSharpGeneratorDriver.Create(
            generators: new[] { new UnitGenerator().AsSourceGenerator() },
            parseOptions: parseOptions,
            optionsProvider: new DictionaryAnalyzerConfigOptionsProvider(buildProperties ?? new Dictionary<string, string>()),
            driverOptions: new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true));

        var result = driver.RunGeneratorsAndUpdateCompilation(compilation, out var output, out var generatorDiagnostics);
        return new GeneratorResult(result, (CSharpCompilation)output, generatorDiagnostics);
    }

    private static string AllSources(GeneratorResult result) =>
        string.Join(Environment.NewLine, result.Driver.GetRunResult().Results.Single().GeneratedSources.Select(s => s.SourceText.ToString()));
}

/// <summary>Serves fixed <c>build_property.*</c> values as the global analyzer config options.</summary>
internal sealed class DictionaryAnalyzerConfigOptionsProvider : AnalyzerConfigOptionsProvider
{
    private readonly ImmutableDictionary<string, string> _values;

    public DictionaryAnalyzerConfigOptionsProvider(IReadOnlyDictionary<string, string> buildProperties)
    {
        _values = buildProperties.Select(p => new KeyValuePair<string, string>("build_property." + p.Key, p.Value))
            .ToImmutableDictionary(StringComparer.OrdinalIgnoreCase);
        GlobalOptions = new DictionaryAnalyzerConfigOptions(_values);
    }

    public override AnalyzerConfigOptions GlobalOptions { get; }

    public override AnalyzerConfigOptions GetOptions(SyntaxTree tree) => new DictionaryAnalyzerConfigOptions(ImmutableDictionary<string, string>.Empty);

    public override AnalyzerConfigOptions GetOptions(AdditionalText textFile) => new DictionaryAnalyzerConfigOptions(ImmutableDictionary<string, string>.Empty);

    private sealed class DictionaryAnalyzerConfigOptions : AnalyzerConfigOptions
    {
        private readonly ImmutableDictionary<string, string> _values;

        public DictionaryAnalyzerConfigOptions(ImmutableDictionary<string, string> values) => _values = values;

        public override bool TryGetValue(string key, out string value)
        {
            if (_values.TryGetValue(key, out var found))
            {
                value = found;
                return true;
            }

            value = string.Empty;
            return false;
        }
    }
}
