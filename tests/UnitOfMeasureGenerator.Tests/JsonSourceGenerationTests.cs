using System.Text.Json;
using System.Text.Json.Serialization;
using UnitOfMeasureGenerator.Packs.Audio;
using UnitOfMeasureGenerator.Packs.Storage;

namespace UnitOfMeasureGenerator.Tests;

public class JsonSourceGenerationTests
{
    [Fact]
    public void Serialize_UsesNumbersAndCamelCase()
    {
        var session = new Session(
            new Hertz(48000),
            new Bytes(2048),
            new[] { new Seconds(0.5), new Seconds(1.25) },
            new Dictionary<string, Milliseconds> { ["a"] = new Milliseconds(10) },
            null);

        var json = JsonSerializer.Serialize(session, SessionContext.Default.Session);

        Assert.Equal("{\"rate\":48000,\"size\":2048,\"marks\":[0.5,1.25],\"timings\":{\"a\":10},\"optional\":null}", json);
    }

    [Fact]
    public void Deserialize_AcceptsFormattedStrings()
    {
        var session = JsonSerializer.Deserialize("{\"rate\":\"44100 Hz\",\"size\":10,\"marks\":[],\"timings\":{},\"optional\":null}", SessionContext.Default.Session);

        Assert.NotNull(session);
        Assert.Equal(new Hertz(44100), session!.Rate);
        Assert.Equal(new Bytes(10), session.Size);
        Assert.Empty(session.Marks);
        Assert.Empty(session.Timings);
        Assert.Null(session.Optional);
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize("{\"rate\":\"44.1 kHz\",\"size\":10,\"marks\":[],\"timings\":{}}", SessionContext.Default.Session));
    }

    [Fact]
    public void Deserialize_RejectsWrongTokenWithJsonException()
    {
        Assert.Throws<JsonException>(() => JsonSerializer.Deserialize("{\"rate\":1,\"size\":[1],\"marks\":[],\"timings\":{}}", SessionContext.Default.Session));
    }

    [Fact]
    public void NullableQuantity_Null_RoundTrips()
    {
        var original = new Session(new Hertz(8000), new Bytes(0), Array.Empty<Seconds>(), new Dictionary<string, Milliseconds>(), null);

        var json = JsonSerializer.Serialize(original, SessionContext.Default.Session);
        var back = JsonSerializer.Deserialize(json, SessionContext.Default.Session);

        Assert.Contains("\"optional\":null", json);
        Assert.NotNull(back);
        Assert.Null(back!.Optional);
    }

    [Fact]
    public void Context_DoesNotRequireReflection()
    {
        var options = new JsonSerializerOptions
        {
            TypeInfoResolver = SessionContext.Default,
            PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        };
        options.MakeReadOnly(populateMissingResolver: false);
        var session = new Session(new Hertz(48000), new Bytes(2048), Array.Empty<Seconds>(), new Dictionary<string, Milliseconds>(), new Hertz(1));

        var json = JsonSerializer.Serialize(session, options);
        var back = JsonSerializer.Deserialize<Session>(json, options);

        Assert.Equal("{\"rate\":48000,\"size\":2048,\"marks\":[],\"timings\":{},\"optional\":1}", json);
        Assert.NotNull(back);
        Assert.Equal(new Hertz(48000), back!.Rate);
        Assert.Equal(new Hertz(1), back.Optional);
    }
}

internal sealed record Session(Hertz Rate, Bytes Size, Seconds[] Marks, Dictionary<string, Milliseconds> Timings, Hertz? Optional);

[JsonSerializable(typeof(Session))]
[JsonSourceGenerationOptions(PropertyNamingPolicy = JsonKnownNamingPolicy.CamelCase)]
internal sealed partial class SessionContext : JsonSerializerContext;
