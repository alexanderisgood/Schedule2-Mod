using System;
using S1API.Logging;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Schedule2.Arcade
{
    internal static class ArcadeAudio
    {
        private const int Rate = 24000;
        private static readonly Log Logger = new Log("Schedule2.Arcade");
        private enum Cue { Tap, Launch, Burst, Vehicle, Ignite, Ready }

        // Separate voice limits let a long tail ring out through repeated taps.
        private static readonly Sound Pop = new(Cue.Tap, 155, 2, .31f, 18f);
        private static readonly Sound Whoosh = new(Cue.Launch, 420, 1, .38f, 28f);
        private static readonly Sound Boom = new(Cue.Burst, 1050, 2, .60f, 54f);
        private static readonly Sound Clang = new(Cue.Vehicle, 930, 1, .49f, 44f);
        private static readonly Sound Crackle = new(Cue.Ignite, 490, 1, .32f, 22f);
        private static readonly Sound Click = new(Cue.Ready, 65, 1, .13f, 0f);

        internal static void Tap(Vector3 p) => Pop.Play(p);
        internal static void Launch(Vector3 p) => Whoosh.Play(p);
        internal static void Burst(Vector3 p, bool vehicle) => (vehicle ? Clang : Boom).Play(p);
        internal static void Ignite(Vector3 p) => Crackle.Play(p);
        internal static void Ready(Vector3 p) => Click.Play(p);

        internal static void Clear()
        {
            Pop.Clear();
            Whoosh.Clear();
            Boom.Clear();
            Clang.Clear();
            Crackle.Clear();
            Click.Clear();
        }

        private sealed class Sound
        {
            private static readonly float[] Pitch = { 1f, 1.035f, .976f, 1.016f, .957f, 1.048f, .989f };
            private readonly Cue _cue;
            private readonly int _milliseconds;
            private readonly AudioSource?[] _voices;
            private readonly float _volume;
            private readonly float _range;
            private AudioClip? _clip;
            private int _next;
            private int _pitch;
            private bool _failed;

            internal Sound(Cue cue, int milliseconds, int voices, float volume, float range)
            {
                _cue = cue;
                _milliseconds = milliseconds;
                _voices = new AudioSource?[voices];
                _volume = volume;
                _range = range;
            }

            internal void Play(Vector3 position)
            {
                if (_failed) return;
                try
                {
                    PlayVoice(position);
                }
                catch (Exception error)
                {
                    // A stripped audio binding must not interrupt the effect or retry every frame.
                    _failed = true;
                    Logger.Warning($"Arcade {_cue} audio unavailable: {error.GetBaseException().Message}");
                }
            }

            private void PlayVoice(Vector3 position)
            {
                if (_clip == null) _clip = MakeClip(_cue, _milliseconds);
                var source = _voices[_next];
                if (source == null) _voices[_next] = source = NewVoice();
                _next = (_next + 1) % _voices.Length;
                source.transform.position = position;
                source.clip = _clip;
                if (_cue != Cue.Ready) source.pitch = Pitch[_pitch];
                _pitch = (_pitch + 1) % Pitch.Length;
                source.Play();
            }

            private AudioSource NewVoice()
            {
                var owner = new GameObject("Schedule 2 Audio " + _cue);
                try
                {
                    var source = owner.AddComponent<AudioSource>();
                    source.playOnAwake = false;
                    source.volume = _volume;
                    if (_range > 0f)
                    {
                        source.spatialBlend = 1f;
                        // Some builds omit unused spatial setters. Keep Unity's defaults in that case.
                        SetOptional(source, "dopplerLevel", 0f);
                        SetOptional(source, "rolloffMode", AudioRolloffMode.Linear);
                        SetOptional(source, "minDistance", .12f * _range);
                        SetOptional(source, "maxDistance", _range);
                    }
                    return source;
                }
                catch
                {
                    Object.Destroy(owner);
                    throw;
                }
            }

            private static void SetOptional(AudioSource source, string name, object value)
            {
                var property = typeof(AudioSource).GetProperty(name);
                if (property?.CanWrite == true) property.SetValue(source, value);
            }

            internal void Clear()
            {
                foreach (var voice in _voices)
                    if (voice != null) Object.Destroy(voice.gameObject);
                Array.Clear(_voices, 0, _voices.Length);
                if (_clip != null) Object.Destroy(_clip);
                _clip = null;
                _next = _pitch = 0;
                _failed = false;
            }
        }

        private static AudioClip MakeClip(Cue cue, int milliseconds) =>
            PcmAudio.Create("Schedule 2 " + cue, Render(cue, milliseconds * Rate / 1000), Rate);

        private static float Wave(float cycles) => MathF.Sin(2f * MathF.PI * cycles);

        private static float[] Render(Cue cue, int count)
        {
            var data = new float[count];
            uint seed = 0x19d45b23u + (uint)cue;
            float air = 0f, mid = 0f, bass = 0f, sub = 0f, spark = 0f, peak = 0f;
            for (int i = 0; i < count; i++)
            {
                float t = i / (float)Rate;
                float u = i / (float)(count - 1);
                // A deterministic noise source split into bands by one-pole filters.
                seed ^= seed << 13;
                seed ^= seed >> 17;
                seed ^= seed << 5;
                float noise = (seed >> 8) / 8388608f - 1f;
                air += .78f * (noise - air);
                mid += .21f * (air - mid);
                bass += .035f * (mid - bass);
                sub += .007f * (bass - sub);
                float hiss = air - mid;
                float body = mid - bass;
                float rumble = bass - sub;
                float sample;
                switch (cue)
                {
                    case Cue.Tap:
                        float pop = 124f * t + 5.1f * (1f - MathF.Exp(-94f * t));
                        sample = (Wave(pop) + .29f * Wave(1.94f * pop)) * MathF.Exp(-33f * t)
                            + 1.75f * hiss * MathF.Exp(-105f * t) + body * MathF.Exp(-24f * t);
                        break;
                    case Cue.Launch:
                        // Sweep the whistle up through a breath that brightens as it rises.
                        float glide = t * (147f + 289f * u * u);
                        sample = Wave(.5f * u) * ((2.6f - 1.8f * u) * body + .84f * u * hiss
                            + .16f * Wave(glide) + .05f * Wave(2.01f * glide));
                        break;
                    case Cue.Burst:
                    case Cue.Vehicle:
                        float drop = 53f * t + 4.7f * (1f - MathF.Exp(-44f * t));
                        sample = (Wave(drop) + .39f * Wave(2.04f * drop)) * MathF.Exp(-8f * t)
                            + 7f * rumble * MathF.Exp(-3.7f * t) + 2.4f * body * MathF.Exp(-7f * t)
                            + 1.55f * hiss * MathF.Exp(-43f * t);
                        if (cue == Cue.Vehicle && t > .093f)
                        {
                            float d = t - .093f;
                            sample += (1f - MathF.Exp(-550f * d)) * MathF.Exp(-13f * d) *
                                (1.9f * body + .51f * Wave(163f * d) + .28f * Wave(431f * d) + .16f * Wave(727f * d));
                        }
                        break;
                    case Cue.Ignite:
                        // Sparse, uneven ticks over a much softer rush of air.
                        spark = noise > .9975f ? 1.8f : spark * .985f;
                        sample = (1f - u) * (2.2f * body * MathF.Exp(-8f * t)
                            + (.24f + spark) * hiss + .67f * rumble);
                        break;
                    default: // Ready
                        sample = (.76f * Wave(880f * t) + .34f * Wave(1320f * t)) * MathF.Exp(-74f * t)
                            + .55f * hiss * MathF.Exp(-245f * t);
                        break;
                }

                // Soften transients before the short edge fades, then match peaks with mix headroom.
                float fade = MathF.Min(1f, i / 18f) * MathF.Min(1f, (count - 1 - i) / 288f);
                data[i] = fade * MathF.Tanh(sample);
                peak = MathF.Max(peak, MathF.Abs(data[i]));
            }
            float gain = .8f / MathF.Max(.01f, peak);
            for (int i = 0; i < count; i++) data[i] *= gain;
            return data;
        }
    }
}
