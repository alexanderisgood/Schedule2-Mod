using System;
using System.Collections.Generic;
using S1API.Logging;
using Schedule2.Core.Effects;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Schedule2.Products
{
    internal sealed class EffectAudio : IDisposable
    {
        private static readonly Log Logger = new("Schedule2.Effects");
        private readonly Dictionary<EffectCue, AudioClip> _sounds = new();
        private readonly AudioSource?[] _voices = new AudioSource?[4];
        private readonly GameObject _root;
        private int _next;
        private bool _failed;
        private float _level;

        internal EffectAudio(GameObject root) => _root = root;

        internal void SetLevel(float volume)
        {
            if (_level > 0 && volume <= 0)
                foreach (var voice in _voices)
                    if (voice != null) voice.Stop();
            _level = volume;
        }

        internal void Play(EffectCue cue, float pitch = 1, float gain = 1)
        {
            if (_level < .03f || _failed) return;
            try
            {
                if (!_sounds.TryGetValue(cue, out var clip))
                {
                    clip = PcmAudio.Create("Schedule 2 " + cue, EffectSounds.Render(cue), EffectSounds.Rate);
                    _sounds.Add(cue, clip);
                }
                var voice = _voices[_next];
                if (voice == null)
                {
                    _voices[_next] = voice = _root.AddComponent<AudioSource>();
                    voice.playOnAwake = false;
                    voice.spatialBlend = 0;
                }
                _next = (_next + 1) % _voices.Length;
                voice.clip = clip;
                voice.pitch = pitch;
                voice.volume = .21f * gain * _level;
                voice.Play();
            }
            catch (Exception error)
            {
                _failed = true;
                Logger.Warning("Effect sound unavailable: " + error.GetBaseException().Message);
            }
        }

        public void Dispose()
        {
            SetLevel(0);
            foreach (var clip in _sounds.Values) if (clip != null) Object.Destroy(clip);
            _sounds.Clear();
        }
    }
}
