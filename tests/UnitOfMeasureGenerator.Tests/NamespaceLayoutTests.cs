namespace UnitOfMeasureGenerator.Tests;

public class NamespaceLayoutTests
{
    [Fact]
    public void GlobalNamespaceSet_CompilesAndUsesClassOnlyHintNames()
    {
        var source = """
            using UnitOfMeasure;

            [Unit("Seconds", Symbol = "s")]
            public static partial class Units
            {
            }
            """;
        var program = """
            public static class Program
            {
                public static object Main() => new Seconds(3).ToString();
            }
            """;

        var result = GeneratorHarness.Run(source, program);

        result.AssertNoCompileErrors();
        Assert.Equal(
            Sorted("Units.Seconds.g.cs", "Units.SecondsJsonConverter.g.cs"),
            UnitHintNames(result));
        Assert.Equal("3 s", GeneratorHarness.Execute(result, "Program", "Main"));
    }

    [Fact]
    public void DeeplyNestedNamespace_Compiles()
    {
        var source = """
            using UnitOfMeasure;

            namespace A.B.C;

            [Unit("Seconds", Symbol = "s")]
            [Unit("Milliseconds", Symbol = "ms", Of = typeof(Seconds), Scale = 0.001)]
            public static partial class Units
            {
            }
            """;
        var program = """
            namespace A.B.C;

            public static class Program
            {
                public static object Main() => new Milliseconds(1500).ToString();
            }
            """;

        var result = GeneratorHarness.Run(source, program);

        result.AssertNoCompileErrors();
        Assert.Equal(
            Sorted(
                "A.B.C.Units.Seconds.g.cs",
                "A.B.C.Units.SecondsJsonConverter.g.cs",
                "A.B.C.Units.Milliseconds.g.cs",
                "A.B.C.Units.MillisecondsJsonConverter.g.cs"
            ),
            UnitHintNames(result));
        Assert.Equal("1500 ms", GeneratorHarness.Execute(result, "A.B.C.Program", "Main"));
    }

    [Fact]
    public void BlockScopedNamespace_Compiles()
    {
        var source = """
            using UnitOfMeasure;

            namespace Demo
            {
                [Unit("Seconds", Symbol = "s")]
                public static partial class Units
                {
                }

                public static class Program
                {
                    public static object Main() => new Seconds(2).ToString();
                }
            }
            """;

        var result = GeneratorHarness.Run(source);

        result.AssertNoCompileErrors();
        Assert.Equal(
            Sorted("Demo.Units.Seconds.g.cs", "Demo.Units.SecondsJsonConverter.g.cs"),
            UnitHintNames(result));
        Assert.Equal("2 s", GeneratorHarness.Execute(result, "Demo.Program", "Main"));
    }

    [Fact]
    public void NestedClassSet_Compiles()
    {
        var source = """
            using UnitOfMeasure;

            namespace Demo;

            public static class Outer
            {
                [Unit("Seconds", Symbol = "s")]
                [Unit("Hertz", Symbol = "Hz")]
                public static partial class Units
                {
                }
            }
            """;
        var program = """
            namespace Demo;

            public static class Program
            {
                public static object Main() => new Seconds(4).ToString() + "|" + new Hertz(5).ToString();
            }
            """;

        var result = GeneratorHarness.Run(source, program);

        result.AssertNoCompileErrors();
        Assert.Equal(
            Sorted(
                "Demo.Units.Seconds.g.cs",
                "Demo.Units.SecondsJsonConverter.g.cs",
                "Demo.Units.Hertz.g.cs",
                "Demo.Units.HertzJsonConverter.g.cs"
            ),
            UnitHintNames(result));
        Assert.Equal("4 s|5 Hz", GeneratorHarness.Execute(result, "Demo.Program", "Main"));
    }

    [Fact]
    public void SameUnitNameInDifferentNamespaces_Compiles()
    {
        var source = """
            using UnitOfMeasure;

            namespace Audio
            {
                [Unit("Seconds", Symbol = "s")]
                public static partial class Units
                {
                }
            }

            namespace Video
            {
                [Unit("Seconds", Symbol = "sec")]
                public static partial class Units
                {
                }
            }
            """;
        var program = """
            public static class Program
            {
                public static object Main() =>
                    new Audio.Seconds(1).ToString() + "|" + new Video.Seconds(2).ToString();
            }
            """;

        var result = GeneratorHarness.Run(source, program);

        result.AssertNoCompileErrors();
        Assert.Equal(
            Sorted(
                "Audio.Units.Seconds.g.cs",
                "Audio.Units.SecondsJsonConverter.g.cs",
                "Video.Units.Seconds.g.cs",
                "Video.Units.SecondsJsonConverter.g.cs"
            ),
            UnitHintNames(result));
        Assert.Equal("1 s|2 sec", GeneratorHarness.Execute(result, "Program", "Main"));
    }

    [Fact(Skip = "known: cross-set duplicate reports CS0101")]
    public void SameUnitNameInSameNamespaceAcrossSets_ReportsUomg002()
    {
        var source = """
            using UnitOfMeasure;

            namespace Demo;

            [Unit("Seconds", Symbol = "s")]
            public static partial class Audio
            {
            }

            [Unit("Seconds", Symbol = "sec")]
            public static partial class Video
            {
            }
            """;

        var result = GeneratorHarness.Run(source);

        Assert.Contains(result.GeneratorDiagnostics, d => d.Id == "UOMG002");
        Assert.Empty(result.CompileErrors.Where(d => d.Id == "CS0101"));
    }

    private static List<string> Sorted(params string[] names) => names.OrderBy(n => n, StringComparer.Ordinal).ToList();

    private static List<string> UnitHintNames(GeneratorResult result) =>
        result.Driver.GetRunResult().Results.Single().GeneratedSources
            .Select(s => s.HintName)
            .Where(h => h != AttributeSource.HintName && h != AttributeSource.EmbeddedHintName)
            .OrderBy(h => h, StringComparer.Ordinal)
            .ToList();
}
