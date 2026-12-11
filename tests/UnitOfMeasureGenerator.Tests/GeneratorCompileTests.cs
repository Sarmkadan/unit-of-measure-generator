using System.Globalization;
using System.Reflection;
using System.Runtime.Loader;
using System.Text.RegularExpressions;
using Microsoft.CodeAnalysis;

namespace UnitOfMeasureGenerator.Tests;

public class GeneratorCompileTests
{
    private static object? Run(string body, string extraSource = TestSources.Audio)
    {
        var program = $$"""
            using System;
            using System.Globalization;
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

    private static GeneratorResult CompileWith(string body) =>
        GeneratorHarness.Run(TestSources.Audio, $$"""
            namespace Demo;
            public static class Program
            {
                public static void Main()
                {
                    {{body}}
                }
            }
            """);

    [Fact]
    public void AudioSet_CompilesWithoutDiagnostics()
    {
        var result = GeneratorHarness.Run(TestSources.Audio);

        result.AssertNoCompileErrors();
        Assert.Empty(result.GeneratorDiagnostics);
    }

    [Fact]
    public void DerivedProduct_ComputesSamples()
    {
        var value = Run("""
            Samples samples = new Hertz(48000) * new Seconds(0.5);
            Hertz rate = samples / new Seconds(2);
            Seconds duration = samples / new Hertz(24000);
            return samples.Value + "|" + rate.Value + "|" + duration.Value;
            """);

        Assert.Equal("24000|12000|1", value);
    }

    [Fact]
    public void AliasDeclaredFirst_ProductStillReturnsDerivedUnit()
    {
        const string source = """
            using UnitOfMeasure;

            namespace Demo;

            [Unit("Seconds", Symbol = "s")]
            [Unit("Hertz", Symbol = "Hz")]
            [Unit("Frames", Symbol = "frames", Of = typeof(Samples), Integer = true, Alias = true)]
            [DerivedUnit("Samples", typeof(Hertz), "*", typeof(Seconds), Symbol = "smp")]
            public static partial class Audio
            {
            }
            """;

        var value = Run("""
            var x = new Hertz(3) * new Seconds(0.5);
            return x.GetType().Name + "|" + x.Value.ToString(CultureInfo.InvariantCulture);
            """, source);

        Assert.Equal("Samples|1.5", value);
    }

    [Fact]
    public void ScaleConversions_AreExactInBothDirections()
    {
        var value = Run("""
            var s = new Milliseconds(250).ToSeconds();
            var ms = (Milliseconds)new Seconds(1.5);
            var hz = new Kilohertz(44.1).ToHertz();
            return s.Value.ToString(CultureInfo.InvariantCulture) + "|" + ms.Value.ToString(CultureInfo.InvariantCulture) + "|" + hz.Value.ToString(CultureInfo.InvariantCulture);
            """);

        Assert.Equal("0.25|1500|44100", value);
    }

    [Fact]
    public void DecimalScales_ConvertExactly()
    {
        const string source = """
            using UnitOfMeasure;

            namespace Demo;

            [Unit("Seconds", Symbol = "s")]
            [Unit("Milliseconds", Symbol = "ms", Of = typeof(Seconds), Scale = 0.001)]
            [Unit("Microseconds", Symbol = "us", Of = typeof(Seconds), Scale = 1e-6)]
            [Unit("Nanoseconds", Symbol = "ns", Of = typeof(Seconds), Scale = 1e-9)]
            public static partial class Time
            {
            }
            """;

        var value = Run("""
            return new Seconds(1).ToNanoseconds().Value == 1000000000d
                && new Milliseconds(1).ToMicroseconds().Value == 1000d
                && new Microseconds(1500).ToSeconds().Value == 0.0015
                && new Nanoseconds(250).ToMicroseconds().Value == 0.25;
            """, source);

        Assert.Equal(true, value);
    }

    [Fact]
    public void AddingDifferentDimensions_DoesNotCompile()
    {
        var result = CompileWith("var x = new Seconds(1) + new Hertz(1);");

        Assert.Contains(result.CompileErrors, d => d.Id == "CS0019");
    }

    [Fact]
    public void AddingScaledUnitsWithoutConversion_DoesNotCompile()
    {
        var result = CompileWith("var x = new Seconds(1) + new Milliseconds(1);");

        Assert.Contains(result.CompileErrors, d => d.Id == "CS0019");
    }

    [Fact]
    public void LogarithmicUnit_HasNoLinearAddition()
    {
        var result = CompileWith("var x = new Decibels(-6) + new Decibels(-6);");

        Assert.Contains(result.CompileErrors, d => d.Id == "CS0019");
    }

    [Fact]
    public void LogarithmicUnit_ConvertsToAndFromLinear()
    {
        var value = Run("""
            var level = Decibels.FromLinear(0.5);
            var gained = level + 6.0;
            return Math.Round(level.Value, 3).ToString(CultureInfo.InvariantCulture) + "|" + Math.Round(gained.ToLinear(), 3).ToString(CultureInfo.InvariantCulture) + "|" + (gained - level).ToString(CultureInfo.InvariantCulture);
            """);

        Assert.Equal("-6.021|0.998|6", value);
    }

    [Fact]
    public void ParseAndFormat_RoundTrip()
    {
        var value = Run("""
            var hz = Hertz.Parse("  44100 Hz ");
            var bare = Hertz.Parse("12.5", null);
            var ok = Seconds.TryParse("5 ms", null, out _);
            Span<char> buffer = stackalloc char[32];
            hz.TryFormat(buffer, out var written, "N0", CultureInfo.InvariantCulture);
            return hz.Value + "|" + bare.ToString() + "|" + ok + "|" + buffer.Slice(0, written).ToString();
            """);

        Assert.Equal("44100|12.5 Hz|False|44,100 Hz", value);
    }

    [Fact]
    public void Parse_AcceptsOnlyItsOwnSymbol()
    {
        var value = Run("""
            var seconds = Seconds.TryParse("5 ms", null, out _);
            var milliseconds = Milliseconds.TryParse("5 ms", null, out var parsed);
            return seconds + "|" + milliseconds + "|" + parsed.Value;
            """);

        Assert.Equal("False|True|5", value);
    }

    [Fact]
    public void Json_RoundTripsAsNumberAndAcceptsStrings()
    {
        var value = Run("""
            var json = System.Text.Json.JsonSerializer.Serialize(new Hertz(440));
            var back = System.Text.Json.JsonSerializer.Deserialize<Hertz>(json);
            var fromString = System.Text.Json.JsonSerializer.Deserialize<Hertz>("\"1000 Hz\"");
            return json + "|" + back.Value + "|" + fromString.Value;
            """);

        Assert.Equal("440|440|1000", value);
    }

    [Fact]
    public void GenericMath_WorksThroughInterfaces()
    {
        var program = """
            using System.Numerics;
            namespace Demo;
            public static class Program
            {
                private static T Sum<T>(T[] items) where T : IAdditionOperators<T, T, T>, IAdditiveIdentity<T, T>
                {
                    var total = T.AdditiveIdentity;
                    foreach (var item in items) { total += item; }
                    return total;
                }

                public static object Main() => Sum(new[] { new Seconds(1), new Seconds(2.5) }).Value;
            }
            """;

        var value = GeneratorHarness.Execute(GeneratorHarness.Run(TestSources.Audio, program), "Demo.Program", "Main");

        Assert.Equal(3.5, value);
    }

    [Fact]
    public void IntegerStorage_ConvertsWithIntegerMath()
    {
        var value = Run("""
            var bytes = new Kibibytes(3).ToBytes();
            var kib = new Bytes(4095).ToKibibytes();
            return bytes.Value + "|" + kib.Value + "|" + bytes.Value.GetType().Name;
            """, TestSources.Storage);

        Assert.Equal("3072|3|Int64", value);
    }

    [Fact]
    public void DoubleToInteger_ThrowsOverflowForNaNAndOutOfRangeValues()
    {
        var value = Run("""
            static string Probe(Func<long> convert)
            {
                try { return convert().ToString(CultureInfo.InvariantCulture); }
                catch (OverflowException) { return "overflow"; }
            }

            return Probe(() => new Seconds(double.NaN).ToMilliseconds().Value) + "|"
                + Probe(() => new Seconds(double.PositiveInfinity).ToMilliseconds().Value) + "|"
                + Probe(() => new Seconds(1e16).ToMilliseconds().Value) + "|"
                + Probe(() => new Seconds(1e15).ToMilliseconds().Value) + "|"
                + Probe(() => new Seconds(-9e15).ToMilliseconds().Value);
            """, TestSources.Milliseconds);

        Assert.Equal("overflow|overflow|overflow|1000000000000000000|-9000000000000000000", value);
    }

    [Fact]
    public void DuplicateDimension_ReportsUomg006AndDoesNotCollide()
    {
        var result = GeneratorHarness.Run(TestSources.DuplicateDimension);

        var diagnostic = Assert.Single(result.GeneratorDiagnostics);
        Assert.Equal("UOMG006", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Warning, diagnostic.Severity);
        Assert.DoesNotContain(result.CompileErrors, d => d.Id is "CS0111" or "CS0034");
        Assert.Empty(result.CompileErrors);
    }

    [Fact]
    public void Alias_ConvertsImplicitlyIntoCanonicalUnit()
    {
        var value = GeneratorHarness.Execute(
            GeneratorHarness.Run(TestSources.Alias, """
                namespace Demo;
                public static class Program
                {
                    public static object Main()
                    {
                        Work work = new Work(5);
                        Energy energy = work;
                        Work back = (Work)energy;
                        return energy.Value + "|" + back.Value;
                    }
                }
                """),
            "Demo.Program",
            "Main");

        Assert.Equal("5|5", value);
    }

    [Fact]
    public void Alias_MixedOperandsResolveWithoutAmbiguity()
    {
        var value = GeneratorHarness.Execute(
            GeneratorHarness.Run(TestSources.Alias, """
                namespace Demo;
                public static class Program
                {
                    public static object Main()
                    {
                        var left = (new Energy(2) + new Work(3)).Value;
                        var right = (new Work(3) + new Energy(2)).Value;
                        return left + "|" + right;
                    }
                }
                """),
            "Demo.Program",
            "Main");

        Assert.Equal("5|5", value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("5")]
    [InlineData("+Hz")]
    [InlineData("-Hz")]
    [InlineData(".Hz")]
    [InlineData(",Hz")]
    [InlineData("e")]
    [InlineData("E")]
    [InlineData("E3")]
    [InlineData("e-3")]
    public void InvalidSymbol_ReportsUomg007(string symbol)
    {
        var result = GeneratorHarness.Run($$"""
            using UnitOfMeasure;

            namespace Demo;

            [Unit("Things", Symbol = "{{symbol}}")]
            public static partial class Units
            {
            }
            """);

        var diagnostic = Assert.Single(result.GeneratorDiagnostics);
        Assert.Equal("UOMG007", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
    }

    [Fact]
    public void DuplicateSymbolInSameDimension_ReportsUomg008()
    {
        var result = GeneratorHarness.Run("""
            using UnitOfMeasure;

            namespace Demo;

            [Unit("Seconds", Symbol = "s")]
            [Unit("Milliseconds", Symbol = "s", Of = typeof(Seconds), Scale = 0.001)]
            public static partial class Units
            {
            }
            """);

        var diagnostic = Assert.Single(result.GeneratorDiagnostics);
        Assert.Equal("UOMG008", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        var message = diagnostic.GetMessage(CultureInfo.InvariantCulture);
        Assert.Contains("'Milliseconds'", message, StringComparison.Ordinal);
        Assert.Contains("'Seconds'", message, StringComparison.Ordinal);
    }

    [Fact]
    public void SameSymbolInDifferentDimensions_IsAllowed()
    {
        var result = GeneratorHarness.Run("""
            using UnitOfMeasure;

            namespace Demo;

            [Unit("Seconds", Symbol = "u")]
            [Unit("Meters", Symbol = "u")]
            public static partial class Units
            {
            }
            """);

        Assert.Empty(result.GeneratorDiagnostics);
        Assert.Empty(result.CompileErrors);
    }

    [Fact]
    public void NonStaticClass_ReportsUomg005()
    {
        var result = GeneratorHarness.Run("""
            using UnitOfMeasure;
            [Unit("Meters")]
            public partial class Units { }
            """);

        Assert.Contains(result.GeneratorDiagnostics, d => d.Id == "UOMG005");
    }

    [Fact]
    public void UnknownTypeOfReference_ReportsUomg001AtAttribute()
    {
        var result = GeneratorHarness.Run("""
            using UnitOfMeasure;
            [Unit("Milliseconds", Of = typeof(Seconds), Scale = 0.001)]
            public static partial class Units { }
            """);

        var diagnostic = Assert.Single(result.GeneratorDiagnostics);
        Assert.Equal("UOMG001", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        Assert.Contains("Seconds", diagnostic.GetMessage(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Fact]
    public void UnrelatedEdit_ReusesCachedModel()
    {
        var compilation = GeneratorHarness.CreateCompilation(TestSources.Audio, "namespace Demo; public class Other { }");
        var driver = GeneratorHarness.CreateDriver().RunGenerators(compilation);

        var edited = compilation.ReplaceSyntaxTree(
            compilation.SyntaxTrees.Last(),
            Microsoft.CodeAnalysis.CSharp.CSharpSyntaxTree.ParseText("namespace Demo; public class Other { public int X; }", GeneratorHarness.ParseOptions));
        var result = driver.RunGenerators(edited).GetRunResult().Results.Single();

        var outputs = result.TrackedOutputSteps.SelectMany(s => s.Value).SelectMany(s => s.Outputs);
        Assert.All(outputs, o => Assert.True(
            o.Reason is IncrementalStepRunReason.Cached or IncrementalStepRunReason.Unchanged,
            $"Unexpected reason {o.Reason}"));
    }

    [Fact]
    public void HugeScaleChain_DoesNotCrashGenerator()
    {
        var result = GeneratorHarness.Run("""
            using UnitOfMeasure;

            namespace Demo;

            [Unit("A")]
            [Unit("B", Of = typeof(A), Scale = 1e200)]
            [Unit("C", Of = typeof(B), Scale = 1e200)]
            public static partial class Units
            {
            }
            """);

        Assert.Contains(result.GeneratorDiagnostics, d => d.Id == "UOMG004");
        Assert.DoesNotContain(result.GeneratorDiagnostics, d => d.Id == "CS8785");
        Assert.Contains(result.Driver.GetRunResult().Results.Single().GeneratedSources, s => s.HintName.EndsWith(".A.g.cs", StringComparison.Ordinal));
    }

    [Fact]
    public void ReservedUnitName_ReportsOnlyUomg004_AndGeneratedCodeCompiles()
    {
        var result = GeneratorHarness.Run("""
            using UnitOfMeasure;

            namespace Demo;

            [Unit("Value", Symbol = "v")]
            [Unit("Seconds", Symbol = "s")]
            public static partial class Units
            {
            }
            """);

        var diagnostic = Assert.Single(result.GeneratorDiagnostics);
        Assert.Equal("UOMG004", diagnostic.Id);
        Assert.Empty(result.CompileErrors);
    }

    [Fact]
    public void InternalSet_EmitsInternalStructsAndCompiles()
    {
        var result = GeneratorHarness.Run("""
            using UnitOfMeasure;

            namespace Demo;

            [Unit("Seconds", Symbol = "s")]
            [Unit("Milliseconds", Symbol = "ms", Of = typeof(Seconds), Scale = 0.001)]
            [Unit("Hertz", Symbol = "Hz")]
            [DerivedUnit("Samples", typeof(Hertz), "*", typeof(Seconds))]
            internal static partial class Units
            {
            }

            public class Holder
            {
                internal Seconds S;
            }
            """);

        result.AssertNoCompileErrors();
        Assert.Empty(result.GeneratorDiagnostics);
        using var loaded = LoadOutput(result);
        Assert.False(loaded.Assembly.GetType("Demo.Seconds", throwOnError: true)!.IsPublic);
        Assert.False(loaded.Assembly.GetType("Demo.SecondsJsonConverter", throwOnError: true)!.IsPublic);
    }

    [Fact]
    public void PublicSet_EmitsPublicStructs()
    {
        var result = GeneratorHarness.Run(TestSources.Audio);

        result.AssertNoCompileErrors();
        using var loaded = LoadOutput(result);
        Assert.True(loaded.Assembly.GetType("Demo.Seconds", throwOnError: true)!.IsPublic);
        Assert.True(loaded.Assembly.GetType("Demo.SecondsJsonConverter", throwOnError: true)!.IsPublic);
    }

    [Fact]
    public void GeneratedCodeAttribute_VersionMatchesAssembly()
    {
        var result = GeneratorHarness.Run(TestSources.Audio);
        var version = typeof(UnitGenerator).Assembly.GetName().Version!;
        var expected = $"{version.Major}.{version.Minor}.{version.Build}";

        foreach (var hint in new[] { "Demo.Units.Seconds.g.cs", "Demo.Units.SecondsJsonConverter.g.cs" })
        {
            var match = Regex.Match(result.GeneratedSource(hint), @"GeneratedCode\(""UnitOfMeasureGenerator"", ""([^""]+)""\)");
            Assert.True(match.Success, hint);
            Assert.Equal(expected, match.Groups[1].Value);
        }
    }

    /// <summary>Loads the compiled output in a collectible context so the test can inspect the emitted types.</summary>
    private static LoadedOutput LoadOutput(GeneratorResult result)
    {
        var stream = new MemoryStream();
        var emit = result.Output.Emit(stream);
        Assert.True(emit.Success, string.Join(Environment.NewLine, emit.Diagnostics));
        stream.Position = 0;
        var context = new AssemblyLoadContext("uom-test-load", isCollectible: true);
        return new LoadedOutput(context, context.LoadFromStream(stream));
    }

    private sealed record LoadedOutput(AssemblyLoadContext Context, Assembly Assembly) : IDisposable
    {
        public void Dispose() => Context.Unload();
    }
}
