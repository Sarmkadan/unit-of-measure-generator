using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;

namespace UnitOfMeasureGenerator.Tests;

public class EmitOptionsTests
{
    private const string UserExtension = """
        namespace Demo;

        public readonly partial record struct Seconds
        {
            public static Seconds FromMinutes(double m) => new(m * 60);

            public double Minutes => Value / 60;
        }
        """;

    private const string Probe = """
        using System.Globalization;

        namespace Demo;

        public static class Probe
        {
            public static string Run() =>
                Seconds.FromMinutes(2).Value.ToString(CultureInfo.InvariantCulture) + "|" +
                new Seconds(90).Minutes.ToString(CultureInfo.InvariantCulture);
        }
        """;

    [Fact]
    public void WithoutSystemTextJson_NoConverterIsEmitted()
    {
        var result = GeneratorHarness.Run(name => name != "System.Text.Json.dll", TestSources.Audio);

        var sources = result.Driver.GetRunResult().Results.Single().GeneratedSources;
        Assert.DoesNotContain(sources, s => s.HintName.EndsWith("JsonConverter.g.cs", StringComparison.Ordinal));
        Assert.All(sources, s => Assert.DoesNotContain("System.Text.Json", s.SourceText.ToString(), StringComparison.Ordinal));
        result.AssertNoCompileErrors();
    }

    [Fact]
    public void WithSystemTextJson_ConverterPerUnit()
    {
        var result = GeneratorHarness.Run(TestSources.Audio);

        var converters = result.Driver.GetRunResult().Results.Single().GeneratedSources
            .Where(s => s.HintName.EndsWith("JsonConverter.g.cs", StringComparison.Ordinal))
            .Select(s => s.HintName)
            .ToList();
        Assert.Equal(6, converters.Count);
        Assert.Equal(converters.Count, converters.Distinct(StringComparer.OrdinalIgnoreCase).Count());
        result.AssertNoCompileErrors();
    }

    [Fact]
    public void GenericMathDisabled_OmitsNumericsInterfaces()
    {
        var models = AudioModels();
        var graph = UnitGraphBuilder.Build(models);
        var set = SetOf(models);

        var texts = graph.Units
            .Select(unit => StructEmitter.Emit(set, graph, unit, new EmitOptions(false, false)))
            .ToList();

        foreach (var text in texts)
        {
            Assert.DoesNotContain("System.Numerics", text, StringComparison.Ordinal);
            Assert.DoesNotContain("ISpanParsable", text, StringComparison.Ordinal);
            Assert.DoesNotContain("JsonConverter", text, StringComparison.Ordinal);
            Assert.Contains("global::System.ISpanFormattable", text, StringComparison.Ordinal);
        }

        var trees = texts.Append(AttributeSource.Text).Append(AttributeSource.EmbeddedAttributeText)
            .Select(text => CSharpSyntaxTree.ParseText(text, GeneratorHarness.ParseOptions))
            .ToList();
        var compilation = CSharpCompilation.Create(
            "Emitted" + Guid.NewGuid().ToString("N"),
            trees,
            GeneratorHarness.References.Value,
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));
        Assert.Empty(compilation.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error));
    }

    [Fact]
    public void GenericMathEnabled_LogarithmicUnit_HasNoAdditionInterface()
    {
        var decibels = new UnitModel("Decibels", "dB", UnitKind.Base, null, 1, false, true, 20, null, null, null, null);
        var models = new[] { decibels };
        var graph = UnitGraphBuilder.Build(models);
        var unit = Assert.Single(graph.Units);

        var text = StructEmitter.Emit(SetOf(models), graph, unit, new EmitOptions(false, true));

        Assert.Contains("IComparisonOperators", text, StringComparison.Ordinal);
        Assert.Contains("IMinMaxValue", text, StringComparison.Ordinal);
        Assert.DoesNotContain("IAdditionOperators", text, StringComparison.Ordinal);
    }

    [Fact]
    public void UserPartialExtension_Compiles()
    {
        var result = GeneratorHarness.RunFiles(
            ("Input.cs", TestSources.Audio),
            ("Seconds.Extension.cs", UserExtension),
            ("Probe.cs", Probe));

        result.AssertNoCompileErrors();
        Assert.Equal("120|1.5", GeneratorHarness.Execute(result, "Demo.Probe", "Run"));
    }

    [Fact]
    public void GlobalNamespaceSet_Compiles()
    {
        const string source = """
            using UnitOfMeasure;

            [Unit("Seconds", Symbol = "s")]
            [Unit("Hertz", Symbol = "Hz")]
            public static partial class Units
            {
            }
            """;

        var result = GeneratorHarness.Run(source);

        var hintNames = result.Driver.GetRunResult().Results.Single().GeneratedSources
            .Select(s => s.HintName)
            .ToList();
        Assert.Contains("Units.Seconds.g.cs", hintNames);
        Assert.Contains("Units.Hertz.g.cs", hintNames);
        Assert.All(hintNames.Where(h => h.Contains("Seconds") || h.Contains("Hertz")), h => Assert.StartsWith("Units.", h, StringComparison.Ordinal));
        result.AssertNoCompileErrors();
    }

    private static List<UnitModel> AudioModels() =>
    [
        new UnitModel("Seconds", "s", UnitKind.Base, null, 1, false, false, 20, null, null, null, null),
        new UnitModel("Milliseconds", "ms", UnitKind.Scaled, "Seconds", 0.001, false, false, 20, null, null, null, null),
        new UnitModel("Hertz", "Hz", UnitKind.Base, null, 1, false, false, 20, null, null, null, null),
        new UnitModel("Kilohertz", "kHz", UnitKind.Scaled, "Hertz", 1000, false, false, 20, null, null, null, null),
        new UnitModel("Samples", "smp", UnitKind.Derived, null, 1, false, false, 20, "Hertz", "*", "Seconds", null),
        new UnitModel("Decibels", "dB", UnitKind.Base, null, 1, false, true, 20, null, null, null, null),
    ];

    private static UnitSetModel SetOf(IEnumerable<UnitModel> models) =>
        new("Demo", "Units", true, models.ToEquatableArray(), EquatableArray<DiagnosticInfo>.Empty);
}
