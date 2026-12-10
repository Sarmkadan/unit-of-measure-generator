namespace UnitOfMeasureGenerator.Tests;

internal static class TestSources
{
    public const string Audio = """
        using UnitOfMeasure;

        namespace Demo;

        [Unit("Seconds", Symbol = "s")]
        [Unit("Milliseconds", Symbol = "ms", Of = typeof(Seconds), Scale = 0.001)]
        [Unit("Hertz", Symbol = "Hz")]
        [Unit("Kilohertz", Symbol = "kHz", Of = typeof(Hertz), Scale = 1000)]
        [DerivedUnit("Samples", typeof(Hertz), "*", typeof(Seconds))]
        [Unit("Decibels", Symbol = "dB", Logarithmic = true)]
        public static partial class Units
        {
        }
        """;

    public const string Storage = """
        using UnitOfMeasure;

        namespace Demo;

        [Unit("Bytes", Symbol = "B", Integer = true)]
        [Unit("Kibibytes", Symbol = "KiB", Of = typeof(Bytes), Scale = 1024, Integer = true)]
        public static partial class Storage
        {
        }
        """;
}
