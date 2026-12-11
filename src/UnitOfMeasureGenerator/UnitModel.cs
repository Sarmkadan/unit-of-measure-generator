using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Text;

namespace UnitOfMeasureGenerator;

/// <summary>How a unit was declared.</summary>
internal enum UnitKind
{
    /// <summary>A new base dimension.</summary>
    Base,

    /// <summary>A scaled form of another unit (<c>Of</c> + <c>Scale</c>).</summary>
    Scaled,

    /// <summary>A product or quotient of two units.</summary>
    Derived,
}

/// <summary>
/// One unit declaration as written by the user. Pure data, value-equatable, safe to cache in the incremental pipeline.
/// </summary>
internal sealed record UnitModel(
    string Name,
    string Symbol,
    UnitKind Kind,
    string? Of,
    double Scale,
    bool IsInteger,
    bool IsLogarithmic,
    double LogFactor,
    string? Left,
    string? Operator,
    string? Right,
    LocationInfo? Location,
    bool IsAlias = false);

/// <summary>All units declared on a single partial static class.</summary>
internal sealed record UnitSetModel(
    string? Namespace,
    string ClassName,
    bool IsPublic,
    EquatableArray<UnitModel> Units,
    EquatableArray<DiagnosticInfo> Diagnostics);

/// <summary>Feature switches derived from what the target compilation references.</summary>
internal sealed record EmitOptions(bool SystemTextJson, bool GenericMath);

/// <summary>A value-equatable stand-in for <see cref="Microsoft.CodeAnalysis.Location"/>.</summary>
internal sealed record LocationInfo(string FilePath, TextSpan Span, LinePositionSpan LineSpan)
{
    public static LocationInfo? From(Location? location)
    {
        if (location is null || location.SourceTree is null)
        {
            return null;
        }

        return new LocationInfo(location.SourceTree.FilePath, location.SourceSpan, location.GetLineSpan().Span);
    }

    public Location ToLocation() => Location.Create(FilePath, Span, LineSpan);
}

/// <summary>A value-equatable diagnostic that is materialised only when sources are emitted.</summary>
internal sealed record DiagnosticInfo(string Id, LocationInfo? Location, EquatableArray<string> Arguments)
{
    public static DiagnosticInfo Create(DiagnosticDescriptor descriptor, LocationInfo? location, params string[] arguments) =>
        new(descriptor.Id, location, arguments.ToEquatableArray());

    public Diagnostic ToDiagnostic()
    {
        var descriptor = Descriptors.ById(Id);
        object[] args = new object[Arguments.Length];
        for (var i = 0; i < args.Length; i++)
        {
            args[i] = Arguments[i];
        }

        return Diagnostic.Create(descriptor, Location?.ToLocation(), args);
    }
}
