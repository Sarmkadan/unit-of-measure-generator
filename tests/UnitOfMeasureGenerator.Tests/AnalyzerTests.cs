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
}
