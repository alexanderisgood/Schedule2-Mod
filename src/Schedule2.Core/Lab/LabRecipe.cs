using Schedule2.Core.Effects;
using Schedule2.Core.Market;
using Schedule2.Core.Opioids;

namespace Schedule2.Core.Lab
{
    public sealed class LabRecipe
    {
        public const string PillPress = "schedule2:pill_press";
        public const string BlotterStation = "schedule2:blotter_station";
        public const string PulseBase = "schedule2:pulse_base";
        public const string Cartridge = "schedule2:blotter_cartridge";

        // Ordinals match S1API.Leveling.Rank. Both recipes unlock at tier I.
        private const int Hustler = 3;
        private const int Bagman = 4;
        public static readonly LabRecipe Ecstasy = new(PillPress, ProductEffect.Mdma, "Unpressed MDMA",
            ProductEffect.Ecstasy, "Ecstasy", 4, 60);
        public static readonly LabRecipe TwoCb = new(PillPress, PulseBase, "Pulse Base",
            ProductEffect.TwoCb, "2C-B", 2, 60, Hustler);
        public static readonly LabRecipe Lsd = new(BlotterStation, Cartridge, "Blotter Cartridge",
            ProductEffect.Lsd, "LSD Blotter", 3, 120, Bagman);
        private static readonly LabRecipe[] Recipes = { Ecstasy, TwoCb, Lsd };

        private LabRecipe(string station, string input, string inputName, string output, string name,
            int yield, int minutes, int rankOrdinal = 0)
        {
            Station = station;
            Input = input;
            InputName = inputName;
            Output = output;
            Name = name;
            Yield = yield;
            Minutes = minutes;
            RankOrdinal = rankOrdinal;
        }

        public string Station { get; }
        public string Input { get; }
        public string InputName { get; }
        public string Output { get; }
        public string Name { get; }
        public int Yield { get; }
        public int Minutes { get; }
        public int RankOrdinal { get; }
        public bool Available(int rankIndex) => rankIndex >= OpioidEconomyRules.GetRankIndex(RankOrdinal, 1);

        public static LabRecipe? ForInput(string station, string input)
        {
            foreach (var recipe in Recipes)
                if (recipe.Station == station && recipe.Input == input) return recipe;
            return null;
        }

        internal static LabRecipe? ForOutput(string station, string? output)
        {
            // Before the press had a choice of recipes, a standard batch saved only the station.
            if (output == null) output = station == PillPress ? Ecstasy.Output : Lsd.Output;
            foreach (var recipe in Recipes)
                if (recipe.Station == station && recipe.Output == output) return recipe;
            return null;
        }

        public static LabRecipe? Restriction(BatchComposition mix)
        {
            if (mix.Primary == Lsd.Output || mix.Share(Lsd.Output) > 0) return Lsd;
            if (mix.Primary == TwoCb.Output || mix.Share(TwoCb.Output) > 0) return TwoCb;
            return null;
        }

        public LabBatch Start(int now) => new()
        {
            StationId = Station, OutputId = Output, Quantity = Yield, ReadyAt = now + Minutes
        };
    }

    public sealed class LabBatch
    {
        public string StationId { get; set; } = "";
        public int ReadyAt { get; set; }
        // Null for legacy and hand-loaded batches. Only the job that paid
        // for a batch can automatically put it away.
        public string? OperatorOrder { get; set; }
        public string? UnpressedId { get; set; }
        // Snapshot a paid-for, mixed input at load time. Don't resolve its
        // properties from a different inventory stack when collecting later.
        public string? MixedInputId { get; set; }
        public string? PressedDescriptor { get; set; }
        public int Quantity { get; set; }
        public string? OutputId { get; set; }

        public static LabBatch Repress(string mixId, int quantity, int now) => new()
        {
            StationId = LabRecipe.PillPress, UnpressedId = mixId, Quantity = quantity,
            ReadyAt = now + LabRecipe.Ecstasy.Minutes
        };

        public static LabBatch PressBlend(string source, string descriptor, int now) => new()
        {
            StationId = LabRecipe.PillPress, MixedInputId = source, PressedDescriptor = descriptor,
            Quantity = LabRecipe.Ecstasy.Yield, ReadyAt = now + LabRecipe.Ecstasy.Minutes
        };

        public int InputCount => UnpressedId != null ? Quantity : 1;

        public void BeginPress(int now, bool precise)
        {
            if (StationId == LabRecipe.PillPress)
                ReadyAt = now + LabRecipe.Ecstasy.Minutes - (precise ? 15 : 0);
        }

        public LabRecipe? Recipe() => UnpressedId == null && MixedInputId == null ?
            LabRecipe.ForOutput(StationId, OutputId) : null;

        // The first format recorded neither output nor count. Both old machines
        // made three units. Do not change paid-for jobs on update.
        public int OutputCount() => Quantity > 0 ? Quantity :
            OutputId == null && Recipe() != null ? 3 : Recipe()?.Yield ?? 0;
    }
}
