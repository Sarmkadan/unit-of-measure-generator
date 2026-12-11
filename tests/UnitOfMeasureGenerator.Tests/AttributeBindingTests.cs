using System.Globalization;

namespace UnitOfMeasureGenerator.Tests;

public class AttributeBindingTests
{
    private const string Program = """
        namespace Demo;

        public static class Program
        {
            public static object Main() => new Milliseconds(250).ToSeconds().Value;
        }
        """;

    [Fact]
    public void AliasedUnitAttribute_GeneratesUnit()
    {
        var result = GeneratorHarness.Run("""
            using UnitOfMeasure;
            using U = UnitOfMeasure.UnitAttribute;

            namespace Demo;

            [U("Seconds", Symbol = "s")]
            public static partial class Units {}
            """);

        Assert.Empty(result.GeneratorDiagnostics);
        result.AssertNoCompileErrors();
        Assert.Single(GeneratedHints(result), h => h.EndsWith("Seconds.g.cs", StringComparison.Ordinal));
    }

    [Fact]
    public void FullyQualifiedAttribute_GeneratesUnit()
    {
        var result = GeneratorHarness.Run("""
            namespace Demo;

            [global::UnitOfMeasure.Unit("Hertz")]
            public static partial class Units {}
            """);

        Assert.Empty(result.GeneratorDiagnostics);
        result.AssertNoCompileErrors();
        Assert.Single(GeneratedHints(result), h => h.EndsWith("Hertz.g.cs", StringComparison.Ordinal));
    }

    [Fact]
    public void ForeignUnitAttribute_IsIgnored()
    {
        var result = GeneratorHarness.Run("""
            using UnitOfMeasure;

            namespace Other
            {
                public sealed class UnitAttribute : System.Attribute
                {
                    public UnitAttribute(int x) {}
                }
            }

            namespace Demo
            {
                [Other.Unit(5)]
                [UnitOfMeasure.Unit("Seconds")]
                public static partial class Units {}
            }
            """);

        Assert.Empty(result.GeneratorDiagnostics);
        result.AssertNoCompileErrors();
        var structs = GeneratedHints(result)
            .Where(h => h.StartsWith("Demo.Units.", StringComparison.Ordinal) && !h.Contains("JsonConverter", StringComparison.Ordinal))
            .ToList();
        Assert.Equal(new[] { "Demo.Units.Seconds.g.cs" }, structs);
    }

    [Fact]
    public void UnitsSplitAcrossPartialDeclarations_ResolveEachOther()
    {
        var result = GeneratorHarness.RunFiles(
            ("A.cs", """
                using UnitOfMeasure;

                namespace Demo;

                [Unit("Seconds", Symbol = "s")]
                public static partial class Units {}
                """),
            ("B.cs", """
                using UnitOfMeasure;

                namespace Demo;

                [Unit("Milliseconds", Symbol = "ms", Of = typeof(Seconds), Scale = 0.001)]
                [DerivedUnit("SecondsSquared", typeof(Seconds), "*", typeof(Seconds))]
                public static partial class Units {}
                """),
            ("Program.cs", Program));

        Assert.Empty(result.GeneratorDiagnostics);
        result.AssertNoCompileErrors();

        var hints = GeneratedHints(result);
        foreach (var name in new[] { "Seconds", "Milliseconds", "SecondsSquared" })
        {
            Assert.Single(hints, h => h == $"Demo.Units.{name}.g.cs");
        }

        Assert.Equal(0.25d, Assert.IsType<double>(GeneratorHarness.Execute(result, "Demo.Program", "Main")), precision: 12);
    }

    [Fact]
    public void DuplicateAcrossPartials_ReportsUomg002Once()
    {
        var result = GeneratorHarness.RunFiles(
            ("A.cs", """
                using UnitOfMeasure;

                namespace Demo;

                [Unit("Seconds")]
                public static partial class Units {}
                """),
            ("B.cs", """
                using UnitOfMeasure;

                namespace Demo;

                [Unit("Seconds")]
                public static partial class Units {}
                """));

        var diagnostic = Assert.Single(result.GeneratorDiagnostics);
        Assert.Equal("UOMG002", diagnostic.Id);
        Assert.Contains("Seconds", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    private static List<string> GeneratedHints(GeneratorResult result) =>
        result.Driver.GetRunResult().Results.Single().GeneratedSources
            .Select(s => s.HintName)
            .ToList();
}
