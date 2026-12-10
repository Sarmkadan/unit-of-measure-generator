using System;
using System.Collections.Generic;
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
    public static DimensionVector Parse(string text)
    {
        if (string.IsNullOrWhiteSpace(text) || text == "1")
        {
            return Dimensionless;
        }

        var terms = new List<KeyValuePair<string, int>>();
        foreach (var part in text.Split('*'))
        {
            var caret = part.IndexOf('^');
            if (caret < 0)
            {
                terms.Add(new KeyValuePair<string, int>(part.Trim(), 1));
            }
            else
            {
                var exponent = int.Parse(part.Substring(caret + 1), System.Globalization.CultureInfo.InvariantCulture);
                terms.Add(new KeyValuePair<string, int>(part.Substring(0, caret).Trim(), exponent));
            }
        }

        return new DimensionVector(terms
            .GroupBy(t => t.Key, StringComparer.Ordinal)
            .Select(g => new KeyValuePair<string, int>(g.Key, g.Sum(t => t.Value))));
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
