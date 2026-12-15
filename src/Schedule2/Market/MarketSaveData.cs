using System.Collections.Generic;
using S1API.Internal.Abstraction;
using S1API.Saveables;
using Schedule2.Core.Market;
using Schedule2.Products;

namespace Schedule2.Market
{
    public sealed class MarketSaveData : Saveable
    {
        [SaveableField("Group")]
        private MarketState _group = new MarketState();

        [SaveableField("Invited")]
        private bool _invited;

        [SaveableField("Rivals")]
        private RivalMarketState _rivals = new RivalMarketState();

        [SaveableField("CustomerDependence")]
        private Dictionary<string, CustomerDependence> _customers = new();

        [SaveableField("BatchCompositions")]
        private Dictionary<string, BatchComposition> _compositions = new();

        [SaveableField("ProductRecipes")]
        private Dictionary<string, MixStep> _recipes = new();

        [SaveableField("MixerJobs")]
        private Dictionary<string, MixingStations.Job> _mixerJobs = new();

        [SaveableField("PatrolShift")]
        private Dictionary<string, int> _patrolShift = new();

        private static readonly SaveBinding<MarketSaveData> Binding = new(data =>
        {
            data._group = new();
            data._invited = false;
            data._rivals = new();
            data._customers = new();
            data._compositions = new();
            data._recipes = new();
            data._mixerJobs = new();
            data._patrolShift = new();
        });
        // Joining players receive product definitions before a local save exists.
        private static readonly Dictionary<string, BatchComposition> Received = new();

        internal static MarketState? Group => Binding.Current?._group;
        internal static RivalMarketState? Rivals => Binding.Current?._rivals;
        internal static Dictionary<string, CustomerDependence>? Customers => Binding.Current?._customers;
        internal static Dictionary<string, BatchComposition>? Compositions =>
            GameBridge.IsHost ? Binding.Current?._compositions : Received;
        internal static Dictionary<string, MixingStations.Job>? MixerJobs => Binding.Current?._mixerJobs;
        internal static Dictionary<string, MixStep>? Recipes => Binding.Current?._recipes;
        internal static Dictionary<string, int>? PatrolShift => Binding.Current?._patrolShift;
        internal static bool Invited => Binding.Current?._invited == true;

        public override SaveableLoadOrder LoadOrder => SaveableLoadOrder.BeforeBaseGame;

        protected override void OnCreated() => Binding.Created(this);
        protected override void OnLoaded() => Binding.Loaded(this);

        internal static void MarkInvited()
        {
            if (Binding.Current is { } current) current._invited = true;
        }

        internal static void Reset()
        {
            Binding.Leave();
            Received.Clear();
            MixingJournalApp.Reset();
            CustomerPhoneApp.Reset();
            ProductRecipes.Reset();
        }
    }
}
