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
        private static readonly Color Sea = new Color32(33, 60, 69, 255);
        private static readonly Color32[] Palette =
        {
            Sea, new Color32(75,144,147,255), new Color32(163,91,126,255),
            new Color32(121,151,89,255), new Color32(181,109,79,255),
            new Color32(252,238,192,255), new Color32(223,207,171,255),
            new Color32(240,183,106,255), new Color32(63,69,74,255),
            new Color32(41,65,74,255), new Color32(249,156,69,255), new Color32(255,227,75,255),
            Color.clear, new Color32(78,111,84,255), new Color32(116,130,105,255)
        };
        private readonly Text[] _labels = new Text[Wards.Length];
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

        private RectTransform Shape(string name, Color color, float x, float z, float width, float depth)
        {
            var rect = ClinicUI.Panel(name, _sheet!, color);
            Place(rect, x*Scale, z*Scale, width*Scale, depth*Scale);
            return rect;
        }

        private Text Caption(string text, int size, float x, float z, float width, float depth)
        {
            Shape(text, new Color32(21, 37, 46, 230), x, z, width, depth);
            var label = ClinicUI.Label("Label", _sheet!, text, size, Color.white, TextAnchor.MiddleCenter);
            label.resizeTextForBestFit = true;
            label.resizeTextMinSize = 8;
            label.resizeTextMaxSize = size;
            Place(label.rectTransform, x*Scale, z*Scale, width*Scale-4, depth*Scale-2);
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

            var pixels=Array.ConvertAll(DrawCoast(), code => Palette[(int)code]);
            _atlas=new Texture2D(CoastWidth,CoastHeight,TextureFormat.RGBA32,false)
            {
                name="Bellhaven street plan", wrapMode=TextureWrapMode.Clamp, filterMode=FilterMode.Bilinear
            };
            var upload=typeof(Texture2D).GetMethods().First(m=>m.Name=="SetPixels32" &&
                m.GetParameters().Length==2 && m.GetParameters()[1].ParameterType==typeof(int));
            upload.Invoke(_atlas, new[] { GameBridge.UnityArray(upload.GetParameters()[0].ParameterType,pixels), (object)0 });
            _atlas.Apply(false,true);
            var paper=new GameObject("Channel and streets").AddComponent<RectTransform>();
            paper.SetParent(_sheet,false);
            const float width=CoastWidth*Scale/PixelsPerMetre, height=CoastHeight*Scale/PixelsPerMetre;
            Place(paper,(CoastLeft-X)*Scale+width/2,(CoastBottom-Z)*Scale+height/2,width,height);
            var atlas=paper.gameObject.AddComponent<RawImage>();
            atlas.texture=_atlas;
            atlas.raycastTarget=true;
            Caption("B E L L H A V E N", 32, 0, 95, 78, 11);
            Caption("MANOR TUNNEL", 17, -166, -26, 42, 7);
            Point[] labels={(-55,-36),(44,-45),(-52,46),(46,43)};
            for(int i=0;i<labels.Length;i++)
            {
                _last[i]=int.MinValue;
                _labels[i]=Caption(Wards[i].Name,19,labels[i].x,labels[i].z,49,12);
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
                _labels[i].color = state > 0 ? Color.white : new Color32(228,205,163,255);
                string note = state > 0 ? state + " / " + CustomersPerWard + " contacts" :
                    state == -2 ? "Unlock " + Regions[i] :
                    i == 0 ? "Meet " + People[0].First : "Meet " + Introductions + " in " + Wards[i-1].Name;
                _labels[i].text = Wards[i].Name.ToUpperInvariant() + "\n" + note;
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
