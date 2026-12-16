using System;
using System.Linq;
using Schedule2.UI;
using UnityEngine;
using UnityEngine.UI;
using static Schedule2.Core.Bellhaven.BellhavenPlan;
using Object = UnityEngine.Object;

namespace Schedule2.Bellhaven
{
    // Place the inset behind MapApp's normal POIs. MapPositionUtility projects
    // player arrows, customer icons and running contracts into the same space.
    internal sealed class TownMap : IDisposable
    {
        private static readonly Color Sea = new Color32(33, 60, 69, 255);
        private static readonly Color32[] Palette =
        {
            Sea, new Color32(75,144,147,255), new Color32(163,91,126,255),
            new Color32(121,151,89,255), new Color32(181,109,79,255),
            new Color32(252,238,192,255), new Color32(223,207,171,255),
            new Color32(240,183,106,255), new Color32(63,69,74,255),
            new Color32(41,65,74,255), new Color32(249,156,69,255), new Color32(255,227,75,255)
        };
        private readonly Text[] _labels = new Text[Wards.Length];
        private Texture2D? _atlas;
        private readonly int[] _last = new int[Wards.Length];
        private RectTransform? _inset;

        private static void Place(RectTransform item, float x, float z, float width, float height)
        {
            item.anchorMin = item.anchorMax = item.pivot = Vector2.one * .5f;
            item.sizeDelta = new Vector2(width, height);
            item.anchoredPosition = new Vector2(x, z);
        }

        private RectTransform Shape(string name, Color color, float x, float z, float width, float depth)
        {
            var rect = ClinicUI.Panel(name, _inset!, color);
            Place(rect, x*Scale, z*Scale, width*Scale, depth*Scale);
            return rect;
        }

        private Text Caption(string text, int size, float x, float z, float width, float depth)
        {
            Shape(text, new Color32(21, 37, 46, 230), x, z, width, depth);
            var label = ClinicUI.Label("Label", _inset!, text, size, Color.white, TextAnchor.MiddleCenter);
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 8;
            label.resizeTextMaxSize = size;
            Place(label.rectTransform, x*Scale, z*Scale, width*Scale-4, depth*Scale-2);
            return label;
        }

        private void Build(RectTransform container)
        {
            _inset = ClinicUI.Panel("Bellhaven atlas", container, Sea);
            const float width=AtlasWidth*Scale/PixelsPerMetre, height=AtlasHeight*Scale/PixelsPerMetre;
            Place(_inset, MapX, MapY, width, height);
            _inset.SetAsFirstSibling();

            var pixels=Array.ConvertAll(DrawAtlas(), code => Palette[(int)code]);
            _atlas=new Texture2D(AtlasWidth,AtlasHeight,TextureFormat.RGBA32,false)
            {
                name="Bellhaven street plan", wrapMode=TextureWrapMode.Clamp, filterMode=FilterMode.Bilinear
            };
            var upload=typeof(Texture2D).GetMethods().First(m=>m.Name=="SetPixels32" &&
                m.GetParameters().Length==2 && m.GetParameters()[1].ParameterType==typeof(int));
            upload.Invoke(_atlas, new[] { GameBridge.UnityArray(upload.GetParameters()[0].ParameterType,pixels), (object)0 });
            _atlas.Apply(false,true);
            var paper=new GameObject("Channel and streets").AddComponent<RectTransform>();
            paper.SetParent(_inset,false);
            Place(paper,0,0,width,height);
            var atlas=paper.gameObject.AddComponent<RawImage>();
            atlas.texture=_atlas;
            atlas.raycastTarget=false;
            Caption("BELLHAVEN    /    TRAM FROM HYLAND", 16, 0, 100, 227, 13);
            Point[] labels={(-55,-36),(44,-45),(-52,46),(46,43)};
            for(int i=0;i<labels.Length;i++)
            {
                _last[i]=int.MinValue;
                _labels[i]=Caption(Wards[i].Name,14,labels[i].x,labels[i].z,66,17);
            }
        }

        internal void Refresh(TownSites sites)
        {
            if (_inset == null)
            {
                if (GameBridge.NativeSingleton("ScheduleOne.UI.Phone.Map.MapApp") is not { } app ||
                    GameBridge.GetMember(app,"PoIContainer") is not RectTransform container || container == null) return;
                if (_atlas != null) Object.Destroy(_atlas);
                try { Build(container); }
                catch
                {
                    Dispose();
                    throw;
                }
            }
            for (int i = 0; i < Wards.Length; i++)
            {
                int state = sites.Known[i] > 0 ? sites.Known[i] : !sites.Open[i] ? -2 : -1;
                if (_last[i] == state) continue;
                _last[i] = state;
                _labels[i].color = state > 0 ? Color.white : new Color32(228,205,163,255);
                string note = state > 0 ? state + " / " + CustomersPerWard + " contacts" :
                    state == -2 ? "Unlock " + Regions[i] :
                    i == 0 ? "Meet " + People[0].First : "Meet " + Introductions + " in " + Wards[i-1].Name;
                _labels[i].text = Wards[i].Name.ToUpperInvariant() + "\n" + note;
            }
        }

        public void Dispose()
        {
            if (_inset != null) Object.Destroy(_inset.gameObject);
            if (_atlas != null) Object.Destroy(_atlas);
            _atlas = null;
            _inset = null;
        }
    }
}
