using System;
using System.Linq;
using S1API.Entities;
using S1API.Law;
using S1API.Products;
using Schedule2.Clinic;
using Schedule2.Config;
using Schedule2.Core.Opioids;
using Schedule2.Core.Market;

namespace Schedule2.Products
{
    internal static class HotBatchSystem
    {
        private static readonly Random Random = new Random();

        internal static void Register()
        {
            ProductKind kind = OpioidProductKind.Kind;
            new ProductMixingProfileBuilder(kind)
                // The game exposes four vanilla mixer strategies. This selects a native
                // execution strategy while the output factory preserves our logical kind.
                .WithMixerMap(ProductMixingMap.Methamphetamine)
                .WithOutputFactoryCompatibility(OpioidProductKind.MixingCompatibilityId, 1)
                .WithOutputFactory(BuildMix)
                .Build();

            var profile = new ProductConsumptionProfileBuilder()
                .WithProviderCompatibility(OpioidProductKind.ConsumptionProviderId, 1)
                .OnPlayerApply(context =>
                {
                    Resolve(context);
                    if (context.IsLocalPlayer && OpioidCatalog.TryGetProduct(context.ProductId, context.Definition.Name,
                            out var spec, out int cuts))
                        OpioidConsumption.Apply(context.ProductId, spec.Tier, cuts);
                })
                .OnPlayerClear(context =>
                {
                    if (context.IsLocalPlayer) DrugScreenEffects.Clear(context.ProductId);
                })
                .OnNpcApply(Resolve)
                .Build();
            ProductConsumptionProfileRegistry.RegisterForProductKind(kind, profile);
        }

        private static ProductMixingOutputDefinition BuildMix(ProductMixingOutput output)
        {
            string? name = S1API.Items.ItemManager.GetDefinition(output.SourceProductId)?.Name;
            if (!OpioidCatalog.TryGetProduct(output.SourceProductId, name, out var spec, out int cuts))
                return new ProductMixingOutputDefinition(output.MixName, OpioidProductKind.Kind, Math.Clamp(output.SourcePrice, 1f, 550f));

            OpioidRegistry.RegisterPresentation(output.OutputId, spec);
            HotBatchCalculator.ComputeMixFactors(output.Properties.Select(effect => effect.Id), out float purity, out float safety);
            HotBatchResult batch = HotBatchCalculator.Evaluate(spec.Tier, purity, safety);
            var band = ProductEconomy.For(spec.ProductId)!.Value;
            float price = band.WithEffects(output.CalculateNativeValue(band.Base));
            if (spec.Tier >= OpioidTier.Heroin)
                price = Math.Clamp(MathF.Round(price * batch.PriceMultiplier), 1f, band.Maximum);
            if (cuts > 0) price = OpioidEconomyRules.CutMarketValue(spec.Tier, cuts);
            string title = cuts > 0
                ? $"Cut {spec.DisplayName} · {cuts}× cut · {output.MixName}"
                : spec.DisplayName + " · " + output.MixName;
            return new ProductMixingOutputDefinition(title, OpioidProductKind.Kind, price);
        }

        private static void Resolve(ProductConsumptionContext context)
        {
            if (!GameBridge.IsHost || !ClinicModule.Ready) return;
            if (!OpioidCatalog.TryGetProduct(context.ProductId, context.Definition.Name, out var spec, out int cuts) ||
                spec.Tier < OpioidTier.Heroin) return;

            HotBatchCalculator.ComputeMixFactors(context.Properties.Select(property => property.ID),
                out float purity, out float safety);
            purity += ((int)context.Quality - (int)Quality.Standard) * 0.04f;
            purity *= (float)OpioidEconomyRules.Purity(cuts);
            HotBatchResult result = HotBatchCalculator.Evaluate(spec.Tier, purity, safety);
            if (!HotBatchCalculator.ShouldTriggerOverdose(result.OdProbability, Random.NextDouble())) return;

            LawController.ChangeIntensity(result.HeatSpike * ModConfig.PoliceHeatMultiplier);
            if (context.Player is { } player)
                player.Damage(25);
            else if (!string.IsNullOrEmpty(context.TargetId))
            {
                var buyer = context.NPC ?? NPC.Get(context.TargetId);
                buyer?.Relationship?.Add(-0.5f);
                BuyerScare.BlockUntil(context.TargetId, ClinicModule.Now + result.ScareDurationHours * 60);
            }
            if (spec.Tier == OpioidTier.Fentanyl && ModConfig.PoliceHeatMultiplier > 0 && Player.Local is { } suspect)
                LawManager.CallPolice(suspect);
        }
    }
}
