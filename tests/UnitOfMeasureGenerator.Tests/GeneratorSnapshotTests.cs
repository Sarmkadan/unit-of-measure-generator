namespace UnitOfMeasureGenerator.Tests;

public class GeneratorSnapshotTests
{
    [Fact]
    public Task AudioSet_MatchesSnapshot()
    {
        var result = GeneratorHarness.Run(TestSources.Audio);
        result.AssertNoCompileErrors();
        return Verify(result.Driver).UseDirectory("Snapshots");
    }

    [Fact]
    public Task StorageSet_MatchesSnapshot()
    {
        var result = GeneratorHarness.Run(TestSources.Storage);
        result.AssertNoCompileErrors();
        return Verify(result.Driver).UseDirectory("Snapshots");
    }
}
