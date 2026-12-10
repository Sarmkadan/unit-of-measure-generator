using System.Runtime.CompilerServices;

namespace UnitOfMeasureGenerator.Tests;

internal static class ModuleInitializer
{
    [ModuleInitializer]
    public static void Initialize() => VerifySourceGenerators.Initialize();
}
