using System.Text.Json;
using System.Text.Json.Serialization;
using UnitOfMeasureGenerator.Packs.Audio;
using UnitOfMeasureGenerator.Packs.Storage;

namespace UnitOfMeasureGenerator.Tests;

public class JsonConverterEdgeTests
{
    private static readonly JsonSerializerOptions NamedLiterals = new()
    {
        NumberHandling = JsonNumberHandling.AllowNamedFloatingPointLiterals,
    };

    [Fact]
    public void Bytes_FractionalNumber_ThrowsJsonException()
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Bytes>("1.5"));
    }

    [Fact]
    public void Bytes_Overflow_ThrowsJsonException()
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Bytes>("1e20"));
    }

    [Fact]
    public void Hertz_NaN_WriteThrowsJsonExceptionByDefault()
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Serialize(new Hertz(double.NaN)));
    }

    [Fact]
    public void Hertz_NaN_RoundTripsWithNamedLiterals()
    {
        Assert.Equal("\"NaN\"", JsonSerializer.Serialize(new Hertz(double.NaN), NamedLiterals));
        Assert.Equal("\"Infinity\"", JsonSerializer.Serialize(new Hertz(double.PositiveInfinity), NamedLiterals));
        Assert.Equal("\"-Infinity\"", JsonSerializer.Serialize(new Hertz(double.NegativeInfinity), NamedLiterals));

        Assert.True(double.IsNaN(JsonSerializer.Deserialize<Hertz>("\"NaN\"", NamedLiterals).Value));
        Assert.Equal(double.PositiveInfinity, JsonSerializer.Deserialize<Hertz>("\"Infinity\"", NamedLiterals).Value);
        Assert.Equal(double.NegativeInfinity, JsonSerializer.Deserialize<Hertz>("\"-Infinity\"", NamedLiterals).Value);
    }

    [Fact]
    public void Hertz_NaNString_RejectedByDefault()
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Hertz>("\"NaN\""));
    }

    [Fact]
    public void Hertz_FiniteValues_Unchanged()
    {
        Assert.Equal("48000", JsonSerializer.Serialize(new Hertz(48000)));
        Assert.Equal(48000d, JsonSerializer.Deserialize<Hertz>("48000").Value);
        Assert.Equal(44100d, JsonSerializer.Deserialize<Hertz>("\"44100 Hz\"").Value);
    }
}
