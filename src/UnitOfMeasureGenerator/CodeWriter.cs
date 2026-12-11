using System;
using System.Globalization;
using System.Text;

namespace UnitOfMeasureGenerator;

/// <summary>Minimal indented text writer used by the emitters.</summary>
internal sealed class CodeWriter
{
    private readonly StringBuilder _builder = new();
    private int _indent;

    public CodeWriter Line(string text = "")
    {
        if (text.Length > 0)
        {
            _builder.Append(' ', _indent * 4);
        }

        _builder.Append(text).Append('\n');
        return this;
    }

    public CodeWriter Open(string text)
    {
        if (text.Length > 0)
        {
            Line(text);
        }

        Line("{");
        _indent++;
        return this;
    }

    public CodeWriter Close(string suffix = "")
    {
        _indent--;
        Line("}" + suffix);
        return this;
    }

    public override string ToString() => _builder.ToString();

    /// <summary>Formats a double as a round-trippable C# literal.</summary>
    public static string Literal(double value)
    {
        if (double.IsNaN(value) || double.IsInfinity(value))
        {
            throw new ArgumentOutOfRangeException(nameof(value), value, "Literal must be finite.");
        }

        // "R" is not guaranteed to round-trip on .NET Framework, so pick the shortest
        // precision that parses back to the same bits on whichever runtime hosts the generator.
        var bits = BitConverter.DoubleToInt64Bits(value);
        foreach (var format in RoundTripFormats)
        {
            var text = value.ToString(format, CultureInfo.InvariantCulture);
            if (BitConverter.DoubleToInt64Bits(double.Parse(text, NumberStyles.Float, CultureInfo.InvariantCulture)) == bits)
            {
                return text + "d";
            }
        }

        throw new InvalidOperationException($"No round-trippable representation found for {value.ToString("G17", CultureInfo.InvariantCulture)}.");
    }

    private static readonly string[] RoundTripFormats = { "G15", "G16", "G17" };

    /// <summary>Escapes a string as a C# regular string literal. Control and line-separator characters become <c>\uXXXX</c>.</summary>
    public static string Literal(string value)
    {
        var builder = new StringBuilder(value.Length + 2).Append('"');
        foreach (var c in value)
        {
            switch (c)
            {
                case '\\':
                    builder.Append("\\\\");
                    break;
                case '"':
                    builder.Append("\\\"");
                    break;
                case < ' ' or '\u007F' or '\u0085' or '\u2028' or '\u2029':
                    builder.Append("\\u").Append(((int)c).ToString("X4", CultureInfo.InvariantCulture));
                    break;
                default:
                    builder.Append(c);
                    break;
            }
        }

        return builder.Append('"').ToString();
    }

    /// <summary>Escapes text for use inside an XML documentation comment; line breaks become spaces.</summary>
    public static string XmlText(string value) =>
        value.Replace("&", "&amp;")
            .Replace("<", "&lt;")
            .Replace(">", "&gt;")
            .Replace('\r', ' ')
            .Replace('\n', ' ');
}
