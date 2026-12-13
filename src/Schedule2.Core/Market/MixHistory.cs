using System;
using System.Collections.Generic;
using System.Linq;
using Schedule2.Core.Effects;
using Schedule2.Core.Lab;
using Schedule2.Core.Opioids;

namespace Schedule2.Core.Market
{
    // Stored separately from product descriptors. An alternative route to the
    // same item must never split an existing stack or change its co-op hash.
    public sealed class MixStep
    {
        public string Source { get; set; } = "";
        public string Ingredient { get; set; } = "";
        public int Yield { get; set; } = 1;
        public bool Press { get; set; }

        public bool Valid(string id) => id is { Length: > 0 and <= 256 } &&
            Source is { Length: > 0 and <= 256 } &&
            !string.Equals(id, Source, StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(id, Ingredient, StringComparison.OrdinalIgnoreCase) &&
            (Ingredient == "" ? Press && Yield == LabRecipe.Ecstasy.Yield :
                Ingredient is { Length: > 0 and <= 256 } && Yield is 1 or 2);
    }

    public static class MixHistory
    {
        public const int MaxLines = 64;
        public static bool Record(IDictionary<string, MixStep> book, string output, MixStep step)
        {
            if (!step.Valid(output) || book.TryGetValue(output, out var saved) && saved?.Valid(output) == true) return false;
            book[output] = step;
            return true;
        }

        // The mixer has always recorded the *finished* ID, including for
        // unpressed packets still in storage. Both IDs share the exact digest.
        // Follow that route without inventing a press between powder passes.
        public static MixStep? PacketStep(IReadOnlyDictionary<string, MixStep> book, string packet)
        {
            if (BatchTransfer.PressedId(packet) is not { } finished || !book.TryGetValue(finished, out var step) ||
                step is not { Press: true, Ingredient.Length: > 0 } || !step.Valid(finished)) return null;
            var mix = new MixStep { Source = step.Source, Ingredient = step.Ingredient, Yield = step.Yield };
            return mix.Valid(packet) ? mix : null;
        }

        // Traverse both branches before showing the final step. A saved mix's
        // property list cannot tell us which ingredient the player added first.
        public static IReadOnlyList<string> Describe(string output, Func<string, MixStep?> find,
            Func<string, string> name, Func<string, bool> product, Func<string, bool> missingHistory)
        {
            var lines = new List<string>();
            var visiting = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var shown = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            bool stopped = false;
            void Add(string line)
            {
                if (stopped) return;
                if (lines.Count == MaxLines - 1)
                {
                    lines.Add("Further steps unavailable for this recipe.");
                    stopped = true;
                }
                else lines.Add(line);
            }

            void Visit(string id, int depth)
            {
                if (stopped || shown.Contains(id)) return;
                if (depth >= 32 || !visiting.Add(id))
                {
                    Add("Incomplete recipe. Check the saved input history.");
                    stopped = true;
                    return;
                }
                var step = find(id);
                string label = name(id);
                if (step?.Valid(id) == true)
                {
                    Visit(step.Source, depth + 1);
                    if (step.Ingredient == "")
                        Add($"Pill Press · 1 {name(step.Source)} → {step.Yield} × {label}");
                    else
                    {
                        if (product(step.Ingredient)) Visit(step.Ingredient, depth + 1);
                        string result = step.Press ? "unpressed mix" : label;
                        Add($"Mixing Station · {name(step.Source)} + {name(step.Ingredient)} → {step.Yield} × {result}");
                        if (step.Press)
                        {
                            Add($"Pill Press · {step.Yield} × unpressed mix → {step.Yield} × {label}");
                            Add("For a full brick, put the unpressed mix straight into the Brick Press instead.");
                        }
                    }
                }
                else if (id == ProductEffect.Mdma)
                    Add($"Chemistry Station · 1 Pulse Base + 1 Cooling Blend → 2 × {label}");
                else if (id == ProductEffect.Lsd || id == ProductEffect.TwoCb || id == ProductEffect.Ecstasy)
                {
                    var recipe = id == ProductEffect.Lsd ? LabRecipe.Lsd :
                        id == ProductEffect.TwoCb ? LabRecipe.TwoCb : LabRecipe.Ecstasy;
                    if (recipe == LabRecipe.Ecstasy) Visit(recipe.Input, depth + 1);
                    string station = recipe == LabRecipe.Lsd ? "Blotter Station" : "Pill Press";
                    Add($"{station} · 1 {recipe.InputName} → {recipe.Yield} × {label}");
                }
                else if (OpioidCatalog.TryGetBatch(id, out var spec, out int cuts))
                {
                    if (cuts > 0)
                    {
                        Visit(spec.ProductId, depth + 1);
                        Add($"Mixing Station · Cut {spec.DisplayName} {cuts}× with Pharmaceutical Cut. Each pass doubles units.");
                        if (spec.Tier == OpioidTier.Percs) Add("Pill Press · Repress after each pass.");
                    }
                    else if (spec.Tier is OpioidTier.Heroin or OpioidTier.Fentanyl)
                    {
                        Add("Chemistry Station · 1 Docks Supply + 1 Poppy Flower → 1 Docks Seal");
                        if (spec.Tier == OpioidTier.Heroin)
                            Add($"Chemistry Station · 1 Docks Seal + 1 Morphine Ampoule → 1 × {label}");
                        else
                        {
                            Add("Chemistry Station · 1 Elite Supply + 2 Poppy Flowers → 1 Elite Crest");
                            Add($"Chemistry Station · 1 Docks Seal + 1 Elite Crest + 1 Pharmaceutical Cut → 1 × {label}");
                        }
                    }
                    else Add($"VanceCare · Collect {label} at the clinic.");
                }
                else if (missingHistory(id) || step != null)
                    Add($"Earlier steps for {label} were not recorded.");
                else Add($"Start with {label}.");
                visiting.Remove(id);
                shown.Add(id);
            }
            Visit(output, 0);
            return lines;
        }
    }
}
