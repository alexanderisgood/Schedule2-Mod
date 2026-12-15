using System.Reflection;
using System.Reflection.Emit;
using Schedule2.Core.Lab;
using Schedule2.Core.Performance;
using Xunit;

namespace Schedule2.Tests;

public class NativeMetadataTests
{
    [Theory]
    [InlineData(LabRecipe.BlotterStation)]
    [InlineData(LabRecipe.PillPress)]
    [InlineData(LabRecipe.Cartridge)]
    [InlineData("soil")]
    public void ItemIdFallsBackToDefinitionOnlyWhenInstanceIdIsMissing(string equipment)
    {
        var definition = new { ID = equipment };
        Assert.Equal(equipment, NativeMetadata.ReadItemId(new { Definition = definition }));
        Assert.Equal(equipment, NativeMetadata.ReadItemId(new { ID = "", Definition = definition }));
        Assert.Equal(StationDirectory.DonorClockId, NativeMetadata.ReadItemId(
            new { ID = StationDirectory.DonorClockId, Definition = definition }));
        Assert.Equal("storagerack", NativeMetadata.ReadItemId(new { ID = "storagerack", Definition = definition }));
        Assert.Null(NativeMetadata.ReadItemId(new object()));
        Assert.Null(NativeMetadata.ReadItemId(null));
    }

    private class Owner(int number)
    {
        private int Value { get; } = number;
        private int _counter = number;
        public string Label => "owner";
        public string Status => "parent";
        public static object? Instance { get; set; }
        public void Advance() => _counter++;
    }

    private sealed class Derived(int number) : Owner(number)
    {
        public new string Label = "child";
        public new string? Status => null;
    }

    [Fact]
    public void ReadsInheritedPrivateMembersFromTheCurrentObject()
    {
        var first = new Derived(1);
        var next = new Derived(2);
        Assert.Equal(1, NativeMetadata.Read(first, "Value"));
        Assert.Equal(1, NativeMetadata.Read(first, "_counter"));
        first.Advance();
        Assert.Equal(2, NativeMetadata.Read(first, "_counter"));
        Assert.Equal(2, NativeMetadata.Read(next, "Value"));
        Assert.Equal(1, NativeMetadata.Read(first, "Value"));
    }

    [Fact]
    public void AChildFieldOrNullGetterShadowsTheParentProperty()
    {
        var child = new Derived(3);
        var parent = new Owner(4);
        Assert.Equal("owner", NativeMetadata.Read(parent, "Label"));
        Assert.Equal("child", NativeMetadata.Read(child, "Label"));
        Assert.Null(NativeMetadata.Read(child, "Status"));
        Assert.Equal("parent", NativeMetadata.Read(parent, "Status"));
        child.Label = "updated";
        Assert.Equal("updated", NativeMetadata.Read(child, new string("Label".ToCharArray())));
    }

    [Fact]
    public void MissingMembersStayMissingAndCaseSensitive()
    {
        var child = new Derived(7);
        Assert.Null(NativeMetadata.Read(child, "value"));
        Assert.Equal(7, NativeMetadata.Read(child, "Value"));
        Assert.Null(NativeMetadata.Read(child, "value"));
        Assert.Null(NativeMetadata.Read(child, "Instance"));
        Assert.Null(NativeMetadata.Singleton(null));
        Assert.Null(NativeMetadata.Singleton(typeof(string)));
        Assert.Null(NativeMetadata.Singleton(typeof(string)));
    }

    [Fact]
    public void StaticAccessorFollowsInheritedSingletonAcrossReconnects()
    {
        var type = typeof(Derived);
        try
        {
            Owner.Instance = new object();
            Assert.Same(Owner.Instance, NativeMetadata.Singleton(type));
            Owner.Instance = null;
            Assert.Null(NativeMetadata.Singleton(type));
            Owner.Instance = new object();
            Assert.Same(Owner.Instance, NativeMetadata.Singleton(type));
        }
        finally { Owner.Instance = null; }
    }

    [Fact]
    public void CollisionsNeverShareAccessorsAcrossOwnersOrNames()
    {
        var first = new Owner(1);
        var second = new Derived(2);
        Parallel.For(0, 2048, new ParallelOptions { MaxDegreeOfParallelism = 4 }, i =>
        {
            Owner target = i % 2 == 0 ? first : second;
            Assert.Null(NativeMetadata.Read(target, "missing" + i));
            Assert.Equal(i % 2 + 1, NativeMetadata.Read(target, "Value"));
            Assert.Equal(i % 2 == 0 ? "owner" : "child", NativeMetadata.Read(target, "Label"));
        });
    }

    [Fact]
    public void AnAlreadyLoadedDynamicAssemblyCanGainAnOptionalType()
    {
        string name = "Fixtures.GeneratedType" + Guid.NewGuid().ToString("N");
        var assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName(name), AssemblyBuilderAccess.Run);
        var module = assembly.DefineDynamicModule("Fixture");
        Assert.Null(NativeMetadata.GameType(name));
        var type = module.DefineType(name, TypeAttributes.Public).CreateType();
        Assert.True(SpinWait.SpinUntil(() => NativeMetadata.GameType(name) == type, TimeSpan.FromSeconds(4)));
    }

    [Fact]
    public void AnAssemblyLoadInvalidatesMissesAndInteropWinsWithinAnAssembly()
    {
        Assert.Same(typeof(Owner), NativeMetadata.GameType(typeof(Owner).FullName!));
        string name = "Fixtures.LateGameType" + Guid.NewGuid().ToString("N");
        Assert.Null(NativeMetadata.GameType(name));
        Assert.Null(NativeMetadata.GameType(name));
        var assembly = AssemblyBuilder.DefineDynamicAssembly(new AssemblyName(name), AssemblyBuilderAccess.Run);
        var module = assembly.DefineDynamicModule("Fixture");
        module.DefineType(name, TypeAttributes.Public).CreateType();
        var interop = module.DefineType("Il2Cpp" + name, TypeAttributes.Public).CreateType();
        Assert.Same(interop, NativeMetadata.GameType(name));
        Assert.Same(interop, NativeMetadata.GameType(name));
    }
}
