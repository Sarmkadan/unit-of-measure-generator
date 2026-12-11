using System.Collections.Immutable;
using Microsoft.CodeAnalysis;

namespace UnitOfMeasureGenerator.Tests;

public class AnalyzerTests
{
    private static string Code(string body) => $$"""
        namespace Demo;
        public static class Usage
        {
            public static void Run(Hertz hz, Seconds s, Milliseconds ms, Decibels a, Decibels b, double raw)
            {
                {{body}}
            }
        }
        """;

    private static async Task<string[]> Ids(string body) =>
        (await GeneratorHarness.AnalyzeAsync(TestSources.Audio, Code(body))).Select(d => d.Id).ToArray();

    [Fact]
    public async Task ValuePassedIntoOtherUnit_ReportsUom001()
    {
        Assert.Equal(new[] { "UOM001", "UOM001" }, await Ids("var x = new Seconds(hz.Value); var y = Milliseconds.From(s.Value);"));
    }

    [Fact]
    public async Task WithExpressionAcrossUnits_ReportsUom001()
    {
        Assert.Equal(new[] { "UOM001" }, await Ids("var t = s with { Value = hz.Value };"));
    }

    [Fact]
    public async Task ObjectInitializerAcrossUnits_ReportsUom001()
    {
        Assert.Equal(new[] { "UOM001" }, await Ids("var t = new Seconds { Value = ms.Value };"));
    }

    [Fact]
    public async Task WithExpressionSameUnit_IsClean()
    {
        Assert.Empty(await Ids("var t = s with { Value = s.Value * 2 };"));
    }

    [Fact]
    public async Task NonWrappingMethodOnQuantity_IsClean()
    {
        Assert.Empty(await Ids("var l = Decibels.FromLinear(hz.Value);"));
    }

    [Fact]
    public async Task UserPartialFactory_IsClean()
    {
        const string partial = """
            namespace Demo;
            public readonly partial record struct Seconds
            {
                public static Seconds FromCount(double count, double rate) => new(count / rate);
            }
            """;

        var diagnostics = await GeneratorHarness.AnalyzeAsync(TestSources.Audio, partial, Code("var t = Seconds.FromCount(hz.Value, 2);"));

        Assert.Empty(diagnostics);
    }

    [Fact]
    public async Task ComparingDifferentUnits_ReportsUom002()
    {
        var diagnostics = await GeneratorHarness.AnalyzeAsync(TestSources.Audio, Code("var x = hz.Value > s.Value;"));

        var diagnostic = Assert.Single(diagnostics);
        Assert.Equal("UOM002", diagnostic.Id);
        Assert.Contains("Hertz vs Seconds", diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    [Fact]
    public async Task AddingDifferentUnitValues_ReportsUom003()
    {
        Assert.Equal(new[] { "UOM003" }, await Ids("var total = s.Value + ms.Value;"));
    }

    [Fact]
    public async Task AddingDecibelValues_ReportsUom004()
    {
        Assert.Equal(new[] { "UOM004", "UOM004" }, await Ids("var sum = a.Value + b.Value; var mixed = a.Value - s.Value;"));
    }

    [Fact]
    public async Task SameUnitAndRawDoubleUsage_IsClean()
    {
        Assert.Empty(await Ids("""
            var sum = s.Value + s.Value;
            var cmp = hz.Value < raw;
            var scaled = new Seconds(s.Value * 2);
            var fromRaw = new Hertz(raw);
            var gain = a - b;
            var linear = a.ToLinear() + b.ToLinear();
            """));
    }

    /// <summary>Diagnostic id and the exact source text it is anchored to, in report order.</summary>
    private static (string Id, string Text)[] Summarize(ImmutableArray<Diagnostic> diagnostics) =>
        diagnostics.Select(d => (d.Id, d.Location.SourceTree!.GetText().ToString(d.Location.SourceSpan))).ToArray();

    private static async Task<(string Id, string Text)[]> Spans(string body) =>
        Summarize(await GeneratorHarness.AnalyzeAsync(TestSources.Audio, Code(body)));

    [Fact]
    public async Task ExplicitCastOfValue_IsTreatedAsRawValue()
    {
        Assert.Equal(
            new[] { ("UOM001", "(double)hz.Value"), ("UOM002", "(double)hz.Value > s.Value") },
            await Spans("var x = new Seconds((double)hz.Value); var c = (double)hz.Value > s.Value;"));
    }

    [Fact]
    public async Task ParenthesisedValue_IsTreatedAsRawValue()
    {
        Assert.Equal(
            new[] { ("UOM001", "hz.Value"), ("UOM002", "(hz.Value) > (s.Value)"), ("UOM003", "(s.Value) + (ms.Value)") },
            await Spans("var x = new Seconds((hz.Value)); var c = (hz.Value) > (s.Value); var t = (s.Value) + (ms.Value);"));
    }

    [Fact]
    public async Task NullableQuantityConditionalAccess_IsTreatedAsRawValue()
    {
        Assert.Equal(
            new[] { ("UOM002", "nh?.Value > s.Value"), ("UOM003", "nh?.Value + ms.Value") },
            await Spans("Hertz? nh = hz; var c = nh?.Value > s.Value; var t = nh?.Value + ms.Value;"));
    }

    [Fact]
    public async Task NullableQuantityWithoutValueAccess_IsClean()
    {
        Assert.Empty(await Spans("Hertz? nh = hz; var h = nh ?? hz; var t = nh.Value.Value > 0;"));
    }

    [Fact]
    public async Task ComparisonInsideLambda_IsReported()
    {
        Assert.Equal(
            new[] { ("UOM002", "hz.Value > s.Value"), ("UOM003", "s.Value + ms.Value") },
            await Spans("System.Func<bool> cmp = () => hz.Value > s.Value; System.Func<double> sum = () => s.Value + ms.Value;"));
    }

    [Fact]
    public async Task PatternExpressionsOnOneUnit_AreClean()
    {
        Assert.Empty(await Spans("var p = hz.Value is > 5; var q = s.Value is > 0 and < 10; var r = hz is { Value: > 5 };"));
    }

    [Fact]
    public async Task ComparisonAlongsidePattern_IsReportedWithoutPatternNoise()
    {
        Assert.Equal(
            new[] { ("UOM002", "hz.Value > s.Value") },
            await Spans("var c = (hz.Value is > 5) && hz.Value > s.Value;"));
    }

    /// <summary>
    /// Values are tracked only at the <c>.Value</c> access itself. A raw number copied into a local
    /// (<c>double t = s.Value</c>) loses its unit, so <c>t += ms.Value</c> is deliberately not reported.
    /// Compound assignment to a quantity's <c>Value</c> cannot compile (it is init-only), so there is no such path to analyse.
    /// </summary>
    [Fact]
    public async Task LocalCopyOfValue_IsNotTracked()
    {
        Assert.Empty(await Spans("double t = s.Value; t += ms.Value; var u = t > ms.Value;"));
    }

    [Fact]
    public async Task ReferencedPackQuantities_ReportAcrossUnits()
    {
        const string usage = """
            using UnitOfMeasureGenerator.Packs.Audio;

            namespace Demo;

            public static class Usage
            {
                public static void Run(Hertz hz, Seconds s, DecibelsFullScale level)
                {
                    var x = new Seconds(hz.Value);
                    var t = s.Value + hz.Value;
                    var l = level.Value + s.Value;
                }
            }
            """;

        var diagnostics = await GeneratorHarness.AnalyzeWithReferencesAsync(GeneratorHarness.PacksAudio, usage);

        Assert.Equal(
            new[] { ("UOM001", "hz.Value"), ("UOM003", "s.Value + hz.Value"), ("UOM004", "level.Value + s.Value") },
            Summarize(diagnostics));
    }

    [Fact]
    public async Task GeneratedFile_IsExcludedWhileHandWrittenFileIsReported()
    {
        const string mixing = """
            namespace Demo;
            public static class Mixing
            {
                public static bool Compare(Hertz hz, Seconds s) => hz.Value > s.Value;
            }
            """;

        var generated = await GeneratorHarness.AnalyzeFilesAsync(
            (Path: "Audio.cs", Source: TestSources.Audio),
            (Path: "Mixing.g.cs", Source: "// <auto-generated/>\n" + mixing));
        Assert.Empty(generated);

        var handWritten = await GeneratorHarness.AnalyzeFilesAsync(
            (Path: "Audio.cs", Source: TestSources.Audio),
            (Path: "Mixing.cs", Source: mixing));
        Assert.Equal(new[] { ("UOM002", "hz.Value > s.Value") }, Summarize(handWritten));
    }
}
