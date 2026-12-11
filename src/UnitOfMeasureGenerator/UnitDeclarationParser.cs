using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.CSharp.Syntax;

namespace UnitOfMeasureGenerator;

/// <summary>
/// Reads <c>[Unit]</c> and <c>[DerivedUnit]</c> declarations from a class.
/// Works on syntax plus constant folding, because <c>typeof(Hertz)</c> refers to a type that does not exist yet.
/// </summary>
internal static class UnitDeclarationParser
{
    public static UnitSetModel Parse(GeneratorAttributeSyntaxContext context, CancellationToken cancellationToken)
    {
        var classSyntax = (ClassDeclarationSyntax)context.TargetNode;
        var symbol = (INamedTypeSymbol)context.TargetSymbol;
        var diagnostics = new List<DiagnosticInfo>();

        var isStatic = classSyntax.Modifiers.Any(SyntaxKind.StaticKeyword);
        var isPartial = classSyntax.Modifiers.Any(SyntaxKind.PartialKeyword);
        if (!isStatic || !isPartial)
        {
            diagnostics.Add(DiagnosticInfo.Create(Descriptors.NotPartialStatic, LocationInfo.From(classSyntax.Identifier.GetLocation()), symbol.Name));
        }

        var units = new List<UnitModel>();
        foreach (var attribute in classSyntax.AttributeLists.SelectMany(l => l.Attributes))
        {
            cancellationToken.ThrowIfCancellationRequested();
            var name = SimpleName(attribute.Name);
            if (name is "Unit" or "UnitAttribute")
            {
                var unit = ParseUnit(attribute, context.SemanticModel, diagnostics, cancellationToken);
                if (unit is not null)
                {
                    units.Add(unit);
                }
            }
            else if (name is "DerivedUnit" or "DerivedUnitAttribute")
            {
                var unit = ParseDerived(attribute, context.SemanticModel, diagnostics, cancellationToken);
                if (unit is not null)
                {
                    units.Add(unit);
                }
            }
        }

        var ns = symbol.ContainingNamespace.IsGlobalNamespace ? null : symbol.ContainingNamespace.ToDisplayString();
        return new UnitSetModel(ns, symbol.Name, units.ToEquatableArray(), diagnostics.ToEquatableArray());
    }

    private static UnitModel? ParseUnit(AttributeSyntax attribute, SemanticModel model, List<DiagnosticInfo> diagnostics, CancellationToken ct)
    {
        var location = LocationInfo.From(attribute.GetLocation());
        var positional = Positional(attribute);
        if (positional.Count < 1 || Constant(positional[0], model, ct) is not string name || !IsIdentifier(name))
        {
            diagnostics.Add(DiagnosticInfo.Create(Descriptors.InvalidDeclaration, location, attribute.ToString(), "the first argument must be a valid C# identifier"));
            return null;
        }

        string? symbol = null;
        string? of = null;
        var scale = 1d;
        var isInteger = false;
        var isLog = false;
        var logFactor = 20d;
        var isAlias = false;
        var scaleSupplied = false;
        var logFactorSupplied = false;
        foreach (var (key, expression) in Named(attribute))
        {
            switch (key)
            {
                case "Symbol":
                    symbol = Constant(expression, model, ct) as string;
                    break;
                case "Of":
                    of = TypeOfName(expression);
                    break;
                case "Alias":
                    isAlias = Constant(expression, model, ct) is true;
                    break;
                case "Scale":
                    scale = ToDouble(Constant(expression, model, ct)) ?? double.NaN;
                    scaleSupplied = true;
                    break;
                case "Integer":
                    isInteger = Constant(expression, model, ct) is true;
                    break;
                case "Logarithmic":
                    isLog = Constant(expression, model, ct) is true;
                    break;
                case "LogFactor":
                    logFactor = ToDouble(Constant(expression, model, ct)) ?? double.NaN;
                    logFactorSupplied = true;
                    break;
            }
        }

        if (double.IsNaN(scale) || double.IsInfinity(scale) || scale <= 0)
        {
            diagnostics.Add(DiagnosticInfo.Create(Descriptors.InvalidDeclaration, location, name, "Scale must be a positive finite constant"));
            return null;
        }

        if (isLog && (double.IsNaN(logFactor) || double.IsInfinity(logFactor) || logFactor <= 0))
        {
            diagnostics.Add(DiagnosticInfo.Create(Descriptors.InvalidDeclaration, location, name, "LogFactor must be a positive finite constant"));
            return null;
        }

        if (isLog && isInteger)
        {
            diagnostics.Add(DiagnosticInfo.Create(Descriptors.InvalidDeclaration, location, name, "a logarithmic unit cannot use integer storage"));
            return null;
        }

        if (scaleSupplied && scale != 1 && of is null)
        {
            diagnostics.Add(DiagnosticInfo.Create(Descriptors.InvalidDeclaration, location, name, "Scale requires Of = typeof(...)"));
            return null;
        }

        if (logFactorSupplied && !isLog)
        {
            diagnostics.Add(DiagnosticInfo.Create(Descriptors.InvalidDeclaration, location, name, "LogFactor requires Logarithmic = true"));
            return null;
        }

        var effectiveSymbol = symbol ?? name;
        if (SymbolProblem(effectiveSymbol) is { } symbolProblem)
        {
            diagnostics.Add(DiagnosticInfo.Create(Descriptors.InvalidSymbol, location, name, effectiveSymbol, symbolProblem));
            return null;
        }

        return new UnitModel(
            name,
            effectiveSymbol,
            of is null ? UnitKind.Base : UnitKind.Scaled,
            of,
            scale,
            isInteger,
            isLog,
            logFactor,
            null,
            null,
            null,
            location,
            isAlias);
    }

    private static UnitModel? ParseDerived(AttributeSyntax attribute, SemanticModel model, List<DiagnosticInfo> diagnostics, CancellationToken ct)
    {
        var location = LocationInfo.From(attribute.GetLocation());
        var positional = Positional(attribute);
        if (positional.Count != 4
            || Constant(positional[0], model, ct) is not string name
            || !IsIdentifier(name))
        {
            diagnostics.Add(DiagnosticInfo.Create(Descriptors.InvalidDeclaration, location, attribute.ToString(), "expected (name, typeof(Left), \"*\" or \"/\", typeof(Right))"));
            return null;
        }

        var left = TypeOfName(positional[1]);
        var op = Constant(positional[2], model, ct) as string;
        var right = TypeOfName(positional[3]);
        if (left is null || right is null || (op != "*" && op != "/"))
        {
            diagnostics.Add(DiagnosticInfo.Create(Descriptors.InvalidDeclaration, location, name, "expected (name, typeof(Left), \"*\" or \"/\", typeof(Right))"));
            return null;
        }

        string? symbol = null;
        var isInteger = false;
        foreach (var (key, expression) in Named(attribute))
        {
            if (key == "Symbol")
            {
                symbol = Constant(expression, model, ct) as string;
            }
            else if (key == "Integer")
            {
                isInteger = Constant(expression, model, ct) is true;
            }
        }

        var effectiveSymbol = symbol ?? name;
        if (SymbolProblem(effectiveSymbol) is { } symbolProblem)
        {
            diagnostics.Add(DiagnosticInfo.Create(Descriptors.InvalidSymbol, location, name, effectiveSymbol, symbolProblem));
            return null;
        }

        return new UnitModel(
            name,
            effectiveSymbol,
            UnitKind.Derived,
            null,
            1d,
            isInteger,
            false,
            20d,
            left,
            op,
            right,
            location);
    }

    private static List<ExpressionSyntax> Positional(AttributeSyntax attribute)
    {
        if (attribute.ArgumentList is null)
        {
            return new List<ExpressionSyntax>();
        }

        // Constructor slots: both attributes take name at 0; DerivedUnit takes left, op and right at 1-3.
        var slots = new List<ExpressionSyntax?>();
        var next = 0;
        foreach (var argument in attribute.ArgumentList.Arguments)
        {
            if (argument.NameEquals is not null)
            {
                continue;
            }

            int index;
            if (argument.NameColon is { } nameColon)
            {
                index = nameColon.Name.Identifier.ValueText switch
                {
                    "name" => 0,
                    "left" => 1,
                    "op" => 2,
                    "right" => 3,
                    _ => -1,
                };
                if (index < 0)
                {
                    continue;
                }
            }
            else
            {
                while (next < slots.Count && slots[next] is not null)
                {
                    next++;
                }

                index = next;
            }

            while (slots.Count <= index)
            {
                slots.Add(null);
            }

            slots[index] = argument.Expression;
        }

        // A hole below the last filled slot means a required argument is missing; an empty list makes the caller report UOMG004.
        if (slots.Any(s => s is null))
        {
            return new List<ExpressionSyntax>();
        }

        return slots.Select(s => s!).ToList();
    }

    private static IEnumerable<(string Key, ExpressionSyntax Expression)> Named(AttributeSyntax attribute) =>
        attribute.ArgumentList?.Arguments
            .Where(a => a.NameEquals is not null)
            .Select(a => (a.NameEquals!.Name.Identifier.ValueText, a.Expression))
        ?? Enumerable.Empty<(string, ExpressionSyntax)>();

    private static object? Constant(ExpressionSyntax expression, SemanticModel model, CancellationToken ct)
    {
        var value = model.GetConstantValue(expression, ct);
        return value.HasValue ? value.Value : null;
    }

    private static double? ToDouble(object? value) => value switch
    {
        double d => d,
        float f => f,
        int i => i,
        long l => l,
        uint u => u,
        ulong ul => ul,
        short s => s,
        ushort us => us,
        byte b => b,
        sbyte sb => sb,
        char c => c,
        decimal m => (double)m,
        _ => null,
    };

    private static string? TypeOfName(ExpressionSyntax expression) =>
        expression is TypeOfExpressionSyntax typeOf ? SimpleName(typeOf.Type) : null;

    private static string SimpleName(TypeSyntax type) => type switch
    {
        QualifiedNameSyntax qualified => qualified.Right.Identifier.ValueText,
        AliasQualifiedNameSyntax alias => alias.Name.Identifier.ValueText,
        SimpleNameSyntax simple => simple.Identifier.ValueText,
        _ => type.ToString(),
    };

    /// <summary>
    /// Returns why <paramref name="symbol"/> cannot be used for parsing and formatting, or <c>null</c> if it can.
    /// The generated TryParse strips the symbol from the end of the input, so a symbol that starts like a number
    /// or looks like an exponent (<c>e</c>, <c>E3</c>) would let the same text read as different quantities.
    /// </summary>
    private static string? SymbolProblem(string symbol)
    {
        if (string.IsNullOrWhiteSpace(symbol))
        {
            return "the symbol must not be empty or whitespace";
        }

        var first = symbol[0];
        if (first is >= '0' and <= '9' or '+' or '-' or '.' or ',')
        {
            return "the symbol must not start with a digit, a sign or a decimal separator";
        }

        if (first is 'e' or 'E' && symbol.Skip(1).All(c => c is '+' or '-' or (>= '0' and <= '9')))
        {
            return "the symbol looks like an exponent and would be ambiguous with a number";
        }

        return null;
    }

    private static bool IsIdentifier(string name) =>
        SyntaxFacts.IsValidIdentifier(name) && SyntaxFacts.GetKeywordKind(name) == SyntaxKind.None;
}
