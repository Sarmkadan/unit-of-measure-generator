using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace UnitOfMeasureGenerator.Tests;

/// <summary>
/// Checks that generated code compiles without warnings under the settings real consumers use: XML documentation
/// diagnostics, warnings as errors, a disabled nullable context and checked arithmetic.
/// </summary>
public class GeneratedCodeHygieneTests
{
    [Fact]
    public void StrictDocs_NoWarnings()
    {
        AssertNoGeneratedDiagnostics(NullableContextOptions.Enable, checkOverflow: false);
    }

    [Fact]
    public void NullableDisabled_NoWarnings()
    {
        AssertNoGeneratedDiagnostics(NullableContextOptions.Disable, checkOverflow: false);
    }

    [Fact]
    public void CheckedOverflow_NoWarnings()
    {
        AssertNoGeneratedDiagnostics(NullableContextOptions.Enable, checkOverflow: true);
    }

    private static void AssertNoGeneratedDiagnostics(NullableContextOptions nullable, bool checkOverflow)
    {
        foreach (var (name, source) in new[] { ("Audio", TestSources.Audio), ("Storage", TestSources.Storage) })
        {
            var result = GeneratorHarness.RunStrict(nullable, checkOverflow, source);
            Assert.Empty(result.GeneratorDiagnostics.Where(d => d.Severity == DiagnosticSeverity.Error));

            var generatedTrees = result.Driver.GetRunResult().Results
                .SelectMany(r => r.GeneratedSources)
                .Select(s => s.SyntaxTree)
                .ToHashSet();
            Assert.NotEmpty(generatedTrees);

            var diagnostics = result.Output.GetDiagnostics()
                .Where(d => d.Location.SourceTree is { } tree && generatedTrees.Contains(tree))
                .Select(d => $"{name}: {d}")
                .ToList();

            Assert.Empty(diagnostics);
        }
    }
}
