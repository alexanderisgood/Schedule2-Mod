using System;

namespace Schedule2.Core.Effects
{
    // Only the recipe evaluator decides eligibility. Display names, icons, properties
    // and saved item IDs (including legacy ones) never select an activity.
    public sealed class HybridShow
    {
        private static readonly EffectActivity[] Activities =
        {
            new(EffectKind.SweetLeaf, "Sweet Leaf", "Jump to scatter hearts from the butterfly vines."),
            new(EffectKind.DiscoBud, "Disco Bud", "Walk to speed up the dancing buds."),
            new(EffectKind.Wonderland, "Wonderland", "Jump to send your visitor through the looking glass."),
            new(EffectKind.NeonHaze, "Neon Haze", "Run to race down neon lanes."),
            new(EffectKind.FairyRing, "Fairy Ring", "Jump to lift the circle of flowers."),
            new(EffectKind.Kaleidoscope, "Kaleidoscope", "Jump to open a ring of mirrored facets."),
            new(EffectKind.Heartbeat, "Heartbeat", "Walk to quicken the twin hearts."),
            new(EffectKind.Aurora, "Aurora", "Jump to send stars through the northern lights."),
            new(EffectKind.Stardust, "Stardust", "Jump to unfurl the spiral galaxies."),
            new(EffectKind.Pulsewave, "Pulsewave", "Jump to send a ripple through the sound waves.")
        };

        internal static EffectActivity? Find(string? name)
        {
            if (name == null) return null;
            foreach (var activity in Activities)
                if (activity.Name == name) return activity;
            return null;
        }

        // One roll per local use, after duplicate guest notifications are paired.
        // A menu or a change to reduced motion must not re-roll the scene.
        public HybridShow(Random random) => Alternate = random.Next(4) == 0;

        public bool Alternate { get; }
        public float Phase { get; private set; }
        public float Flourish { get; private set; }
        private float _remaining;

        public void Suspend() => Flourish = _remaining = 0;

        public bool Step(float dt, float speed, bool jump, bool reduced)
        {
            if (dt <= 0) return false;
            Phase += dt * (reduced ? .26f : 1 + Math.Clamp(speed, 0, 6) * .12f);
            _remaining = Math.Max(0, _remaining - dt);
            bool start = jump && _remaining == 0;
            if (start) _remaining = 1.2f;
            float arc = MathF.Sin(MathF.PI * (_remaining / 1.2f));
            Flourish = arc * arc * (reduced ? .28f : 1);
            return start;
        }
    }
}
