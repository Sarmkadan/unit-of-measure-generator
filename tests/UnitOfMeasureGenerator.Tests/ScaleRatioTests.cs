namespace UnitOfMeasureGenerator.Tests;

public class ScaleRatioTests
{
    [Theory]
    [InlineData(999999999.9999999, 1000000000d, false)]
    [InlineData(1000.0000000000001, 1000d, false)]
    [InlineData(0.001, 1000d, true)]
    [InlineData(1e-9, 1000000000d, true)]
    [InlineData(0.0254, 0.0254, false)]
    [InlineData(2.5, 2.5, false)]
    [InlineData(1d, 1d, false)]
    public void Snap_ReturnsExpected(double ratio, double expectedFactor, bool expectedDivide)
    {
        var (factor, divide) = ScaleRatio.Snap(ratio);

        Assert.Equal(expectedFactor, factor);
        Assert.Equal(expectedDivide, divide);
    }
}
