using System.Globalization;
using UnitOfMeasureGenerator.Packs.Audio;
using UnitOfMeasureGenerator.Packs.Storage;

// Several tests call Parse without a provider on purpose: they document the default (invariant) behaviour.
#pragma warning disable CA1305

namespace UnitOfMeasureGenerator.Tests;

/// <summary>Culture, buffer and parsing edge cases of the generated formatting members, run against the shipped packs.</summary>
[Collection(CultureMutatingCollectionDefinition.CultureMutatingCollection)]
public class FormattingRuntimeTests
{
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");

    [Fact]
    public void ToString_IgnoresCurrentCulture()
    {
        WithCurrentCulture(German, () =>
        {
            Assert.Equal("1.5 s", new Seconds(1.5).ToString());
            Assert.Equal("44.1 kHz", $"{new Kilohertz(44.1)}");
        });
    }

    [Fact]
    public void ToString_WithExplicitProvider_UsesIt()
    {
        Assert.Equal("1.234,5 s", new Seconds(1234.5).ToString("N1", German));
    }

    [Fact]
    public void Parse_WithExplicitProvider_UsesIt()
    {
        Assert.Equal(2.5, Seconds.Parse("2,5 s", German).Value);
    }

    [Fact]
    public void Parse_DefaultProvider_IgnoresCurrentCulture()
    {
        WithCurrentCulture(German, () =>
        {
            Assert.Equal(2.5, Seconds.Parse("2.5 s").Value);
        });
    }

    [Fact]
    public void TryFormat_ExactFitBuffer_Succeeds()
    {
        Span<char> buffer = stackalloc char[8];

        Assert.True(new Kibibytes(1234).TryFormat(buffer, out var charsWritten, default, null));
        Assert.Equal(8, charsWritten);
        Assert.Equal("1234 KiB", new string(buffer.Slice(0, charsWritten)));
    }

    [Fact]
    public void TryFormat_OneCharTooSmall_ReturnsFalse()
    {
        Span<char> buffer = stackalloc char[7];

        Assert.False(new Kibibytes(1234).TryFormat(buffer, out var charsWritten, default, null));
        Assert.Equal(0, charsWritten);
    }

    [Fact]
    public void TryFormat_EmptyBuffer_ReturnsFalse()
    {
        Assert.False(new Seconds(1).TryFormat(Span<char>.Empty, out var charsWritten, default, null));
        Assert.Equal(0, charsWritten);
    }

    [Theory]
    [InlineData("5", 5d)]
    [InlineData("5s", 5d)]
    [InlineData("5   s", 5d)]
    [InlineData("\t5 s\n", 5d)]
    [InlineData("-3.5 s", -3.5d)]
    [InlineData("1e3 s", 1000d)]
    [InlineData("+2 s", 2d)]
    [InlineData("NaN s", double.NaN)]
    [InlineData("5 s", 5d)]
    public void Parse_Theory_Accepts(string input, double expected)
    {
        Assert.Equal(expected, Seconds.Parse(input, null).Value);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("s")]
    [InlineData(" s ")]
    [InlineData("5 S")]
    [InlineData("5 ms")]
    [InlineData("s 5")]
    [InlineData("5 s s")]
    [InlineData("0x10 s")]
    public void TryParse_Theory_Rejects(string input)
    {
        Assert.False(Seconds.TryParse(input, null, out _));
    }

    [Fact]
    public void Parse_Null_ThrowsArgumentNullException()
    {
        Assert.Throws<ArgumentNullException>(() => Seconds.Parse((string)null!));
    }

    [Fact]
    public void TryParse_Null_ReturnsFalseWithDefault()
    {
        var parsed = Seconds.TryParse((string?)null, null, out var result);

        Assert.False(parsed);
        Assert.Equal(default(Seconds), result);
    }

    [Fact]
    public void IntegerUnit_RejectsFraction()
    {
        Assert.False(Bytes.TryParse("1.5 B", null, out _));
        Assert.Equal(-7L, Bytes.Parse("-7 B").Value);
    }

    [Fact]
    public void RoundTrip_FloatingUnits()
    {
        double[] values = [0d, -0.125d, 1e-7d, 123456789.125d];

        foreach (var value in values)
        {
            AssertRoundTrip(new Seconds(value));
            AssertRoundTrip(new Milliseconds(value));
            AssertRoundTrip(new Hertz(value));
            AssertRoundTrip(new Kilohertz(value));
            AssertRoundTrip(new Samples(value));
            AssertRoundTrip(new DecibelsFullScale(value));
        }
    }

    [Fact]
    public void RoundTrip_IntegerUnits()
    {
        long[] values = [0L, -1L, long.MaxValue];

        foreach (var value in values)
        {
            AssertRoundTrip(new Frames(value));
            AssertRoundTrip(new Bytes(value));
            AssertRoundTrip(new Kibibytes(value));
            AssertRoundTrip(new Mebibytes(value));
        }
    }

    private static void AssertRoundTrip<T>(T value)
        where T : ISpanParsable<T>
    {
        Assert.Equal(value, T.Parse(value.ToString(), null));
    }

    private static void WithCurrentCulture(CultureInfo culture, Action action)
    {
        var original = CultureInfo.CurrentCulture;
        try
        {
            CultureInfo.CurrentCulture = culture;
            action();
        }
        finally
        {
            CultureInfo.CurrentCulture = original;
        }
    }
}

#pragma warning restore CA1305
