using System.Reflection;

namespace UnitOfMeasureGenerator.Tests;

/// <summary>
/// Pins the numeric contract of logarithmic units: level-to-ratio conversion, the LogFactor scale (10 for power,
/// 20 by default for amplitude, any positive constant otherwise), gain arithmetic and the members that are omitted.
/// </summary>
public class LogarithmicUnitTests
{
    private const string LogSet = """
        using UnitOfMeasure;

        namespace Demo;

        [Unit("PowerDb", Symbol = "dBm", Logarithmic = true, LogFactor = 10)]
        [Unit("AmpDb", Symbol = "dBV", Logarithmic = true)]
        [Unit("OddDb", Logarithmic = true, LogFactor = 2.5)]
        public static partial class Units
        {
        }
        """;

    private static object? Run(string body, string extraSource = LogSet)
    {
        var program = $$"""
            using System;
            using System.Globalization;
            using System.Linq;
            using System.Reflection;
            namespace Demo;
            public static class Program
            {
                public static object Main()
                {
                    {{body}}
                }
            }
            """;
        return GeneratorHarness.Execute(GeneratorHarness.Run(extraSource, program), "Demo.Program", "Main");
    }

    private static void Near(double expected, double actual, double tolerance) =>
        Assert.True(Math.Abs(expected - actual) <= tolerance, $"Expected {expected} within {tolerance} of {actual}.");

    [Fact]
    public void PowerDb_ToLinear()
    {
        var value = Run("""
            return new[] { new PowerDb(30).ToLinear(), new PowerDb(-10).ToLinear(), PowerDb.FromLinear(1000).Value };
            """);

        var values = (double[])value!;
        Near(1000, values[0], 1e-9);
        Near(0.1, values[1], 1e-9);
        Near(30, values[2], 1e-9);
    }

    [Fact]
    public void AmpDb_ToLinear_Minus6_IsHalfRoughly()
    {
        // 10^(-6 / 20) = 10^-0.3 ≈ 0.5012: the 20 default LogFactor makes -6 dB a near-halving of amplitude.
        var value = Run("""
            return new AmpDb(-6).ToLinear();
            """);

        Near(Math.Pow(10, -0.3), (double)value!, 1e-12);
    }

    [Fact]
    public void FromLinear_ToLinear_RoundTrips()
    {
        // Relative error across 1e-6..1e6 for each factor; the worst case is reported, not asserted per ratio.
        var value = Run("""
            double worst = 0;
            for (var step = 0; step <= 1200; step++)
            {
                var ratio = Math.Pow(10, -6 + step * 0.01);
                worst = Math.Max(worst, Math.Abs(AmpDb.FromLinear(ratio).ToLinear() - ratio) / ratio);
                worst = Math.Max(worst, Math.Abs(PowerDb.FromLinear(ratio).ToLinear() - ratio) / ratio);
                worst = Math.Max(worst, Math.Abs(OddDb.FromLinear(ratio).ToLinear() - ratio) / ratio);
            }
            return worst;
            """);

        Assert.True((double)value! <= 1e-12, $"Worst relative round-trip error was {(double)value!}.");
    }

    [Fact]
    public void FromLinear_ZeroNegativeNaN_Throw()
    {
        // Zero, negative and NaN ratios are rejected with ArgumentOutOfRangeException. +Infinity is deliberately
        // accepted: log10(+Infinity) is +Infinity, so the level is +Infinity and is not clamped or rejected.
        var value = Run("""
            static string Probe(double ratio)
            {
                try
                {
                    return AmpDb.FromLinear(ratio).Value.ToString("R", CultureInfo.InvariantCulture);
                }
                catch (ArgumentOutOfRangeException e) when (e.ParamName == "ratio")
                {
                    return "throw";
                }
            }
            return string.Join("|", Probe(0), Probe(-1), Probe(double.NaN), Probe(double.PositiveInfinity));
            """);

        Assert.Equal("throw|throw|throw|Infinity", value);
    }

    [Fact]
    public void ToLinear_NegativeInfinity_IsZero()
    {
        var value = Run("""
            return new AmpDb(double.NegativeInfinity).ToLinear();
            """);

        Assert.Equal(0d, (double)value!);
    }

    [Fact]
    public void ToLinear_NaN_IsNaN()
    {
        var value = Run("""
            return double.IsNaN(new AmpDb(double.NaN).ToLinear());
            """);

        Assert.True((bool)value!);
    }

    [Fact]
    public void GainArithmetic()
    {
        // level + gain and level - gain stay levels; level - level is a plain double gain.
        var value = Run("""
            return new[] { (new AmpDb(-12) + 6.0).Value, (new AmpDb(-12) - 3.0).Value, new AmpDb(-6) - new AmpDb(-12) };
            """);

        Assert.Equal(new[] { -6d, -15d, 6d }, (double[])value!);
    }

    [Fact]
    public void Comparison_OrdersByLevel()
    {
        var value = Run("""
            var quiet = new AmpDb(-20);
            var loud = new AmpDb(-6);
            return new[]
            {
                quiet < loud,
                quiet > loud,
                quiet <= quiet,
                loud >= quiet,
                quiet.CompareTo(loud) < 0,
                loud.CompareTo(quiet) > 0,
            };
            """);

        Assert.Equal(new[] { true, false, true, true, true, true }, (bool[])value!);
    }

    [Fact]
    public void Logarithmic_OmitsLinearOnlyMembers()
    {
        // Abs, Min, Max and multiplication are meaningless on a level and are not emitted. IMinMaxValue needs only
        // MinValue/MaxValue, so the generic-math surface does not depend on Min/Max.
        var value = Run("""
            var names = new[] { typeof(AmpDb), typeof(PowerDb), typeof(OddDb) }
                .SelectMany(t => t.GetMethods(BindingFlags.Public | BindingFlags.Static)
                    .Where(m => m.Name is "Abs" or "Min" or "Max" or "op_Multiply")
                    .Select(m => t.Name + "." + m.Name))
                .ToArray();
            return names;
            """);

        Assert.Empty((string[])value!);
    }

    [Fact]
    public void Format_UsesSymbol()
    {
        // Without an explicit Symbol the unit name is used, so OddDb formats with its own name.
        var value = Run("""
            return new[] { new PowerDb(3).ToString(), new PowerDb(-2.5).ToString(), new AmpDb(-6).ToString(), new OddDb(2).ToString() };
            """);

        Assert.Equal(new[] { "3 dBm", "-2.5 dBm", "-6 dBV", "2 OddDb" }, (string[])value!);
    }

    [Fact]
    public void OddDb_ToLinearUsesFactor()
    {
        var value = Run("""
            return new[] { new OddDb(-5).ToLinear(), new OddDb(0).ToLinear(), new OddDb(7.5).ToLinear(), OddDb.FromLinear(10).Value };
            """);

        var values = (double[])value!;
        Near(Math.Pow(10, -5 / 2.5), values[0], 1e-9);
        Near(Math.Pow(10, 0 / 2.5), values[1], 1e-9);
        Near(Math.Pow(10, 7.5 / 2.5), values[2], 1e-9);
        Near(2.5, values[3], 1e-9);
    }
}
