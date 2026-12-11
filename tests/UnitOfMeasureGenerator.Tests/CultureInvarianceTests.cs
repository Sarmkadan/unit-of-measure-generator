using System.Globalization;

namespace UnitOfMeasureGenerator.Tests;

[CollectionDefinition(CultureMutatingCollection, DisableParallelization = true)]
public static class CultureMutatingCollectionDefinition
{
    public const string CultureMutatingCollection = "CultureMutating";
}

/// <summary>Generated source must not depend on the thread culture of the machine that builds it.</summary>
[Collection(CultureMutatingCollectionDefinition.CultureMutatingCollection)]
public class CultureInvarianceTests
{
    private const string Source = """
        using UnitOfMeasure;

        namespace Demo;

        [Unit("Seconds")]
        [Unit("Milliseconds", Symbol = "ms", Of = typeof(Seconds), Scale = 0.001)]
        [Unit("Meters")]
        [Unit("Inches", Of = typeof(Meters), Scale = 0.0254)]
        [Unit("Level", Symbol = "lv", Logarithmic = true, LogFactor = 2.5)]
        [DerivedUnit("Velocity", typeof(Meters), "/", typeof(Seconds))]
        public static partial class Units
        {
        }
        """;

    [Theory]
    [InlineData("de-DE")]
    [InlineData("fr-FR")]
    [InlineData("tr-TR")]
    [InlineData("ar-SA")]
    [InlineData("fa-IR")]
    public void GeneratedText_IsIdenticalAcrossCultures(string cultureName)
    {
        var expected = GenerateUnder(CultureInfo.InvariantCulture.Name);
        var actual = GenerateUnder(cultureName);

        Assert.Equal(expected.Keys.Order(), actual.Keys.Order());
        foreach (var (hintName, text) in expected)
        {
            Assert.Equal(text, actual[hintName]);
        }
    }

    [Fact]
    public void LogFactorDocComment_UsesInvariantDecimalPoint()
    {
        var sources = GenerateUnder("de-DE");

        var level = Assert.Single(sources, pair => pair.Key.EndsWith("Level.g.cs", StringComparison.Ordinal)).Value;
        Assert.Contains("10^(Value / 2.5)", level, StringComparison.Ordinal);
        Assert.DoesNotContain("2,5", level, StringComparison.Ordinal);
    }

    private static Dictionary<string, string> GenerateUnder(string cultureName)
    {
        var originalCulture = CultureInfo.CurrentCulture;
        var originalUICulture = CultureInfo.CurrentUICulture;
        try
        {
            var culture = CultureInfo.GetCultureInfo(cultureName);
            CultureInfo.CurrentCulture = culture;
            CultureInfo.CurrentUICulture = culture;

            var result = GeneratorHarness.Run(Source);
            result.AssertNoCompileErrors();
            return result.Driver.GetRunResult().Results.Single().GeneratedSources
                .ToDictionary(s => s.HintName, s => s.SourceText.ToString(), StringComparer.Ordinal);
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
            CultureInfo.CurrentUICulture = originalUICulture;
        }
    }
}
