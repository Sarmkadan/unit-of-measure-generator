using System.Globalization;

namespace UnitOfMeasureGenerator.Tests;

public class UnitOptionValidationTests
{
    [Fact]
    public void IntegerLogarithmic_ReportsUomg004()
    {
        var result = RunUnits("""[Unit("Level", Logarithmic = true, Integer = true)]""");

        var diagnostic = Assert.Single(result.GeneratorDiagnostics);
        Assert.Equal("UOMG004", diagnostic.Id);
        Assert.Contains("integer storage", diagnostic.GetMessage(CultureInfo.InvariantCulture));
        Assert.DoesNotContain(result.CompileErrors, d => d.Location.SourceTree?.FilePath != "Input.cs");
    }

    [Fact]
    public void InfiniteLogFactor_ReportsUomg004_NotCs8785()
    {
        var result = RunUnits("""[Unit("Level", Logarithmic = true, LogFactor = double.PositiveInfinity)]""");

        var diagnostic = Assert.Single(result.GeneratorDiagnostics);
        Assert.Equal("UOMG004", diagnostic.Id);
        Assert.DoesNotContain(result.Output.GetDiagnostics(), d => d.Id == "CS8785");
        Assert.DoesNotContain(result.GeneratorDiagnostics, d => d.Id == "CS8785");
    }

    [Theory]
    [InlineData("1000u", 1000d)]
    [InlineData("(short)1000", 1000d)]
    [InlineData("(byte)10", 10d)]
    [InlineData("1000UL", 1000d)]
    public void UnsignedScaleConstant_IsAccepted(string scale, double expected)
    {
        var attributes = $"""
            [Unit("Hertz", Symbol = "Hz")]
            [Unit("Kilohertz", Of = typeof(Hertz), Scale = {scale})]
            """;
        var program = """
            namespace Demo;

            public static class Program
            {
                public static object Main() => new Kilohertz(1).ToHertz().Value;
            }
            """;

        var result = RunUnits(attributes, program);

        Assert.Empty(result.GeneratorDiagnostics);
        result.AssertNoCompileErrors();
        Assert.Equal(expected, Assert.IsType<double>(GeneratorHarness.Execute(result, "Demo.Program", "Main")));
    }

    [Fact]
    public void ScaleWithoutOf_ReportsUomg004()
    {
        var result = RunUnits("""[Unit("Kilohertz", Scale = 1000)]""");

        var diagnostic = Assert.Single(result.GeneratorDiagnostics);
        Assert.Equal("UOMG004", diagnostic.Id);
        Assert.Contains("Scale requires Of = typeof(...)", diagnostic.GetMessage(CultureInfo.InvariantCulture));
    }

    [Fact]
    public void ScaleOfOneWithoutOf_IsAccepted()
    {
        var result = RunUnits("""[Unit("Seconds", Scale = 1)]""");

        Assert.Empty(result.GeneratorDiagnostics);
        result.AssertNoCompileErrors();
    }

    [Fact]
    public void LogFactorWithoutLogarithmic_ReportsUomg004()
    {
        var result = RunUnits("""[Unit("Level", LogFactor = 10)]""");

        var diagnostic = Assert.Single(result.GeneratorDiagnostics);
        Assert.Equal("UOMG004", diagnostic.Id);
        Assert.Contains("LogFactor requires Logarithmic = true", diagnostic.GetMessage(CultureInfo.InvariantCulture));
    }

    private static GeneratorResult RunUnits(string attributes, string? program = null)
    {
        var units = $$"""
            using UnitOfMeasure;

            namespace Demo;

            {{attributes}}
            public static partial class U
            {
            }
            """;

        return program is null
            ? GeneratorHarness.Run(units)
            : GeneratorHarness.Run(units, program);
    }
}
