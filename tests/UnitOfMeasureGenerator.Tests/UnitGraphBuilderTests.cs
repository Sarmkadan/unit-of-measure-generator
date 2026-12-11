namespace UnitOfMeasureGenerator.Tests;

public class UnitGraphBuilderTests
{
    private static UnitModel Base(string name) =>
        new(name, name, UnitKind.Base, null, 1, false, false, 20, null, null, null, null);

    private static UnitModel Scaled(string name, string of, double scale) =>
        new(name, name, UnitKind.Scaled, of, scale, false, false, 20, null, null, null, null);

    private static UnitModel Derived(string name, string left, string op, string right) =>
        new(name, name, UnitKind.Derived, null, 1, false, false, 20, left, op, right, null);

    private static UnitModel Alias(string name, string of, double scale = 1) =>
        new(name, name, UnitKind.Scaled, of, scale, false, false, 20, null, null, null, null, IsAlias: true);

    [Fact]
    public void ScaledChain_MultipliesScales()
    {
        var graph = UnitGraphBuilder.Build(new[] { Base("Bytes"), Scaled("KiB", "Bytes", 1024), Scaled("MiB", "KiB", 1024) });

        var mib = graph.Units.Single(u => u.Name == "MiB");
        Assert.Equal(1024d * 1024d, mib.Scale);
        Assert.Equal("Bytes", mib.Dimension.ToString());
        Assert.False(mib.IsCanonical);
        Assert.True(graph.Units.Single(u => u.Name == "Bytes").IsCanonical);
    }

    [Fact]
    public void Derived_ResolvesForwardReferencesAndCombinesDimensions()
    {
        var graph = UnitGraphBuilder.Build(new[] { Derived("Rate", "Bytes", "/", "Seconds"), Base("Bytes"), Base("Seconds") });

        Assert.Empty(graph.Diagnostics);
        Assert.Equal("Bytes*Seconds^-1", graph.Units.Single(u => u.Name == "Rate").Dimension.ToString());
    }

    [Fact]
    public void Canonical_PrefersDerivedOverScaledAlias_RegardlessOfOrder()
    {
        var graph = UnitGraphBuilder.Build(new[] { Scaled("Frames", "Samples", 1), Base("Hertz"), Base("Seconds"), Derived("Samples", "Hertz", "*", "Seconds") });

        Assert.True(graph.Units.Single(u => u.Name == "Samples").IsCanonical);
        Assert.False(graph.Units.Single(u => u.Name == "Frames").IsCanonical);
    }

    [Fact]
    public void Canonical_PrefersDerivedOverScaledAlias_WhenAliasIsDeclaredLast()
    {
        var graph = UnitGraphBuilder.Build(new[] { Base("Hertz"), Base("Seconds"), Derived("Samples", "Hertz", "*", "Seconds"), Scaled("Frames", "Samples", 1) });

        Assert.True(graph.Units.Single(u => u.Name == "Samples").IsCanonical);
        Assert.False(graph.Units.Single(u => u.Name == "Frames").IsCanonical);
    }

    [Fact]
    public void Canonical_PrefersDoubleOverIntegerAlias()
    {
        // Both are scale-1 derived units of Hertz*Seconds; a base unit would win on kind, so none is declared.
        var integerUnit = new UnitModel("Frames", "frames", UnitKind.Derived, null, 1, true, false, 20, "Hertz", "*", "Seconds", null);
        var doubleUnit = new UnitModel("Samples", "smp", UnitKind.Derived, null, 1, false, false, 20, "Hertz", "*", "Seconds", null);
        var graph = UnitGraphBuilder.Build(new[] { Base("Hertz"), Base("Seconds"), integerUnit, doubleUnit });

        Assert.True(graph.Units.Single(u => u.Name == "Samples").IsCanonical);
        Assert.False(graph.Units.Single(u => u.Name == "Frames").IsCanonical);
    }

    [Fact]
    public void Derived_FromScaledUnits_IsNotCanonical()
    {
        var graph = UnitGraphBuilder.Build(new[] { Base("S"), Scaled("Ms", "S", 0.001), Base("B"), Derived("BPerMs", "B", "/", "Ms") });

        var unit = graph.Units.Single(u => u.Name == "BPerMs");
        Assert.Equal(1000d, unit.Scale, 9);
        Assert.False(unit.IsCanonical);
    }

    [Fact]
    public void SecondLinearUnitWithSameDimension_ReportsUomg006AndIsNotCanonical()
    {
        var graph = UnitGraphBuilder.Build(new[]
        {
            Base("Bytes"), Base("Seconds"),
            Derived("Throughput", "Bytes", "/", "Seconds"),
            Derived("Rate", "Bytes", "/", "Seconds"),
        });

        var diagnostic = Assert.Single(graph.Diagnostics);
        Assert.Equal("UOMG006", diagnostic.Id);
        Assert.Equal(new[] { "Rate", "Throughput" }, diagnostic.Arguments.ToArray());
        Assert.True(graph.Units.Single(u => u.Name == "Throughput").IsCanonical);
        Assert.False(graph.Units.Single(u => u.Name == "Rate").IsCanonical);
    }

    [Fact]
    public void Alias_DoesNotReportUomg006AndNeverBecomesCanonical()
    {
        var graph = UnitGraphBuilder.Build(new[]
        {
            Alias("Rate", "Throughput"),
            Derived("Throughput", "Bytes", "/", "Seconds"),
            Base("Bytes"), Base("Seconds"),
        });

        Assert.Empty(graph.Diagnostics);
        Assert.False(graph.Units.Single(u => u.Name == "Rate").IsCanonical);
        Assert.True(graph.Units.Single(u => u.Name == "Throughput").IsCanonical);
    }

    [Fact]
    public void Alias_WithScale_ReportsUomg004()
    {
        var graph = UnitGraphBuilder.Build(new[] { Base("Seconds"), Alias("Milliseconds", "Seconds", 0.001) });

        Assert.Equal("UOMG004", Assert.Single(graph.Diagnostics).Id);
    }

    [Fact]
    public void UnknownReference_ReportsUomg001()
    {
        var graph = UnitGraphBuilder.Build(new[] { Scaled("Ms", "Seconds", 0.001) });

        Assert.Empty(graph.Units);
        Assert.Equal("UOMG001", Assert.Single(graph.Diagnostics).Id);
    }

    [Fact]
    public void Duplicate_ReportsUomg002AndKeepsFirst()
    {
        var graph = UnitGraphBuilder.Build(new[] { Base("Seconds"), Base("Seconds") });

        Assert.Single(graph.Units);
        Assert.Equal("UOMG002", Assert.Single(graph.Diagnostics).Id);
    }

    [Fact]
    public void Cycle_ReportsUomg003Once()
    {
        var graph = UnitGraphBuilder.Build(new[] { Scaled("A", "B", 2), Scaled("B", "A", 2) });

        Assert.Empty(graph.Units);
        Assert.Equal("UOMG003", Assert.Single(graph.Diagnostics).Id);
    }

    [Fact]
    public void DimensionlessDerivedUnit_IsRejected()
    {
        var graph = UnitGraphBuilder.Build(new[] { Base("S"), Derived("Ratio", "S", "/", "S") });

        Assert.Equal("UOMG004", Assert.Single(graph.Diagnostics).Id);
    }

    [Fact]
    public void ScaleOverflow_ReportsUomg004AndDropsUnit()
    {
        // 1e200 alone is rejected by the 1e150 bound, so B is dropped and C, which depends on B, is dropped silently.
        var graph = UnitGraphBuilder.Build(new[] { Base("A"), Scaled("B", "A", 1e200), Scaled("C", "B", 1e200) });

        Assert.Equal("UOMG004", Assert.Single(graph.Diagnostics).Id);
        Assert.Equal(new[] { "A" }, graph.Units.Select(u => u.Name).ToArray());
    }

    [Fact]
    public void ScaleUnderflow_ReportsUomg004()
    {
        // 1e-200 alone is rejected by the 1e-150 bound, so B is dropped and C, which depends on B, is dropped silently.
        var graph = UnitGraphBuilder.Build(new[] { Base("A"), Scaled("B", "A", 1e-200), Scaled("C", "B", 1e-200) });

        Assert.Equal("UOMG004", Assert.Single(graph.Diagnostics).Id);
        Assert.Equal(new[] { "A" }, graph.Units.Select(u => u.Name).ToArray());
    }

    [Fact]
    public void DerivedScaleOverflow_ReportsUomg004()
    {
        // 1e140 / 1e-140 = 1e280 is finite, but exceeds the 1e150 bound that keeps pairwise ratios finite.
        var graph = UnitGraphBuilder.Build(new[]
        {
            Base("S"), Base("M"),
            Scaled("Big", "S", 1e140), Scaled("Small", "M", 1e-140),
            Derived("Quotient", "Big", "/", "Small"),
        });

        Assert.Equal("UOMG004", Assert.Single(graph.Diagnostics).Id);
        Assert.DoesNotContain(graph.Units, u => u.Name == "Quotient");
        Assert.Contains(graph.Units, u => u.Name == "Big");
        Assert.Contains(graph.Units, u => u.Name == "Small");
    }

    [Fact]
    public void ReservedName_Value_ReportsUomg004()
    {
        var graph = UnitGraphBuilder.Build(new[] { Base("Value"), Base("Seconds") }, "Units");

        var diagnostic = Assert.Single(graph.Diagnostics);
        Assert.Equal("UOMG004", diagnostic.Id);
        Assert.Equal("Value", diagnostic.Arguments[0]);
        Assert.Contains("reserved", diagnostic.Arguments[1], StringComparison.Ordinal);
        Assert.Equal(new[] { "Seconds" }, graph.Units.Select(u => u.Name).ToArray());
    }

    [Fact]
    public void NameEqualToSetClass_ReportsUomg004()
    {
        var graph = UnitGraphBuilder.Build(new[] { Base("Units"), Base("Seconds") }, "Units");

        var diagnostic = Assert.Single(graph.Diagnostics);
        Assert.Equal("UOMG004", diagnostic.Id);
        Assert.Contains("set class 'Units'", diagnostic.Arguments[1], StringComparison.Ordinal);
        Assert.Equal(new[] { "Seconds" }, graph.Units.Select(u => u.Name).ToArray());
    }

    [Fact]
    public void NameCollidingWithConverterOfAnotherUnit_ReportsUomg004()
    {
        var graph = UnitGraphBuilder.Build(new[] { Base("Hertz"), Base("HertzJsonConverter"), Base("Seconds"), Derived("Samples", "Hertz", "*", "Seconds") });

        var diagnostic = Assert.Single(graph.Diagnostics);
        Assert.Equal("UOMG004", diagnostic.Id);
        Assert.Equal("HertzJsonConverter", diagnostic.Arguments[0]);
        Assert.Contains("JSON converter of 'Hertz'", diagnostic.Arguments[1], StringComparison.Ordinal);
        Assert.Equal(new[] { "Hertz", "Seconds", "Samples" }, graph.Units.Select(u => u.Name).ToArray());
        Assert.Equal("Hertz*Seconds", graph.Units.Single(u => u.Name == "Samples").Dimension.ToString());
    }
}
