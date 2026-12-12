using System;
using System.Collections.Generic;
using Schedule2.Assets;
using Schedule2.UI;
using UnityEngine;

namespace Schedule2.Clinic
{
    internal sealed partial class ClinicBuilding : IDisposable
    {
        private readonly Transform _root;
        private readonly List<Material> _materials = new List<Material>();
        private Texture2D? _tileTexture;

        internal ClinicBuilding(Transform root) => _root = root;
        internal bool HasAuthoredShell { get; private set; }

        internal (GameObject Door, GameObject Reception, GameObject Ledger, GameObject Counter) Furnish(ClinicSite site)
        {
            Material? render = Finish("Painted plaster", 0.77f, 0.73f, 0.65f);
            Material? masonry = Finish("Weathered brown masonry", 0.40f, 0.30f, 0.25f);
            Material? metal = Finish("Dark powder-coated steel", 0.15f, 0.19f, 0.18f);
            Material? green = Finish("Sage green enamel", 0.31f, 0.41f, 0.34f);
            Material? laminate = Finish("Cream laminate", 0.81f, 0.79f, 0.70f);
            Material? tile = TiledFloor();
            Material? vinyl = Finish("Sea-glass vinyl", 0.23f, 0.46f, 0.45f);
            Material? oak = Finish("Oiled oak", 0.52f, 0.37f, 0.24f);

            // The Blender FBX imports with its lettering facing Unity +Z.
            HasAuthoredShell = Asset(BundleLoader.StorefrontAssetName, 0, 0, 0, 180f) != null;
            BuildShell(render, masonry, metal, green, tile, site);
            BuildEntranceDoors(metal, laminate);
            Material? diffuser = Finish("Warm fluorescent diffuser", 0.96f, 0.94f, 0.83f);
            if (diffuser != null && diffuser.HasProperty("_EmissionColor"))
            {
                diffuser.EnableKeyword("_EMISSION");
                diffuser.SetColor("_EmissionColor", new Color(0.56f, 0.55f, 0.46f));
            }
            LightFixture("Waiting room light", 0.15f, -1.05f, diffuser, metal);
            LightFixture("Exam room light", -3.30f, 0.72f, diffuser, metal);
            LightFixture("Dispensary light", 3.58f, 0.25f, diffuser, metal);

            Box("Exam partition", -1.4f, 1.4f, 1.2f, 0.16f, 2.8f, 3.6f, render);
            Box("Pharmacy partition", 2.4f, 1.4f, 1.15f, 0.16f, 2.8f, 3.7f, render);
            Box("Pharmacy front return", 2.4f, 1.4f, -2.56f, 0.16f, 2.8f, 0.88f, render);
            Box("Staff door header", 2.4f, 2.47f, -1.41f, 0.16f, 0.66f, 1.42f, render);
            Box("Exam wall trim", -1.4f, 0.16f, 1.2f, 0.19f, 0.12f, 3.6f, green, solid: false);
            Box("Pharmacy wall trim", 2.4f, 0.16f, 1.15f, 0.19f, 0.12f, 3.7f, green, solid: false);
            var door = Box("Staff door", 2.4f, 1.06f, -1.41f, 0.16f, 2.12f, 1.42f, green);
            ChildTrim(door, "Recessed panel", new Vector3(-0.51f, 0.11f, 0), new Vector3(0.02f, 0.61f, 0.76f), metal);
            ChildTrim(door, "Staff door pull", new Vector3(-0.65f, -0.09f, -0.36f), new Vector3(0.26f, 0.12f, 0.04f), laminate);

            // A single steel beam carries the waiting chairs. The tilted vinyl backs face the exam aisle.
            Box("Waiting bench beam", -3.48f, 0.31f, -2.55f, 2.0f, 0.08f, 0.12f, metal, solid: false);
            foreach (float x in new[] { -4.22f, -2.76f })
                Box("Bench foot", x, 0.18f, -2.55f, 0.12f, 0.31f, 0.44f, metal, solid: false);
            foreach (float x in new[] { -4.20f, -3.48f, -2.76f })
            {
                Box("Waiting chair seat", x, 0.45f, -2.54f, 0.61f, 0.13f, 0.50f, vinyl);
                Box("Waiting chair back", x, 0.71f, -2.76f, 0.60f, 0.43f, 0.09f, vinyl)
                    .transform.localRotation = Quaternion.Euler(-9, 0, 0);
            }
            foreach (float x in new[] { -4.53f, -2.43f })
            {
                Box("Bench arm post", x, 0.51f, -2.55f, 0.043f, 0.26f, 0.05f, metal, solid: false);
                Box("Bench armrest", x, 0.65f, -2.53f, 0.077f, 0.054f, 0.34f, oak, solid: false);
            }

            var reception = Box("Reception", 0.55f, 0.48f, 1.0f, 2.07f, 0.96f, 0.78f, green);
            Box("Reception worktop", 0.55f, 0.99f, 1.0f, 2.22f, 0.09f, 0.94f, laminate, solid: false);
            Box("Reception kick plate", 0.55f, 0.14f, 0.604f, 2.07f, 0.19f, 0.035f, metal, solid: false);
            Box("Reception monitor", 1.14f, 1.24f, 1.14f, 0.42f, 0.27f, 0.10f, metal, solid: false);
            Box("Reception monitor stand", 1.14f, 1.085f, 1.15f, 0.21f, 0.11f, 0.17f, metal, solid: false);
            // Keep the form behind the raised ledge and facing the waiting room.
            Asset("prop_clipboard_rx", 0.08f, 1.035f, 0.90f, 180f);

            // A writing ledge on the patient side and a short wing behind the counter.
            Box("Reception writing ledge", 0.55f, 1.095f, 0.56f, 2.22f, 0.075f, 0.23f, oak, solid: false);
            Box("Reception front apron", 0.55f, 0.98f, 0.59f, 2.07f, 0.19f, 0.064f, green, solid: false);
            Box("Counter return", 1.37f, 0.48f, 1.76f, 0.39f, 0.96f, 0.76f, green);
            Box("Return worktop", 1.37f, 0.99f, 1.76f, 0.49f, 0.09f, 0.81f, laminate, solid: false);
            Box("Keyboard", 1.14f, 1.048f, 1.34f, 0.38f, 0.024f, 0.14f, metal, solid: false);
            Box("Reception sign back", 0.55f, 0.61f, 0.594f, 1.32f, 0.26f, 0.035f, oak, solid: false);
            Inscription("RECEPTION", 0.55f, 0.61f, 0.572f, 1.20f, 0.21f);
            // The records cubby makes the back wall readable from the entrance.
            Box("Records cabinet", 0.38f, 0.46f, 2.66f, 2.35f, 0.87f, 0.40f, green);
            Box("Records counter", 0.38f, 0.92f, 2.65f, 2.43f, 0.07f, 0.46f, oak, solid: false);
            foreach (float x in new[] { -0.40f, 0.38f, 1.16f })
            {
                Box("Records drawer", x, 0.64f, 2.448f, 0.73f, 0.36f, 0.046f, vinyl, solid: false);
                Box("Drawer bar pull", x, 0.73f, 2.40f, 0.23f, 0.026f, 0.044f, metal, solid: false);
            }
            Box("Practice plaque", 0.38f, 1.84f, 2.886f, 2.34f, 0.59f, 0.055f, green, solid: false);
            Inscription("VANCE WALK-IN", 0.38f, 1.90f, 2.852f, 2.05f, 0.24f);
            Inscription("PATIENT SERVICES", 0.38f, 1.68f, 2.852f, 1.31f, 0.11f);

            var ledger = Box("Exam desk", -3.52f, 0.43f, -1.28f, 1.52f, 0.86f, 0.65f, laminate);
            Box("Exam desktop", -3.52f, 0.87f, -1.28f, 1.64f, 0.076f, 0.74f, green, solid: false);
            Box("Ledger", -3.70f, 0.926f, -1.22f, 0.28f, 0.041f, 0.35f, masonry, solid: false)
                .transform.localRotation = Quaternion.Euler(0f, -12f, 0f);
            Asset("prop_reflex_hammer", -3.15f, 0.909f, -1.25f);
            // The step faces the desk and the drawers open into the aisle.
            Asset("clinic_exam_table", -3.58f, 0.025f, 1.36f, 180f);
            Asset("prop_eye_chart", -3.3f, 1.38f, 2.86f, 180f);

            // Folded privacy screen at the outer end of the desk leaves a passage beside the partition.
            for (int panel = 0; panel < 3; panel++)
            {
                float x = -4.59f + panel * 0.33f;
                float angle = panel % 2 == 0 ? -13f : 13f;
                Box("Screen fabric", x, 1.08f, -0.86f, 0.34f, 1.29f, 0.035f, vinyl, solid: false)
                    .transform.localRotation = Quaternion.Euler(0, angle, 0);
                Box("Screen top rail", x, 1.75f, -0.86f, 0.35f, 0.044f, 0.045f, metal, solid: false)
                    .transform.localRotation = Quaternion.Euler(0, angle, 0);
                Box("Screen hinge", x - 0.166f, 0.92f, -0.86f + (panel % 2 == 0 ? -0.038f : 0.038f),
                    0.036f, 1.68f, 0.036f, metal, solid: false);
            }
            // A handwash station at the rear wall serves the exam table.
            Box("Washstand", -4.42f, 0.47f, 2.65f, 0.78f, 0.88f, 0.47f, green);
            Box("Basin rim", -4.42f, 0.94f, 2.63f, 0.86f, 0.09f, 0.56f, laminate, solid: false);
            Box("Inset basin", -4.42f, 0.988f, 2.60f, 0.61f, 0.018f, 0.32f, metal, solid: false);
            Box("Tap riser", -4.42f, 1.08f, 2.84f, 0.048f, 0.20f, 0.05f, metal, solid: false);
            Box("Tap spout", -4.42f, 1.18f, 2.77f, 0.048f, 0.043f, 0.18f, metal, solid: false);
            Box("Paper towel dispenser", -4.55f, 1.56f, 2.81f, 0.34f, 0.34f, 0.16f, laminate, solid: false);
            Box("Paper towel", -4.55f, 1.35f, 2.76f, 0.23f, 0.13f, 0.016f, render, solid: false);
            // Open patient ledger, with an ochre cover and a bound spine.
            Box("Ledger pages", -3.70f, 0.952f, -1.22f, 0.258f, 0.012f, 0.318f, laminate, solid: false)
                .transform.localRotation = Quaternion.Euler(0, -12, 0);
            Box("Ledger spine", -3.70f, 0.961f, -1.22f, 0.012f, 0.01f, 0.317f, masonry, solid: false)
                .transform.localRotation = Quaternion.Euler(0, -12, 0);

            var counter = Box("Pharmacy counter", 4.30f, 0.48f, -1.50f, 0.98f, 0.96f, 1.28f, green);
            Box("Pharmacy worktop", 4.30f, 0.99f, -1.50f, 1.04f, 0.09f, 1.36f, laminate, solid: false);
            Asset("clinic_med_cabinet", 4.35f, 0.80f, 2.73f, 180f);

            return (door, reception, ledger, counter);
        }

        internal GameObject AddSeedStand(Vector3 position)
        {
            Vector3 local = _root.InverseTransformPoint(position);
            var (x, y, z) = (local.x, local.y, local.z);
            Material? boards = Finish("Seed stand painted wood", .25f, .35f, .28f);
            Material? wood = Finish("Seed stand cedar", .59f, .43f, .28f);
            var counter = Box("Mara's seed counter", x, y + .89f, z, 1.04f, .09f, .6f, wood);
            Box("Seed stand front", x, y + .48f, z - .24f, .87f, .77f, .07f, boards);
            Box("Seed stand shelf", x, y + .17f, z, .90f, .06f, .50f, wood, solid: false);
            foreach (float side in new[] { -.43f, .43f })
            foreach (float depth in new[] { -.22f, .22f })
                Box("Seed stand leg", x + side, y + .44f, z + depth, .065f, .88f, .065f, boards);
            var tray = Box("Seed display tray", x, y + .951f, z + .015f, .86f, .032f, .36f, boards, solid: false);
            Inscription("MARA'S SEEDS", x, y + .63f, z - .28f, .82f, .125f);
            float trayTop = tray.transform.localPosition.y + tray.transform.localScale.y * .5f;
            Asset("poppy_seed", x - .25f, trayTop, z, 174f);
            Asset("poppy_earlybird_seed", x, trayTop, z + .01f, 181f);
            Asset("poppy_longbloom_seed", x + .25f, trayTop, z, 187f);
            return counter;
        }

        internal (GameObject Pot, Transform Soil)[] AddPoppyTray(int potCount)
        {
            Material? steel = Finish("Nursery bench frame", 0.19f, 0.23f, 0.21f);
            Material? wood = Finish("Nursery bench laminate", 0.54f, 0.45f, 0.33f);
            Material? clay = Finish("Terracotta", 0.62f, 0.33f, 0.24f);
            Material? soil = Finish("Potting soil", 0.19f, 0.13f, 0.09f);

            Box("Nursery bench top", 4.45f, 0.77f, 0.83f, 0.75f, 0.08f, 1.44f, wood);
            Box("Lower nursery shelf", 4.45f, 0.23f, 0.83f, 0.68f, 0.055f, 1.37f, wood, solid: false);
            foreach (float x in new[] { 4.14f, 4.76f })
            foreach (float z in new[] { 0.18f, 1.48f })
                Box("Bench leg", x, 0.39f, z, 0.046f, 0.73f, 0.046f, steel, solid: false);
            Box("Potting mix bin", 4.44f, 0.39f, 1.10f, 0.49f, 0.26f, 0.58f, clay, solid: false);
            Box("Bin lid", 4.44f, 0.533f, 1.10f, 0.52f, 0.035f, 0.61f, wood, solid: false);
            foreach (float z in new[] { 0.22f, 1.44f })
                Box("Lamp wall bracket", 4.66f, 2.04f, z, 0.51f, 0.048f, 0.051f, steel, solid: false);
            Box("Nursery task lamp", 4.45f, 2.025f, 0.83f, 0.24f, 0.085f, 1.42f, steel, solid: false);
            Box("Nursery lamp diffuser", 4.45f, 1.975f, 0.83f, 0.20f, 0.025f, 1.34f,
                Finish("Opal task light", 0.88f, 0.88f, 0.76f), solid: false);
            var pots = new (GameObject Pot, Transform Soil)[potCount];
            for (int index = 0; index < pots.Length; index++)
            {
                float z = 0.38f + index * 0.45f;
                var pot = new GameObject("Poppy planter " + (index + 1));
                pot.transform.SetParent(_root, false);
                pot.transform.localPosition = new Vector3(4.40f, 0.91f, z);
                var collider = pot.AddComponent<BoxCollider>();
                collider.size = new Vector3(0.32f, 0.25f, 0.32f);
                Part(pot.transform, "Clay pot", Vector3.zero, new Vector3(0.30f, 0.10f, 0.30f),
                    clay, false, true, PrimitiveType.Cylinder);
                Part(pot.transform, "Pot rim", new Vector3(0, 0.09f, 0), new Vector3(0.33f, 0.021f, 0.33f),
                    clay, false, true, PrimitiveType.Cylinder);
                Part(pot.transform, "Soil", new Vector3(0, 0.11f, 0), new Vector3(0.28f, 0.005f, 0.28f),
                    soil, false, true, PrimitiveType.Cylinder);

                // The soil disc is flattened. A sibling keeps the flowers in proportion
                // and gives the widest variety room between the pots 45 cm apart.
                var anchor = new GameObject("Soil surface").transform;
                anchor.SetParent(pot.transform, false);
                anchor.localPosition = Vector3.up * .114f;
                // Stagger the pots so each variety presents a bloom to the aisle on -X.
                anchor.localRotation = Quaternion.Euler(0, -48 + index * 18, 0);
                anchor.localScale = Vector3.one * .80f;
                pots[index] = (pot, anchor);
            }

            return pots;
        }

        private void BuildShell(Material? render, Material? masonry, Material? metal, Material? green, Material? tile,
            ClinicSite site)
        {
            Box("Foundation", 0, 0.015f - site.FoundationDepth * 0.5f, 0,
                ClinicSite.FoundationWidth, site.FoundationDepth, ClinicSite.FoundationLength, masonry);
            Box("Linoleum", 0, 0.019f, 0, 9.98f, 0.012f, 5.98f, tile, solid: false);
            Box("Entry threshold", 0, -0.043f, -3.085f, 2.33f, 0.11f, 0.23f, metal);
            int risers = Mathf.CeilToInt(site.EntryRise / ClinicSite.StepHeight);
            Material? concrete = Finish("Entry concrete", 0.47f, 0.46f, 0.42f);
            float landingTop = 0.045f - site.EntryRise;
            Box("Sidewalk connection", 0, landingTop - 0.08f, -4.02f, 2.36f, 0.16f, 1.48f, concrete);
            for (int tread = 1; tread < risers; tread++)
            {
                float top = 0.015f - site.EntryRise * tread / risers;
                float height = top + site.EntryRise + 0.045f;
                Box("Masonry entry step", 0, top - height * 0.5f, -2.94f - 0.36f * tread,
                    2.30f, height, 0.36f, concrete);
            }
            Box("Entry mat", 0, 0.033f, -2.52f, 1.52f, 0.017f, 0.60f, metal, solid: false);

            bool showFallback = !HasAuthoredShell;
            Material? glass = showFallback ? Finish("Frosted shop glass", 0.51f, 0.64f, 0.60f) : null;
            Box("Roof slab", 0, 2.84f, 0, 10.12f, 0.16f, 6.12f, render, visible: showFallback);
            Box("Rear wall", 0, 1.4f, 3, 10, 2.8f, 0.16f, render, visible: showFallback);

            foreach (float side in new[] { -1f, 1f })
            {
                Box("Side wall", side * 5, 1.4f, 0, 0.16f, 2.8f, 6, render, visible: showFallback);
                Box("Shopfront base", side * 3.1f, 0.38f, -3, 3.8f, 0.76f, 0.15f, masonry, visible: showFallback);
                Box("Shopfront window", side * 3.1f, 1.55f, -3, 3.8f, 1.60f, 0.13f, glass, visible: showFallback);
                if (!showFallback) continue;
                Box("Window sill", side * 3.1f, 0.77f, -3.08f, 3.8f, 0.09f, 0.15f, metal, solid: false);
                Box("Window mullion", side * 3.1f, 1.51f, -3.08f, 0.075f, 1.46f, 0.10f, metal, solid: false);
            }

            Box("Shopfront fascia", 0, 2.59f, -3.0f, 10.05f, 0.52f, 0.20f, green, visible: showFallback);
            if (showFallback) Asset("clinic_sign_vance", 0, 2.22f, -3.13f, 180f);
        }

        private void Inscription(string text, float x, float y, float z, float width, float height)
        {
            var sign = new GameObject(text);
            var rect = sign.AddComponent<RectTransform>();
            rect.SetParent(_root, false);
            rect.localPosition = new Vector3(x, y, z);
            rect.localScale = Vector3.one * 0.0025f;
            rect.sizeDelta = new Vector2(width, height) / 0.0025f;
            sign.AddComponent<Canvas>().renderMode = RenderMode.WorldSpace;
            var label = ClinicUI.Label("Enamel lettering", rect, text, Mathf.RoundToInt(height * 305),
                new Color(0.98f, 0.95f, 0.84f), TextAnchor.MiddleCenter);
            ClinicUI.Stretch(label.rectTransform, Vector2.zero, Vector2.one);
        }

        private void LightFixture(string name, float x, float z, Material? diffuser, Material? housing)
        {
            Box(name, x, 2.731f, z, 1.31f, 0.055f, 0.28f, housing, solid: false);
            Box(name + " lens", x, 2.693f, z, 1.23f, 0.027f, 0.21f, diffuser, solid: false);
            var emitter = new GameObject(name + " emitter");
            emitter.transform.SetParent(_root, false);
            emitter.transform.localPosition = new Vector3(x, 2.61f, z);
            emitter.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            var light = emitter.AddComponent<Light>();
            light.type = LightType.Spot;
            light.spotAngle = 112f;
            light.shadows = LightShadows.None;
            light.range = 4f;
            light.intensity = 1.25f;
            light.color = new Color(1f, 0.95f, 0.84f);
        }

        private Material? TiledFloor()
        {
            Material? material = Finish("Speckled linoleum", 0.69f, 0.67f, 0.60f);
            if (material == null) return null;

            const int pixels = 32;
            _tileTexture = new Texture2D(pixels, pixels, TextureFormat.RGBA32, true)
            {
                filterMode = FilterMode.Bilinear,
                wrapMode = TextureWrapMode.Repeat
            };
            for (int y = 0; y < pixels; y++)
            for (int x = 0; x < pixels; x++)
            {
                float shade = x == 0 || y == 0 ? 0.69f : 0.89f + ((x * 19 ^ y * 17) % 11) * 0.01f;
                _tileTexture.SetPixel(x, y, new Color(shade, shade, shade));
            }
            _tileTexture.Apply(true, true);

            string slot = material.HasProperty("_BaseMap") ? "_BaseMap" : "_MainTex";
            material.SetTexture(slot, _tileTexture);
            material.SetTextureScale(slot, new Vector2(14, 8));
            return material;
        }

        private Material? Finish(string name, float r, float g, float b, float smoothness = 0.08f)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null) shader = Shader.Find("Standard");
            if (shader == null) return null;
            var material = new Material(shader) { name = name, color = new Color(r, g, b) };
            if (material.HasProperty("_Smoothness")) material.SetFloat("_Smoothness", smoothness);
            if (material.HasProperty("_Glossiness")) material.SetFloat("_Glossiness", smoothness);
            _materials.Add(material);
            return material;
        }

        private GameObject Box(string name, float x, float y, float z, float width, float height, float depth,
            Material? material, bool solid = true, bool visible = true) =>
            Part(_root, name, new Vector3(x, y, z), new Vector3(width, height, depth), material, solid, visible);

        private static void ChildTrim(GameObject parent, string name, Vector3 position, Vector3 size, Material? material) =>
            Part(parent.transform, name, position, size, material, false, true);

        private static GameObject Part(Transform parent, string name, Vector3 position, Vector3 size,
            Material? material, bool solid, bool visible, PrimitiveType primitive = PrimitiveType.Cube)
        {
            var part = GameObject.CreatePrimitive(primitive);
            part.name = name;
            part.transform.SetParent(parent, false);
            part.transform.localPosition = position;
            part.transform.localScale = size;
            var renderer = part.GetComponent<Renderer>();
            renderer.enabled = visible;
            if (visible && material != null) renderer.sharedMaterial = material;
            if (!solid) UnityEngine.Object.Destroy(part.GetComponent<Collider>());
            return part;
        }

        private GameObject? Asset(string name, float x, float y, float z, float yaw = 0) =>
            BundleLoader.InstantiatePrefab(name, _root.TransformPoint(new Vector3(x, y, z)),
                _root.rotation * Quaternion.Euler(0, yaw, 0), _root);

        public void Dispose()
        {
            foreach (var prompt in _entrancePrompts) prompt.Remove();
            foreach (Material material in _materials) UnityEngine.Object.Destroy(material);
            if (_tileTexture != null) UnityEngine.Object.Destroy(_tileTexture);
        }
    }
}
