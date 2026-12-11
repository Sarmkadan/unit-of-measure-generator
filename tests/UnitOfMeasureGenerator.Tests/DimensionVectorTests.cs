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

    [Theory]
    [InlineData("A**B")]
    [InlineData("*")]
    [InlineData("A*")]
    [InlineData("*A")]
    [InlineData("^2")]
    [InlineData("A^")]
    [InlineData("A^x")]
    [InlineData("A^2^3")]
    [InlineData("A^99999999999")]
    [InlineData("A B")]
    [InlineData("1A")]
    [InlineData("A^1.5")]
    public void TryParse_RejectsMalformed(string text)
    {
        Assert.False(DimensionVector.TryParse(text, out _));

        var ex = Assert.Throws<FormatException>(() => DimensionVector.Parse(text));
        Assert.Contains(text, ex.Message);
    }

    [Theory]
    [InlineData("A^1", "A")]
    [InlineData(" A * B^-1 ", "A*B^-1")]
    [InlineData("B*A", "A*B")]
    [InlineData("A*A", "A^2")]
    [InlineData("A*A^-1", "1")]
    [InlineData("A^0", "1")]
    [InlineData("_x9^+2", "_x9^2")]
    public void TryParse_AcceptsEquivalentForms(string text, string expected)
    {
        Assert.True(DimensionVector.TryParse(text, out var result));

        Assert.Equal(expected, result.ToString());
    }

    [Fact]
    public void Parse_ToString_RoundTrip_Randomised()
    {
        var random = new Random(12345);
        var pool = Enumerable.Range(0, 10).Select(i => "D" + i).ToArray();

        for (var n = 0; n < 500; n++)
        {
            var vector = DimensionVector.Dimensionless;
            var count = random.Next(1, 7);
            for (var k = 0; k < count; k++)
            {
                var name = pool[random.Next(pool.Length)];
                var exponent = random.Next(-4, 5);
                vector = vector.Multiply(DimensionVector.Base(name).Pow(exponent));
            }

            var parsed = DimensionVector.Parse(vector.ToString());

            Assert.True(parsed.Equals(vector), vector.ToString());
            Assert.Equal(vector.GetHashCode(), parsed.GetHashCode());
        }
    }
}
