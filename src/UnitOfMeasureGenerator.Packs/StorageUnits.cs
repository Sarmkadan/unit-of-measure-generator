using UnitOfMeasure;

namespace UnitOfMeasureGenerator.Packs.Storage;

/// <summary>
/// Storage unit pack with binary multiples. Byte counts are stored as 64-bit integers so large sizes stay exact.
/// </summary>
[Unit("Bytes", Symbol = "B", Integer = true)]
[Unit("Kibibytes", Symbol = "KiB", Of = typeof(Bytes), Scale = 1024, Integer = true)]
[Unit("Mebibytes", Symbol = "MiB", Of = typeof(Kibibytes), Scale = 1024, Integer = true)]
[Unit("StorageSeconds", Symbol = "s")]
[DerivedUnit("BytesPerSecond", typeof(Bytes), "/", typeof(StorageSeconds), Symbol = "B/s")]
public static partial class StorageUnits
{
}
