using Schedule2.Core.Logistics;
using Xunit;
using static Schedule2.Core.Logistics.ManagerOrder;

namespace Schedule2.Tests;

public sealed class ManagerRecruitmentTests
{
    private readonly ManagerRecruitment _menu = new();
    private readonly List<string> _hires = new();
    private readonly HashSet<string> _owned = new() { Bunker, Docks, "bungalow" };
    private string? _problem;

    private bool Select(string label) => _menu.Select(label, _owned.Contains, _ => _problem, site =>
    {
        _hires.Add(site);
        return "Hired";
    });

    private string Choice(string start) => _menu.Choices.Single(row => row.Text.StartsWith(start)).Label;

    [Theory]
    [InlineData(Bunker, "Bunker")]
    [InlineData(Docks, "Docks Warehouse")]
    public void OnlyAnExplicitConfirmationHiresForTheQuotedSite(string code, string name)
    {
        _owned.Remove(code == Docks ? Bunker : Docks);
        Assert.True(Select(ManagerRecruitment.Role));
        Assert.Equal(2, _menu.Choices.Count); // One eligible site and Back.
        Assert.True(Select(Choice(name)));
        Assert.Contains(name, _menu.Text);
        Assert.Contains("$20,000", _menu.Text);
        Assert.Contains("$1,500", _menu.Text);
        Assert.Empty(_hires);
        var confirm = Choice("Hire Manager");
        Assert.True(Select(confirm));
        Assert.Equal("Hired", _menu.Text);
        Assert.False(Select(confirm));
        Assert.Equal(code, Assert.Single(_hires));
    }

    [Fact]
    public void CancelOrChangingBuildingsInvalidatesTheOldQuote()
    {
        Select(ManagerRecruitment.Role);
        Select(Choice("Bunker"));
        var firstQuote = Choice("Hire Manager");
        Select(Choice("Choose another"));
        Select(Choice("Docks Warehouse"));
        Assert.False(Select(firstQuote));
        Select(ManagerRecruitment.Role);
        Select(Choice("Docks Warehouse"));
        var secondQuote = Choice("Hire Manager");
        Assert.False(Select(Choice("Back")));
        Assert.False(Select(secondQuote));
        Assert.Empty(_hires);
    }

    [Fact]
    public void OnlyOffersBackWhenNeitherEligiblePropertyIsOwned()
    {
        _owned.Remove(Bunker);
        _owned.Remove(Docks);
        Select(ManagerRecruitment.Role);
        Assert.Single(_menu.Choices);
        Assert.Contains("own", _menu.Text);
        Assert.False(Select(Choice("Back")));
        Assert.Empty(_hires);
    }

    [Theory]
    [InlineData("Need $20,000 in the bank.")]
    [InlineData("This site already has a Manager.")]
    [InlineData("No employee slots left.")]
    public void RefusalExplainsWhyAndNeverOffersPayment(string reason)
    {
        _problem = reason;
        Select(ManagerRecruitment.Role);
        Select(Choice("Bunker"));
        Assert.Equal(reason, _menu.Text);
        Assert.DoesNotContain(_menu.Choices, row => row.Text.StartsWith("Hire Manager"));
        Assert.True(Select(Choice("Choose another")));
        Assert.Empty(_hires);
    }

    [Fact]
    public void FindsCloseMethodAcrossDialogueCanvasVersions()
    {
        Assert.Equal("EndDialogue", ManagerRecruitment.FindCloseMethod(typeof(LegacyDialogueCanvas))?.Name);
        Assert.Equal("OnClose", ManagerRecruitment.FindCloseMethod(typeof(ModernDialogueCanvas))?.Name);
        Assert.Equal("OnStateDeactivated", ManagerRecruitment.FindCloseMethod(typeof(FallbackDialogueCanvas))?.Name);
        Assert.Null(ManagerRecruitment.FindCloseMethod(typeof(object)));
    }

    [Fact]
    public void PrefersTheCanvasHookOverACommonScreenCallback()
    {
        var close = ManagerRecruitment.FindCloseMethod(typeof(SpecializedCanvas));
        Assert.Equal(typeof(SpecializedCanvas), close?.DeclaringType);
        Assert.Equal("OnStateDeactivated", close?.Name);
        var inherited = ManagerRecruitment.FindCloseMethod(typeof(InheritedCanvas));
        Assert.Equal(typeof(Screen), inherited?.DeclaringType);
        Assert.Equal(typeof(Screen), inherited?.ReflectedType);
    }

    [Fact]
    public void SkipsIncompatibleCloseOverloads()
    {
        Assert.Equal("OnStateDeactivated", ManagerRecruitment.FindCloseMethod(typeof(OverloadedCanvas))?.Name);
    }

    private class Screen
    {
        protected void OnClose() { }
    }

    private sealed class InheritedCanvas : Screen { }

    private sealed class SpecializedCanvas : Screen
    {
        private void OnStateDeactivated() { }
    }

    private sealed class OverloadedCanvas
    {
        public void EndDialogue<T>() { }
        public void EndDialogue(bool immediate) { }
        public bool OnClose() => true;
        public void OnStateDeactivated() { }
    }

    private sealed class LegacyDialogueCanvas
    {
        public void EndDialogue() { }
        public void OnClose() { }
    }

    private sealed class ModernDialogueCanvas
    {
        public void OnClose() { }
        public void OnStateDeactivated() { }
    }

    private sealed class FallbackDialogueCanvas
    {
        private void OnStateDeactivated() { }
    }
}
