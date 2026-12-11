using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace UnitOfMeasureGenerator.Tests;

public class UnitGraphPropertyTests
{
    private static readonly double[] ScaledFactors = { 0.001, 0.5, 2, 60, 1024 };

    /// <summary>Keeps generated scales far inside the resolver's 1e-150..1e150 bounds, so generated sets never hit UOMG004.</summary>
    private const double MinGeneratedScale = 1e-100;
    private const double MaxGeneratedScale = 1e100;

    private sealed record Expected(Dictionary<string, int> Exponents, double Scale);

    private sealed record GeneratedSet(IReadOnlyList<UnitModel> Models, IReadOnlyDictionary<string, Expected> ByName);

    public static TheoryData<int> Seeds()
    {
        var data = new TheoryData<int>();
        for (var seed = 1; seed <= 50; seed++)
        {
            data.Add(seed);
        }

        return data;
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Resolve_MatchesIndependentModel(int seed)
    {
        var set = RandomSet(seed);

        var graph = UnitGraphBuilder.Build(set.Models);

        Assert.Empty(graph.Diagnostics);
        Assert.Equal(set.Models.Count, graph.Units.Count);
        foreach (var unit in graph.Units)
        {
            AssertMatchesExpected(seed, set.ByName[unit.Name], unit);
        }
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void Resolve_IsIndependentOfDeclarationOrder(int seed)
    {
        var set = RandomSet(seed);
        var shuffled = Shuffle(set.Models, new Random(seed + 1000));

        var graph = UnitGraphBuilder.Build(shuffled);

        Assert.Empty(graph.Diagnostics);
        Assert.Equal(shuffled.Select(m => m.Name), graph.Units.Select(u => u.Name));
        foreach (var unit in graph.Units)
        {
            AssertMatchesExpected(seed, set.ByName[unit.Name], unit);
        }
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void SameDimension_IsSymmetricAndExcludesSelf(int seed)
    {
        var graph = UnitGraphBuilder.Build(RandomSet(seed).Models);

        foreach (var a in graph.Units)
        {
            var peers = graph.SameDimension(a).ToList();
            Assert.DoesNotContain(peers, p => ReferenceEquals(p, a));

            foreach (var b in graph.Units.Where(u => !ReferenceEquals(u, a)))
            {
                var aSeesB = peers.Any(p => ReferenceEquals(p, b));
                var bSeesA = graph.SameDimension(b).Any(p => ReferenceEquals(p, a));

                Assert.True(aSeesB == bSeesA, $"seed {seed}: asymmetric SameDimension for '{a.Name}' and '{b.Name}'");
                Assert.True(aSeesB == a.Dimension.Equals(b.Dimension), $"seed {seed}: SameDimension('{a.Name}') disagrees with dimension equality for '{b.Name}'");
            }
        }
    }

    [Theory]
    [MemberData(nameof(Seeds))]
    public void CanonicalFor_ReturnsScaleOneUnitOfThatDimension(int seed)
    {
        var graph = UnitGraphBuilder.Build(RandomSet(seed).Models);

        Assert.Empty(graph.Diagnostics);
        foreach (var unit in graph.Units)
        {
            var canonical = graph.CanonicalFor(unit.Dimension);
            if (canonical is null)
            {
                continue;
            }

            Assert.True(canonical.Dimension.Equals(unit.Dimension), $"seed {seed}: canonical of '{unit.Name}' has another dimension");
            Assert.True(Math.Abs(canonical.Scale - 1) < 1e-12, $"seed {seed}: canonical '{canonical.Name}' has scale {canonical.Scale}");
            Assert.True(canonical.IsCanonical, $"seed {seed}: canonical '{canonical.Name}' is not flagged IsCanonical");
        }

        foreach (var group in graph.Units.GroupBy(u => u.Dimension.ToString()))
        {
            var expectedCount = graph.CanonicalFor(group.First().Dimension) is null ? 0 : 1;
            Assert.Equal(expectedCount, group.Count(u => u.IsCanonical));
        }
    }

    [Fact]
    public void DeepScaledChain_Resolves()
    {
        // Declared in reverse so that resolving the first declaration recurses through the whole chain.
        // Every link is an alias: otherwise 2000 scale-1 units of one dimension would each raise UOMG006.
        const int length = 2000;
        var models = new List<UnitModel>();
        for (var i = length; i >= 1; i--)
        {
            var of = i == 1 ? "Base0" : "S" + (i - 1);
            models.Add(Alias("S" + i, of));
        }

        models.Add(Base("Base0"));

        var graph = UnitGraphBuilder.Build(models);

        Assert.Empty(graph.Diagnostics);
        Assert.Equal(length + 1, graph.Units.Count);
        var baseDimension = DimensionVector.Base("Base0");
        Assert.All(graph.Units, u => Assert.Equal(baseDimension, u.Dimension));
        Assert.All(graph.Units, u => Assert.Equal(1d, u.Scale, 12));
    }

    [Fact]
    public void SelfReference_ReportsUomg003()
    {
        var graph = UnitGraphBuilder.Build(new[] { Scaled("A", "A", 2) });

        Assert.Empty(graph.Units);
        Assert.Equal("UOMG003", Assert.Single(graph.Diagnostics).Id);
    }

    [Fact]
    public void FailedReference_DoesNotCascade()
    {
        var graph = UnitGraphBuilder.Build(new[] { Scaled("Ms", "Missing", 0.001), Derived("X", "Ms", "*", "Ms") });

        Assert.Empty(graph.Units);
        var diagnostic = Assert.Single(graph.Diagnostics);
        Assert.Equal("UOMG001", diagnostic.Id);
        Assert.Equal("Ms", diagnostic.Arguments[0]);
    }

    [Fact]
    public void LogarithmicUnit_IsNeverCanonicalNorSameDimension()
    {
        var decibel = new UnitModel("Decibel", "dB", UnitKind.Base, null, 1, false, true, 10, null, null, null, null);
        var graph = UnitGraphBuilder.Build(new[] { decibel, Base("Seconds"), Derived("Rate", "Seconds", "/", "Seconds") });

        var log = graph.Units.Single(u => u.Name == "Decibel");
        Assert.False(log.IsCanonical);
        Assert.Null(graph.CanonicalFor(log.Dimension));
        Assert.Empty(graph.SameDimension(log));
        foreach (var other in graph.Units.Where(u => !ReferenceEquals(u, log)))
        {
            Assert.DoesNotContain(graph.SameDimension(other), u => ReferenceEquals(u, log));
        }
    }

    /// <summary>
    /// Builds a random, valid unit set: 3..6 base units followed by 10..25 scaled or derived units that only reference earlier units.
    /// Candidates are skipped (and redrawn) when the derived dimension is dimensionless, when the expected scale leaves
    /// <see cref="MinGeneratedScale"/>..<see cref="MaxGeneratedScale"/>, or when a second scale-1 linear unit would share a dimension
    /// with an earlier one (UOMG006). Expected dimensions and scales are computed here, independently of the resolver.
    /// </summary>
    private static GeneratedSet RandomSet(int seed)
    {
        var random = new Random(seed);
        var models = new List<UnitModel>();
        var byName = new Dictionary<string, Expected>(StringComparer.Ordinal);
        var scaleOneDimensions = new HashSet<string>(StringComparer.Ordinal);

        var baseCount = random.Next(3, 7);
        for (var i = 0; i < baseCount; i++)
        {
            var name = "B" + i;
            models.Add(Base(name));
            byName[name] = new Expected(new Dictionary<string, int> { [name] = 1 }, 1d);
            scaleOneDimensions.Add(DimensionText(byName[name].Exponents));
        }

        var target = models.Count + random.Next(10, 26);
        while (models.Count < target)
        {
            var name = "U" + models.Count;
            UnitModel model;
            Expected expected;
            if (random.Next(2) == 0)
            {
                var of = models[random.Next(models.Count)].Name;
                var factor = ScaledFactors[random.Next(ScaledFactors.Length)];
                model = Scaled(name, of, factor);
                expected = new Expected(new Dictionary<string, int>(byName[of].Exponents), byName[of].Scale * factor);
            }
            else
            {
                var left = models[random.Next(models.Count)].Name;
                var right = models[random.Next(models.Count)].Name;
                var op = random.Next(2) == 0 ? "*" : "/";
                var sign = op == "*" ? 1 : -1;
                var exponents = new Dictionary<string, int>(byName[left].Exponents, StringComparer.Ordinal);
                foreach (var term in byName[right].Exponents)
                {
                    exponents.TryGetValue(term.Key, out var current);
                    exponents[term.Key] = current + (sign * term.Value);
                }

                var scale = op == "*" ? byName[left].Scale * byName[right].Scale : byName[left].Scale / byName[right].Scale;
                model = Derived(name, left, op, right);
                expected = new Expected(exponents, scale);
            }

            if (!IsAcceptable(expected, scaleOneDimensions))
            {
                continue;
            }

            if (Math.Abs(expected.Scale - 1d) < 1e-12)
            {
                scaleOneDimensions.Add(DimensionText(expected.Exponents));
            }

            models.Add(model);
            byName[name] = expected;
        }

        return new GeneratedSet(models, byName);
    }

    private static bool IsAcceptable(Expected expected, HashSet<string> scaleOneDimensions)
    {
        if (expected.Exponents.Values.All(v => v == 0))
        {
            return false;
        }

        if (expected.Scale < MinGeneratedScale || expected.Scale > MaxGeneratedScale)
        {
            return false;
        }

        return !(Math.Abs(expected.Scale - 1d) < 1e-12 && scaleOneDimensions.Contains(DimensionText(expected.Exponents)));
    }

    /// <summary>Renders exponents in the canonical form used by <see cref="DimensionVector.ToString"/>, built without it.</summary>
    private static string DimensionText(IReadOnlyDictionary<string, int> exponents)
    {
        var terms = exponents
            .Where(t => t.Value != 0)
            .OrderBy(t => t.Key, StringComparer.Ordinal)
            .Select(t => t.Value == 1 ? t.Key : t.Key + "^" + t.Value.ToString(CultureInfo.InvariantCulture))
            .ToArray();
        return terms.Length == 0 ? "1" : string.Join("*", terms);
    }

    private static void AssertMatchesExpected(int seed, Expected expected, ResolvedUnit unit)
    {
        Assert.True(
            DimensionText(expected.Exponents) == unit.Dimension.ToString(),
            $"seed {seed}: '{unit.Name}' has dimension '{unit.Dimension}', expected '{DimensionText(expected.Exponents)}'");

        var tolerance = 1e-9 * Math.Abs(expected.Scale);
        Assert.True(
            Math.Abs(unit.Scale - expected.Scale) <= tolerance,
            $"seed {seed}: '{unit.Name}' has scale {unit.Scale:R}, expected {expected.Scale:R}");
    }

    private static List<T> Shuffle<T>(IReadOnlyList<T> items, Random random)
    {
        var copy = items.ToList();
        for (var i = copy.Count - 1; i > 0; i--)
        {
            var j = random.Next(i + 1);
            (copy[i], copy[j]) = (copy[j], copy[i]);
        }

        return copy;
    }

    private static UnitModel Base(string name) =>
        new(name, name, UnitKind.Base, null, 1, false, false, 20, null, null, null, null);

    private static UnitModel Scaled(string name, string of, double scale) =>
        new(name, name, UnitKind.Scaled, of, scale, false, false, 20, null, null, null, null);

    private static UnitModel Alias(string name, string of) =>
        new(name, name, UnitKind.Scaled, of, 1, false, false, 20, null, null, null, null, IsAlias: true);

    private static UnitModel Derived(string name, string left, string op, string right) =>
        new(name, name, UnitKind.Derived, null, 1, false, false, 20, left, op, right, null);
}
