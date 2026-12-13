using System;
using System.Collections.Generic;
using System.Globalization;

namespace Schedule2.Core.Opioids
{
    /// <summary>
    /// Immutable catalog of all five Schedule 2 opioid tiers and precursor item IDs.
    /// </summary>
    public static class OpioidCatalog
    {
        public const string ProductKindId = "schedule2:opioid";
        public const string AceticPrecursorId = "schedule2:acetic_precursor";
        public const string SyntheticPrecursorId = "schedule2:synthetic_precursor";
        public const string DocksSealId = "schedule2:docks_seal";
        public const string EliteCrestId = "schedule2:elite_crest";
        public const string CuttingAgentId = "schedule2:cutting_agent";
        public const string PoppyFlowerId = "schedule2:poppy_flower";

        public static readonly OpioidDefinitionSpec Codeine = new OpioidDefinitionSpec(
            tier: OpioidTier.Codeine,
            productId: "schedule2:codeine",
            displayName: "Codeine Syrup",
            description: "Prescription-strength purple promethazine-codeine cough syrup sourced from clinic walk-ins.",
            rankName: "Hoodlum I",
            requiredRankOrdinal: 1,
            requiredRankTier: 1,
            region: "Westville",
            basePrice: 85f,
            minPrice: 65f,
            maxPrice: 175f,
            baseAddictiveness: 0.62f,
            clinicYield: new ClinicYieldSpec(standardYield: 2, bumpedYield: 4),
            cooldownHours: 0.0,
            clinicAuditHeatGain: 0,
            requiresSecondOpinion: false,
            requiredVanceTrust: 0,
            requiredDealerTrust: 0,
            requiredCompletedScams: 0,
            visualAssetName: "opioid_codeine_bottle",
            secondaryAssetName: "opioid_codeine_bottle");

        public static readonly OpioidDefinitionSpec Percs = new OpioidDefinitionSpec(
            tier: OpioidTier.Percs,
            productId: "schedule2:percs",
            displayName: "Hyland Percs",
            description: "Schedule II oxycodone tablets pressed as blue '30' pills in an orange Rx bottle.",
            rankName: "Peddler III",
            requiredRankOrdinal: 2,
            requiredRankTier: 3,
            region: "Westville -> Downtown",
            basePrice: 65f,
            minPrice: 50f,
            maxPrice: 140f,
            baseAddictiveness: 0.74f,
            clinicYield: new ClinicYieldSpec(standardYield: 2, bumpedYield: 4),
            cooldownHours: 18.0,
            clinicAuditHeatGain: 15,
            requiresSecondOpinion: false,
            requiredVanceTrust: 15,
            requiredDealerTrust: 10,
            requiredCompletedScams: 1,
            visualAssetName: "opioid_percs_bottle",
            secondaryAssetName: "perc_pill");

        public static readonly OpioidDefinitionSpec Morphine = new OpioidDefinitionSpec(
            tier: OpioidTier.Morphine,
            productId: "schedule2:morphine",
            displayName: "Morphine Ampoules",
            description: "Clinic ampoules. Sell them directly or pair one with a Docks Seal at the Chemistry Station.",
            rankName: "Hustler II",
            requiredRankOrdinal: 3,
            requiredRankTier: 2,
            region: "Downtown",
            basePrice: 150f,
            minPrice: 120f,
            maxPrice: 320f,
            baseAddictiveness: 0.84f,
            clinicYield: new ClinicYieldSpec(standardYield: 1, bumpedYield: 2),
            cooldownHours: 24.0,
            clinicAuditHeatGain: 25,
            requiresSecondOpinion: false,
            requiredVanceTrust: 35,
            requiredDealerTrust: 25,
            requiredCompletedScams: 2,
            visualAssetName: "opioid_morphine_vial",
            secondaryAssetName: "syringe_prop");

        public static readonly OpioidDefinitionSpec Heroin = new OpioidDefinitionSpec(
            tier: OpioidTier.Heroin,
            productId: "schedule2:heroin",
            displayName: "Stamp Heroin",
            description: "Folded wax stamp bags from Vance’s Docks operation. High loyalty, serious heat, and Hot-Batch risk.",
            rankName: "Enforcer I",
            requiredRankOrdinal: 5,
            requiredRankTier: 1,
            region: "Docks",
            basePrice: 200f,
            minPrice: 160f,
            maxPrice: 450f,
            baseAddictiveness: 0.92f,
            clinicYield: new ClinicYieldSpec(standardYield: 0, bumpedYield: 0),
            cooldownHours: 0.0,
            clinicAuditHeatGain: 0,
            requiresSecondOpinion: true,
            requiredVanceTrust: 55,
            requiredDealerTrust: 50,
            requiredCompletedScams: 0,
            visualAssetName: "opioid_heroin_bag",
            secondaryAssetName: "heroin_brick");

        public static readonly OpioidDefinitionSpec Fentanyl = new OpioidDefinitionSpec(
            tier: OpioidTier.Fentanyl,
            productId: "schedule2:fentanyl",
            displayName: "Synthetic Fentanyl",
            description: "Extreme-potency synthetic opioid micro-vials. Requires careful cut balance to avoid lethal Hot-Batch OD alerts.",
            rankName: "Block Boss I",
            requiredRankOrdinal: 7,
            requiredRankTier: 1,
            region: "Suburbia -> Uptown",
            basePrice: 275f,
            minPrice: 220f,
            maxPrice: 550f,
            baseAddictiveness: 0.98f,
            clinicYield: new ClinicYieldSpec(standardYield: 0, bumpedYield: 0),
            cooldownHours: 0.0,
            clinicAuditHeatGain: 0,
            requiresSecondOpinion: true,
            requiredVanceTrust: 80,
            requiredDealerTrust: 75,
            requiredCompletedScams: 0,
            visualAssetName: "opioid_fentanyl_vial",
            secondaryAssetName: "fent_pack");

        private static readonly OpioidDefinitionSpec[] AllSpecs =
        {
            Codeine,
            Percs,
            Morphine,
            Heroin,
            Fentanyl
        };

        private static readonly Dictionary<OpioidTier, OpioidDefinitionSpec> ByTier = BuildTierMap();
        private static readonly Dictionary<string, OpioidDefinitionSpec> ByProductId = BuildProductIdMap();

        public static IReadOnlyList<OpioidDefinitionSpec> All => AllSpecs;

        public static OpioidDefinitionSpec GetSpec(OpioidTier tier)
        {
            if (ByTier.TryGetValue(tier, out OpioidDefinitionSpec? spec))
            {
                return spec;
            }

            throw new ArgumentOutOfRangeException(nameof(tier), tier, "Unknown opioid tier.");
        }

        public static bool TryGetByProductId(string? productId, out OpioidDefinitionSpec spec)
        {
            if (!string.IsNullOrWhiteSpace(productId) && ByProductId.TryGetValue(productId!, out OpioidDefinitionSpec? found))
            {
                spec = found;
                return true;
            }

            spec = null!;
            return false;
        }

        public static OpioidTier? ResolveTier(string? productId)
        {
            return TryGetBatch(productId, out OpioidDefinitionSpec spec, out _) ? spec.Tier : (OpioidTier?)null;
        }

        public static string CutId(OpioidTier tier) => BatchId(tier, 1);

        public static string BatchId(OpioidTier tier, int cuts)
        {
            if (cuts < 0) throw new ArgumentOutOfRangeException(nameof(cuts));
            string product = GetSpec(tier).ProductId;
            if (cuts == 0) return product;
            return cuts == 1 ? product + "_cut" : product + "_cut_" + cuts.ToString(CultureInfo.InvariantCulture);
        }

        public static bool TryGetBatch(string? id, out OpioidDefinitionSpec spec, out int cuts)
        {
            cuts = 0;
            if (TryGetByProductId(id, out spec)) return true;
            if (id == null) return false;
            int suffix = id.IndexOf("_cut", StringComparison.OrdinalIgnoreCase);
            if (suffix < 0 || !TryGetByProductId(id.Substring(0, suffix), out spec)) return false;
            if (id.Length == suffix + 4)
            {
                cuts = 1;
                return true;
            }

            if (id[suffix + 4] != '_' ||
                !int.TryParse(id.Substring(suffix + 5), NumberStyles.None, CultureInfo.InvariantCulture, out int depth) ||
                depth < 2 || !string.Equals(BatchId(spec.Tier, depth), id, StringComparison.OrdinalIgnoreCase))
                return false;
            cuts = depth;
            return true;
        }

        // Generated mixer products have opaque IDs. Our output factory persists the tier and
        // dilution in the title, including older single-cut titles without an explicit count.
        public static bool TryGetProduct(string? id, string? name, out OpioidDefinitionSpec spec, out int cuts)
        {
            if (TryGetBatch(id, out spec, out cuts)) return true;
            if (name == null) return false;
            foreach (var tier in AllSpecs)
            {
                if (name.StartsWith(tier.DisplayName + " · ", StringComparison.Ordinal))
                {
                    spec = tier;
                    return true;
                }
                string prefix = "Cut " + tier.DisplayName + " · ";
                if (!name.StartsWith(prefix, StringComparison.Ordinal)) continue;
                int marker = name.IndexOf("× cut · ", prefix.Length, StringComparison.Ordinal);
                cuts = marker > prefix.Length && int.TryParse(name.Substring(prefix.Length, marker - prefix.Length),
                    NumberStyles.None, CultureInfo.InvariantCulture, out int count) && count > 0 ? count : 1;
                spec = tier;
                return true;
            }
            return false;
        }

        private static Dictionary<OpioidTier, OpioidDefinitionSpec> BuildTierMap()
        {
            Dictionary<OpioidTier, OpioidDefinitionSpec> map = new Dictionary<OpioidTier, OpioidDefinitionSpec>(AllSpecs.Length);
            foreach (OpioidDefinitionSpec spec in AllSpecs)
            {
                map[spec.Tier] = spec;
            }

            return map;
        }

        private static Dictionary<string, OpioidDefinitionSpec> BuildProductIdMap()
        {
            Dictionary<string, OpioidDefinitionSpec> map = new Dictionary<string, OpioidDefinitionSpec>(StringComparer.OrdinalIgnoreCase);
            foreach (OpioidDefinitionSpec spec in AllSpecs)
            {
                map[spec.ProductId] = spec;
            }

            return map;
        }
    }
}
