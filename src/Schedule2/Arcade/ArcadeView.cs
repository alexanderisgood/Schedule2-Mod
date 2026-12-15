using Schedule2.Core.Arcade;
using UnityEngine;
using UnityEngine.Rendering;
using Form = Schedule2.Arcade.ArcadeShapes.Form;
using Ink = Schedule2.Arcade.ArcadeShapes.Ink;
using Object = UnityEngine.Object;

namespace Schedule2.Arcade
{
    /// <summary>All animation stays on our visual child. Native camera, hands and input stay owned by the game.</summary>
    internal sealed class ArcadeView
    {
        private readonly Transform _art;
        private readonly Vector3 _rest;
        private readonly ArcadeShapes _shapes;
        private readonly GameObject _overlay;
        private readonly MeshRenderer _strip;
        private readonly MeshRenderer _flash;
        private readonly float _width;
        private readonly bool _big;
        private float _kick;
        private bool _recovering;
        internal readonly Component Equip;
        internal readonly ArcadeItem Kind;
        internal Vector3 Tip => _flash.transform.position;

        internal ArcadeView(Component equip, Transform art, ArcadeShapes shapes, ArcadeItem kind)
        {
            _shapes = shapes;
            Kind = kind;
            Equip = equip;
            _art = art;
            _rest = art.localPosition;
            _big = kind == ArcadeItem.Rpg;
            _overlay = new GameObject("Charge and glint") { layer = art.gameObject.layer };
            try
            {
                _overlay.transform.SetParent(art, false);
                _width = _big ? .027f : .021f;
                var basePosition = _big ? new Vector3(-.054f,.4112f,-.121f) : new Vector3(0,.2651f,-.231f);
                var bed = Part(Form.Box, Ink.Coal);
                bed.transform.localPosition = basePosition;
                bed.transform.localScale = new Vector3(_width+.002f,.0065f,.001f);
                _strip = Part(Form.Box, Ink.Aqua);
                _strip.transform.localPosition = basePosition - Vector3.forward*.0016f;
                _flash = Part(Form.Dart, Ink.Glint);
                _flash.transform.localPosition = new Vector3(0, -_rest.y / art.localScale.y, _big ? .78f : .279f);
                _flash.transform.localRotation = Quaternion.Euler(90,0,0);
                _flash.enabled = false;
            }
            catch
            {
                Object.Destroy(_overlay);
                throw;
            }
        }

        private MeshRenderer Part(Form shape, Ink color)
        {
            var node = new GameObject("Model detail") { layer = _art.gameObject.layer };
            node.transform.SetParent(_overlay.transform, false);
            node.AddComponent<MeshFilter>().sharedMesh = _shapes.Shape(shape);
            var view = node.AddComponent<MeshRenderer>();
            view.sharedMaterial = _shapes.Paint(color);
            view.shadowCastingMode = ShadowCastingMode.Off;
            view.receiveShadows = false;
            return view;
        }

        internal void Pose(float dt, float charge, bool recovering, bool tap)
        {
            float amount = charge * _width;
            _strip.transform.localScale = new Vector3(amount, .004f, .00065f);
            var pos = _strip.transform.localPosition;
            pos.x = (_big ? -.054f : 0) - (_width - amount);
            _strip.transform.localPosition = pos;
            if (_recovering != recovering)
            {
                _recovering = recovering;
                _strip.sharedMaterial = _shapes.Paint(recovering ? Ink.Gold : Ink.Aqua);
                if (!recovering) ArcadeAudio.Ready(Equip.transform.position);
            }

            _kick = tap ? 1 : Mathf.Max(0, _kick - dt * (_big ? 2.35f : 8.2f));
            float snap = _kick * _kick;
            var pose = Quaternion.Euler(-snap * (_big ? 9 : 4), 0, snap*2);
            _art.localRotation = pose;
            _art.localPosition = pose * _rest + new Vector3(0,.013f,-.043f) * snap;
            _flash.enabled = _kick > (_big ? .78f : .47f);
            if (_flash.enabled) _flash.transform.localScale = new Vector3(.046f,.129f,.043f) * snap * (_big ? 2f : 1f);
        }

        internal void Release()
        {
            if (_art != null)
            {
                _art.localPosition = _rest;
                _art.localRotation = Quaternion.identity;
            }
            if (_overlay != null) Object.Destroy(_overlay);
        }
    }
}
