using System;

namespace UnitOfMeasureGenerator;

/// <summary>Snaps a scale ratio to a whole factor when it is one up to floating-point noise.</summary>
internal static class ScaleRatio
{
    private const double RelativeTolerance = 1e-12;

    /// <summary>
    /// Returns the factor to apply to a value and whether to divide by it instead of multiplying.
    /// A ratio within 1e-12 (relative) of a whole number is snapped to that whole number, so that a
    /// reciprocal such as 1 / 1e-9 is emitted as <c>Value / 1000000000d</c>, which is correctly rounded.
    /// Other ratios are returned unchanged with <c>Divide</c> set to <c>false</c>.
    /// </summary>
    public static (double Factor, bool Divide) Snap(double ratio)
    {
        if (ratio >= 1d && Math.Abs(ratio - Math.Round(ratio)) <= ratio * RelativeTolerance)
        {
            return (Math.Round(ratio), false);
        }

        if (ratio < 1d)
        {
            var inverse = 1d / ratio;
            if (Math.Abs(inverse - Math.Round(inverse)) <= inverse * RelativeTolerance)
            {
                return (Math.Round(inverse), true);
            }
        }

        return (ratio, false);
    }
}
