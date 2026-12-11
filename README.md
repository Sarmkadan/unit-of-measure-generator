# unit-of-measure-generator

A Roslyn source generator that turns a short declaration of units (Hz, dB, samples, ms, bytes, EUR...)
into zero-cost, strongly typed `readonly record struct` quantities - plus an analyzer that catches
code which unwraps those quantities and mixes raw numbers across units.

## Why

`double sampleRate`, `double durationMs`, `long sizeInKib` - the type system cannot tell them apart, so
`sampleRate * durationMs` compiles and is off by a factor of 1000. Units-of-measure libraries fix that
at runtime with boxing, dictionaries or reflection. This generator does it at compile time:

- each unit is a one-field struct over `double` or `long` - no allocation, no lookup tables
- operators exist only for dimensionally valid combinations (`Hertz * Seconds -> Samples`); `Seconds + Hertz` does not compile
- scale conversions (`ms <-> s`, `kHz <-> Hz`, `KiB <-> B`) are generated with the right constants, using exact integer math for integer units
- logarithmic units (dB, dBFS) get gain arithmetic and `ToLinear()`/`FromLinear()` instead of meaningless linear addition

## Features

- Incremental generator (`IIncrementalGenerator`) with value-equatable models, so unrelated edits do not regenerate code
- Base, scaled and derived units with dimension vector arithmetic
- Generic math: `IAdditionOperators`, `ISubtractionOperators`, `IMultiplyOperators<T, double, T>`, `IComparisonOperators`, `IMinMaxValue`, `IAdditiveIdentity`...
- `ISpanFormattable` and `ISpanParsable` (`"44.1 kHz"`, `"512 B"`), invariant culture by default
- A `System.Text.Json` converter per unit (writes numbers, reads numbers or `"440 Hz"` strings)
- Analyzer rules UOM001-UOM004 for raw-value misuse
- Feature switches, set in the project file (`false` turns a feature off; any other value or omitting it keeps auto-detection):
  - `UnitOfMeasureGenerateJson`: emit the `System.Text.Json` converters. Auto-detected from a referenced `System.Text.Json`.
  - `UnitOfMeasureGenerateGenericMath`: implement the `System.Numerics` generic math interfaces. Auto-detected from a referenced `System.Numerics` and a C# 11+ language version; the generated code needs C# 11.
- Ready-made audio and storage packs

## Install

```xml
<ItemGroup>
  <PackageReference Include="UnitOfMeasureGenerator" Version="0.1.0" PrivateAssets="all" />
</ItemGroup>
```

Or, from source:

```xml
<ProjectReference Include="path/to/src/UnitOfMeasureGenerator/UnitOfMeasureGenerator.csproj"
                  OutputItemType="Analyzer" ReferenceOutputAssembly="false" />
```

Requires .NET 7+ for generic math and span parsing in the generated code (the generator itself targets netstandard2.0). Requires a C# compiler of Roslyn 4.8 or newer (.NET 8 SDK / VS 17.8).

## Quick start

```csharp
using UnitOfMeasure;

namespace MyApp;

[Unit("Seconds", Symbol = "s")]
[Unit("Milliseconds", Symbol = "ms", Of = typeof(Seconds), Scale = 0.001)]
[Unit("Hertz", Symbol = "Hz")]
[Unit("Kilohertz", Symbol = "kHz", Of = typeof(Hertz), Scale = 1000)]
[DerivedUnit("Samples", typeof(Hertz), "*", typeof(Seconds))]
[Unit("Decibels", Symbol = "dB", Logarithmic = true)]
public static partial class AudioUnits
{
}
```

```csharp
Samples n = new Kilohertz(44.1).ToHertz() * new Milliseconds(500).ToSeconds(); // 22050 smp
Seconds t = n / new Hertz(48000);
var rate = Hertz.Parse("48000 Hz", CultureInfo.InvariantCulture);
var louder = new Decibels(-12) + 6.0;          // gain in dB
double ratio = louder.ToLinear();               // 0.501...

var bad = new Seconds(1) + new Hertz(1);        // CS0019: does not compile
```

### Declarations

| Attribute | Meaning |
|-----------|---------|
| `[Unit("Seconds")]` | New base dimension |
| `[Unit("Milliseconds", Of = typeof(Seconds), Scale = 0.001)]` | Scaled unit: `1 ms * 0.001 = 1 s` |
| `[Unit("Bytes", Integer = true)]` | Stored as `long` instead of `double` |
| `[Unit("Decibels", Logarithmic = true, LogFactor = 20)]` | Logarithmic level, `ToLinear() = 10^(v / LogFactor)` |
| `[DerivedUnit("BytesPerSecond", typeof(Bytes), "/", typeof(Seconds))]` | Product or quotient of two units |

Arithmetic between different units is generated for the canonical (scale 1) unit of each dimension.
Convert scaled units first (`ms.ToSeconds()`), which keeps every operator unambiguous.

### Analyzer rules

| Id | Flags |
|----|-------|
| UOM001 | `new Seconds(hz.Value)` - a raw value reinterpreted as another unit |
| UOM002 | `hz.Value > s.Value` - comparing numbers of different units |
| UOM003 | `s.Value + ms.Value` - adding numbers of different units |
| UOM004 | `a.Value + b.Value` where `a` is dB - linear addition of a logarithmic level |

Generator errors: UOMG001 unknown unit, UOMG002 duplicate, UOMG003 circular definition,
UOMG004 invalid declaration, UOMG005 class is not `static partial`.

### Packs

`UnitOfMeasureGenerator.Packs` ships two ready sets:

- **Audio** (`UnitOfMeasureGenerator.Packs.Audio`): `Seconds`, `Milliseconds`, `Hertz`, `Kilohertz`, `Samples`, `Frames` (integer), `DecibelsFullScale`
- **Storage** (`UnitOfMeasureGenerator.Packs.Storage`): `Bytes`, `Kibibytes`, `Mebibytes` (all integer, exact), `StorageSeconds`, `BytesPerSecond`

## Building

```bash
dotnet build
dotnet test
```

Tests include Verify snapshot tests of the generated sources and in-memory compile-and-run tests.

## Roadmap

- v0.2: EF Core value converters for every quantity
- v0.2: runtime parsing of free-text quantities with unit lookup (`"1.5 MiB"` into any storage unit)
- Powers in declarations (`Seconds^2`) and cross-set unit references
- Code fixes for UOM001-UOM004
- `IUtf8SpanFormattable`/`IUtf8SpanParsable` and JSON dictionary-key support

## License

MIT - see [LICENSE](LICENSE).
