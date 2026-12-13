using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Schedule2.Core.Effects;
using Schedule2.Core.Market;
using Xunit;

namespace Schedule2.Tests;

public sealed class BatchIdentityTests
{
    [Theory]
    [InlineData("weed", "ogkush")]
    [InlineData("cocaine", "cocaine")]
    [InlineData("meth", "meth")]
    [InlineData(ProductEffect.Ecstasy, "meth")]
    public void TemplateIsIndependentOfThePlayersCustomProductRegistry(string primary, string expected)
    {
        var mix = BatchComposition.Single(primary).Blend(BatchComposition.Single(ProductEffect.Mdma));
        Assert.Equal(expected, BatchIdentity.Template(mix.Primary));
        Assert.Equal(expected, BatchIdentity.Template(mix.Cut().Primary));
    }

    [Fact]
    public void DescriptorIsStableAcrossCulturesAndIngredientOrder()
    {
        CultureInfo old = CultureInfo.CurrentCulture;
        try
        {
            var batch = BatchComposition.Single("weed").Blend(BatchComposition.Single(ProductEffect.Mdma)).Cut().Cut();
            CultureInfo.CurrentCulture = new CultureInfo("en-GB");
            var expected = BatchIdentity.Describe(batch);
            Assert.Contains("Unpressed MDMA 12.5%", expected);
            CultureInfo.CurrentCulture = new CultureInfo("de-DE");
            batch.Substances = batch.Substances.Reverse().ToDictionary(p => p.Key, p => p.Value);
            Assert.Equal(expected, BatchIdentity.Describe(batch));
        }
        finally { CultureInfo.CurrentCulture = old; }
    }

    private const string Parent = "schedule2:batch_0123456789abcdef01234567";
    private static readonly string Child = "schedule2:mix/batch_0123456789abcdef01234567/" + new string('a', 64);

    [Fact]
    public void FollowUpMixInheritsTheSourceEvenWhenChildrenArriveFirst()
    {
        var source = BatchComposition.Single("weed").Blend(BatchComposition.Single(ProductEffect.Mdma));
        var restored = new Dictionary<string, BatchComposition> { [Parent] = source };
        string nested = "schedule2:mix/" + Child.Split(':')[1] + "/" + new string('f', 64);
        string digest = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(nested))).ToLowerInvariant();
        string bounded = "schedule2:mix/" + digest + "/" + new string('b', 64);
        foreach (var (id, composition) in BatchIdentity.Descendants(restored, new[] { bounded, nested, Child, Child }))
            restored.Add(id, composition);
        Assert.Equal(4, restored.Count);
        Assert.Same(source, restored[Child]);
        Assert.Same(source, restored[bounded]);
    }

    [Fact]
    public void UnrelatedOrMalformedOutputsCannotInheritAnotherBatchesProfile()
    {
        var roots = new Dictionary<string, BatchComposition> { [Parent] = BatchComposition.Single("weed") };
        Assert.Empty(BatchIdentity.Descendants(roots, new[]
        {
            Child.Replace("schedule2:", "other:"), Child.Replace("0123", "8123"),
            Child[..^1], Child + "0", Child[..^1] + "x", Child.Replace("batch_", "foo_"),
            "schedule2:mix/", "schedule2:mix/" + new string('f', 260)
        }));
    }
}
