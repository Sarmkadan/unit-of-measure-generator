using System.Collections.Immutable;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.Diagnostics;
using Microsoft.CodeAnalysis.Operations;

namespace UnitOfMeasureGenerator;

/// <summary>
/// Flags code that unwraps generated quantities to raw numbers and then mixes them across units:
/// UOM001 reinterpreting a value as another unit, UOM002 comparing values of different units,
/// UOM003 adding values of different units, UOM004 linear addition of logarithmic levels.
/// Only a direct <c>.Value</c> read (optionally cast, parenthesised or behind <c>?.</c>) is recognised; a raw number
/// stored in a local or field first loses its unit and is not tracked.
/// </summary>
[DiagnosticAnalyzer(LanguageNames.CSharp)]
public sealed class UnitMixingAnalyzer : DiagnosticAnalyzer
{
    /// <inheritdoc />
    public override ImmutableArray<DiagnosticDescriptor> SupportedDiagnostics { get; } = ImmutableArray.Create(
        Descriptors.ValueAcrossUnits,
        Descriptors.ComparisonAcrossUnits,
        Descriptors.ArithmeticAcrossUnits,
        Descriptors.LogarithmicLinearAddition);

    /// <inheritdoc />
    public override void Initialize(AnalysisContext context)
    {
        context.ConfigureGeneratedCodeAnalysis(GeneratedCodeAnalysisFlags.None);
        context.EnableConcurrentExecution();
        context.RegisterOperationAction(AnalyzeBinary, OperationKind.Binary);
        context.RegisterOperationAction(AnalyzeArgument, OperationKind.Argument);
        context.RegisterOperationAction(AnalyzeAssignment, OperationKind.SimpleAssignment);
    }

    private static void AnalyzeBinary(OperationAnalysisContext context)
    {
        var binary = (IBinaryOperation)context.Operation;
        var left = QuantityValue.From(binary.LeftOperand);
        var right = QuantityValue.From(binary.RightOperand);

        switch (binary.OperatorKind)
        {
            case BinaryOperatorKind.Add:
            case BinaryOperatorKind.Subtract:
                var logarithmic = left is { Logarithmic: true } ? left : right is { Logarithmic: true } ? right : null;
                if (logarithmic is not null && left is not null && right is not null)
                {
                    context.ReportDiagnostic(Diagnostic.Create(Descriptors.LogarithmicLinearAddition, binary.Syntax.GetLocation(), logarithmic.Type.Name));
                }
                else if (left is not null && right is not null && !SymbolEqualityComparer.Default.Equals(left.Type, right.Type))
                {
                    context.ReportDiagnostic(Diagnostic.Create(Descriptors.ArithmeticAcrossUnits, binary.Syntax.GetLocation(), left.Type.Name, right.Type.Name));
                }

                break;

            case BinaryOperatorKind.Equals:
            case BinaryOperatorKind.NotEquals:
            case BinaryOperatorKind.LessThan:
            case BinaryOperatorKind.LessThanOrEqual:
            case BinaryOperatorKind.GreaterThan:
            case BinaryOperatorKind.GreaterThanOrEqual:
                if (left is not null && right is not null && !SymbolEqualityComparer.Default.Equals(left.Type, right.Type))
                {
                    context.ReportDiagnostic(Diagnostic.Create(
                        Descriptors.ComparisonAcrossUnits,
                        binary.Syntax.GetLocation(),
                        left.Type.Name,
                        right.Type.Name,
                        left.Dimension,
                        right.Dimension));
                }

                break;
        }
    }

    private static void AnalyzeArgument(OperationAnalysisContext context)
    {
        var argument = (IArgumentOperation)context.Operation;
        var parameter = argument.Parameter;
        var source = QuantityValue.From(argument.Value);
        var targetType = parameter?.ContainingType;
        if (parameter is null || source is null || targetType is null || QuantityValue.ReadAttribute(targetType) is null
            || !IsWrappingParameter(parameter))
        {
            return;
        }

        if (!SymbolEqualityComparer.Default.Equals(source.Type, targetType))
        {
            context.ReportDiagnostic(Diagnostic.Create(Descriptors.ValueAcrossUnits, argument.Syntax.GetLocation(), source.Type.Name, targetType.Name));
        }
    }

    private static void AnalyzeAssignment(OperationAnalysisContext context)
    {
        var assignment = (ISimpleAssignmentOperation)context.Operation;
        if (assignment.Target is not IPropertyReferenceOperation { Property.Name: "Value" } target)
        {
            return;
        }

        var targetType = target.Property.ContainingType;
        if (QuantityValue.ReadAttribute(targetType) is null)
        {
            return;
        }

        var source = QuantityValue.From(assignment.Value);
        if (source is not null && !SymbolEqualityComparer.Default.Equals(source.Type, targetType))
        {
            context.ReportDiagnostic(Diagnostic.Create(Descriptors.ValueAcrossUnits, assignment.Syntax.GetLocation(), source.Type.Name, targetType.Name));
        }
    }

    /// <summary>True when the parameter belongs to a constructor or a static <c>From</c> factory that wraps a raw number.</summary>
    private static bool IsWrappingParameter(IParameterSymbol parameter)
    {
        if (parameter.ContainingSymbol is not IMethodSymbol method || method.Parameters.Length != 1)
        {
            return false;
        }

        return method.MethodKind == MethodKind.Constructor
            || (method.IsStatic && method.Name == "From");
    }

    /// <summary>A <c>quantity.Value</c> access, with the quantity's metadata.</summary>
    private sealed class QuantityValue
    {
        private QuantityValue(INamedTypeSymbol type, string dimension, bool logarithmic)
        {
            Type = type;
            Dimension = dimension;
            Logarithmic = logarithmic;
        }

        public INamedTypeSymbol Type { get; }

        public string Dimension { get; }

        public bool Logarithmic { get; }

        /// <summary>
        /// Unwraps casts, parentheses and <c>?.</c> access to find a <c>.Value</c> read. Returns null for anything else,
        /// including raw numbers copied into locals.
        /// </summary>
        public static QuantityValue? From(IOperation operation)
        {
            IOperation? current = operation;
            while (current is IConversionOperation or IParenthesizedOperation or IConditionalAccessOperation)
            {
                current = current switch
                {
                    IConversionOperation conversion => conversion.Operand,
                    IParenthesizedOperation parenthesized => parenthesized.Operand,
                    IConditionalAccessOperation conditional => conditional.WhenNotNull,
                    _ => null,
                };
            }

            if (current is not IPropertyReferenceOperation { Property.Name: "Value" } property)
            {
                return null;
            }

            var type = property.Property.ContainingType;
            var attribute = ReadAttribute(type);
            return attribute is null ? null : new QuantityValue(type, attribute.Value.Dimension, attribute.Value.Logarithmic);
        }

        public static (string Dimension, bool Logarithmic)? ReadAttribute(INamedTypeSymbol type)
        {
            foreach (var attribute in type.GetAttributes())
            {
                if (attribute.AttributeClass?.ToDisplayString() != AttributeSource.QuantityAttributeMetadataName
                    || attribute.ConstructorArguments.Length != 2)
                {
                    continue;
                }

                var dimension = attribute.ConstructorArguments[1].Value as string ?? string.Empty;
                var logarithmic = false;
                foreach (var named in attribute.NamedArguments)
                {
                    if (named.Key == "Logarithmic" && named.Value.Value is bool value)
                    {
                        logarithmic = value;
                    }
                }

                return (dimension, logarithmic);
            }

            return null;
        }
    }
}
