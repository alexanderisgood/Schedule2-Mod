using System;
using S1API.Entities;
using S1API.Logging;
using UnityEngine;

namespace Schedule2.Products
{
    // Bend the local visual skeleton over its feet, leaving the controller, root,
    // camera rig and animation state alone. Re-read the animated pose every frame.
    internal sealed class LeanPose
    {
        private readonly Transform _owner;
        private readonly Joint _back, _neck, _left, _right;

        private LeanPose(Transform owner, Transform back, Transform neck, Transform? left, Transform? right)
        {
            _owner = owner;
            _back = new Joint(back);
            _neck = new Joint(neck);
            _left = new Joint(left);
            _right = new Joint(right);
        }

        internal static LeanPose? ForPlayer(Player player)
        {
            try
            {
                if (GameBridge.GetMember(player, "S1Player") is { } native &&
                    GameBridge.GetMember(native, "Avatar") is Component avatar && avatar != null)
                    return Bind(player.Transform, avatar.transform);
            }
            catch (Exception e)
            {
                new Log("Schedule2.Effects").Warning("Using camera nod only. " + e.GetBaseException().Message);
            }
            return null;
        }

        internal static LeanPose? Bind(Transform owner, Transform avatar)
        {
            if (!avatar.IsChildOf(owner)) return null;
            Transform? back = null, neck = null, left = null, right = null;
            var animator = avatar.GetComponentInChildren<Animator>(true);
            if (animator != null && animator.avatar != null && animator.avatar.isValid && animator.isHuman)
            {
                back = animator.GetBoneTransform(HumanBodyBones.Spine);
                neck = animator.GetBoneTransform(HumanBodyBones.Neck) ?? animator.GetBoneTransform(HumanBodyBones.Head);
                left = animator.GetBoneTransform(HumanBodyBones.LeftUpperArm);
                right = animator.GetBoneTransform(HumanBodyBones.RightUpperArm);
            }
            else
            {
                // Generic rigs lack a humanoid map. Accept a neck or head only
                // under a named spine, never an equip anchor or the avatar root.
                foreach (var bone in GameBridge.Hierarchy(avatar))
                {
                    if (bone == avatar) continue;
                    string name = bone.name.ToLowerInvariant().Replace("mixamorig:", "").Replace("_", "").Replace(".", "");
                    if (back == null && name is "spine" or "spine01" or "spine001" or "chest")
                        back = bone;
                    if (back == null || !bone.IsChildOf(back)) continue;
                    if (neck == null && name is "neck" or "neck01" or "head") neck = bone;
                    if (name is "leftarm" or "leftupperarm" or "upperarml") left = bone;
                    if (name is "rightarm" or "rightupperarm" or "upperarmr") right = bone;
                }
            }
            if (back == null || back == avatar || !back.IsChildOf(avatar) ||
                neck == null || neck == back || !neck.IsChildOf(back)) return null;
            return new LeanPose(owner, back, neck, left, right);
        }

        internal void Apply(Transform camera, float amount)
        {
            if (amount < .001f || _owner == null || _back.Bone == null || _neck.Bone == null ||
                camera.IsChildOf(_back.Bone) || !_back.Bone.IsChildOf(_owner)) return;
            Vector3 axis = _owner.right;
            _back.Bend(axis, 38 * amount);
            _neck.Bend(axis, 17 * amount * amount);
            // Let the upper arms hang instead of pointing forward with the torso.
            _left.Bend(axis, -32 * amount);
            _right.Bend(axis, -32 * amount);
        }

        internal void Restore()
        {
            _back.Restore();
            _neck.Restore();
            _left.Restore();
            _right.Restore();
        }

        private sealed class Joint
        {
            internal readonly Transform? Bone;
            private Quaternion _before, _after;
            private bool _applied;

            internal Joint(Transform? bone) => Bone = bone;

            internal void Bend(Vector3 axis, float degrees)
            {
                if (Bone == null) return;
                _before = Bone.localRotation;
                Bone.rotation = Quaternion.AngleAxis(degrees, axis) * Bone.rotation;
                _after = Bone.localRotation;
                _applied = true;
            }

            internal void Restore()
            {
                if (!_applied) return;
                _applied = false;
                if (Bone != null && Mathf.Abs(Quaternion.Dot(Bone.localRotation, _after)) > .999999f)
                    Bone.localRotation = _before;
            }
        }
    }
}
