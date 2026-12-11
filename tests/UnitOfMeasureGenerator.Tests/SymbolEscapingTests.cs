namespace UnitOfMeasureGenerator.Tests;

public class SymbolEscapingTests
{
    private const string Symbols = """
        using UnitOfMeasure;

        namespace Demo;

        [Unit("Inches", Symbol = "\"")]
        [Unit("Odd", Symbol = "a\\b")]
        [Unit("Tagged", Symbol = "<3&")]
        public static partial class Units
        {
        }
        """;

    [Fact]
    public void Literal_EscapesControlCharacters()
    {
        Assert.Equal("\"a\\u000Ab\\u0009 \"", CodeWriter.Literal("a\nb\t "));
    }

    [Fact]
    public void Literal_KeepsPrintableNonAscii()
    {
        Assert.Equal("\"µs\"", CodeWriter.Literal("µs"));
    }

    [Fact]
    public void XmlText_EscapesMarkup()
    {
        Assert.Equal("&lt;R&amp;D&gt;", CodeWriter.XmlText("<R&D>"));
    }

    [Fact]
    public void QuoteSymbol_CompilesAndRoundTrips()
    {
        var result = GeneratorHarness.Run(Symbols, """
            namespace Demo;
            public static class Program
            {
                public static object Main() => new Inches(2).ToString() + "|" + Inches.Parse("2 \"").Value;
            }
            """);
        result.AssertNoCompileErrors();

        var value = GeneratorHarness.Execute(result, "Demo.Program", "Main");
        Assert.Equal("2 \"|2", value);
    }

    [Fact]
    public void QuoteSymbol_JsonExceptionNamesSymbol()
    {
        var result = GeneratorHarness.Run(Symbols, """
            using System.Text.Json;
            namespace Demo;
            public static class Program
            {
                public static object Main()
                {
                    try
                    {
                        JsonSerializer.Deserialize<Inches>("true");
                        return "no exception";
                    }
                    catch (JsonException e)
                    {
                        return e.Message;
                    }
                }
            }
            """);
        result.AssertNoCompileErrors();

        var message = Assert.IsType<string>(GeneratorHarness.Execute(result, "Demo.Program", "Main"));
        Assert.Contains("'\"'", message);
    }

    [Fact]
    public void ControlCharacterSymbol_Compiles()
    {
        var result = GeneratorHarness.Run("""
            using UnitOfMeasure;

            namespace Demo;

            [Unit("Weird", Symbol = "a\nb")]
            public static partial class Units
            {
            }
            """);

        result.AssertNoCompileErrors();
    }
}
