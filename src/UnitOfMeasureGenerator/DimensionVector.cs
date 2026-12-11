using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;

namespace UnitOfMeasureGenerator;

/// <summary>
/// A product of base dimensions raised to integer exponents, e.g. <c>Seconds^-1</c> for frequency.
/// Terms are kept sorted by dimension name and never contain zero exponents, so equal dimensions compare equal.
/// </summary>
internal sealed class DimensionVector : IEquatable<DimensionVector>
{
    private readonly KeyValuePair<string, int>[] _terms;

    private DimensionVector(IEnumerable<KeyValuePair<string, int>> terms)
    {
        _terms = terms
            .Where(t => t.Value != 0)
            .OrderBy(t => t.Key, StringComparer.Ordinal)
            .ToArray();
    }

    /// <summary>Gets the dimensionless vector.</summary>
    public static DimensionVector Dimensionless { get; } = new(Array.Empty<KeyValuePair<string, int>>());

    /// <summary>Gets the terms as (dimension, exponent) pairs, sorted by dimension name.</summary>
    public IReadOnlyList<KeyValuePair<string, int>> Terms => _terms;

    /// <summary>Gets a value indicating whether every exponent is zero.</summary>
    public bool IsDimensionless => _terms.Length == 0;

    /// <summary>Creates a vector for a single base dimension with exponent 1.</summary>
    public static DimensionVector Base(string dimension) => new(new[] { new KeyValuePair<string, int>(dimension, 1) });

    /// <summary>Multiplies two dimensions by adding exponents.</summary>
    public DimensionVector Multiply(DimensionVector other) => Combine(other, 1);

    /// <summary>Divides two dimensions by subtracting exponents.</summary>
    public DimensionVector Divide(DimensionVector other) => Combine(other, -1);

    /// <summary>Raises the dimension to an integer power.</summary>
    public DimensionVector Pow(int exponent) =>
        new(_terms.Select(t => new KeyValuePair<string, int>(t.Key, t.Value * exponent)));

    /// <summary>Parses the canonical form produced by <see cref="ToString"/>.</summary>
    /// <exception cref="FormatException">The text is not a valid canonical form; the message includes the text.</exception>
    public static DimensionVector Parse(string text)
    {
        if (!TryParse(text, out var result))
        {
            throw new FormatException("'" + text + "' is not a valid dimension.");
        }

        return result;
    }

    /// <summary>
    /// Attempts to parse the canonical form produced by <see cref="ToString"/>, accepting equivalent spellings
    /// such as surrounding spaces, <c>^1</c> or <c>^+2</c>. Null, empty, whitespace and <c>1</c> yield
    /// <see cref="Dimensionless"/>. Returns false, and sets <paramref name="result"/> to <see cref="Dimensionless"/>,
    /// instead of throwing when the text is malformed or an exponent does not fit in an <see cref="int"/>.
    /// </summary>
    public static bool TryParse(string? text, out DimensionVector result)
    {
        result = Dimensionless;
        if (string.IsNullOrWhiteSpace(text) || text == "1")
        {
            return true;
        }

        var sums = new Dictionary<string, long>(StringComparer.Ordinal);
        foreach (var part in text!.Split('*'))
        {
            var pieces = part.Trim().Split('^');
            if (pieces.Length > 2 || !IsValidName(pieces[0]))
            {
                return false;
            }

            var exponent = 1;
            if (pieces.Length == 2 &&
                !int.TryParse(pieces[1], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out exponent))
            {
                return false;
            }

            sums.TryGetValue(pieces[0], out var sum);
            sums[pieces[0]] = sum + exponent;
        }

        var terms = new List<KeyValuePair<string, int>>(sums.Count);
        foreach (var pair in sums)
        {
            if (pair.Value < int.MinValue || pair.Value > int.MaxValue)
            {
                return false;
            }

            terms.Add(new KeyValuePair<string, int>(pair.Key, (int)pair.Value));
        }

        result = new DimensionVector(terms);
        return true;
    }

    private static bool IsValidName(string name)
    {
        if (name.Length == 0 || char.IsDigit(name[0]))
        {
            return false;
        }

        foreach (var c in name)
        {
            if (!char.IsLetterOrDigit(c) && c != '_')
            {
                return false;
            }
        }

        return true;
    }

    private DimensionVector Combine(DimensionVector other, int sign)
    {
        var result = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var term in _terms)
        {
            result[term.Key] = term.Value;
        }

        foreach (var term in other._terms)
        {
            result.TryGetValue(term.Key, out var existing);
            result[term.Key] = existing + (sign * term.Value);
        }

        return new DimensionVector(result);
    }

    public bool Equals(DimensionVector? other)
    {
        if (other is null || other._terms.Length != _terms.Length)
        {
            return false;
        }

        for (var i = 0; i < _terms.Length; i++)
        {
            if (_terms[i].Key != other._terms[i].Key || _terms[i].Value != other._terms[i].Value)
            {
                return false;
            }
        }

        return true;
    }

    public override bool Equals(object? obj) => Equals(obj as DimensionVector);

    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(ToString());

    /// <summary>Returns the canonical form, e.g. <c>Bytes*Seconds^-1</c>, or <c>1</c> when dimensionless.</summary>
    public override string ToString()
    {
        if (_terms.Length == 0)
        {
            return "1";
        }

        var builder = new StringBuilder();
        foreach (var term in _terms)
        {
            if (builder.Length > 0)
            {
                builder.Append('*');
            }

            builder.Append(term.Key);
            if (term.Value != 1)
            {
                builder.Append('^').Append(term.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
        }

        return builder.ToString();
    }
}
