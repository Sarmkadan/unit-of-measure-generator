namespace UnitOfMeasureGenerator.Tests;

public class GeneratorSnapshotTests
{
    [Fact]
    public Task AudioSet_MatchesSnapshot()
    {
        var result = GeneratorHarness.Run(TestSources.Audio);
        result.AssertNoCompileErrors();
        return Verify(result.Driver).UseDirectory("Snapshots");
    }

    [Fact]
    public Task StorageSet_MatchesSnapshot()
    {
        var result = GeneratorHarness.Run(TestSources.Storage);
        result.AssertNoCompileErrors();
        return Verify(result.Driver).UseDirectory("Snapshots");
    }

    [Fact]
    public Task MissingTypeofTarget_MatchesSnapshot()
    {
        var result = GeneratorHarness.Run("""
            using UnitOfMeasure;

            namespace Demo;

            [Unit("Seconds", Symbol = "s")]
            [Unit("Milliseconds", Symbol = "ms", Of = typeof(Microseconds), Scale = 0.001)]
            public static partial class Units
            {
            }
            """);

        AssertGeneratorDidNotThrow(result);
        Assert.Equal(
            new[] { "Unit(\"Milliseconds\", Symbol = \"ms\", Of = typeof(Microseconds), Scale = 0.001)" },
            SpanTexts(result, "UOMG001"));
        return Verify(result.Driver).UseDirectory("Snapshots");
    }

    [Fact]
    public Task DuplicateNames_MatchesSnapshot()
    {
        var result = GeneratorHarness.Run("""
            using UnitOfMeasure;

            namespace Demo;

            [Unit("Seconds", Symbol = "s")]
            [Unit("Seconds", Symbol = "sec")]
            public static partial class Units
            {
            }
            """);

        AssertGeneratorDidNotThrow(result);
        Assert.Equal(new[] { "Unit(\"Seconds\", Symbol = \"sec\")" }, SpanTexts(result, "UOMG002"));
        return Verify(result.Driver).UseDirectory("Snapshots");
    }

    [Fact]
    public Task ScaleCycle_MatchesSnapshot()
    {
        var result = GeneratorHarness.Run("""
            using UnitOfMeasure;

            namespace Demo;

            [Unit("Alpha", Of = typeof(Beta), Scale = 2)]
            [Unit("Beta", Of = typeof(Gamma), Scale = 3)]
            [Unit("Gamma", Of = typeof(Alpha), Scale = 5)]
            public static partial class Units
            {
            }
            """);

        AssertGeneratorDidNotThrow(result);
        Assert.Single(SpanTexts(result, "UOMG003"));
        return Verify(result.Driver).UseDirectory("Snapshots");
    }

    [Fact]
    public Task InvalidScales_MatchesSnapshot()
    {
        var result = GeneratorHarness.Run("""
            using UnitOfMeasure;

            namespace Demo;

            [Unit("Seconds", Symbol = "s")]
            [Unit("Zero", Of = typeof(Seconds), Scale = 0.0)]
            [Unit("Negative", Of = typeof(Seconds), Scale = -1.0)]
            [Unit("NotANumber", Of = typeof(Seconds), Scale = 0.0/0.0)]
            public static partial class Units
            {
            }
            """);

        AssertGeneratorDidNotThrow(result);
        Assert.Equal(
            new[]
            {
                "Unit(\"Zero\", Of = typeof(Seconds), Scale = 0.0)",
                "Unit(\"Negative\", Of = typeof(Seconds), Scale = -1.0)",
                "Unit(\"NotANumber\", Of = typeof(Seconds), Scale = 0.0/0.0)",
            },
            SpanTexts(result, "UOMG004"));
        return Verify(result.Driver).UseDirectory("Snapshots");
    }

    [Fact]
    public Task DerivedUnitWithAdditionOperator_MatchesSnapshot()
    {
        var result = GeneratorHarness.Run("""
            using UnitOfMeasure;

            namespace Demo;

            [Unit("Seconds", Symbol = "s")]
            [DerivedUnit("Sum", typeof(Seconds), "+", typeof(Seconds))]
            public static partial class Units
            {
            }
            """);

        AssertGeneratorDidNotThrow(result);
        Assert.Equal(new[] { "DerivedUnit(\"Sum\", typeof(Seconds), \"+\", typeof(Seconds))" }, SpanTexts(result, "UOMG004"));
        return Verify(result.Driver).UseDirectory("Snapshots");
    }

    [Fact]
    public Task DerivedUnitWithoutTypeofArgument_MatchesSnapshot()
    {
        var result = GeneratorHarness.Run("""
            using UnitOfMeasure;

            namespace Demo;

            [Unit("Meters", Symbol = "m")]
            [Unit("Seconds", Symbol = "s")]
            [DerivedUnit("Speed", "Meters", "/", typeof(Seconds))]
            public static partial class Units
            {
            }
            """);

        AssertGeneratorDidNotThrow(result);
        Assert.Equal(new[] { "DerivedUnit(\"Speed\", \"Meters\", \"/\", typeof(Seconds))" }, SpanTexts(result, "UOMG004"));
        return Verify(result.Driver).UseDirectory("Snapshots");
    }

    [Fact]
    public Task LogarithmicUnitInDerivedUnit_MatchesSnapshot()
    {
        var result = GeneratorHarness.Run("""
            using UnitOfMeasure;

            namespace Demo;

            [Unit("Seconds", Symbol = "s")]
            [Unit("Decibels", Symbol = "dB", Logarithmic = true)]
            [DerivedUnit("Power", typeof(Decibels), "*", typeof(Seconds))]
            public static partial class Units
            {
            }
            """);

        AssertGeneratorDidNotThrow(result);
        Assert.Equal(new[] { "DerivedUnit(\"Power\", typeof(Decibels), \"*\", typeof(Seconds))" }, SpanTexts(result, "UOMG004"));
        return Verify(result.Driver).UseDirectory("Snapshots");
    }

    [Fact]
    public Task NonPartialClass_MatchesSnapshot()
    {
        var result = GeneratorHarness.Run("""
            using UnitOfMeasure;

            namespace Demo;

            [Unit("Seconds", Symbol = "s")]
            public static class Units
            {
            }
            """);

        AssertGeneratorDidNotThrow(result);
        Assert.Equal(new[] { "Units" }, SpanTexts(result, "UOMG005"));
        return Verify(result.Driver).UseDirectory("Snapshots");
    }

    [Fact]
    public Task GlobalNamespaceSet_MatchesSnapshot()
    {
        var result = GeneratorHarness.Run("""
            using UnitOfMeasure;

            [Unit("Seconds", Symbol = "s")]
            [Unit("Milliseconds", Symbol = "ms", Of = typeof(Seconds), Scale = 0.001)]
            public static partial class Units
            {
            }
            """);

        AssertGeneratorDidNotThrow(result);
        result.AssertNoCompileErrors();
        var hintNames = result.Driver.GetRunResult().Results.Single().GeneratedSources.Select(s => s.HintName).ToArray();
        Assert.Contains("Units.Seconds.g.cs", hintNames);
        Assert.Contains("Units.SecondsJsonConverter.g.cs", hintNames);
        return Verify(result.Driver).UseDirectory("Snapshots");
    }

    [Fact]
    public Task KeywordUnitName_MatchesSnapshot()
    {
        var result = GeneratorHarness.Run("""
            using UnitOfMeasure;

            namespace Demo;

            [Unit("Seconds", Symbol = "s")]
            [Unit("double", Symbol = "d")]
            public static partial class Units
            {
            }
            """);

        AssertGeneratorDidNotThrow(result);
        Assert.Equal(new[] { "Unit(\"double\", Symbol = \"d\")" }, SpanTexts(result, "UOMG004"));
        return Verify(result.Driver).UseDirectory("Snapshots");
    }

    /// <summary>A generator exception surfaces as CS8785 instead of a diagnostic, so its absence proves the generator completed.</summary>
    private static void AssertGeneratorDidNotThrow(GeneratorResult result)
    {
        Assert.All(result.Driver.GetRunResult().Results, r => Assert.Null(r.Exception));
        Assert.DoesNotContain(result.GeneratorDiagnostics, d => d.Id == "CS8785");
        Assert.DoesNotContain(result.Output.GetDiagnostics(), d => d.Id == "CS8785");
    }

    /// <summary>
    /// Returns the source text covered by each generator diagnostic with <paramref name="id"/>, in report order.
    /// Generator locations are stored as a file path and span, so the text is read from the compilation's tree with that path.
    /// </summary>
    private static string[] SpanTexts(GeneratorResult result, string id) =>
        result.GeneratorDiagnostics
            .Where(d => d.Id == id)
            .Select(d =>
            {
                var path = d.Location.GetLineSpan().Path;
                var tree = result.Output.SyntaxTrees.Single(t => t.FilePath == path);
                return tree.GetText().ToString(d.Location.SourceSpan);
            })
            .ToArray();
}
