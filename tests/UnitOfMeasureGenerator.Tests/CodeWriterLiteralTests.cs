using System.Globalization;
using Microsoft.CodeAnalysis;

namespace UnitOfMeasureGenerator.Tests;

public class CodeWriterLiteralTests
{
    private const int RandomCount = 2000;

    public static TheoryData<double> AdversarialValues()
    {
        var data = new TheoryData<double>
        {
            0.1,
            0.2 + 0.1,
            1 / 3.0,
            1e-300,
            double.Epsilon,
            double.MaxValue,
            double.MinValue,
            0.001,
            1000,
            1.7976931348623157E+308,
            9007199254740993.0,
        };

        var random = new Random(20261211);
        for (var i = 0; i < RandomCount; i++)
        {
            double value;
            do
            {
                value = BitConverter.Int64BitsToDouble(random.NextInt64());
            }
            while (!double.IsFinite(value));

            data.Add(value);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(AdversarialValues))]
    public void Literal_RoundTripsAdversarialValues(double value)
    {
        var literal = CodeWriter.Literal(value);

        Assert.EndsWith("d", literal, StringComparison.Ordinal);
        var parsed = double.Parse(literal[..^1], NumberStyles.Float, CultureInfo.InvariantCulture);
        Assert.Equal(BitConverter.DoubleToInt64Bits(value), BitConverter.DoubleToInt64Bits(parsed));
    }

    [Theory]
    [InlineData(1e-5)]
    [InlineData(1e20)]
    [InlineData(5e-324)]
    [InlineData(1e-300)]
    [InlineData(double.MaxValue)]
    [InlineData(-2.5e-7)]
    public void Literal_IsValidCSharpToken(double value)
    {
        var source = $"class C {{ const double X = {CodeWriter.Literal(value)}; }}";

        var compilation = GeneratorHarness.CreateCompilation("LiteralProbe" + Guid.NewGuid().ToString("N"), new[] { ("C.cs", source) });
        var errors = compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).Select(d => d.GetMessage(CultureInfo.InvariantCulture)).ToArray();

        Assert.Empty(errors);
    }

    [Theory]
    [InlineData(double.NaN)]
    [InlineData(double.PositiveInfinity)]
    [InlineData(double.NegativeInfinity)]
    public void Literal_NonFinite_Throws(double value)
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => CodeWriter.Literal(value));
    }

    [Theory]
    [InlineData(0.001, "0.001d")]
    [InlineData(1000d, "1000d")]
    [InlineData(0.0009765625, "0.0009765625d")]
    public void Literal_MatchesExistingSnapshotValues(double value, string expected)
    {
        Assert.Equal(expected, CodeWriter.Literal(value));
    }
}
