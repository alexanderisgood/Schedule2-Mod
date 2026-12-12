using S1API.Products;
using Schedule2.Core.Opioids;
using UnityEngine;

namespace Schedule2.Products
{
    /// <summary>
    /// Registers and exposes the shared <c>schedule2:opioid</c> logical product kind
    /// and its Product Manager display metadata.
    /// </summary>
    public static class OpioidProductKind
    {
        public const string ModOwnerId = "schedule2";
        public const string KindId = OpioidCatalog.ProductKindId;
        public const string SaveProviderId = "schedule2:opioid_provider";
        public const string ConsumptionProviderId = "schedule2:opioid_consumption";
        public const string MixingCompatibilityId = "schedule2:opioid_mix";

        private static ProductKind? _kind;
        private static bool _metadataBuilt;
        private static Sprite? _kindIcon;

        public static ProductKind Kind => EnsureRegistered();

        public static ProductKind EnsureRegistered()
        {
            if (_kind == null)
            {
                _kind = new ProductKindBuilder(KindId)
                    .WithCompatibilityDrugType(DrugType.Heroin)
                    .Build();
            }

            if (!_metadataBuilt)
            {
                _kindIcon ??= CreateOpioidKindIcon();
                new ProductKindMetadataBuilder(_kind)
                    .WithDisplayName("Opioids")
                    .WithColor(new Color(0.56f, 0.20f, 0.64f, 1f))
                    .WithIcon(_kindIcon)
                    .WithSortOrder(45)
                    .WithSearchAliases(
                        "opioid",
                        "opioids",
                        "rx",
                        "painkiller",
                        "codeine",
                        "percs",
                        "morphine",
                        "heroin",
                        "fentanyl")
                    .WithProductManagerVisibility(true)
                    .Build();
                _metadataBuilt = true;
            }

            return _kind;
        }

        private static Sprite CreateOpioidKindIcon()
        {
            const int size = 32;
            Texture2D tex = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                filterMode = FilterMode.Point,
                wrapMode = TextureWrapMode.Clamp
            };

            Color bg = new Color(0.24f, 0.10f, 0.30f, 1f);
            Color border = new Color(0.82f, 0.68f, 0.92f, 1f);
            Color cross = new Color(0.96f, 0.94f, 0.96f, 1f);

            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    bool isBorder = x < 2 || x >= size - 2 || y < 2 || y >= size - 2;
                    bool inVertBar = x >= 13 && x <= 18 && y >= 7 && y <= 24;
                    bool inHorizBar = y >= 13 && y <= 18 && x >= 7 && x <= 24;

                    if (isBorder)
                    {
                        tex.SetPixel(x, y, border);
                    }
                    else if (inVertBar || inHorizBar)
                    {
                        tex.SetPixel(x, y, cross);
                    }
                    else
                    {
                        tex.SetPixel(x, y, bg);
                    }
                }
            }

            tex.Apply(false, false);
            return Sprite.Create(tex, new Rect(0f, 0f, size, size), new Vector2(0.5f, 0.5f), 100f);
        }
    }
}
