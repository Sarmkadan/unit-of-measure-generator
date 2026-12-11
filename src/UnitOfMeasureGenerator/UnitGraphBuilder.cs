using System;
using System.Collections.Generic;
using System.Linq;

namespace UnitOfMeasureGenerator;

/// <summary>A unit with its dimension and scale resolved against the rest of the set.</summary>
internal sealed class ResolvedUnit
{
    public ResolvedUnit(UnitModel model, DimensionVector dimension, double scale)
    {
        Model = model;
        Dimension = dimension;
        Scale = scale;
    }

    public UnitModel Model { get; }

    public string Name => Model.Name;

    /// <summary>Gets the dimension expressed in base units of this set.</summary>
    public DimensionVector Dimension { get; }

    /// <summary>Gets the factor that converts a value in this unit into the coherent (scale 1) unit of its dimension.</summary>
    public double Scale { get; }

    /// <summary>Gets a value indicating whether this unit is the representative unit of its dimension for arithmetic.</summary>
    public bool IsCanonical { get; internal set; }

    public string StorageType => Model.IsInteger ? "long" : "double";
}

/// <summary>The resolved unit set: every unit with its dimension, plus lookups used by the emitters.</summary>
internal sealed class UnitGraph
{
    private readonly Dictionary<DimensionVector, ResolvedUnit> _canonical;

    public UnitGraph(IReadOnlyList<ResolvedUnit> units, IReadOnlyList<DiagnosticInfo> diagnostics)
    {
        Units = units;
        Diagnostics = diagnostics;
        _canonical = SelectCanonical(units);
        foreach (var unit in _canonical.Values)
        {
            unit.IsCanonical = true;
        }
    }

    /// <summary>Gets a value indicating whether the unit may represent its dimension in arithmetic: linear, scale 1 and not an alias.</summary>
    public static bool CanBeCanonical(ResolvedUnit unit) =>
        !unit.Model.IsLogarithmic && !unit.Model.IsAlias && Math.Abs(unit.Scale - 1d) < 1e-12;

    /// <summary>
    /// Picks one canonical unit per dimension from <paramref name="units"/>, which must be in declaration order.
    /// Base and derived units beat scaled ones, double storage beats integer storage, and the earliest declaration breaks ties,
    /// so the result type of arithmetic does not depend on the order of attributes.
    /// </summary>
    public static Dictionary<DimensionVector, ResolvedUnit> SelectCanonical(IEnumerable<ResolvedUnit> units)
    {
        var best = new Dictionary<DimensionVector, ResolvedUnit>();
        foreach (var unit in units)
        {
            if (!CanBeCanonical(unit))
            {
                continue;
            }

            if (!best.TryGetValue(unit.Dimension, out var current) || Rank(unit) < Rank(current))
            {
                best[unit.Dimension] = unit;
            }
        }

        return best;
    }

    /// <summary>Lower is preferred: non-scaled before scaled, then double before integer.</summary>
    private static int Rank(ResolvedUnit unit) =>
        (unit.Model.Kind == UnitKind.Scaled ? 2 : 0) + (unit.Model.IsInteger ? 1 : 0);

    public IReadOnlyList<ResolvedUnit> Units { get; }

    public IReadOnlyList<DiagnosticInfo> Diagnostics { get; }

    /// <summary>Returns the canonical unit for a dimension, if the set declares one.</summary>
    public ResolvedUnit? CanonicalFor(DimensionVector dimension) =>
        _canonical.TryGetValue(dimension, out var unit) ? unit : null;

    /// <summary>Returns the other linear units that share a dimension with <paramref name="unit"/>.</summary>
    public IEnumerable<ResolvedUnit> SameDimension(ResolvedUnit unit) =>
        Units.Where(u => !ReferenceEquals(u, unit) && !u.Model.IsLogarithmic && u.Dimension.Equals(unit.Dimension));
}

/// <summary>
/// Resolves references between units (Of, Left, Right), computing dimension vectors and scale factors,
/// and detects unknown, duplicate and circular declarations.
/// </summary>
internal static class UnitGraphBuilder
{
    /// <summary>Bounds on accepted scales; any two accepted scales have a finite, non-zero ratio in double.</summary>
    private const double MaxScale = 1e150;
    private const double MinScale = 1e-150;

    /// <summary>Names the generated code uses for its own members and injected types; a unit with one of them cannot be emitted.</summary>
    private static readonly string[] ReservedNames =
    {
        "Value", "Symbol", "Unit", "Quantity", "UnitAttribute", "QuantityAttribute", "DerivedUnitAttribute", "DerivedUnit",
    };

    private const string JsonConverterSuffix = "JsonConverter";

    /// <summary>
    /// Builds the graph of a unit set. Units whose name clashes with generated code (reserved names, the set class,
    /// or the JSON converter of another unit) are reported with UOMG004 and left out; the rest of the set still resolves.
    /// </summary>
    public static UnitGraph Build(IEnumerable<UnitModel> models, string? setClassName = null)
    {
        var diagnostics = new List<DiagnosticInfo>();
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var declared = new List<UnitModel>();
        foreach (var model in models)
        {
            if (ReservedReason(model.Name, setClassName) is { } reason)
            {
                diagnostics.Add(DiagnosticInfo.Create(Descriptors.InvalidDeclaration, model.Location, model.Name, reason));
                continue;
            }

            if (!seen.Add(model.Name))
            {
                diagnostics.Add(DiagnosticInfo.Create(Descriptors.DuplicateUnit, model.Location, model.Name));
                continue;
            }

            declared.Add(model);
        }

        var ordered = new List<UnitModel>();
        foreach (var model in declared)
        {
            var owner = model.Name.EndsWith(JsonConverterSuffix, StringComparison.Ordinal)
                ? model.Name.Substring(0, model.Name.Length - JsonConverterSuffix.Length)
                : null;
            if (owner is not null && seen.Contains(owner))
            {
                diagnostics.Add(DiagnosticInfo.Create(Descriptors.InvalidDeclaration, model.Location, model.Name, "the name collides with the generated JSON converter of '" + owner + "'"));
                continue;
            }

            ordered.Add(model);
        }

        var byName = ordered.ToDictionary(m => m.Name, StringComparer.Ordinal);
        var resolved = new Dictionary<string, ResolvedUnit?>(StringComparer.Ordinal);
        var visiting = new HashSet<string>(StringComparer.Ordinal);
        var result = new List<ResolvedUnit>();
        foreach (var model in ordered)
        {
            var unit = Resolve(model.Name, byName, resolved, visiting, diagnostics);
            if (unit is not null)
            {
                result.Add(unit);
            }
        }

        ValidateDimensions(result, diagnostics);
        ValidateSymbols(result, diagnostics);
        return new UnitGraph(result, diagnostics);
    }

    /// <summary>Returns why a unit name cannot be emitted, or null when it does not clash with generated code.</summary>
    private static string? ReservedReason(string name, string? setClassName)
    {
        if (Array.IndexOf(ReservedNames, name) >= 0)
        {
            return "the name is reserved: the generated code already declares a member or type with it";
        }

        if (setClassName is not null && name == setClassName)
        {
            return "the name is the same as the unit set class '" + setClassName + "'";
        }

        return null;
    }

    /// <summary>Reports every unit whose symbol was already used by an earlier unit of the same dimension.</summary>
    private static void ValidateSymbols(List<ResolvedUnit> units, List<DiagnosticInfo> diagnostics)
    {
        var bySymbol = new Dictionary<(DimensionVector Dimension, string Symbol), ResolvedUnit>();
        foreach (var unit in units)
        {
            var key = (unit.Dimension, unit.Model.Symbol);
            if (bySymbol.TryGetValue(key, out var first))
            {
                diagnostics.Add(DiagnosticInfo.Create(Descriptors.DuplicateSymbol, unit.Model.Location, unit.Name, unit.Model.Symbol, first.Name));
            }
            else
            {
                bySymbol.Add(key, unit);
            }
        }
    }

    /// <summary>
    /// Checks aliases against the canonical unit of their dimension, and reports every other scale-1 linear unit
    /// that shares a dimension with the canonical unit. The canonical unit is chosen by <see cref="UnitGraph.SelectCanonical"/>.
    /// </summary>
    private static void ValidateDimensions(List<ResolvedUnit> units, List<DiagnosticInfo> diagnostics)
    {
        var canonical = UnitGraph.SelectCanonical(units);

        foreach (var unit in units.Where(u => u.Model.IsAlias))
        {
            if (unit.Model.Kind != UnitKind.Scaled
                || Math.Abs(unit.Scale - 1d) >= 1e-12
                || !canonical.ContainsKey(unit.Dimension))
            {
                diagnostics.Add(DiagnosticInfo.Create(Descriptors.InvalidDeclaration, unit.Model.Location, unit.Name, "an alias must be declared with Of, resolve to scale 1 and share its dimension with a canonical unit"));
            }
        }

        foreach (var unit in units.Where(u => !u.Model.IsAlias && UnitGraph.CanBeCanonical(u)))
        {
            if (canonical.TryGetValue(unit.Dimension, out var first) && !ReferenceEquals(first, unit))
            {
                diagnostics.Add(DiagnosticInfo.Create(Descriptors.DuplicateDimension, unit.Model.Location, unit.Name, first.Name));
            }
        }
    }

    private static ResolvedUnit? Resolve(
        string name,
        Dictionary<string, UnitModel> byName,
        Dictionary<string, ResolvedUnit?> resolved,
        HashSet<string> visiting,
        List<DiagnosticInfo> diagnostics)
    {
        if (resolved.TryGetValue(name, out var done))
        {
            return done;
        }

        var model = byName[name];
        if (!visiting.Add(name))
        {
            diagnostics.Add(DiagnosticInfo.Create(Descriptors.CircularUnit, model.Location, name));
            resolved[name] = null;
            return null;
        }

        ResolvedUnit? unit = model.Kind switch
        {
            UnitKind.Base => new ResolvedUnit(model, DimensionVector.Base(model.Name), 1d),
            UnitKind.Scaled => ResolveScaled(model, byName, resolved, visiting, diagnostics),
            _ => ResolveDerived(model, byName, resolved, visiting, diagnostics),
        };

        visiting.Remove(name);
        if (resolved.TryGetValue(name, out var existing))
        {
            return existing;
        }

        resolved[name] = unit;
        return unit;
    }

    private static ResolvedUnit? ResolveScaled(
        UnitModel model,
        Dictionary<string, UnitModel> byName,
        Dictionary<string, ResolvedUnit?> resolved,
        HashSet<string> visiting,
        List<DiagnosticInfo> diagnostics)
    {
        if (model.IsLogarithmic)
        {
            diagnostics.Add(DiagnosticInfo.Create(Descriptors.InvalidDeclaration, model.Location, model.Name, "a logarithmic unit cannot be a scaled form of another unit"));
            return null;
        }

        var target = Reference(model, model.Of!, byName, resolved, visiting, diagnostics);
        if (target is null)
        {
            return null;
        }

        var scale = model.Scale * target.Scale;
        if (!IsUsableScale(scale))
        {
            diagnostics.Add(DiagnosticInfo.Create(Descriptors.InvalidDeclaration, model.Location, model.Name, "the combined scale relative to the base unit is outside the representable range"));
            return null;
        }

        return new ResolvedUnit(model, target.Dimension, scale);
    }

    /// <summary>Checks that a scale is positive, finite and within the bounds that keep pairwise conversion ratios finite.</summary>
    private static bool IsUsableScale(double scale) =>
        scale > 0 && !double.IsInfinity(scale) && !double.IsNaN(scale) && scale >= MinScale && scale <= MaxScale;

    private static ResolvedUnit? ResolveDerived(
        UnitModel model,
        Dictionary<string, UnitModel> byName,
        Dictionary<string, ResolvedUnit?> resolved,
        HashSet<string> visiting,
        List<DiagnosticInfo> diagnostics)
    {
        var left = Reference(model, model.Left!, byName, resolved, visiting, diagnostics);
        var right = Reference(model, model.Right!, byName, resolved, visiting, diagnostics);
        if (left is null || right is null)
        {
            return null;
        }

        var dimension = model.Operator == "*" ? left.Dimension.Multiply(right.Dimension) : left.Dimension.Divide(right.Dimension);
        if (dimension.IsDimensionless)
        {
            diagnostics.Add(DiagnosticInfo.Create(Descriptors.InvalidDeclaration, model.Location, model.Name, "the derived dimension is dimensionless; use a plain double"));
            return null;
        }

        var scale = model.Operator == "*" ? left.Scale * right.Scale : left.Scale / right.Scale;
        if (!IsUsableScale(scale))
        {
            diagnostics.Add(DiagnosticInfo.Create(Descriptors.InvalidDeclaration, model.Location, model.Name, "the combined scale relative to the base unit is outside the representable range"));
            return null;
        }

        return new ResolvedUnit(model, dimension, scale);
    }

    private static ResolvedUnit? Reference(
        UnitModel owner,
        string name,
        Dictionary<string, UnitModel> byName,
        Dictionary<string, ResolvedUnit?> resolved,
        HashSet<string> visiting,
        List<DiagnosticInfo> diagnostics)
    {
        if (!byName.ContainsKey(name))
        {
            diagnostics.Add(DiagnosticInfo.Create(Descriptors.UnknownUnit, owner.Location, owner.Name, name));
            return null;
        }

        var target = Resolve(name, byName, resolved, visiting, diagnostics);
        if (target is not null && target.Model.IsLogarithmic)
        {
            diagnostics.Add(DiagnosticInfo.Create(Descriptors.InvalidDeclaration, owner.Location, owner.Name, $"logarithmic unit '{name}' cannot be combined with other units"));
            return null;
        }

        return target;
    }
}
