using System.Globalization;
using System.Numerics;
using System.Text.Json;
using UnitOfMeasureGenerator.Packs.Audio;
using UnitOfMeasureGenerator.Packs.Storage;

namespace UnitOfMeasureGenerator.Tests;

public class PacksRuntimeTests
{
    [Fact]
    public void Audio_SampleRateTimesDuration_IsSamples()
    {
        Samples samples = new Kilohertz(44.1).ToHertz() * new Milliseconds(500).ToSeconds();

        Assert.Equal(22050d, samples.Value, 6);
        Assert.Equal(22050L, samples.ToFrames().Value);
    }

    [Fact]
    public void Audio_FramesRoundTripThroughSamples()
    {
        var frames = new Frames(1024);

        Seconds duration = frames.ToSamples() / new Hertz(48000);

        Assert.Equal(1024d / 48000d, duration.Value, 12);
    }

    [Fact]
    public void Audio_DecibelsFullScale_ConvertsAmplitude()
    {
        var level = new DecibelsFullScale(-20);

        Assert.Equal(0.1, level.ToLinear(), 12);
        Assert.Equal(0d, DecibelsFullScale.FromLinear(1).Value, 12);
        Assert.Throws<ArgumentOutOfRangeException>(() => DecibelsFullScale.FromLinear(0));
    }

    [Fact]
    public void Audio_ParsesScaledSymbols()
    {
        Assert.Equal(44.1, Kilohertz.Parse("44.1 kHz", CultureInfo.InvariantCulture).Value);
        Assert.Equal(-3.5, DecibelsFullScale.Parse("-3.5 dBFS", CultureInfo.InvariantCulture).Value);
        Assert.False(Hertz.TryParse("44.1 kHz", CultureInfo.InvariantCulture, out _));
        Assert.Throws<FormatException>(() => Seconds.Parse("abc", CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Parse_RejectsMalformedDigitGrouping()
    {
        Assert.False(Kilohertz.TryParse("44,1 kHz", null, out _));
        Assert.False(Seconds.TryParse("1,5 s", CultureInfo.InvariantCulture, out _));
        Assert.Equal(44100d, Hertz.Parse("44,100 Hz", CultureInfo.InvariantCulture).Value);
        Assert.Equal(1234.5, Hertz.Parse("1,234.5 Hz", CultureInfo.InvariantCulture).Value);
        Assert.Equal(1024L, Bytes.Parse("1,024 B", CultureInfo.InvariantCulture).Value);
        Assert.False(Bytes.TryParse("1,02 B", null, out _));
        Assert.Equal(1.5, Seconds.Parse("1,5 s", CultureInfo.GetCultureInfo("de-DE")).Value);
        Assert.Equal(1234.5, Seconds.Parse("1.234,5 s", CultureInfo.GetCultureInfo("de-DE")).Value);
    }

    [Fact]
    public void Json_RejectsDecimalCommaString()
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Hertz>("\"0,5 Hz\""));
    }

    [Fact]
    public void Parse_ErrorMessage_IsBounded()
    {
        var exception = Assert.Throws<FormatException>(() => Seconds.Parse(new string('x', 100000), CultureInfo.InvariantCulture));

        Assert.True(exception.Message.Length < 200);
    }

    [Fact]
    public void Storage_BinaryMultiplesAreExact()
    {
        var mib = new Mebibytes(5);

        Assert.Equal(5L * 1024 * 1024, mib.ToBytes().Value);
        Assert.Equal(5120L, mib.ToKibibytes().Value);
        Assert.Equal(1L, new Bytes((1024 * 1024) + 1023).ToMebibytes().Value);
    }

    [Fact]
    public void Storage_HugeSizes_StayExact()
    {
        var bytes = new Mebibytes(8_000_000_000).ToBytes();

        Assert.Equal(8_000_000_000L * 1024 * 1024, bytes.Value);
        Assert.Throws<OverflowException>(() => new Mebibytes(long.MaxValue / 1024).ToBytes());
    }

    [Fact]
    public void Storage_AdditionOverflowsInsteadOfWrapping()
    {
        Assert.Equal(long.MaxValue, (new Bytes(long.MaxValue - 1) + new Bytes(1)).Value);
        Assert.Throws<OverflowException>(() => new Bytes(long.MaxValue) + new Bytes(1));
    }

    [Fact]
    public void Storage_NegatingMinValueThrows()
    {
        Assert.Equal(long.MaxValue, (-new Bytes(-long.MaxValue)).Value);
        Assert.Throws<OverflowException>(() => -new Bytes(long.MinValue));
    }

    [Fact]
    public void Storage_NegativeBytesDownscaleTowardNegativeInfinity()
    {
        Assert.Equal(-1L, new Bytes(-1).ToKibibytes().Value);
        Assert.Equal(-1L, new Bytes(-1024).ToKibibytes().Value);
        Assert.Equal(-2L, new Bytes(-1025).ToKibibytes().Value);
        Assert.Equal(0L, new Bytes(1023).ToKibibytes().Value);
        Assert.Equal(-1L, (new Bytes(-1) / 2).Value);
    }

    [Fact]
    public void Audio_SamplesToFrames_RejectsNaNAndOutOfRange()
    {
        Assert.Throws<OverflowException>(() => new Samples(double.NaN).ToFrames());
        Assert.Throws<OverflowException>(() => new Samples(double.PositiveInfinity).ToFrames());
        Assert.Throws<OverflowException>(() => new Samples(1e19).ToFrames());
        Assert.Throws<OverflowException>(() => new Samples(9223372036854775808d).ToFrames());
        Assert.Equal(9223372036854774784L, new Samples(9223372036854774784d).ToFrames().Value);
        Assert.Equal(long.MinValue, new Samples(-9223372036854775808d).ToFrames().Value);
    }

    [Fact]
    public void Storage_ThroughputDividesBytesByTime()
    {
        BytesPerSecond rate = new Mebibytes(10).ToBytes() / new StorageSeconds(4);

        Assert.Equal(10d * 1024 * 1024 / 4, rate.Value);
        Assert.Equal("2,621,440 B/s", rate.ToString("N0", CultureInfo.InvariantCulture));
    }

    [Fact]
    public void Formatting_FailsGracefullyOnSmallBuffer()
    {
        Span<char> tiny = stackalloc char[5];

        Assert.False(new Kibibytes(1234).TryFormat(tiny, out var written, default, CultureInfo.InvariantCulture));
        Assert.Equal(0, written);
        Assert.Equal("1234 KiB", $"{new Kibibytes(1234)}");
    }

    [Fact]
    public void Json_SerializesQuantityPropertiesAsNumbers()
    {
        var json = JsonSerializer.Serialize(new Track(new Hertz(48000), new Bytes(2048)));

        Assert.Equal("{\"Rate\":48000,\"Size\":2048}", json);
        var back = JsonSerializer.Deserialize<Track>("{\"Rate\":\"44100 Hz\",\"Size\":10}");
        Assert.Equal(new Track(new Hertz(44100), new Bytes(10)), back);
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Track>("{\"Rate\":true,\"Size\":1}"));
    }

    [Fact]
    public void GenericMath_MaxAcrossQuantities()
    {
        Assert.Equal(new Bytes(9), Largest(new[] { new Bytes(3), new Bytes(9), new Bytes(1) }));
        Assert.Equal(new Seconds(-1), -new Seconds(1));
        Assert.True(new Milliseconds(5) < new Milliseconds(6));
    }

    private static T Largest<T>(IEnumerable<T> items)
        where T : IComparisonOperators<T, T, bool>, IMinMaxValue<T>
    {
        var best = T.MinValue;
        foreach (var item in items)
        {
            if (item > best)
            {
                best = item;
            }
        }

        return best;
    }

    private sealed record Track(Hertz Rate, Bytes Size);
}
