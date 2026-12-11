using System.Collections.Immutable;
using System.Reflection;
using System.Runtime.Loader;
using Microsoft.CodeAnalysis;
using Microsoft.CodeAnalysis.CSharp;
using Microsoft.CodeAnalysis.Diagnostics;

namespace UnitOfMeasureGenerator.Tests;

/// <summary>
/// Runs the generator and analyzer over in-memory sources, and compiles and executes the result.
/// </summary>
internal static class GeneratorHarness
{
    internal static readonly Lazy<ImmutableArray<MetadataReference>> References = new(() =>
        ((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!)
            .Split(Path.PathSeparator)
            .Where(p => Path.GetFileName(p).StartsWith("System", StringComparison.Ordinal) || Path.GetFileName(p) == "netstandard.dll")
            .Select(p => (MetadataReference)MetadataReference.CreateFromFile(p))
            .ToImmutableArray());

    public static readonly CSharpParseOptions ParseOptions = new(LanguageVersion.Latest);

    public static CSharpCompilation CreateCompilation(params string[] sources) =>
        CreateCompilation(sources.Select(s => (Path: "Input.cs", Source: s)).ToArray());

    public static CSharpCompilation CreateCompilation(params (string Path, string Source)[] files) =>
        CreateCompilation("Generated" + Guid.NewGuid().ToString("N"), files);

    public static CSharpCompilation CreateCompilation(string assemblyName, (string Path, string Source)[] files, params MetadataReference[] extraReferences) =>
        CreateCompilation(assemblyName, files, null, extraReferences);

    /// <summary>
    /// Like <see cref="CreateCompilation(string, (string Path, string Source)[], MetadataReference[])"/>, but keeps only the
    /// shared <c>System*</c> references whose file name passes <paramref name="referenceFilter"/> (null keeps all).
    /// </summary>
    public static CSharpCompilation CreateCompilation(string assemblyName, (string Path, string Source)[] files, Func<string, bool>? referenceFilter, params MetadataReference[] extraReferences) =>
        CSharpCompilation.Create(
            assemblyName,
            files.Select(f => CSharpSyntaxTree.ParseText(f.Source, ParseOptions, path: f.Path)),
            SelectReferences(referenceFilter).AddRange(extraReferences),
            new CSharpCompilationOptions(OutputKind.DynamicallyLinkedLibrary, nullableContextOptions: NullableContextOptions.Enable));

    private static ImmutableArray<MetadataReference> SelectReferences(Func<string, bool>? referenceFilter) =>
        referenceFilter is null
            ? References.Value
            : References.Value
                .Where(r => r is PortableExecutableReference pe && pe.FilePath is { } file && referenceFilter(Path.GetFileName(file)))
                .ToImmutableArray();

    /// <summary>Parse options of a consumer with <c>GenerateDocumentationFile</c> enabled: XML doc comments are diagnosed.</summary>
    public static readonly CSharpParseOptions StrictParseOptions = new(LanguageVersion.Latest, documentationMode: DocumentationMode.Diagnose);

    public static GeneratorDriver CreateDriver(CSharpParseOptions? parseOptions = null) =>
        CSharpGeneratorDriver.Create(
            new[] { new UnitGenerator().AsSourceGenerator() },
            parseOptions: parseOptions ?? ParseOptions,
            driverOptions: new GeneratorDriverOptions(IncrementalGeneratorOutputKind.None, trackIncrementalGeneratorSteps: true));

    /// <summary>
    /// Compilation configured like a strict consumer: XML doc diagnostics on, every warning promoted to an error,
    /// and the given nullable context and overflow checking. Use <see cref="RunStrict"/> to run the generator over it.
    /// </summary>
    public static CSharpCompilation CreateStrictCompilation(NullableContextOptions nullable, bool checkOverflow, params string[] sources) =>
        CSharpCompilation.Create(
            "Strict" + Guid.NewGuid().ToString("N"),
            sources.Select(s => CSharpSyntaxTree.ParseText(s, StrictParseOptions, path: "Input.cs")),
            References.Value,
            new CSharpCompilationOptions(
                OutputKind.DynamicallyLinkedLibrary,
                generalDiagnosticOption: ReportDiagnostic.Error,
                nullableContextOptions: nullable,
                checkOverflow: checkOverflow));

    /// <summary>Strict-consumer compilation with nullable enabled and overflow checking off.</summary>
    public static CSharpCompilation CreateStrictCompilation(params string[] sources) =>
        CreateStrictCompilation(NullableContextOptions.Enable, checkOverflow: false, sources);

    /// <summary>Runs the generator with strict parse options, so generated trees are parsed the way a strict consumer parses them.</summary>
    public static GeneratorResult RunStrict(NullableContextOptions nullable, bool checkOverflow, params string[] sources) =>
        RunCompilation(CreateStrictCompilation(nullable, checkOverflow, sources), StrictParseOptions);

    /// <summary>Quantities from the shipped UnitOfMeasureGenerator.Packs.Audio assembly (compiled output, not source).</summary>
    public static readonly MetadataReference PacksAudio =
        MetadataReference.CreateFromFile(typeof(UnitOfMeasureGenerator.Packs.Audio.AudioUnits).Assembly.Location);

    public static GeneratorResult Run(params string[] sources) => RunFiles(sources.Select(s => (Path: "Input.cs", Source: s)).ToArray());

    /// <summary>Like <see cref="Run(string[])"/>, but only shared <c>System*</c> references whose file name passes <paramref name="referenceFilter"/> are added.</summary>
    public static GeneratorResult Run(Func<string, bool> referenceFilter, params string[] sources) =>
        RunCompilation(CreateCompilation(
            "Generated" + Guid.NewGuid().ToString("N"),
            sources.Select(s => (Path: "Input.cs", Source: s)).ToArray(),
            referenceFilter));

    /// <summary>Like <see cref="Run(string[])"/>, but each source gets its own file path.</summary>
    public static GeneratorResult RunFiles(params (string Path, string Source)[] files) => RunCompilation(CreateCompilation(files));

    private static GeneratorResult RunCompilation(CSharpCompilation compilation, CSharpParseOptions? parseOptions = null)
    {
        var driver = CreateDriver(parseOptions).RunGeneratorsAndUpdateCompilation(compilation, out var output, out var generatorDiagnostics);
        return new GeneratorResult(driver, (CSharpCompilation)output, generatorDiagnostics);
    }

    public static Task<ImmutableArray<Diagnostic>> AnalyzeAsync(params string[] sources) =>
        AnalyzeFilesAsync(sources.Select(s => (Path: "Input.cs", Source: s)).ToArray());

    /// <summary>Like <see cref="AnalyzeAsync(string[])"/>, but each source gets its own file path (for generated-file checks).</summary>
    public static Task<ImmutableArray<Diagnostic>> AnalyzeFilesAsync(params (string Path, string Source)[] files) =>
        AnalyzeCompilationAsync(CreateCompilation(files));

    /// <summary>Like <see cref="AnalyzeAsync(string[])"/>, with an extra metadata reference such as <see cref="PacksAudio"/>.</summary>
    public static Task<ImmutableArray<Diagnostic>> AnalyzeWithReferencesAsync(MetadataReference reference, params string[] sources) =>
        AnalyzeCompilationAsync(CreateCompilation(
            "Generated" + Guid.NewGuid().ToString("N"),
            sources.Select(s => (Path: "Input.cs", Source: s)).ToArray(),
            reference));

    private static async Task<ImmutableArray<Diagnostic>> AnalyzeCompilationAsync(CSharpCompilation compilation)
    {
        var result = RunCompilation(compilation);
        result.AssertNoCompileErrors();
        var withAnalyzer = result.Output.WithAnalyzers(ImmutableArray.Create<DiagnosticAnalyzer>(new UnitMixingAnalyzer()));
        var diagnostics = await withAnalyzer.GetAnalyzerDiagnosticsAsync();
        return diagnostics.OrderBy(d => d.Location.SourceSpan.Start).ToImmutableArray();
    }

    /// <summary>Compiles the generated output, loads it in an isolated context and invokes a static method.</summary>
    public static object? Execute(GeneratorResult result, string typeName, string methodName)
    {
        result.AssertNoCompileErrors();
        using var stream = new MemoryStream();
        var emit = result.Output.Emit(stream);
        Assert.True(emit.Success, string.Join(Environment.NewLine, emit.Diagnostics));
        stream.Position = 0;
        var context = new AssemblyLoadContext("uom-test", isCollectible: true);
        try
        {
            var assembly = context.LoadFromStream(stream);
            var method = assembly.GetType(typeName, throwOnError: true)!.GetMethod(methodName, BindingFlags.Public | BindingFlags.Static)!;
            return method.Invoke(null, null);
        }
        finally
        {
            context.Unload();
        }
    }
}

internal sealed record GeneratorResult(GeneratorDriver Driver, CSharpCompilation Output, ImmutableArray<Diagnostic> GeneratorDiagnostics)
{
    public ImmutableArray<Diagnostic> CompileErrors =>
        Output.GetDiagnostics().Where(d => d.Severity == DiagnosticSeverity.Error).ToImmutableArray();

    public void AssertNoCompileErrors()
    {
        Assert.Empty(GeneratorDiagnostics.Where(d => d.Severity == DiagnosticSeverity.Error));
        Assert.Empty(CompileErrors);
    }

    public string GeneratedSource(string hintSuffix) =>
        Driver.GetRunResult().Results.Single().GeneratedSources
            .Single(s => s.HintName.EndsWith(hintSuffix, StringComparison.Ordinal))
            .SourceText.ToString();
}
