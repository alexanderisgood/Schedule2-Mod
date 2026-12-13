using System;

namespace Schedule2.Core.Lab
{
    // Bottom-pivot models from gen_lab.py and gen_opioids.py. The footprint
    // encloses the whole unit, including both tablets or the corners of a sheet.
    // All lengths here are metres. Only the interactive copy gets a thicker
    // profile so thin pieces have a usable contact surface as the hopper drops them.
    public sealed class PackagingModel
    {
        public static readonly PackagingModel Ecstasy = new(.064f, .022f);
        public static readonly PackagingModel TwoCb = new(.132f, .021f);
        public static readonly PackagingModel Blotter = new(.134f, .0085f);
        public static readonly PackagingModel Codeine = new(.084f, .170f);
        public static readonly PackagingModel Percs = new(.080f, .121f);
        public static readonly PackagingModel Morphine = new(.034f, .085f);
        public static readonly PackagingModel Heroin = new(.093f, .019f);
        public static readonly PackagingModel Fentanyl = new(.028f, .070f);

        public float Scale { get; }
        public float VerticalScale { get; }
        public float CentreOffset { get; }
        public float JarScale { get; }
        public float JarStep { get; }
        public float BagScale { get; }
        public bool Upright { get; }

        private PackagingModel(float diameter, float height)
        {
            // Reserve clearance inside the 24 mm loading envelope even when
            // tumbling. The station and the convex collider use the same pose.
            Scale = .021f / MathF.Sqrt(diameter * diameter + height * height);
            VerticalScale = Math.Max(Scale, .006f / height);
            CentreOffset = -.5f * height * VerticalScale;

            // Package contents are static copies. Lay flat pieces in a stack
            // and stand the vials in two tiers of three and two.
            Upright = height > diameter;
            BagScale = Upright ? .050f / height : .044f / diameter;
            JarScale = Upright ? Math.Min(.016f / diameter, .033f / height)
                : Math.Min(.037f / diameter, .013f / height);
            JarStep = height * JarScale + .001f;
        }
    }
}
