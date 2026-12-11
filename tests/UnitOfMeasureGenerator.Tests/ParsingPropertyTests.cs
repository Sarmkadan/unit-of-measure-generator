using System.Globalization;
using System.Text;
using System.Text.Json;
using UnitOfMeasureGenerator.Packs.Audio;
using UnitOfMeasureGenerator.Packs.Storage;

namespace UnitOfMeasureGenerator.Tests;

/// <summary>Seeded randomized checks of the TryParse/Parse contract shared by generated quantities.</summary>
public class ParsingPropertyTests
{
    private const int Seed = 12345;
    private const int Iterations = 5000;

    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    private static readonly string[] GarbageAlphabet = BuildGarbageAlphabet();

    private static readonly string[] WhitespaceAlphabet = { " ", "\t", "\u00A0" };

    private static readonly ParseTarget[] Targets =
    {
        new("Hertz",
            s => Hertz.TryParse(s, Invariant, out var v) ? v.ToString(null, Invariant) : null,
            s => Hertz.TryParse(s.AsSpan(), Invariant, out _),
            s => Hertz.Parse(s, Invariant).ToString(null, Invariant)),
        new("Kilohertz",
            s => Kilohertz.TryParse(s, Invariant, out var v) ? v.ToString(null, Invariant) : null,
            s => Kilohertz.TryParse(s.AsSpan(), Invariant, out _),
            s => Kilohertz.Parse(s, Invariant).ToString(null, Invariant)),
        new("DecibelsFullScale",
            s => DecibelsFullScale.TryParse(s, Invariant, out var v) ? v.ToString(null, Invariant) : null,
            s => DecibelsFullScale.TryParse(s.AsSpan(), Invariant, out _),
            s => DecibelsFullScale.Parse(s, Invariant).ToString(null, Invariant)),
        new("Bytes",
            s => Bytes.TryParse(s, Invariant, out var v) ? v.ToString(null, Invariant) : null,
            s => Bytes.TryParse(s.AsSpan(), Invariant, out _),
            s => Bytes.Parse(s, Invariant).ToString(null, Invariant)),
    };

    private static readonly DoubleTarget[] DoubleTargets =
    {
        new("Hertz",
            (d, format, provider) => new Hertz(d).ToString(format, provider),
            (s, provider) => { var ok = Hertz.TryParse(s, provider, out var v); return (ok, v.Value); }),
        new("Kilohertz",
            (d, format, provider) => new Kilohertz(d).ToString(format, provider),
            (s, provider) => { var ok = Kilohertz.TryParse(s, provider, out var v); return (ok, v.Value); }),
        new("DecibelsFullScale",
            (d, format, provider) => new DecibelsFullScale(d).ToString(format, provider),
            (s, provider) => { var ok = DecibelsFullScale.TryParse(s, provider, out var v); return (ok, v.Value); }),
    };

    /// <summary>One pack type under test: string and span TryParse, the parsed value's text, and Parse.</summary>
    private sealed record ParseTarget(
        string Name,
        Func<string, string?> TryText,
        Func<string, bool> TrySpan,
        Func<string, string> ParseText);

    /// <summary>A double-backed pack type with its formatting and parsing entry points.</summary>
    private sealed record DoubleTarget(
        string Name,
        Func<double, string?, IFormatProvider, string> Format,
        Func<string, IFormatProvider, (bool Ok, double Value)> TryParse);

    [Fact]
    public void TryParse_RandomGarbage_NeverThrows()
    {
        var random = new Random(Seed);

        for (var i = 0; i < Iterations; i++)
        {
            var text = RandomGarbage(random);

            foreach (var target in Targets)
            {
                var context = $"seed={Seed} iteration={i} type={target.Name} input={Show(text)}";
                string? viaString = null;
                var viaSpan = false;

                var error = Record.Exception(() =>
                {
                    viaString = target.TryText(text);
                    viaSpan = target.TrySpan(text);
                });

                Assert.True(error is null, $"{context} threw {error?.GetType().Name}: {error?.Message}");
                Assert.True((viaString is not null) == viaSpan, $"{context} string and span overloads disagree");
            }
        }
    }

    [Fact]
    public void Parse_AgreesWithTryParse()
    {
        var random = new Random(Seed);

        for (var i = 0; i < Iterations; i++)
        {
            var text = RandomGarbage(random);

            foreach (var target in Targets)
            {
                var context = $"seed={Seed} iteration={i} type={target.Name} input={Show(text)}";
                var tried = target.TryText(text);

                if (tried is not null)
                {
                    var parsed = target.ParseText(text);
                    Assert.True(parsed == tried, $"{context}: TryParse gave {tried} but Parse gave {parsed}");
                }
                else
                {
                    Assert.Throws<FormatException>(() => target.ParseText(text));
                }
            }
        }
    }

    [Fact]
    public void Double_RoundTrip_R()
    {
        var random = new Random(Seed);
        var values = new List<double> { -0.0, 0.0, double.Epsilon, -double.Epsilon, double.MaxValue, double.MinValue };

        for (var i = 0; i < Iterations; i++)
        {
            values.Add(RandomFiniteDouble(random));
        }

        foreach (var target in DoubleTargets)
        {
            foreach (var value in values)
            {
                var text = target.Format(value, "R", Invariant);
                var (ok, parsed) = target.TryParse(text, Invariant);
                var context = $"seed={Seed} type={target.Name} value={value:R} bits={BitConverter.DoubleToInt64Bits(value):X16} text={Show(text)}";

                Assert.True(ok, $"{context}: TryParse returned false");
                Assert.True(BitConverter.DoubleToInt64Bits(parsed) == BitConverter.DoubleToInt64Bits(value),
                    $"{context}: parsed {parsed:R} with bits {BitConverter.DoubleToInt64Bits(parsed):X16}");
            }
        }
    }

    [Fact]
    public void Long_RoundTrip()
    {
        var random = new Random(Seed);
        var values = new List<long> { long.MinValue, long.MaxValue, -1, 0, 1 };
        var buffer = new byte[sizeof(long)];

        for (var i = 0; i < Iterations; i++)
        {
            random.NextBytes(buffer);
            values.Add(BitConverter.ToInt64(buffer));
        }

        foreach (var value in values)
        {
            var text = new Bytes(value).ToString(null, Invariant);
            var ok = Bytes.TryParse(text, Invariant, out var parsed);
            var context = $"seed={Seed} value={value} text={Show(text)}";

            Assert.True(ok, $"{context}: TryParse returned false");
            Assert.True(parsed.Value == value, $"{context}: parsed {parsed.Value}");
        }
    }

    [Theory]
    [InlineData("de-DE")]
    [InlineData("fr-FR")]
    [InlineData("ar-SA")]
    [InlineData("tr-TR")]
    [InlineData("ja-JP")]
    public void Culture_RoundTrip(string cultureName)
    {
        var culture = CultureInfo.GetCultureInfo(cultureName);
        var random = new Random(Seed);

        for (var i = 0; i < Iterations; i++)
        {
            var value = RandomFiniteDouble(random);

            foreach (var target in DoubleTargets)
            {
                var text = target.Format(value, null, culture);
                var (ok, parsed) = target.TryParse(text, culture);
                var context = $"seed={Seed} iteration={i} culture={cultureName} type={target.Name} value={value:R} text={Show(text)}";

                Assert.True(ok, $"{context}: TryParse returned false");
                Assert.True(BitConverter.DoubleToInt64Bits(parsed) == BitConverter.DoubleToInt64Bits(value),
                    $"{context}: parsed {parsed:R}");
            }
        }
    }

    [Fact]
    public void Whitespace_Tolerance()
    {
        var random = new Random(Seed);

        for (var i = 0; i < Iterations; i++)
        {
            var value = Math.Round((random.NextDouble() * 2000) - 1000, 3);
            var number = value.ToString("R", Invariant);
            var text = RandomPadding(random) + number + RandomPadding(random) + "Hz" + RandomPadding(random);
            var context = $"seed={Seed} iteration={i} input={Show(text)}";

            Assert.True(Hertz.TryParse(text, Invariant, out var parsed), $"{context}: TryParse returned false");
            Assert.True(parsed.Value == value, $"{context}: parsed {parsed.Value:R}");
        }

        string[] padded =
        {
            "  44100 Hz  ",
            "44100   Hz",
            "44100\tHz",
            "44100\u00A0Hz",
            "44100 \t Hz",
            "\t44100 Hz\u00A0",
        };

        foreach (var text in padded)
        {
            Assert.True(Hertz.TryParse(text, Invariant, out var parsed), $"input={Show(text)}: TryParse returned false");
            Assert.Equal(44100d, parsed.Value);
        }

        string[] blank = { "", " ", "\t", "\u00A0", " \t\u00A0 ", " Hz", "\u00A0Hz" };

        foreach (var text in blank)
        {
            Assert.False(Hertz.TryParse(text, Invariant, out _), $"input={Show(text)} must not parse");
            Assert.Throws<FormatException>(() => Hertz.Parse(text, Invariant));
        }
    }

    private static string[] BuildGarbageAlphabet()
    {
        var tokens = new List<string>();

        foreach (var c in "0123456789+-.,eE \t\u00A0HzkdBFS\0")
        {
            tokens.Add(c.ToString());
        }

        for (var c = 'a'; c <= 'z'; c++)
        {
            tokens.Add(c.ToString());
            tokens.Add(char.ToUpperInvariant(c).ToString());
        }

        // One non-BMP code point, kept as a single token so the pair is never split.
        tokens.Add("\uD83D\uDE00");

        for (var c = '\u0660'; c <= '\u0669'; c++)
        {
            tokens.Add(c.ToString());
        }

        return tokens.ToArray();
    }

    /// <summary>Builds 0-40 tokens from the alphabet; a surrogate pair token counts as one.</summary>
    private static string RandomGarbage(Random random)
    {
        var builder = new StringBuilder();
        var count = random.Next(0, 41);

        for (var i = 0; i < count; i++)
        {
            builder.Append(GarbageAlphabet[random.Next(GarbageAlphabet.Length)]);
        }

        return builder.ToString();
    }

    private static string RandomPadding(Random random)
    {
        var builder = new StringBuilder();
        var count = random.Next(0, 4);

        for (var i = 0; i < count; i++)
        {
            builder.Append(WhitespaceAlphabet[random.Next(WhitespaceAlphabet.Length)]);
        }

        return builder.ToString();
    }

    private static double RandomFiniteDouble(Random random)
    {
        var buffer = new byte[sizeof(long)];

        while (true)
        {
            random.NextBytes(buffer);
            var value = BitConverter.Int64BitsToDouble(BitConverter.ToInt64(buffer));

            if (double.IsFinite(value))
            {
                return value;
            }
        }
    }

    /// <summary>Escapes the input so control characters and lone code units show up in failure messages.</summary>
    private static string Show(string text) => JsonSerializer.Serialize(text);
}
