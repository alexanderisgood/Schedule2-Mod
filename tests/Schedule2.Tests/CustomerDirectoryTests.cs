using System;
using System.Linq;
using System.Text.Json;
using Schedule2.Core.Market;
using Xunit;

namespace Schedule2.Tests;

public class CustomerDirectoryTests
{
    [Fact]
    public void CustomersKeepDistinctIdsAndUseCurrentNames()
    {
        var contacts = new[]
        {
            new CustomerContact { Id = "c", Name = "Mia" },
            new CustomerContact { Id = "b", Name = "Zoë" },
            new CustomerContact { Id = "a", Name = "Zoë" },
            new CustomerContact { Id = "c", Name = "alex", Area = "Docks" },
            new CustomerContact { Name = "No id" },
            new CustomerContact { Id = "no_name", Name = "  " },
            new CustomerContact { Id = new string('x', 97), Name = "Too long for a card request" },
            null!
        };
        var index = CustomerDirectory.Index(contacts);
        Assert.Equal(new[] { "c", "a", "b" }, index.Select(c => c.Id));
        Assert.Equal("Docks", index[0].Area);
    }

    [Fact]
    public void EmptyAndUnrecordedCustomersHaveNoFakeReadings()
    {
        Assert.Empty(CustomerDirectory.Breakdown(null));
        Assert.Empty(CustomerDirectory.Breakdown(new CustomerDependence()));
    }

    [Fact]
    public void APhoneRefreshDoesNotReorderTiesOrMutateAnEarlierSnapshot()
    {
        var customer = new CustomerDependence();
        customer.Substances["weed"] = new SubstanceDependence { Level = .66, Change = .1 };
        customer.Substances["meth"] = new SubstanceDependence { Level = .66, Change = -.1 };
        customer.Substances["shrooms"] = new SubstanceDependence { Level = .81 };
        var rows = CustomerDirectory.Breakdown(customer);
        Assert.Equal(new[] { "shrooms", "meth", "weed" }, rows.Select(s => s.Id));
        customer.Substances["weed"].Level = .99;
        Assert.Equal(.66, rows.Last().Level);
        Assert.Equal("weed", CustomerDirectory.Breakdown(customer)[0].Id);
    }

    [Fact]
    public void AllSubstancesSurviveMoreThanOnePage()
    {
        var customer = new CustomerDependence();
        foreach (string id in Enumerable.Range(1, 13).Select(i => "item" + i))
            customer.Substances.Add(id, new SubstanceDependence { Level = customer.Substances.Count / 13d });
        var restored = JsonSerializer.Deserialize<CustomerDependence>(JsonSerializer.Serialize(customer));
        var rows = CustomerDirectory.Breakdown(restored);
        Assert.Equal(13, rows.Length);
        Assert.Equal("item13", rows[0].Id);
        Assert.Equal("item1", rows[12].Id);
    }

    [Fact]
    public void InvalidSaveValuesCannotBreakTheBarOrOverwriteTheSave()
    {
        var customer = new CustomerDependence();
        customer.Substances["invalid"] = new SubstanceDependence { Level = double.NaN };
        customer.Substances["high"] = new SubstanceDependence { Level = 1.4 };
        customer.Substances["low"] = new SubstanceDependence { Level = -.7 };
        customer.Substances["null"] = null!;
        var rows = CustomerDirectory.Breakdown(customer);
        Assert.Equal(new double[] { 1, 0 }, rows.Select(s => s.Level));
        Assert.Equal(1.4, customer.Substances["high"].Level);
    }

    [Theory]
    [InlineData(0, 0, "0%")]
    [InlineData(.002, .002, "<1% ↑")]
    [InlineData(.01, .001, "1%")]
    [InlineData(.584, -.02, "58% ↓")]
    [InlineData(1, .05, "100% ↑")]
    public void TinyAmountsAndTrendArrowsAgreeOnBothScreens(double amount, double change, string expected)
    {
        Assert.Equal(expected, CustomerDirectory.Reading(amount, change));
    }
}
