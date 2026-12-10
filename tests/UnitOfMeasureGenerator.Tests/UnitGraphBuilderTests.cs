namespace UnitOfMeasureGenerator.Tests;

public class UnitGraphBuilderTests
{
    private static UnitModel Base(string name) =>
        new(name, name, UnitKind.Base, null, 1, false, false, 20, null, null, null, null);

    private static UnitModel Scaled(string name, string of, double scale) =>
        new(name, name, UnitKind.Scaled, of, scale, false, false, 20, null, null, null, null);

    private static UnitModel Derived(string name, string left, string op, string right) =>
        new(name, name, UnitKind.Derived, null, 1, false, false, 20, left, op, right, null);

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
    public void Derived_FromScaledUnits_IsNotCanonical()
    {
        var graph = UnitGraphBuilder.Build(new[] { Base("S"), Scaled("Ms", "S", 0.001), Base("B"), Derived("BPerMs", "B", "/", "Ms") });

        var unit = graph.Units.Single(u => u.Name == "BPerMs");
        Assert.Equal(1000d, unit.Scale, 9);
        Assert.False(unit.IsCanonical);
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
}
