using S1API.Entities;
using S1API.Logging;
using Schedule2.Core.Opioids;

namespace Schedule2.Clinic
{
    internal static class ClinicContacts
    {
        private static readonly Log Logger = new Log("Schedule2.ClinicContacts");

        internal static void Refresh()
        {
            if (!GameBridge.IsHost || Player.Local == null || !NPC.CustomNpcsReady ||
                ClinicModule.Rank < OpioidCatalog.Codeine.RequiredRankIndex) return;

            var state = ClinicModule.State;
            if (NPC.Get<SeedDealer>() is { } mara && MakeKnown(mara) && !state.MaraTextSent)
            {
                state.MaraTextSent = Send(mara, "Mara here. I sell three kinds of poppy seeds from my stand outside " +
                    "Vance Walk-In in Westville. Look for my name on the map. For Pharmaceutical Cut, ask Oscar at the warehouse after 6 PM.");
            }

            if (NPC.Get<DrVanceNPC>() is not { } doctor || !MakeKnown(doctor)) return;
            if (!state.VanceTextSent)
            {
                state.VanceTextSent = Send(doctor, "Dr. Vance here. If you need a walk-in appointment, check " +
                    "VanceCare for the clinic hours and come to reception. Bring cash for the visit fee.");
            }
            else if (state.SecondOpinion && !state.VanceWholesaleTextSent)
            {
                state.VanceWholesaleTextSent = Send(doctor, "About that ledger. Come to the back window " +
                    "for orders. I'll tell you where and when to collect.");
            }
        }

        private static bool MakeKnown(NPC npc)
        {
            if (!npc.Relationship.IsUnlocked)
                npc.Relationship.Unlock(NPCRelationship.UnlockType.DirectApproach, notify: false);
            return npc.Relationship.IsUnlocked;
        }

        private static bool Send(NPC npc, string text)
        {
            // S1API silently skips a send until the game finishes creating the conversation.
            if (GameBridge.GetMember(npc, "S1NPC") is not { } native ||
                GameBridge.GetMember(native, "MSGConversation") == null) return false;

            npc.SendTextMessage(text);
            Logger.Msg($"Sent native contact text from {npc.FullName}.");
            return true;
        }
    }
}
