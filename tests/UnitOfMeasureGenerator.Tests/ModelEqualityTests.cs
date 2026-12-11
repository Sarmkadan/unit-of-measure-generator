using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;
using Microsoft.CodeAnalysis.Text;

namespace UnitOfMeasureGenerator.Tests;

public class ModelEqualityTests
{
    private static UnitModel Unit(
        string name = "Meter",
        string symbol = "m",
        UnitKind kind = UnitKind.Base,
        string? of = null,
        double scale = 1,
        bool isInteger = false,
        bool isLogarithmic = false,
        double logFactor = 20,
        string? left = null,
        string? op = null,
        string? right = null,
        LocationInfo? location = null) =>
        new(name, symbol, kind, of, scale, isInteger, isLogarithmic, logFactor, left, op, right, location);

    private static LocationInfo Location(int start = 0) =>
        new("src/Units.cs", new TextSpan(start, 4), new LinePositionSpan(new LinePosition(1, 0), new LinePosition(1, 4)));

    private static DiagnosticInfo Diagnostic(string arg = "A") =>
        DiagnosticInfo.Create(Descriptors.ById("UOMG001"), null, arg, "B");

    private static UnitSetModel UnitSet(EquatableArray<UnitModel> units, EquatableArray<DiagnosticInfo>? diagnostics = null) =>
        new("Demo", "Units", true, units, diagnostics ?? EquatableArray<DiagnosticInfo>.Empty);

    [Fact]
    public void EquatableArray_Default_EqualsEmpty()
    {
        var defaultArray = default(EquatableArray<string>);
        var empty = EquatableArray<string>.Empty;

        Assert.True(defaultArray.Equals(empty));
        Assert.True(empty.Equals(defaultArray));
        Assert.Equal(empty.GetHashCode(), defaultArray.GetHashCode());
        Assert.Equal(0, defaultArray.Length);
        Assert.Empty(defaultArray);
        Assert.True(defaultArray.Items.IsEmpty);
    }

    [Fact]
    public void EquatableArray_SameElements_EqualAndSameHash()
    {
        var first = new[] { "a", "b", "c" }.ToEquatableArray();
        var second = new[] { "a", "b", "c" }.ToEquatableArray();

        Assert.True(first.Equals(second));
        Assert.True(first.Equals((object)second));
        Assert.Equal(first.GetHashCode(), second.GetHashCode());
    }

    [Fact]
    public void EquatableArray_DifferentOrder_NotEqual()
    {
        var first = new[] { "a", "b" }.ToEquatableArray();
        var second = new[] { "b", "a" }.ToEquatableArray();

        Assert.False(first.Equals(second));
    }

    [Fact]
    public void EquatableArray_DifferentLength_NotEqual()
    {
        var shorter = new[] { "a" }.ToEquatableArray();
        var longer = new[] { "a", "a" }.ToEquatableArray();

        Assert.False(shorter.Equals(longer));
        Assert.False(longer.Equals(shorter));
        Assert.False(EquatableArray<string>.Empty.Equals(shorter));
    }

    [Fact]
    public void EquatableArray_OperatorsMatchEquals()
    {
        var a = new[] { "x", "y" }.ToEquatableArray();
        var same = new[] { "x", "y" }.ToEquatableArray();
        var other = new[] { "y", "x" }.ToEquatableArray();

        Assert.True(a == same);
        Assert.False(a != same);
        Assert.False(a == other);
        Assert.True(a != other);
        Assert.True(default(EquatableArray<string>) == EquatableArray<string>.Empty);
    }

    [Fact]
    public void UnitModel_EqualWhenAllFieldsEqual()
    {
        var first = Unit(of: "Base", scale: 2, left: "A", op: "*", right: "B", location: Location());
        var second = Unit(of: "Base", scale: 2, left: "A", op: "*", right: "B", location: Location());

        Assert.Equal(first, second);
        Assert.Equal(first.GetHashCode(), second.GetHashCode());
    }

    [Fact]
    public void UnitModel_DifferentName_NotEqual()
    {
        Assert.NotEqual(Unit(), Unit(name: "Metre"));
    }

    [Fact]
    public void UnitModel_DifferentSymbol_NotEqual()
    {
        Assert.NotEqual(Unit(), Unit(symbol: "M"));
    }

    [Fact]
    public void UnitModel_DifferentKind_NotEqual()
    {
        Assert.NotEqual(Unit(), Unit(kind: UnitKind.Derived));
    }

    [Fact]
    public void UnitModel_DifferentOf_NotEqual()
    {
        Assert.NotEqual(Unit(kind: UnitKind.Scaled, of: "Km"), Unit(kind: UnitKind.Scaled, of: "Mile"));
    }

    [Fact]
    public void UnitModel_DifferentScale_NotEqual()
    {
        Assert.NotEqual(Unit(scale: 1), Unit(scale: 1000));
    }

    [Fact]
    public void UnitModel_DifferentIsInteger_NotEqual()
    {
        Assert.NotEqual(Unit(isInteger: false), Unit(isInteger: true));
    }

    [Fact]
    public void UnitModel_DifferentIsLogarithmic_NotEqual()
    {
        Assert.NotEqual(Unit(isLogarithmic: false), Unit(isLogarithmic: true));
    }

    [Fact]
    public void UnitModel_DifferentLogFactor_NotEqual()
    {
        Assert.NotEqual(Unit(isLogarithmic: true, logFactor: 20), Unit(isLogarithmic: true, logFactor: 10));
    }

    [Fact]
    public void UnitModel_DifferentLeft_NotEqual()
    {
        Assert.NotEqual(Unit(kind: UnitKind.Derived, left: "A", op: "*", right: "B"), Unit(kind: UnitKind.Derived, left: "C", op: "*", right: "B"));
    }

    [Fact]
    public void UnitModel_DifferentOperator_NotEqual()
    {
        Assert.NotEqual(Unit(kind: UnitKind.Derived, left: "A", op: "*", right: "B"), Unit(kind: UnitKind.Derived, left: "A", op: "/", right: "B"));
    }

    [Fact]
    public void UnitModel_DifferentRight_NotEqual()
    {
        Assert.NotEqual(Unit(kind: UnitKind.Derived, left: "A", op: "*", right: "B"), Unit(kind: UnitKind.Derived, left: "A", op: "*", right: "C"));
    }

    [Fact]
    public void UnitModel_DifferentLocation_NotEqual()
    {
        Assert.NotEqual(Unit(location: Location(0)), Unit(location: Location(10)));
        Assert.NotEqual(Unit(location: Location()), Unit(location: null));
    }

    [Fact]
    public void UnitSetModel_EqualityIncludesUnitsAndDiagnostics()
    {
        var units = new[] { Unit(), Unit(name: "Second", symbol: "s") }.ToEquatableArray();
        var diagnostics = new[] { Diagnostic() }.ToEquatableArray();

        Assert.Equal(UnitSet(units, diagnostics), UnitSet(new[] { Unit(), Unit(name: "Second", symbol: "s") }.ToEquatableArray(), new[] { Diagnostic() }.ToEquatableArray()));

        Assert.NotEqual(UnitSet(units, diagnostics), UnitSet(new[] { Unit() }.ToEquatableArray(), diagnostics));
        Assert.NotEqual(UnitSet(units, diagnostics), UnitSet(units, new[] { Diagnostic(arg: "C") }.ToEquatableArray()));
        Assert.NotEqual(UnitSet(units, diagnostics), UnitSet(units));
    }

    [Fact]
    public void LocationInfo_From_Null_And_NoSyntaxTree_ReturnNull()
    {
        Assert.Null(LocationInfo.From(null));
        Assert.Null(LocationInfo.From(Microsoft.CodeAnalysis.Location.None));
    }

    [Fact]
    public void LocationInfo_RoundTripsThroughToLocation()
    {
        const string path = "src/Units.cs";
        var tree = CSharpSyntaxTree.ParseText("namespace Demo;\n[Unit(\"A\")]\npublic static partial class Units { }\n", path: path);
        var original = tree.GetRoot().DescendantNodes().OfType<AttributeSyntax>().Single().GetLocation();

        var roundTripped = LocationInfo.From(original)!.ToLocation();

        Assert.Equal(original.GetLineSpan().Path, roundTripped.GetLineSpan().Path);
        Assert.Equal(path, roundTripped.GetLineSpan().Path);
        Assert.Equal(original.SourceSpan, roundTripped.SourceSpan);
        Assert.Equal(original.GetLineSpan().Span, roundTripped.GetLineSpan().Span);
    }

    [Fact]
    public void DiagnosticInfo_ToDiagnostic_FormatsArguments()
    {
        var diagnostic = Diagnostic("A").ToDiagnostic();

        Assert.Equal("UOMG001", diagnostic.Id);
        Assert.Equal(DiagnosticSeverity.Error, diagnostic.Severity);
        var message = diagnostic.GetMessage(System.Globalization.CultureInfo.InvariantCulture);
        Assert.Contains("A", message, StringComparison.Ordinal);
        Assert.Contains("B", message, StringComparison.Ordinal);
    }

    [Fact]
    public void Descriptors_ById_UnknownId_Throws()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Descriptors.ById("UOMG999"));
    }
}
