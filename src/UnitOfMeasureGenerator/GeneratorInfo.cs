using System;

namespace UnitOfMeasureGenerator;

/// <summary>Facts about the generator that are written into the source it emits.</summary>
internal static class GeneratorInfo
{
    /// <summary>The assembly version as <c>Major.Minor.Build</c>, taken from the package <c>Version</c>.</summary>
    public static readonly string Version = Format(typeof(UnitGenerator).Assembly.GetName().Version);

    private static string Format(global::System.Version version) => $"{version.Major}.{version.Minor}.{version.Build}";
}
