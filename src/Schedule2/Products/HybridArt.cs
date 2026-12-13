using System;
using System.Collections.Generic;
using System.Linq;
using S1API.Items;
using S1API.Products;
using UnityEngine;
using Object = UnityEngine.Object;

namespace Schedule2.Products
{
    // One immutable set of providers per design. Every recipe hash (including
    // restored and remixed items) gets its own exact product and package keys.
    internal sealed partial class HybridArt
    {
        private enum Form { Bud, Mushrooms, Tablet }
        private static readonly Dictionary<string, HybridArt> Designs = new(StringComparer.Ordinal);
        private readonly string _name;
        private readonly Form _form;
        private readonly Geometry _art = new();
        private readonly ProductPresentationProfile _presentation;
        private readonly ProductPackagingContentProfile _bag, _jar, _brick;
        private GameObject? _model, _gesture;
        private Sprite? _icon;

        internal static bool Register(string productId, string recipeName)
        {
            if (Design(recipeName) is not { } design) return false;
            ProductPresentationProfileRegistry.RegisterForProduct("schedule2", productId, design._presentation);
            ProductPackaging.RegisterHybrid(productId, design._bag, design._jar, design._brick);
            return true;
        }

        internal static Sprite? Icon(string recipeName) => Design(recipeName)?.InventoryIcon();

        private static HybridArt? Design(string name)
        {
            if (string.IsNullOrEmpty(name)) return null;
            if (name == "Moon Garden") name = "Wonderland";
            if (Designs.TryGetValue(name, out var cached)) return cached;
            HybridArt? design = name switch
            {
                "Sweet Leaf" => new(name, Form.Bud, 0xff709a,
                    g => g.Bud(0x256a58, 0x87d873, 0xc63269, 0xfa527f, 0xff91b4, 0xffc0c3)),
                "Disco Bud" => new(name, Form.Bud, 0x9777ef,
                    g => g.Bud(0x281e58, 0x5b5de5, 0x7f40b7, 0xff4ec7, 0x8e80ff, 0x77dcff, mirror: true)),
                "Wonderland" => new(name, Form.Bud, 0xff9b3d,
                    g => g.Bud(0x5246ae, 0x53a5f9, 0x3acc88, 0xffdb39, 0xff8a38, 0xff4270)),
                "Neon Haze" => new(name, Form.Bud, 0xc3ff49,
                    g => g.Bud(0x49236e, 0xb253ef, 0x13887c, 0x32d98c, Glow | 0xa9fb38, Glow | 0xeaff6b)),
                "Aurora" => new(name, Form.Bud, 0x28efc5,
                    g => g.Bud(0x343665, 0x8072ed, 0x4840a4, 0x3386db, Glow | 0x25eccf, Glow | 0xa9ffdb, crown: true)),
                "Fairy Ring" => new(name, Form.Mushrooms, 0xf77787, g => g.Mushrooms(false)),
                "Stardust" => new(name, Form.Mushrooms, 0x5551bd, g => g.Mushrooms(true)),
                "Kaleidoscope" => new(name, Form.Tablet, 0x26b8da, g => g.Kaleidoscope()),
                "Heartbeat" => new(name, Form.Tablet, 0xed395c, g => g.Heartbeat()),
                "Pulsewave" => new(name, Form.Tablet, 0x324cd5, g => g.Pulsewave()),
                _ => null
            };
            if (design != null) Designs.Add(name, design);
            return design;
        }

        private HybridArt(string name, Form form, int wrapper, Action<Geometry> draw)
        {
            _name = name;
            _form = form;
            draw(_art);
            _art.Center();
            bool flat = form == Form.Tablet;
            // Limit the entire convex hull to a 23 mm sphere around the grab
            // point in every pose. Only S1API's functional clone has physics.
            float scale = .023f / _art.Diameter;
            var grab = new ProductPresentationTransform(Vector3.down * (.5f * _art.Height * scale),
                Vector3.zero, Vector3.one * scale);
            _presentation = new ProductPresentationProfileBuilder()
                .WithLooseVisual(Model).WithStoredVisual(Model)
                .WithStationVisual(Model, grab).WithFunctionalProductVisual(Model, grab)
                .WithFunctionalProductConvexMeshColliders()
                .WithHeldVisual(Model, Pose(0, flat ? -38 : -12, 10, 7, .79f))
                .WithAvatarHeldVisual(Model, Pose(0, flat ? -25 : -8, 0, 9, .65f))
                .WithIcon(InventoryIcon).WithConsumptionPrefab(Gesture).Build();

            _bag = new ProductPackagingContentProfileBuilder().WithContent(Model)
                .AddPlacement(flat ? Pose(.025f, -68, 0, -9, .81f) :
                    new ProductPresentationTransform(Vector3.up * .007f, new Vector3(0, 7, -6),
                        new Vector3(.84f, .84f, .49f))).Build();
            var jar = new ProductPackagingContentProfileBuilder().WithContent(Model);
            int pieces = flat ? 5 : 3;
            float size = Math.Min(.071f / (pieces * _art.Height), .041f / _art.Diameter);
            float step = _art.Height * size;
            for (int i = 0; i < pieces; i++)
                jar.AddPlacement(Pose(.005f + i * step, 0, 19 + i * 139, 0, size));
            _jar = jar.Build();
            var template = form switch
            {
                Form.Bud => ProductPackagingVisualTemplate.Marijuana,
                Form.Mushrooms => ProductPackagingVisualTemplate.Shrooms,
                _ => ProductPackagingVisualTemplate.Methamphetamine
            };
            _brick = new ProductPackagingContentProfileBuilder()
                .WithNativeFilledVisualScaffold(template, clone => ProductPackaging.Tint(clone, Colour(wrapper))).Build();
        }

        private static ProductPresentationTransform Pose(float height, float pitch, float yaw, float roll, float scale) =>
            new(Vector3.up * height, new Vector3(pitch, yaw, roll), Vector3.one * scale);

        private GameObject Model()
        {
            if (_model != null) return _model;
            var root = new GameObject(_name);
            try
            {
                root.transform.SetParent(OpioidConsumption.PrefabStorage, false);
                _art.Apply(root);
                return _model = root;
            }
            catch
            {
                Object.Destroy(root);
                throw;
            }
        }

        private GameObject? Gesture()
        {
            if (_gesture != null) return _gesture;
            var source = ItemManager.GetAllItemDefinitions().OfType<ShroomDefinition>()
                .Select(GameBridge.GetConsumeAnimation).FirstOrDefault(animation => animation != null);
            if (source == null) return null;
            return _gesture = OpioidConsumption.BuildGesture(source, Model(), _form == Form.Tablet ? .025f : .035f);
        }
    }
}
