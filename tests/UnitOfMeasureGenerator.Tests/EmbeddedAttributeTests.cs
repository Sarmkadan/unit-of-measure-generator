using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace UnitOfMeasureGenerator.Tests;

public class EmbeddedAttributeTests
{
    private const string InternalsVisibleToAppB = """
        [assembly: System.Runtime.CompilerServices.InternalsVisibleTo("AppB")]
        """;

    private const string Usage = """
        public static class U
        {
            public static bool M(Demo.Bytes b, Demo.Hertz h) => b.Value > h.Value;
        }
        """;

    private static (CSharpCompilation Output, GeneratorDriver Driver) BuildLibA()
    {
        var libA = GeneratorHarness.CreateCompilation("LibA", [("Storage.cs", TestSources.Storage), ("Friends.cs", InternalsVisibleToAppB)]);
        var driver = GeneratorHarness.CreateDriver().RunGeneratorsAndUpdateCompilation(libA, out var output, out _);
        return ((CSharpCompilation)output, driver);
    }

    [Fact]
    public void InternalsVisibleTo_DoesNotProduceCs0436()
    {
        var (libAOutput, _) = BuildLibA();

        var appB = GeneratorHarness.CreateCompilation("AppB", [("Audio.cs", TestSources.Audio)], libAOutput.ToMetadataReference());
        var driver = GeneratorHarness.CreateDriver().RunGeneratorsAndUpdateCompilation(appB, out var output, out var generatorDiagnostics);
        var result = new GeneratorResult(driver, (CSharpCompilation)output, generatorDiagnostics);

        var diagnostics = result.Output.GetDiagnostics();
        Assert.DoesNotContain(diagnostics, d => d.Id == "CS0436");
        result.AssertNoCompileErrors();
    }

    [Fact]
    public void AttributesAreMarkedEmbedded()
    {
        var result = GeneratorHarness.Run(TestSources.Audio);

        var source = result.GeneratedSource("UnitOfMeasure.Attributes.g.cs");
        Assert.Equal(3, source.Split("Microsoft.CodeAnalysis.Embedded", StringSplitOptions.None).Length - 1);
    }

    [Fact]
    public async Task AnalyzerStillSeesQuantitiesFromReferencedAssembly()
    {
        var (libAOutput, _) = BuildLibA();

        var appB = GeneratorHarness.CreateCompilation("AppB", [("Audio.cs", TestSources.Audio), ("Usage.cs", Usage)], libAOutput.ToMetadataReference());
        var driver = GeneratorHarness.CreateDriver().RunGeneratorsAndUpdateCompilation(appB, out var output, out var generatorDiagnostics);
        var result = new GeneratorResult(driver, (CSharpCompilation)output, generatorDiagnostics);
        result.AssertNoCompileErrors();

        var withAnalyzer = result.Output.WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new UnitMixingAnalyzer()));
        var diagnostics = await withAnalyzer.GetAnalyzerDiagnosticsAsync();

        Assert.Single(diagnostics, d => d.Id == "UOM002");
    }
}
