using System.Text;
using System.Security.Cryptography;
using Schedule2.Core.Effects;
using Schedule2.Core.Market;
using Schedule2.Core.Products;
using Xunit;

namespace Schedule2.Tests;

public sealed class MixIdentityTests
{
    [Theory]
    [InlineData("meth")]
    [InlineData("my_existing_meth_mix")]
    [InlineData(null)]
    public void NativeLookupsNeverReuseTwoCbBanana(string? source)
    {
        var pressed = BatchTransfer.DescriptorId(BatchTransfer.Prefix, "2C-B · Banana");
        Assert.False(MixIdentity.CanReuse(source, pressed));
        Assert.False(MixIdentity.CanReuse(source, ProductEffect.TwoCb));
        Assert.False(MixIdentity.CanReuse(source, "schedule2:mix/2cb/banana"));
        Assert.True(MixIdentity.CanReuse(source, "native_banana"));
    }

    [Fact]
    public void CustomInputsKeepTheirOwnGeneratedDescendants()
    {
        const string first = "schedule2:mix/lsd/first";
        Assert.True(MixIdentity.CanReuse(ProductEffect.Lsd, first));
        Assert.True(MixIdentity.CanReuse(first, "schedule2:mix/mix/lsd/first/second"));
        Assert.False(MixIdentity.CanReuse(first, "schedule2:mix/lsd/second"));
        Assert.False(MixIdentity.CanReuse(ProductEffect.TwoCb, first));
        Assert.False(MixIdentity.CanReuse(ProductEffect.TwoCb, "native_banana"));
        Assert.False(MixIdentity.CanReuse(ProductEffect.Lsd, "schedule2:mix/lsd-extra/second"));
        Assert.True(MixIdentity.CanReuse(first, first));
    }

    [Fact]
    public void S1ApiLongMixIdsStillRequireTheExactParent()
    {
        string source = "schedule2:mix/lsd/" + new string('a', 64);
        string hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(source))).ToLowerInvariant();
        string child = $"schedule2:mix/{hash}/" + new string('b', 64);
        Assert.True(MixIdentity.CanReuse(source, child));
        Assert.False(MixIdentity.CanReuse("meth", child));
        Assert.False(MixIdentity.CanReuse(source + "x", child));
    }

    [Fact]
    public void RecoveryRequiresAllEffectsRegardlessOfOrder()
    {
        string[] requested = ["one", "two"];
        Assert.True(MixIdentity.SameEffects(requested, ["TWO", "one"]));
        Assert.False(MixIdentity.SameEffects(requested, ["one"]));
        Assert.False(MixIdentity.SameEffects(requested, ["one", "two", "three"]));
        Assert.False(MixIdentity.SameEffects(requested, ["one", "one"]));
        Assert.False(MixIdentity.SameEffects([""], [""]));
    }
}
