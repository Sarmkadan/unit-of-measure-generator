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
