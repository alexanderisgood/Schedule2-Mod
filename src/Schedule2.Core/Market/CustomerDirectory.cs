using System;
using System.Collections.Generic;
using System.Linq;

namespace Schedule2.Core.Market
{
    // The host sends names and areas, never save records or portraits. Portraits
    // are resolved locally by ID, even if two customers have the same name.
    public sealed class CustomerContact
    {
        public string Id { get; set; } = "";
        public string Name { get; set; } = "";
        public string Area { get; set; } = "";
    }

    public static class CustomerDirectory
    {
        public static CustomerContact[] Index(IEnumerable<CustomerContact> contacts) =>
            contacts.Where(c => c?.Id is { Length: > 0 and <= 96 } &&
                    !string.IsNullOrWhiteSpace(c.Name) && c.Name.Length <= 128 && c.Area is { Length: <= 64 })
                .GroupBy(c => c.Id, StringComparer.Ordinal).Select(g => g.Last())
                .OrderBy(c => c.Name, StringComparer.OrdinalIgnoreCase)
                .ThenBy(c => c.Id, StringComparer.Ordinal).ToArray();

        // Snapshot the same values for the phone, handover and co-op response.
        // Sorting the copied values also keeps rows stable for equal percentages.
        public static (string Id, double Level, double Change)[] Breakdown(CustomerDependence? history) =>
            history?.Substances.Where(p => p.Key.Length is > 0 and <= 96 && p.Value != null &&
                    double.IsFinite(p.Value.Level) && double.IsFinite(p.Value.Change))
                .Select(p => (Id: p.Key, Level: Math.Clamp(p.Value.Level, 0, 1), p.Value.Change))
                .OrderByDescending(row => row.Level).ThenBy(row => row.Id, StringComparer.Ordinal).ToArray()
                ?? Array.Empty<(string, double, double)>();

        public static string Reading(double level, double change)
        {
            string value = level > 0 && level < .01 ? "<1%" : FormattableString.Invariant($"{level:0%}");
            return value + (change > .001 ? " ↑" : change < -.001 ? " ↓" : "");
        }
    }
}
