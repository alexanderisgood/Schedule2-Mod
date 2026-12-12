using System;

namespace Schedule2.Core.Effects
{
    public enum EffectCue { Pop, Spring, Ice, Shatter, Purr, Heartbeat, Petals, Bumper, Kick, Clap, Chord, Love, Breath }

    // Very short one-shots. The world events set the tempo and pitch, with no looping
    // music or changes to the game's mixer. Generate each voice only on first use.
    public static class EffectSounds
    {
        public const int Rate = 24000;
        private static float Wave(float turns) => MathF.Sin(2 * MathF.PI * turns);

        public static float[] Render(EffectCue cue)
        {
            int milliseconds = cue switch
            {
                EffectCue.Pop => 150, EffectCue.Spring => 395, EffectCue.Ice => 810,
                EffectCue.Shatter => 325, EffectCue.Purr => 545, EffectCue.Heartbeat => 540,
                EffectCue.Petals => 1080, EffectCue.Bumper => 225, EffectCue.Kick => 235,
                EffectCue.Clap => 155, EffectCue.Chord => 460, EffectCue.Breath => 1360, _ => 710
            };
            float[] samples = new float[milliseconds * Rate / 1000];
            float previous = 0, peak = .01f, voice = 0, air = 0, low = 0;
            uint seed = 5167;
            for (int i = 0; i < samples.Length; i++)
            {
                float t = i / (float)Rate;
                float u = i / (samples.Length - 1f);
                seed ^= seed << 13;
                seed ^= seed >> 17;
                seed ^= seed << 5;
                float noise = (seed >> 8) / 8388608f - 1f;
                float high = noise - previous;
                previous = noise;
                float sample;
                switch (cue)
                {
                    case EffectCue.Pop:
                        sample = Wave(t * (428 + 650 * u)) * MathF.Exp(-4.2f * u) +
                                 .1f * high * MathF.Exp(-28 * u);
                        break;
                    case EffectCue.Spring:
                        voice += (275 + 520 * u + 107 * Wave(2.6f * u)) / Rate;
                        sample = (Wave(voice) + .18f * Wave(2 * voice)) * (1 - u);
                        break;
                    case EffectCue.Ice:
                        sample = Bell(t, 784) + .42f * Bell(t - .082f, 1174.7f);
                        break;
                    case EffectCue.Shatter:
                        sample = (.44f * high + .12f * Wave(t * 2130)) * MathF.Exp(-12 * u) +
                                 .19f * (Bell(t, 1568) + Bell(t - .04f, 2489) + Bell(t - .077f, 1976));
                        break;
                    case EffectCue.Purr:
                        voice += (376 + 245 * Wave(.6f * u) + 11 * Wave(7 * u) - 86 * u) / Rate;
                        sample = (.67f * Wave(voice) + .23f * Wave(voice * 2) + .12f * Wave(voice * 3) +
                                  .023f * noise) * (.88f + .12f * Wave(12 * u)) * Wave(.5f * u);
                        break;
                    case EffectCue.Breath:
                        // A soft exhale with a narrowing noise band. No looping or mixer edits.
                        air += (.32f - .19f * u) * (noise - air);
                        low += .056f * (air - low);
                        sample = (air - low) * Wave(.5f * u) * (1f - u) * (1f + .08f * Wave(3.2f * u));
                        break;
                    case EffectCue.Heartbeat:
                        sample = Thump(t, 78) + .72f * Thump(t - .195f, 93);
                        break;
                    case EffectCue.Petals:
                        sample = Bell(t, 329.63f) + .78f * Bell(t - .098f, 493.88f) +
                                 .62f * Bell(t - .21f, 739.99f);
                        break;
                    case EffectCue.Bumper:
                        sample = Bell(t, 523.25f) + .42f * Bell(t - .044f, 1046.5f) +
                                 .22f * Wave(322 * t) * MathF.Exp(-75 * t);
                        break;
                    case EffectCue.Kick:
                        sample = Thump(t, 65.4f) + .12f * high * MathF.Exp(-160 * t);
                        break;
                    case EffectCue.Clap:
                        sample = (.53f * high + .48f * noise) *
                                 (MathF.Exp(-23 * t) + (t > .025f ? MathF.Exp(-58 * (t - .025f)) : 0));
                        break;
                    case EffectCue.Chord:
                        sample = (Wave(261.6f * t) + Wave(329.6f * t) + Wave(392 * t)
                                    + .6f * Wave(493.88f * t)) * MathF.Exp(-6 * t);
                        break;
                    default:
                        sample = Bell(t, 392) + .8f * Bell(t - .126f, 493.88f) + .7f * Bell(t - .245f, 587.33f);
                        break;
                }
                // Both ends must be zero even if a clip is pitched up.
                float envelope = Math.Min(1, t * 320) * Math.Min(1, (1 - u) * 4);
                samples[i] = sample * envelope;
                peak = Math.Max(peak, Math.Abs(samples[i]));
            }
            for (int i = 0; i < samples.Length; i++) samples[i] *= .86f / peak;
            return samples;
        }

        private static float Bell(float t, float hz) => t <= 0 ? 0 :
            Math.Min(1, t * 140) * (Wave(hz * t) + .21f * Wave(hz * 2.012f * t) +
            .11f * Wave(hz * 3.93f * t)) * MathF.Exp(-5.7f * t);

        private static float Thump(float t, float hz) => t <= 0 ? 0 :
            Math.Min(1, 460 * t) * Wave(t * hz + 1.38f * (1 - MathF.Exp(-58 * t))) * MathF.Exp(-17 * t);
    }
}
