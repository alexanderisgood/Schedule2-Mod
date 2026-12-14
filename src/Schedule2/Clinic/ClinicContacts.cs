using S1API.Entities;
using S1API.Logging;
using Schedule2.Core.Opioids;

namespace Schedule2.Clinic
{
    internal static class ClinicContacts
    {
        private static readonly Log Logger = new Log("Schedule2.ClinicContacts");

        internal static void EnsureDialogueDatabase(NPC npc)
        {
            // S1API needs a database for custom containers. Leave an inherited supplier
            // database intact, since BuildAndSetDatabase would also reinitialize it.
            if (GameBridge.GetMember(npc.Dialogue, "Handler") is { } handler &&
                GameBridge.GetMember(handler, "Database") is UnityEngine.Object database && database != null)
                return;
            npc.Dialogue.BuildAndSetDatabase(_ => { });
        }

        // S1API registers the wrapper before FishNet spawns the NPC. A different mod's
        // pending NPC can also keep the global readiness flag false after ours are ready.
        internal static T? Spawned<T>() where T : NPC
        {
            if (NPC.Get<T>() is not T npc) return null;
            var obj = npc.gameObject;
            if (obj == null || !obj.activeInHierarchy) return null;
            if (NPC.CustomNpcsReady) return npc;
            return GameBridge.GetMember(npc, "S1NPC") is { } native &&
                GameBridge.GetMember(native, "NetworkObject") is { } network &&
                GameBridge.GetMember(network, "IsSpawned") is true ? npc : null;
        }

        internal static void Refresh(DrVanceNPC? doctor, SeedDealer? mara, int rank)
        {
            if (!GameBridge.IsHost || Player.Local == null) return;

            var state = ClinicModule.State;
            if (mara != null && state.SeedsAvailable(rank) && MakeKnown(mara) && !state.MaraTextSent)
            {
                state.MaraTextSent = Send(mara, "Mara here. I sell three kinds of poppy seeds from my stand outside " +
                    "Vance Walk-In in Westville. Look for my name on the map. For Pharmaceutical Cut, ask Oscar at the warehouse after 6 PM.");
            }

            if (rank < OpioidCatalog.Codeine.RequiredRankIndex || doctor == null || !MakeKnown(doctor)) return;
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
            var relationship = npc.Relationship;
            if (relationship.IsUnlocked) return true;
            relationship.Unlock(NPCRelationship.UnlockType.DirectApproach, notify: false);
            return relationship.IsUnlocked;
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
