using System.Collections.Generic;
using UnityEngine;

namespace Titanica
{
    /// <summary>
    /// Walks the giant model with code, since the pack has a rig but no clips.
    /// Two copies share the pose: the one the player sees has its head and arms folded away so the
    /// first-person view and the floating hands stay clean, and a shadow-only copy keeps the full silhouette on the ground.
    /// The pose lags and sways on purpose, like the enemies.
    /// </summary>
    public class GiantBody : MonoBehaviour
    {
        public TitanController titan;
        [Tooltip("Rigs to pose. The first is the visible one.")]
        public Transform[] rigs;
        [Tooltip("Bones folded to nothing on the visible rig only.")]
        public string[] hiddenOnVisible = { "head.x" };

        public float strideDegrees = 30f;
        public float kneeDegrees = 40f;
        public float cycleSeconds = 1.05f;

        /// <summary>0 to 1: the titan throws his head back and roars. Set by RoarFX.</summary>
        public float Roar01 { get; set; }
        /// <summary>The visible rig's head, for the roar's mouth.</summary>
        public Transform Head { get; private set; }

        class Rig
        {
            public Transform Root;
            public Vector3 RootHome;
            public readonly List<Transform> Bones = new List<Transform>();
            public readonly List<Quaternion> Rest = new List<Quaternion>();
            public Transform ThighL, ThighR, ShinL, ShinR, Spine, Chest, Neck, HeadBone;
        }

        readonly List<Rig> _rigs = new List<Rig>();
        float _phase;
        float _move;
        float _sway;
        float _swayVelocity;
        float _lastSpeed;

        void Awake()
        {
            if (titan == null)
                titan = GetComponentInParent<TitanController>();

            for (int i = 0; i < rigs.Length; i++)
            {
                if (rigs[i] == null)
                    continue;
                var rig = new Rig { Root = rigs[i], RootHome = rigs[i].localPosition };
                rig.ThighL = Track(rig, "thigh_stretch.l");
                rig.ThighR = Track(rig, "thigh_stretch.r");
                rig.ShinL = Track(rig, "leg_stretch.l");
                rig.ShinR = Track(rig, "leg_stretch.r");
                rig.Spine = Track(rig, "spine_01.x");
                rig.Chest = Track(rig, "spine_03.x");
                rig.Neck = Track(rig, "neck.x");
                rig.HeadBone = Track(rig, "head.x");
                if (i == 0)
                    Head = rig.HeadBone;
                _rigs.Add(rig);

                if (i == 0)
                {
                    foreach (string hidden in hiddenOnVisible)
                    {
                        // The arms used to fold away for the floating hands. GiantArms drives them now.
                        if (hidden.StartsWith("arm"))
                            continue;
                        Transform bone = Find(rigs[i], hidden);
                        if (bone != null)
                        {
                            _hidden.Add((bone, bone.localScale));
                            bone.localScale = Vector3.one * 0.0001f;
                        }
                    }
                }
            }
        }

        readonly List<(Transform bone, Vector3 scale)> _hidden = new List<(Transform, Vector3)>();

        /// <summary>Seen from outside (by the mage) the giant needs its head back. The arms stay folded: the hands float.</summary>
        public void ShowFromOutside()
        {
            foreach (var (bone, scale) in _hidden)
            {
                if (bone != null && bone.name.StartsWith("head"))
                    bone.localScale = scale;
            }

            if (rigs.Length > 0 && rigs[0] != null)
            {
                foreach (Renderer r in rigs[0].GetComponentsInChildren<Renderer>(true))
                    r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        /// <summary>Back to first person: the head and arms fold away again.</summary>
        public void ShowFromInside()
        {
            foreach (var (bone, _) in _hidden)
            {
                if (bone != null)
                    bone.localScale = Vector3.one * 0.0001f;
            }
        }

                Transform Track(Rig rig, string boneName)
        {
            Transform bone = Find(rig.Root, boneName);
            if (bone == null)
                return null;
            rig.Bones.Add(bone);
            rig.Rest.Add(bone.localRotation);
            return bone;
        }

        static Transform Find(Transform root, string boneName)
        {
            foreach (Transform t in root.GetComponentsInChildren<Transform>(true))
            {
                if (t.name == boneName)
                    return t;
            }

            return null;
        }

        void LateUpdate()
        {
            float speed = titan != null ? titan.PlanarSpeed : 0f;
            float top = titan != null ? Mathf.Max(1f, titan.moveSpeed) : 7f;
            float dt = Time.deltaTime;
            _move = Mathf.MoveTowards(_move, Mathf.Clamp01(speed / top), dt * 3f);
            _phase += dt * Mathf.PI * 2f / cycleSeconds * Mathf.Max(_move, 0f);

            // A soft spring on the torso. Starting and stopping rocks the giant forward and back.
            float accel = dt > 0f ? (speed - _lastSpeed) / dt : 0f;
            _lastSpeed = speed;
            float swayTarget = Mathf.Clamp(accel * 0.6f, -10f, 10f) + _move * 5f;
            _sway = Mathf.SmoothDamp(_sway, swayTarget, ref _swayVelocity, 0.25f);

            Quaternion yaw = transform.rotation;
            Vector3 right = yaw * Vector3.right;
            Vector3 forward = yaw * Vector3.forward;
            float breathe = Mathf.Sin(Time.time * 1.4f) * 1.2f;

            for (int r = 0; r < _rigs.Count; r++)
            {
                Rig rig = _rigs[r];
                for (int b = 0; b < rig.Bones.Count; b++)
                    rig.Bones[b].localRotation = rig.Rest[b];

                float swing = Mathf.Sin(_phase) * strideDegrees * _move;
                // Forward swing is a negative turn about the giant's right, for a leg that hangs straight down.
                Turn(rig.ThighL, -swing, right);
                Turn(rig.ThighR, swing, right);
                Turn(rig.ShinL, Mathf.Max(0f, Mathf.Sin(_phase + 1.2f)) * kneeDegrees * _move, right);
                Turn(rig.ShinR, Mathf.Max(0f, Mathf.Sin(_phase + Mathf.PI + 1.2f)) * kneeDegrees * _move, right);

                float roll = Mathf.Sin(_phase) * 4f * _move;
                Turn(rig.Spine, roll, forward);
                Turn(rig.Spine, _sway, right);
                Turn(rig.Chest, breathe - Mathf.Sin(_phase * 2f) * 1.5f * _move, right);

                if (Roar01 > 0.001f)
                {
                    // Chest out, head back, and a shudder through the neck at the top of the scream.
                    float roar = Roar01 * Roar01 * (3f - 2f * Roar01);
                    float shudder = Mathf.Sin(Time.time * 47f) * 1.6f * roar;
                    Turn(rig.Spine, -8f * roar, right);
                    Turn(rig.Chest, -12f * roar, right);
                    Turn(rig.Neck, -16f * roar + shudder, right);
                    Turn(rig.HeadBone, -20f * roar, right);
                }

                // The model root sits directly under the titan, so this offset is in metres.
                float bob = Mathf.Abs(Mathf.Cos(_phase)) * 0.18f * _move;
                rig.Root.localPosition = rig.RootHome - Vector3.up * bob;
            }
        }

        static void Turn(Transform bone, float degrees, Vector3 worldAxis)
        {
            if (bone == null || Mathf.Abs(degrees) < 0.001f)
                return;
            bone.rotation = Quaternion.AngleAxis(degrees, worldAxis) * bone.rotation;
        }
    }
}
