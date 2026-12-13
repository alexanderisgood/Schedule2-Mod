using System;
using System.Collections.Generic;
using Schedule2.Core.Lab;
using Schedule2.UI;
using UnityEngine;

namespace Schedule2.Products
{
    internal static partial class LabStations
    {
        // A worker uses the same physical lever, ram and impact sound as a
        // player. No camera, UI, input capture or inventory callback here.
        private static readonly List<(string Key, float Start, PressStroke Stroke, PressMachine Model)> Strokes = new();

        private static void StrikePress(string key)
        {
            if (GameBridge.IsHost) CoopLink.Broadcast(Channel, new Response { Station = key, Stroke = true });
            if (Locate(key) is not { } station || station.Station.Id != PillPress || PressLever.Using(station.Target) ||
                Strokes.Exists(s => s.Key == key) || station.Target.transform.Find("FurnitureVisual") is not { } model ||
                model == null) return;
            try
            {
                float start = Time.time;
                var stroke = new PressStroke(start);
                stroke.Step(start, true, true);
                Strokes.Add((key, start, stroke, new PressMachine(model)));
            }
            catch (Exception e) { ClinicUI.ReportFailure("Fitting the Chemist lever", e); }
        }

        private static void UpdateStrokes()
        {
            for (int i = Strokes.Count - 1; i >= 0; --i)
            {
                var s = Strokes[i];
                try
                {
                    var result = s.Stroke.Step(Time.time, false, Time.time < s.Start + 1.42f);
                    s.Model.Move(s.Stroke);
                    if (!result.HasValue && s.Stroke.Phase != PressPhase.Cancelled) continue;
                }
                catch (Exception e) { ClinicUI.ReportFailure("Animating the Chemist lever", e); }
                Strokes.RemoveAt(i);
                s.Model.Dispose();
            }
        }

        private static void ClearStrokes()
        {
            foreach (var s in Strokes) s.Model.Dispose();
            Strokes.Clear();
        }
    }
}
