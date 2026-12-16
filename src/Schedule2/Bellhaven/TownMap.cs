using System;
using System.Linq;
using Schedule2.UI;
using UnityEngine;
using UnityEngine.UI;
using static Schedule2.Core.Bellhaven.BellhavenPlan;
using Object = UnityEngine.Object;

namespace Schedule2.Bellhaven
{
    // Grow the existing scroll view to the east. ContentRect also parents the
    // game's POIs, including static icons positioned before our first refresh.
    internal sealed class TownMap : IDisposable
    {
        private static Color32 Rgb(int rgb) => new((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb, 255);
        private static Color32 Pigment(Ink ink) => ink switch
        {
            Ink.Water => Rgb(0x19394E), Ink.Sound => Rgb(0x204C60), Ink.Shoal => Rgb(0x2E6878),
            Ink.Foam => Rgb(0x7BBDC1), Ink.Ripple => Rgb(0x245066), Ink.Seawall => Rgb(0x18303C),
            Ink.Quay => Rgb(0x54AEA6), Ink.Mile => Rgb(0xBF7398),
            Ink.Orchard => Rgb(0x99BA6C), Ink.Works => Rgb(0xDA8C65),
            Ink.Hill => Rgb(0x487761), Ink.Upland => Rgb(0x3F6A58), Ink.Forest => Rgb(0x35584E),
            Ink.Ridge => Rgb(0x89947F), Ink.Rock => Rgb(0x606F67),
            Ink.Garden => Rgb(0xACCA76), Ink.Tree => Rgb(0x4D875D),
            Ink.Leaf => Rgb(0x7BA65C), Ink.Blossom => Rgb(0xFFC1CC),
            Ink.Avenue => Rgb(0xFFF2CD), Ink.Lane => Rgb(0xDCDAC1), Ink.Trail => Rgb(0xF6BC65),
            Ink.Kerb => Rgb(0x445258), Ink.Paving => Rgb(0xC59474), Ink.Rail => Rgb(0x303844),
            Ink.Timber => Rgb(0xB97C50), Ink.Iron => Rgb(0xF25C4D), Ink.Shadow => Rgb(0x334A52),
            Ink.Eave => Rgb(0xB5C4BD), Ink.Roof => Rgb(0x384754),
            Ink.Badge => Rgb(0x142C3D), Ink.Porcelain => Rgb(0xFFFCED),
            Ink.Landmark => Rgb(0xFFB94E), Ink.Market => Rgb(0xFFE172),
            Ink.Clear => Color.clear,
            _ => throw new ArgumentOutOfRangeException(nameof(ink))
        };

        private static readonly Color32[] Palette = Enum.GetValues(typeof(Ink)).Cast<Ink>().Select(Pigment).ToArray();
        private readonly Text[] _progress = new Text[Wards.Length];
        private Texture2D? _atlas;
        private readonly int[] _last = new int[Wards.Length];
        private RectTransform? _sheet, _content, _background;
        private Vector2 _backgroundMax;
        internal static bool Expanded => _active != null;
        private static RectTransform? _active;

        private void Expand(RectTransform content,RectTransform background,bool extend)
        {
            float delta=extend ? EastExtension : -EastExtension;
            for(int i=0;i<content.childCount;i++)
            {
                var child=content.GetChild(i).GetComponent<RectTransform>();
                if(child==null || child==background || child==_sheet) continue;
                var anchor=Mathf.Lerp(child.anchorMin.x,child.anchorMax.x,child.pivot.x);
                child.anchoredPosition-=Vector2.right*(delta*anchor);
            }
            content.sizeDelta+=Vector2.right*delta;
            content.anchoredPosition+=Vector2.right*(delta*content.pivot.x*content.localScale.x);
            if (background!=null)
                background.anchorMax=extend ? new Vector2(2048f/(2048+EastExtension),_backgroundMax.y) : _backgroundMax;
            _active=extend ? content : null;
        }

        private static void Place(RectTransform item, float x, float z, float width, float height)
        {
            item.anchorMin = item.anchorMax = item.pivot = Vector2.one * .5f;
            item.sizeDelta = new Vector2(width, height);
            item.anchoredPosition = new Vector2(x, z);
        }

        private Text Caption(string text, int size, float x, float z, float width, float depth, bool bold = true)
        {
            var label = ClinicUI.Label("Label", _sheet!, text, size, Pigment(Ink.Porcelain), TextAnchor.MiddleCenter);
            if (bold) label.fontStyle = FontStyle.Bold;
            ClinicUI.Fit(label, size*3/4);
            Place(label.rectTransform, x*Scale, z*Scale, width*Scale, depth*Scale);
            return label;
        }

        private void Build(RectTransform container,RectTransform background)
        {
            _content=container;
            _background=background;
            _backgroundMax=background.anchorMax;
            _sheet = ClinicUI.Panel("Bellhaven coast", container, Color.clear);
            Place(_sheet, MapX, MapY, 0, 0);
            _sheet.SetSiblingIndex(background.GetSiblingIndex()+1);

            var pixels=Array.ConvertAll(DrawCoast(TownBusinesses.Registered), code => Palette[(int)code]);
            _atlas=new Texture2D(CoastWidth,CoastHeight,TextureFormat.RGBA32,false)
            {
                name="Bellhaven street plan", wrapMode=TextureWrapMode.Clamp, filterMode=FilterMode.Bilinear
            };
            var upload=typeof(Texture2D).GetMethods().First(m=>m.Name=="SetPixels32" &&
                m.GetParameters().Length==2 && m.GetParameters()[1].ParameterType==typeof(int));
            upload.Invoke(_atlas, new[] { GameBridge.UnityArray(upload.GetParameters()[0].ParameterType,pixels), (object)0 });
            _atlas.Apply(false,true);
            var paper=new GameObject("Channel and streets") { layer = _sheet.gameObject.layer }.AddComponent<RectTransform>();
            paper.SetParent(_sheet,false);
            const float width=CoastWidth*Scale/PixelsPerMetre, height=CoastHeight*Scale/PixelsPerMetre;
            Place(paper,(CoastLeft-X)*Scale+width/2,(CoastBottom-Z)*Scale+height/2,width,height);
            var atlas=paper.gameObject.AddComponent<RawImage>();
            atlas.texture=_atlas;
            atlas.raycastTarget=true;
            Caption("B E L L H A V E N", 36, 0, TownLabelZ, 80, 11);
            Caption("MANOR TUNNEL", 18, TunnelLabel.x, TunnelLabel.z, 39, 6);
            for (int i = 0; i < WardLabels.Length; i++)
            {
                var p = WardLabels[i];
                _last[i] = int.MinValue;
                Caption(Wards[i].Name.ToUpperInvariant(), 24, p.x, p.z+2.65f, WardLabelWidth, 7);
                _progress[i] = Caption("", 19, p.x, p.z-3, WardLabelWidth, 6, false);
            }
            Expand(container,background,true);
        }

        internal void Refresh(TownSites sites)
        {
            if (_sheet == null)
            {
                if (GameBridge.NativeSingleton("ScheduleOne.UI.Phone.Map.MapApp") is not { } app ||
                    GameBridge.GetMember(app,"ContentRect") is not RectTransform container || container == null ||
                    GameBridge.GetMember(app,"BackgroundImage") is not Image image || image == null) return;
                Dispose();
                if (Mathf.Abs(container.sizeDelta.x-2048)>.5f || image.transform.parent!=container) return;
                try { Build(container,image.rectTransform); }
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
                _progress[i].color = state > 0 ? Rgb(0xA9E8DE) : Rgb(0xFFD89A);
                _progress[i].text = state > 0 ? state + " / " + CustomersPerWard + " contacts" :
                    state == -2 ? "Unlock " + Regions[i] :
                    i == 0 ? "Meet " + People[0].First : "Meet " + Introductions + " in " + Wards[i-1].Name;
            }
        }

        public void Dispose()
        {
            if (_content!=null && _active==_content) Expand(_content,_background!,false);
            _content=_background=null;
            if (_sheet != null) Object.Destroy(_sheet.gameObject);
            if (_atlas != null) Object.Destroy(_atlas);
            _atlas = null;
            _sheet = null;
        }
    }
}
