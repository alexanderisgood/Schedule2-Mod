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

        private static MarketSaveData? _current;
        // Joining players receive product definitions before a local save exists.
        private static readonly Dictionary<string, BatchComposition> Received = new();

        internal static MarketState? Group => _current?._group;
        internal static RivalMarketState? Rivals => _current?._rivals;
        internal static Dictionary<string, CustomerDependence>? Customers => _current?._customers;
        internal static Dictionary<string, BatchComposition>? Compositions =>
            GameBridge.IsHost ? _current?._compositions : Received;
        internal static Dictionary<string, MixingStations.Job>? MixerJobs => _current?._mixerJobs;
        internal static Dictionary<string, MixStep>? Recipes => _current?._recipes;
        internal static Dictionary<string, int>? PatrolShift => _current?._patrolShift;
        internal static bool Invited => _current?._invited == true;

        public override SaveableLoadOrder LoadOrder => SaveableLoadOrder.BeforeBaseGame;

        protected override void OnCreated() => _current = this;
        protected override void OnLoaded() => _current = this;

        internal static void MarkInvited()
        {
            if (_current != null) _current._invited = true;
        }

        internal static void Reset()
        {
            _current = null;
            Received.Clear();
            MixingJournalApp.Reset();
            CustomerPhoneApp.Reset();
            ProductRecipes.Reset();
        }
    }
}
