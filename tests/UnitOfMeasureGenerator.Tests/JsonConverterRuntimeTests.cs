using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;
using UnitOfMeasureGenerator.Packs.Audio;
using UnitOfMeasureGenerator.Packs.Storage;

namespace UnitOfMeasureGenerator.Tests;

public class JsonConverterRuntimeTests
{
    public record Clip(Hertz Rate, Frames Length);

    private static readonly JsonSerializerOptions CompactWeb = new(JsonSerializerDefaults.Web);
    private static readonly JsonSerializerOptions IndentedWeb = new(JsonSerializerDefaults.Web) { WriteIndented = true };

    [Fact]
    public void NullableQuantity_RoundTripsNull()
    {
        Assert.Equal("null", JsonSerializer.Serialize<Hertz?>(null));
        Assert.Null(JsonSerializer.Deserialize<Hertz?>("null"));
        Assert.Equal(new Hertz(440), JsonSerializer.Deserialize<Hertz?>("440"));
    }

    [Fact]
    public void NullForNonNullable_ThrowsJsonException()
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Hertz>("null"));
    }

    [Fact]
    public void Collections_RoundTrip()
    {
        Assert.Equal("[1,2]", JsonSerializer.Serialize(new[] { new Bytes(1), new Bytes(2) }));

        var seconds = JsonSerializer.Deserialize<List<Seconds>>("[0.5,\"2 s\"]");

        Assert.Equal(2, seconds!.Count);
        Assert.Equal(0.5, seconds[0].Value);
        Assert.Equal(2d, seconds[1].Value);
    }

    [Fact]
    public void IntegerUnit_FractionalNumber_ThrowsJsonException()
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Bytes>("1.5"));
    }

    [Fact]
    public void IntegerUnit_LargeValue_IsExact()
    {
        var bytes = JsonSerializer.Deserialize<Bytes>("9007199254740993");

        Assert.Equal(9007199254740993L, bytes.Value);
        Assert.Equal("9007199254740993", JsonSerializer.Serialize(bytes));
    }

    [Fact]
    public void IntegerUnit_OutOfRange_ThrowsJsonException()
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Bytes>("9223372036854775808"));
    }

    [Fact]
    public void WrongSymbolString_ThrowsWithSymbolInMessage()
    {
        var exception = Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Hertz>("\"5 kHz\""));

        Assert.Contains("'Hz'", exception.Message);
        Assert.Contains("Hertz", exception.Message);
    }

    [Theory]
    [InlineData("true")]
    [InlineData("{}")]
    [InlineData("[]")]
    [InlineData("\"\"")]
    [InlineData("\"abc\"")]
    public void UnsupportedTokens_Throw(string json)
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Hertz>(json));
    }

    [Fact]
    public void EscapedStringToken_IsUnescaped()
    {
        // The JSON text below is "44 Hz": the digits are escaped in the string token.
        var hertz = JsonSerializer.Deserialize<Hertz>("\"\\u0034\\u0034 Hz\"");

        Assert.Equal(new Hertz(44), hertz);
    }

    [Fact]
    public void NaN_Write_ThrowsJsonException()
    {
        // Named floating-point literals are not written by default. The write path throws JsonException
        // (not ArgumentException, as the converter's contract is JSON-level).
        Assert.Throws<JsonException>(() => JsonSerializer.Serialize(new Hertz(double.NaN)));
    }

    [Fact]
    public void NaN_StringRead_ThrowsJsonException()
    {
        // The unit-string parse only accepts finite values, so "NaN Hz" is rejected even though
        // a bare "NaN" string is accepted when JsonNumberHandling.AllowNamedFloatingPointLiterals is set.
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize<Hertz>("\"NaN Hz\""));
    }

    [Fact]
    public void LogarithmicUnit_RoundTrips()
    {
        Assert.Equal("-3.5", JsonSerializer.Serialize(new DecibelsFullScale(-3.5)));
        Assert.Equal(-3.5, JsonSerializer.Deserialize<DecibelsFullScale>("\"-3.5 dBFS\"").Value);
    }

    [Fact]
    public void Options_CamelCaseAndIndent_DoNotAffectValue()
    {
        var clip = new Clip(new Hertz(48000), new Frames(1024));

        Assert.Equal("{\"rate\":48000,\"length\":1024}", JsonSerializer.Serialize(clip, CompactWeb));

        var indented = JsonSerializer.Serialize(clip, IndentedWeb);

        Assert.Contains("\n", indented);
        Assert.Equal(clip, JsonSerializer.Deserialize<Clip>(indented, IndentedWeb));
    }

    [Fact]
    public void ConverterAttribute_IsPresentOnEveryPackType()
    {
        var assembly = typeof(Hertz).Assembly;
        var structs = assembly.GetTypes()
            .Where(t => t.IsValueType && t.IsPublic && !t.IsEnum)
            .Where(t => t.GetField("Symbol", BindingFlags.Public | BindingFlags.Static) is { IsLiteral: true })
            .ToList();

        Assert.NotEmpty(structs);
        foreach (var type in structs)
        {
            var attribute = type.GetCustomAttribute<JsonConverterAttribute>();

            Assert.True(attribute is not null, $"{type.FullName} is missing [JsonConverter].");
            Assert.Equal($"{type.Name}JsonConverter", attribute!.ConverterType!.Name);
        }
    }
}
