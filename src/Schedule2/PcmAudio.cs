using System;
using System.Linq;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Schedule2
{
    internal static class PcmAudio
    {
        internal static AudioClip Create(string name, float[] samples, int rate)
        {
            // Mono accepts float[], while the IL2CPP wrapper accepts Il2CppStructArray<float>.
            var upload = typeof(AudioClip).GetMethods().First(method => method.Name == "SetData" &&
                !method.IsStatic && method.GetParameters().Length == 2 &&
                method.GetParameters()[1].ParameterType == typeof(int));
            var buffer = GameBridge.UnityArray(upload.GetParameters()[0].ParameterType, samples);
            // A native build can retain only a Create overload taking trailing PCM callbacks.
            object?[] args = { name, samples.Length, 1, rate, false, null, null };
            var create = typeof(AudioClip).GetMethods().Where(m => m.IsStatic && m.Name == "Create")
                .OrderBy(m => m.GetParameters().Length).First(m =>
                {
                    var p = m.GetParameters();
                    // Exclude the legacy overloads taking a second bool for 3D audio.
                    return p.Length >= 5 && p.Length <= args.Length &&
                        (p.Length == 5 || p[5].ParameterType != typeof(bool));
                });
            var clip = create.Invoke(null, args.Take(create.GetParameters().Length).ToArray()) as AudioClip;
            if (clip == null) throw new InvalidOperationException("Could not create a PCM clip.");
            try
            {
                if (upload.Invoke(clip, new[] { buffer, (object)0 }) is not true)
                    throw new InvalidOperationException("Unity rejected the PCM samples.");
                return clip;
            }
            catch
            {
                Object.Destroy(clip);
                throw;
            }
        }
    }
}
