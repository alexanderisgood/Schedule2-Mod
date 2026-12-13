using System;
using System.Linq;
using Newtonsoft.Json;
using S1API.Entities;
using S1API.Items;
using S1API.Products;
using Schedule2.Clinic;
using Schedule2.Core.Lab;
using Schedule2.Core.Market;

namespace Schedule2.Products
{
    internal static partial class LabStations
    {
        // Both peers use the same input resolver. The host always reconstructs
        // the descriptor, yield, unlock and timer from its own definitions.
        private static LabBatch? ResolveInput(string station, string input, int count, int now)
        {
            if (count <= 0) return null;
            if (LabRecipe.ForInput(station, input) is { } plain) return plain.Start(now);
            if (station != PillPress) return null;
            if (LabSaveData.Unpressed?.ContainsKey(input) == true ||
                !GameBridge.IsHost && input.StartsWith(PillBatches.Prefix, StringComparison.Ordinal))
                return count <= PillBatches.StackLimit ? LabBatch.Repress(input, count, now) : null;
            if (ItemManager.GetDefinition(input) is not CustomProductDefinition product ||
                BatchProducts.Composition(input) is not { } source || MixedPress.Convert(source) is not { } result)
                return null;

            string name = product.Name;
            if (name.StartsWith(LabRecipe.Ecstasy.InputName, StringComparison.OrdinalIgnoreCase))
                name = name.Substring(LabRecipe.Ecstasy.InputName.Length).TrimStart(' ', '·');
            if (name.Length > 120) name = name.Substring(0, 120);
            float price = product.MarketValue > 0 ? product.MarketValue : product.BasePrice;
            var data = new BatchProducts.BatchDescriptor
            {
                Composition = result, Name = name.Length == 0 ? "Pressed Ecstasy" : $"Ecstasy · {name}",
                Template = BatchIdentity.Template(result.Primary),
                Effects = product.Properties.Select(effect => effect.ID).ToArray(),
                Price = MixedPress.TabletValue(source, result, price), Quality = product.DefaultQuality,
                InputValue = ProductEconomy.Bound(source, price), FromPress = true
            };
            return LabBatch.PressBlend(input, JsonConvert.SerializeObject(data, Formatting.None), now);
        }

        private static BatchProducts.BatchDescriptor? MixFor(LabBatch batch)
        {
            if (batch.UnpressedId != null && LabSaveData.Unpressed?.TryGetValue(batch.UnpressedId, out var packet) == true)
                return packet;
            if (batch.MixedInputId != null && batch.PressedDescriptor is { } json)
                return CoopLink.Read<BatchProducts.BatchDescriptor>(json);
            return null;
        }

        private static string LoadLabel(LabBatch batch, string output)
        {
            if (batch.MixedInputId is { } input) return $"Press 1 {ItemManager.GetDefinition(input)?.Name} for {output}";
            return batch.Recipe() is { } recipe ? $"Load 1 {recipe.InputName} for {output}" : $"Repress {output}";
        }

        private static void RecordPress(LabBatch batch, string productId)
        {
            if (batch.MixedInputId is { } input)
                ProductRecipes.Record(productId, input, "", LabRecipe.Ecstasy.Yield, true);
        }

        private static bool ValidStack(object slot, string input, int count) =>
            GameBridge.GetMember(slot, "ItemInstance") is { } item &&
            GameBridge.GetMember(item, "ID") as string == input && !MixingStations.Packaged(item) &&
            (GameBridge.GetMember(slot, "Quantity") ?? GameBridge.GetMember(item, "Quantity")) is int qty && qty >= count;

        // No reservation or inventory debit until the stroke finishes. If someone
        // else loads first, normal busy checks win and the player keeps the input.
        private static void Operate(InstalledStation station, string key, string label,
            object slot, string input, int count, Action<bool> commit)
        {
            bool host = GameBridge.IsHost;
            bool Valid() => ClinicModule.Ready && host == GameBridge.IsHost &&
                station.Target != null && station.Target.activeInHierarchy && station.Id == key &&
                Player.Local is { } player && !player.IsDead && !player.IsUnconscious &&
                !player.IsReadyToSleep && !player.IsSleeping && !player.IsArrested &&
                (station.Target.transform.position - player.Position).sqrMagnitude <= 25 &&
                ValidStack(slot, input, count);
            void Complete(bool precise)
            {
                try
                {
                    if (Valid()) commit(precise);
                    else station.Show("Check the selected stack and try again.", temporary: true);
                }
                catch (Exception error)
                {
                    Logger.Warning($"Loading station failed. {error.GetBaseException().Message}");
                    station.Show("Check the station and try again.", temporary: true);
                }
            }
            if (station.Station.Id == PillPress)
            {
                if (PressLever.Active) return;
                if (!PressLever.Start(station.Target, label, Valid, Complete, station.Prompt))
                    station.Show("Press unavailable. Check your loose stack and try again.", temporary: true);
                return;
            }
            // The blotter station uses the usual single interaction.
            Complete(false);
        }
    }
}
