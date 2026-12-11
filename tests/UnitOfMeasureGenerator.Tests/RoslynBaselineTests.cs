using System;
using System.Linq;
using System.Reflection;

namespace UnitOfMeasureGenerator.Tests;

public class RoslynBaselineTests
{
    [Fact]
    public void GeneratorAssembly_ReferencesCodeAnalysis48OrOlder()
    {
        var references = typeof(UnitGenerator).Assembly.GetReferencedAssemblies()
            .Where(a => string.Equals(a.Name, "Microsoft.CodeAnalysis", StringComparison.Ordinal))
            .ToList();

        Assert.Single(references);
        Assert.True(
            references[0].Version <= new Version(4, 8, 0, 0),
            $"Generator must stay loadable on Roslyn 4.8 (.NET 8 SDK), but references Microsoft.CodeAnalysis {references[0].Version}.");
    }
}
