using UnitOfMeasure;

namespace UnitOfMeasureGenerator.Packs.Audio;

/// <summary>
/// Audio unit pack: time, sample rate, sample and frame counts, and dBFS levels.
/// <c>Hertz * Seconds = Samples</c>, <c>Samples / Seconds = Hertz</c>, and <c>Frames</c> are whole sample frames.
/// </summary>
[Unit("Seconds", Symbol = "s")]
[Unit("Milliseconds", Symbol = "ms", Of = typeof(Seconds), Scale = 0.001)]
[Unit("Hertz", Symbol = "Hz")]
[Unit("Kilohertz", Symbol = "kHz", Of = typeof(Hertz), Scale = 1000)]
[DerivedUnit("Samples", typeof(Hertz), "*", typeof(Seconds), Symbol = "smp")]
[Unit("Frames", Symbol = "frames", Of = typeof(Samples), Integer = true, Alias = true)]
[Unit("DecibelsFullScale", Symbol = "dBFS", Logarithmic = true, LogFactor = 20)]
public static partial class AudioUnits
{
}
