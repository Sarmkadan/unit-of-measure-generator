using System.Globalization;

namespace UnitOfMeasureGenerator.Tests;

public class HintNameTests
{
    [Fact]
    public void UnitsDifferingOnlyByCase_BothGenerate()
    {
        var source = """
            using UnitOfMeasure;

            namespace Demo;

            [Unit("Kb", Symbol = "kb")]
            [Unit("KB", Symbol = "kB")]
            public static partial class Storage
            {
            }
            """;
        var program = """
            namespace Demo;
            public static class Program
            {
                public static object Main() => new Kb(1).ToString() + "|" + new KB(2).ToString();
            }
            """;

        var result = GeneratorHarness.Run(source, program);

        result.AssertNoCompileErrors();
        Assert.DoesNotContain(result.GeneratorDiagnostics, d => d.Id == "CS8785");
        Assert.DoesNotContain(result.CompileErrors, d => d.Id == "CS8785");
        var hintNames = HintNames(result);
        Assert.Contains("Demo.Storage.Kb.g.cs", hintNames);
        Assert.Contains("Demo.Storage.KB_2.g.cs", hintNames);
        Assert.Equal(hintNames.Count, hintNames.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        Assert.Equal("1 kb|2 kB", GeneratorHarness.Execute(result, "Demo.Program", "Main"));
    }

    [Fact]
    public void UnitNamedLikeConverter_ReportsUomg004_NotCrash()
    {
        var source = """
            using UnitOfMeasure;

            namespace Demo;

            [Unit("Hertz", Symbol = "Hz")]
            [Unit("HertzJsonConverter", Symbol = "HzConverter")]
            public static partial class Units
            {
            }
            """;

        var result = GeneratorHarness.Run(source);

        var diagnostic = Assert.Single(result.GeneratorDiagnostics);
        Assert.Equal("UOMG004", diagnostic.Id);
        Assert.Contains("HertzJsonConverter", diagnostic.GetMessage(CultureInfo.InvariantCulture));
        Assert.DoesNotContain(result.Output.GetDiagnostics(), d => d.Id == "CS8785");
        Assert.Contains("Demo.Units.Hertz.g.cs", HintNames(result));
    }

    [Fact]
    public void ExistingSets_KeepHintNames()
    {
        var result = GeneratorHarness.Run(TestSources.Audio);

        result.AssertNoCompileErrors();
        var hintNames = HintNames(result);
        Assert.Contains("Demo.Units.Hertz.g.cs", hintNames);
        Assert.Contains("Demo.Units.HertzJsonConverter.g.cs", hintNames);
    }

    private static List<string> HintNames(GeneratorResult result) =>
        result.Driver.GetRunResult().Results.Single().GeneratedSources.Select(s => s.HintName).ToList();
}
