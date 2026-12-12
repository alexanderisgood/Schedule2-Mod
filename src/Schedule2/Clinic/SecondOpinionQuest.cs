using S1API.Quests;
using S1API.Quests.Constants;
using Schedule2.Core.Clinic;
using Schedule2.Core.Opioids;
using UnityEngine;

namespace Schedule2.Clinic
{
    public sealed class SecondOpinionQuest : Quest
    {
        protected override string Title => "Second Opinion";
        protected override string Description => "Use Vance’s off-book prescriptions to secure a backroom arrangement.";
        protected override bool AutoBegin => false;

        public SecondOpinionQuest() => AddEntry("Confront Dr. Vance about his prescription ledger");

        internal bool Active => QuestState == QuestState.Active;

        internal static bool Eligible(ClinicMemory memory, int rank) =>
            rank >= OpioidCatalog.Morphine.RequiredRankIndex && (memory.ScamCount >= 3 || memory.FoundClue);

        internal void Offer(Vector3 location)
        {
            if (Active) return;
            foreach (QuestEntry entry in QuestEntries)
                entry.POIPosition = location;
            Begin();
        }

        internal void Conclude()
        {
            foreach (QuestEntry entry in QuestEntries)
                entry.Complete();
            if (Active) Complete();
        }
    }
}
