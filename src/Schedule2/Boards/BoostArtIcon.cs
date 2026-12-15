using UnityEngine;

namespace Schedule2.Boards
{
    internal sealed partial class BoostArt
    {
        // Paint the shop icon from the exact triangle list, including a short jet.
        // This also works at preload, before any scene camera or lighting is available.
        internal static Sprite CreateIcon()
        {
            var model = new Model();
            model.Board();
            model.Turbine(Nozzle);
            model.Flame(Nozzle, .21f);

            return UI.ItemIcon.Render("Afterburner", model.Points, i => ColorOf(model.Paint[i]),
                i => model.Paint[i] >= Ink.Mint);
        }
    }
}
