using System;
using System.Linq;
using Microsoft.CodeAnalysis;

namespace UnitOfMeasureGenerator;

/// <summary>
/// All diagnostics reported by the generator (UOMG) and the unit-mixing analyzer (UOM).
/// </summary>
internal static class Descriptors
{
    private const string GeneratorCategory = "UnitOfMeasure.Generator";
    private const string UsageCategory = "UnitOfMeasure.Usage";

    public static readonly DiagnosticDescriptor UnknownUnit = new(
        "UOMG001", "Unknown unit", "Unit '{0}' references unknown unit '{1}'", GeneratorCategory, DiagnosticSeverity.Error, true);

    public static readonly DiagnosticDescriptor DuplicateUnit = new(
        "UOMG002", "Duplicate unit", "Unit '{0}' is declared more than once", GeneratorCategory, DiagnosticSeverity.Error, true);

    public static readonly DiagnosticDescriptor CircularUnit = new(
        "UOMG003", "Circular unit definition", "Unit '{0}' is defined in terms of itself", GeneratorCategory, DiagnosticSeverity.Error, true);

    public static readonly DiagnosticDescriptor InvalidDeclaration = new(
        "UOMG004", "Invalid unit declaration", "Unit '{0}' is invalid: {1}", GeneratorCategory, DiagnosticSeverity.Error, true);

    public static readonly DiagnosticDescriptor NotPartialStatic = new(
        "UOMG005", "Unit set must be a partial static class", "Class '{0}' declares units and must be 'static partial'", GeneratorCategory, DiagnosticSeverity.Error, true);

    public static readonly DiagnosticDescriptor DuplicateDimension = new(
        "UOMG006", "Unit duplicates the dimension of another unit", "Unit '{0}' duplicates the dimension of '{1}', which is already canonical; declare it with Alias = true to convert implicitly", GeneratorCategory, DiagnosticSeverity.Warning, true);

    public static readonly DiagnosticDescriptor InvalidSymbol = new(
        "UOMG007", "Invalid unit symbol", "Unit '{0}' has invalid symbol '{1}': {2}", GeneratorCategory, DiagnosticSeverity.Error, true);

    public static readonly DiagnosticDescriptor DuplicateSymbol = new(
        "UOMG008", "Unit symbol duplicates another symbol in its dimension", "Unit '{0}' uses symbol '{1}', which '{2}' already uses in the same dimension", GeneratorCategory, DiagnosticSeverity.Error, true);

    public static readonly DiagnosticDescriptor ValueAcrossUnits = new(
        "UOM001", "Raw value passed across units", "'{0}.Value' is passed into '{1}'; convert the quantity instead of reinterpreting its number", UsageCategory, DiagnosticSeverity.Warning, true);

    public static readonly DiagnosticDescriptor ComparisonAcrossUnits = new(
        "UOM002", "Raw values of different units compared", "Comparing '{0}.Value' with '{1}.Value' compares numbers of different units ({2} vs {3})", UsageCategory, DiagnosticSeverity.Warning, true);

    public static readonly DiagnosticDescriptor ArithmeticAcrossUnits = new(
        "UOM003", "Raw values of different units mixed", "Adding or subtracting '{0}.Value' and '{1}.Value' mixes numbers of different units", UsageCategory, DiagnosticSeverity.Warning, true);

    public static readonly DiagnosticDescriptor LogarithmicLinearAddition = new(
        "UOM004", "Logarithmic unit used in linear addition", "'{0}' is logarithmic; adding or subtracting its raw value linearly is not meaningful, use ToLinear() or the quantity operators", UsageCategory, DiagnosticSeverity.Warning, true);

    private static readonly DiagnosticDescriptor[] All =
    {
        UnknownUnit, DuplicateUnit, CircularUnit, InvalidDeclaration, NotPartialStatic, DuplicateDimension,
        InvalidSymbol, DuplicateSymbol, ValueAcrossUnits, ComparisonAcrossUnits, ArithmeticAcrossUnits, LogarithmicLinearAddition,
    };

    public static DiagnosticDescriptor ById(string id) =>
        All.FirstOrDefault(d => d.Id == id) ?? throw new ArgumentOutOfRangeException(nameof(id), id, "Unknown diagnostic id.");
}
