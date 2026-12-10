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

    /// <summary>Energy and Work share one dimension (kg·m²/s²) through two derived routes; only Energy is canonical.</summary>
    public const string DuplicateDimension = """
        using UnitOfMeasure;

        namespace Demo;

        [Unit("Seconds")]
        [Unit("Meters")]
        [Unit("Kilograms")]
        [DerivedUnit("Velocity", typeof(Meters), "/", typeof(Seconds))]
        [DerivedUnit("Momentum", typeof(Kilograms), "*", typeof(Velocity))]
        [DerivedUnit("Acceleration", typeof(Velocity), "/", typeof(Seconds))]
        [DerivedUnit("Force", typeof(Kilograms), "*", typeof(Acceleration))]
        [DerivedUnit("Energy", typeof(Force), "*", typeof(Meters))]
        [DerivedUnit("Work", typeof(Momentum), "*", typeof(Velocity))]
        public static partial class Physics
        {
        }
        """;

    /// <summary>Same as <see cref="DuplicateDimension"/>, with Work declared as an alias of Energy.</summary>
    public const string Alias = """
        using UnitOfMeasure;

        namespace Demo;

        [Unit("Seconds")]
        [Unit("Meters")]
        [Unit("Kilograms")]
        [DerivedUnit("Velocity", typeof(Meters), "/", typeof(Seconds))]
        [DerivedUnit("Momentum", typeof(Kilograms), "*", typeof(Velocity))]
        [DerivedUnit("Acceleration", typeof(Velocity), "/", typeof(Seconds))]
        [DerivedUnit("Force", typeof(Kilograms), "*", typeof(Acceleration))]
        [DerivedUnit("Energy", typeof(Force), "*", typeof(Meters))]
        [Unit("Work", Of = typeof(Energy), Alias = true)]
        public static partial class Physics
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

    public const string Milliseconds = """
        using UnitOfMeasure;

        namespace Demo;

        [Unit("Seconds")]
        [Unit("Milliseconds", Symbol = "ms", Of = typeof(Seconds), Scale = 0.001, Integer = true)]
        public static partial class Timing
        {
        }
        """;
}
