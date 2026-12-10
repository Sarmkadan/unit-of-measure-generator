namespace UnitOfMeasureGenerator.Tests;

public class DimensionVectorTests
{
    [Fact]
    public void Multiply_AddsExponents()
    {
        var hz = DimensionVector.Base("Hertz");
        var s = DimensionVector.Base("Seconds");

        Assert.Equal("Hertz*Seconds", hz.Multiply(s).ToString());
        Assert.Equal("Seconds^2", s.Multiply(s).ToString());
    }

    [Fact]
    public void Divide_ByItself_IsDimensionless()
    {
        var s = DimensionVector.Base("Seconds");

        var result = s.Divide(s);

        Assert.True(result.IsDimensionless);
        Assert.Equal(DimensionVector.Dimensionless, result);
        Assert.Equal("1", result.ToString());
    }

    [Fact]
    public void Equality_IsIndependentOfConstructionOrder()
    {
        var a = DimensionVector.Base("B").Multiply(DimensionVector.Base("A"));
        var b = DimensionVector.Base("A").Multiply(DimensionVector.Base("B"));

        Assert.Equal(a, b);
        Assert.Equal(a.GetHashCode(), b.GetHashCode());
    }

    [Fact]
    public void Pow_Negative_InvertsDimension()
    {
        var rate = DimensionVector.Base("Bytes").Divide(DimensionVector.Base("Seconds"));

        Assert.Equal("Bytes^-1*Seconds", rate.Pow(-1).ToString());
        Assert.True(rate.Multiply(rate.Pow(-1)).IsDimensionless);
    }

    [Theory]
    [InlineData("1")]
    [InlineData("Seconds")]
    [InlineData("Bytes*Seconds^-1")]
    [InlineData("A^2*B^-3*C")]
    public void Parse_RoundTripsCanonicalForm(string text)
    {
        Assert.Equal(text, DimensionVector.Parse(text).ToString());
    }
}
