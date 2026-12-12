using MelonLoader;
using S1API.Logging;
using System.Collections;

namespace Schedule2.Clinic
{
    internal static class DrVanceDialogue
    {
        internal const string Intake = "Hop on the crinkly paper. Don't tear it. That's the good roll.";
        internal const string Feint = "Didn't even swing. Only nervous folks flinch at a rubber triangle.";
        internal const string Finish = "Take a stale peppermint on the way out. You were never here.";
        internal const string Backroom = "Walk-in rates stop at sundown.";
        private static readonly Log Logger = new Log("Schedule2.Clinic");
        private const string ContainerId = "schedule2_vance_clinic";

        internal static void Configure(DrVanceNPC doctor)
        {
            doctor.Dialogue.BuildAndRegisterContainer(ContainerId, container => container
                .AddNode("ENTRY", "If the machine up front ate your dollar, join the club. What brings you in?", choices => choices
                    .Add("INTAKE", "I need an appointment.", "NEXT")
                    .Add("ASK_LEDGER", "Can we talk about the ledger?", "LEDGER")
                    .Add("PAPERWORK", "What's the visit like?", "PAPERWORK"))
                .AddNode("PAPERWORK", "Tell me what happened, I'll ask a few questions, and we'll see if your story holds up. Same as anywhere with worse chairs.", choices => choices
                    .Add("INTAKE", "Let's do it.", "NEXT"))
                .AddNode("LEDGER", "Keep your voice down. The vents in here run straight to reception.", choices => choices
                    .Add("LEDGER", "Show me what you have.", "NEXT"))
                .AddNode("NEXT", "Come through. I'll grab the chart."));
            doctor.Dialogue.OnChoiceSelected("INTAKE", () => OpenAfterDialogue(doctor, false))
                .OnChoiceSelected("LEDGER", () => OpenAfterDialogue(doctor, true))
                .UseContainerOnInteract(ContainerId);
            Logger.Msg("Registered Dr. Vance clinic dialogue.");
        }

        private static void OpenAfterDialogue(DrVanceNPC doctor, bool backroom)
        {
            doctor.Dialogue.End();
            MelonCoroutines.Start(ShowNextFrame(backroom));
        }

        private static IEnumerator ShowNextFrame(bool backroom)
        {
            yield return null;
            if (backroom) ClinicModule.OpenBusiness();
            else ClinicModule.OpenIntake();
        }
    }
}
