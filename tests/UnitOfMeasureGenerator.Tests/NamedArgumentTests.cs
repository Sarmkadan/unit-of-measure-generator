namespace UnitOfMeasureGenerator.Tests;

public class NamedArgumentTests
{
    [Fact]
    public void NamedNameArgument_GeneratesUnit()
    {
        var result = GeneratorHarness.Run("""
            using UnitOfMeasure;

            namespace Demo;

            [Unit(name: "Seconds", Symbol = "s")]
            public static partial class Units
            {
            }
            """);

        Assert.Empty(result.GeneratorDiagnostics);
        result.AssertNoCompileErrors();
        var hintNames = result.Driver.GetRunResult().Results.Single().GeneratedSources.Select(s => s.HintName);
        Assert.Contains(hintNames, h => h.EndsWith("Seconds.g.cs", StringComparison.Ordinal));
    }

    [Fact]
    public void NamedDerivedArguments_InAnyOrder_Generate()
    {
        var result = GeneratorHarness.Run("""
            using UnitOfMeasure;

            namespace Demo;

            [Unit("Hertz", Symbol = "Hz")]
            [Unit("Seconds", Symbol = "s")]
            [DerivedUnit(right: typeof(Seconds), name: "Samples", left: typeof(Hertz), op: "*")]
            public static partial class Units
            {
            }
            """, """
            namespace Demo;
            public static class Program
            {
                public static object Main() => (new Hertz(10) * new Seconds(2)).Value;
            }
            """);

        Assert.Empty(result.GeneratorDiagnostics);
        result.AssertNoCompileErrors();
        Assert.Equal(20d, GeneratorHarness.Execute(result, "Demo.Program", "Main"));
    }

    [Fact]
    public void MixedPositionalAndNamed_Generate()
    {
        var result = GeneratorHarness.Run("""
            using UnitOfMeasure;

            namespace Demo;

            [Unit("Hertz", Symbol = "Hz")]
            [Unit("Seconds", Symbol = "s")]
            [DerivedUnit("Samples", typeof(Hertz), op: "*", right: typeof(Seconds))]
            public static partial class Units
            {
            }
            """);

        Assert.Empty(result.GeneratorDiagnostics);
    }

    [Fact]
    public void MissingMiddleArgument_StillReportsUomg004()
    {
        var result = GeneratorHarness.Run("""
            using UnitOfMeasure;

            namespace Demo;

            [Unit("Hertz", Symbol = "Hz")]
            [DerivedUnit("X", typeof(Hertz))]
            public static partial class Units
            {
            }
            """);

        var diagnostic = Assert.Single(result.GeneratorDiagnostics);
        Assert.Equal("UOMG004", diagnostic.Id);
    }
}
