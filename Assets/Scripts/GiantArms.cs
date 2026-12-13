using System.Collections.Generic;
using UnityEngine;

namespace Titanica
{
    /// <summary>
    /// The giant's own arms do the work. Each TitanHand is now an invisible target: the real arm reaches for it with
    /// two-bone IK, the real hand takes its angle, and the real fingers copy its curl.
    /// When a hand is out of reach the giant bends at the waist and squats, the way you'd reach for the floor.
    /// Runs after GiantBody, which resets the walk pose each frame.
    /// </summary>
    [DefaultExecutionOrder(100)]
    public class GiantArms : MonoBehaviour
    {
        public TitanController titan;
        public GiantBody body;

        [Tooltip("Ogre arms: longer and beefier than the model's, so the giant can reach the ground with a bow.")]
        public float armScale = 1.5f;
        [Tooltip("Extra size on the hands alone, on top of armScale.")]
        public float handScale = 1.15f;
        public float maxBend = 85f;
        [Tooltip("How far the hips drop in a full squat, in metres.")]
        public float maxCrouch = 1.9f;
        [Tooltip("Bend at which the squat starts.")]
        public float crouchFrom = 30f;
        [Tooltip("Share of the head's movement the first-person camera follows. Low on purpose: big camera swings make people sick.")]
        public float cameraFollow = 0.28f;
        [Tooltip("Share of the head's forward movement the camera follows, so the eye ends up past the bent shoulders.")]
        public float cameraFollowForward = 0.85f;

        public static GiantArms Instance { get; private set; }

        /// <summary>Where the first-person eye should drift to, in the titan's local space.</summary>
        public Vector3 CameraLean { get; private set; }

        /// <summary>Extra downward look while bowing, in degrees, so a slam stays on screen. Never a roll.</summary>
        public float CameraTilt { get; private set; }

        /// <summary>The current bow, in degrees. 0 standing, maxBend touching the floor.</summary>
        public float Bend => _bend;

        const int Thumb = 0;
        static readonly string[] Digits = { "thumb", "index", "middle", "ring", "pinky" };
        static readonly float[] FingerMax = { 62f, 88f, 70f };
        static readonly float[] ThumbMax = { 28f, 40f, 48f };

        class Finger
        {
            public Transform Bone;
            public Quaternion Rest;
            public Vector3 Axis;
            public int Digit;
            public int Segment;
        }

        class Arm
        {
            public TitanHand Hand;
            public float Side;
            public Transform Upper, Lower, Wrist;
            public Quaternion UpperRest, LowerRest, WristRest;
            public float UpperLength, LowerLength;
            // The hand's own frame (fingers forward, palm "up" out of the palm) in the wrist bone's space.
            public Quaternion Frame;
            // From the wrist to the middle of the hand, in that frame, in metres.
            public Vector3 Palm;
            public readonly List<Finger> Fingers = new List<Finger>();
        }

        class Rig
        {
            public Transform Hips, Spine, Chest, Neck, ThighL, ThighR, ShinL, ShinR, Head;
            public Vector3 HipsRest;
            public Quaternion NeckRest;
            public float LegLength;
            public readonly Arm[] Arms = new Arm[2];
        }

        readonly List<Rig> _rigs = new List<Rig>();
        float _bend;
        float _bendVelocity;
        Vector3 _lean;
        Vector3 _leanVelocity;

        void Awake()
        {
            Instance = this;
            if (titan == null)
                titan = GetComponentInParent<TitanController>();
            if (body == null)
                body = GetComponent<GiantBody>();
        }

        void Start()
        {
            if (titan == null || body == null || body.rigs == null)
            {
                enabled = false;
                return;
            }

            foreach (Transform root in body.rigs)
            {
                if (root == null)
                    continue;
                var rig = new Rig
                {
                    Hips = Find(root, "root.x"),
                    Spine = Find(root, "spine_01.x"),
                    Chest = Find(root, "spine_03.x"),
                    Neck = Find(root, "neck.x"),
                    Head = Find(root, "head.x"),
                    ThighL = Find(root, "thigh_stretch.l"),
                    ThighR = Find(root, "thigh_stretch.r"),
                    ShinL = Find(root, "leg_stretch.l"),
                    ShinR = Find(root, "leg_stretch.r"),
                };
                if (rig.Hips == null || rig.Spine == null)
                    continue;
                rig.HipsRest = rig.Hips.localPosition;
                rig.NeckRest = rig.Neck != null ? rig.Neck.localRotation : Quaternion.identity;
                Transform foot = Find(root, "foot.r");
                rig.LegLength = rig.ThighR != null && foot != null ? Mathf.Max(1f, rig.ThighR.position.y - foot.position.y) : 3.6f;
                rig.Arms[0] = BuildArm(root, "l", titan.leftHand, -1f);
                rig.Arms[1] = BuildArm(root, "r", titan.rightHand, 1f);
                _rigs.Add(rig);
            }

            // The old cartoon hands stay as the invisible gameplay hands, shrunk to the size of the real ones.
            if (_rigs.Count > 0)
            {
                FitHand(titan.leftHand, _rigs[0].Arms[0]);
                FitHand(titan.rightHand, _rigs[0].Arms[1]);
            }
        }

        Arm BuildArm(Transform root, string side, TitanHand hand, float sign)
        {
            Transform upper = Find(root, "arm_stretch." + side);
            Transform lower = Find(root, "forearm_stretch." + side);
            Transform wrist = Find(root, "hand." + side);
            if (upper == null || lower == null || wrist == null || hand == null)
                return null;

            // Scale while the model is still in its rest pose, so every measurement below is the scaled one.
            upper.localScale *= armScale;
            wrist.localScale *= handScale;

            var arm = new Arm
            {
                Hand = hand,
                Side = sign,
                Upper = upper,
                Lower = lower,
                Wrist = wrist,
                UpperRest = upper.localRotation,
                LowerRest = lower.localRotation,
                WristRest = wrist.localRotation,
                UpperLength = Vector3.Distance(upper.position, lower.position),
                LowerLength = Vector3.Distance(lower.position, wrist.position),
            };

            Transform index = Find(root, "c_index1." + side);
            Transform pinky = Find(root, "c_pinky1." + side);
            Transform middle1 = Find(root, "c_middle1." + side);
            Transform middle3 = Find(root, "c_middle3." + side);
            Transform middle2 = Find(root, "c_middle2." + side);

            Vector3 fingers = (middle1.position - wrist.position).normalized;
            Vector3 thumbSide = (index.position - pinky.position).normalized;
            // A right hand's palm faces fingers x thumb-side; a left hand is the mirror.
            Vector3 palm = Vector3.Cross(fingers, thumbSide) * sign;
            palm = Vector3.ProjectOnPlane(palm, fingers).normalized;
            Quaternion frame = Quaternion.LookRotation(fingers, palm);
            arm.Frame = Quaternion.Inverse(wrist.rotation) * frame;

            Vector3 tip = middle3.position + (middle3.position - middle2.position) * 0.8f;
            Vector3 center = Vector3.Lerp(wrist.position, tip, 0.5f) + palm * 0.05f;
            arm.Palm = Quaternion.Inverse(frame) * (center - wrist.position);

            for (int d = 0; d < Digits.Length; d++)
            {
                for (int s = 0; s < 3; s++)
                {
                    Transform bone = Find(root, "c_" + Digits[d] + (s + 1) + "." + side);
                    if (bone == null)
                        continue;
                    Transform next = Find(root, "c_" + Digits[d] + (s + 2) + "." + side);
                    Vector3 along = next != null
                        ? (next.position - bone.position).normalized
                        : (bone.position - bone.parent.position).normalized;

                    // Fingers fold toward the palm; the thumb folds across it, toward the little finger.
                    Vector3 goal = d == Thumb ? (palm - thumbSide * 0.8f).normalized : palm;
                    Vector3 axis = Vector3.Cross(along, goal).normalized;
                    if (Vector3.Dot(Quaternion.AngleAxis(10f, axis) * along, goal) < Vector3.Dot(along, goal))
                        axis = -axis;

                    arm.Fingers.Add(new Finger
                    {
                        Bone = bone,
                        Rest = bone.localRotation,
                        Axis = Quaternion.Inverse(bone.rotation) * axis,
                        Digit = d,
                        Segment = s
                    });
                }
            }
            return arm;
        }

        /// <summary>Shrinks a gameplay hand to the real hand's length and hides it. Its grip points and collider scale with it.</summary>
        static void FitHand(TitanHand hand, Arm arm)
        {
            if (hand == null || arm == null || hand.visual == null)
                return;

            float real = arm.Palm.magnitude * 2f;
            Bounds local = default;
            bool any = false;
            foreach (Renderer r in hand.visual.GetComponentsInChildren<Renderer>(true))
            {
                Bounds b = r.bounds;
                Vector3 size = hand.transform.InverseTransformVector(b.size);
                var lb = new Bounds(hand.transform.InverseTransformPoint(b.center), new Vector3(Mathf.Abs(size.x), Mathf.Abs(size.y), Mathf.Abs(size.z)));
                if (any) local.Encapsulate(lb); else local = lb;
                any = true;
                r.enabled = false;
            }
            if (!any || local.size.z < 0.01f)
                return;

            float k = real / local.size.z;
            hand.visual.localScale *= k;
            hand.visual.localPosition *= k;
            foreach (BoxCollider box in hand.GetComponents<BoxCollider>())
            {
                box.center *= k;
                box.size *= k;
            }
        }

        void LateUpdate()
        {
            if (_rigs.Count == 0)
                return;

            Quaternion yaw = Quaternion.Euler(0f, transform.eulerAngles.y, 0f);
            Vector3 right = yaw * Vector3.right;
            Rig main = _rigs[0];
            foreach (Rig rig in _rigs)
                rig.Hips.localPosition = rig.HipsRest;

            // Where each wrist has to be, and how far the waist must bow to get it there.
            var wristGoal = new Vector3[2];
            var wristTurn = new Quaternion[2];
            float needed = 0f;
            for (int a = 0; a < 2; a++)
            {
                Arm arm = main.Arms[a];
                if (arm == null)
                    continue;
                Transform target = arm.Hand.transform;
                Quaternion frame = Quaternion.LookRotation(target.forward, -target.up);
                wristTurn[a] = frame * Quaternion.Inverse(arm.Frame);
                wristGoal[a] = target.position - frame * arm.Palm;
                needed = Mathf.Max(needed, NeededBend(main, arm, wristGoal[a], right));
            }

            // Bow fast, straighten slowly: a slam has to land, standing up can take its time.
            float smooth = needed > _bend ? 0.08f : 0.28f;
            _bend = Mathf.SmoothDamp(_bend, needed, ref _bendVelocity, smooth);
            float crouch = Crouch(_bend);

            Vector3 headBefore = main.Head != null ? main.Head.position : transform.position;
            for (int r = 0; r < _rigs.Count; r++)
            {
                Rig rig = _rigs[r];
                Pose(rig, _bend, crouch, right);
                for (int a = 0; a < 2; a++)
                {
                    if (rig.Arms[a] != null)
                        Reach(rig.Arms[a], wristGoal[a], wristTurn[a], yaw);
                }
            }

            Vector3 shift = main.Head != null ? transform.InverseTransformVector(main.Head.position - headBefore) : Vector3.zero;
            _lean = Vector3.SmoothDamp(_lean, Vector3.ClampMagnitude(new Vector3(shift.x * cameraFollow, shift.y * cameraFollow, shift.z * cameraFollowForward), 2.2f), ref _leanVelocity, 0.3f);
            CameraLean = _lean;
            CameraTilt = Mathf.Lerp(CameraTilt, Mathf.Clamp(_bend - 20f, 0f, 60f) * 0.5f, 1f - Mathf.Exp(-5f * Time.deltaTime));
        }

        float Crouch(float bend) => maxCrouch * Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(crouchFrom, maxBend, bend));

        /// <summary>The smallest bow that brings the shoulder within reach of the goal.</summary>
        float NeededBend(Rig rig, Arm arm, Vector3 goal, Vector3 right)
        {
            float reach = (arm.UpperLength + arm.LowerLength) * 0.97f;
            Vector3 pivot = rig.Spine.position;
            Vector3 shoulder = arm.Upper.position - pivot;
            for (float bend = 0f; bend <= maxBend; bend += 2.5f)
            {
                Vector3 at = pivot + Vector3.down * Crouch(bend) + Quaternion.AngleAxis(bend, right) * shoulder;
                if ((goal - at).sqrMagnitude <= reach * reach)
                    return bend;
            }
            return maxBend;
        }

        void Pose(Rig rig, float bend, float crouch, Vector3 right)
        {
            rig.Hips.localPosition = rig.HipsRest;
            if (rig.Neck != null)
                rig.Neck.localRotation = rig.NeckRest;
            if (bend < 0.01f)
                return;

            // Drop the hips and fold the knees by the same amount, so the feet stay on the ground.
            rig.Hips.position += Vector3.down * crouch;
            float knee = Mathf.Acos(Mathf.Clamp(1f - crouch / rig.LegLength, -1f, 1f)) * Mathf.Rad2Deg;
            Turn(rig.ThighL, -knee, right);
            Turn(rig.ThighR, -knee, right);
            Turn(rig.ShinL, knee * 2f, right);
            Turn(rig.ShinR, knee * 2f, right);

            // Most of the bow in the lower back, the rest higher up. The head tips back to keep looking ahead.
            Turn(rig.Spine, bend * 0.62f, right);
            Turn(rig.Chest, bend * 0.38f, right);
            Turn(rig.Neck, -bend * 0.45f, right);
        }

        void Reach(Arm arm, Vector3 goal, Quaternion wristTurn, Quaternion yaw)
        {
            arm.Upper.localRotation = arm.UpperRest;
            arm.Lower.localRotation = arm.LowerRest;
            arm.Wrist.localRotation = arm.WristRest;

            Vector3 a = arm.Upper.position;
            float la = arm.UpperLength, lb = arm.LowerLength;
            Vector3 toGoal = goal - a;
            float dist = Mathf.Clamp(toGoal.magnitude, Mathf.Abs(la - lb) + 0.01f, (la + lb) * 0.999f);
            Vector3 dir = toGoal.sqrMagnitude > 1e-6f ? toGoal.normalized : yaw * Vector3.forward;

            // Elbows out and back, like leaning on a table.
            Vector3 pole = yaw * new Vector3(arm.Side * 0.85f, -0.35f, -0.6f);
            Vector3 bendDir = Vector3.ProjectOnPlane(pole, dir);
            if (bendDir.sqrMagnitude < 1e-4f)
                bendDir = Vector3.ProjectOnPlane(yaw * Vector3.down, dir);
            bendDir.Normalize();

            float cos = Mathf.Clamp((la * la + dist * dist - lb * lb) / (2f * la * dist), -1f, 1f);
            Vector3 elbow = a + dir * (cos * la) + bendDir * (Mathf.Sqrt(1f - cos * cos) * la);

            arm.Upper.rotation = Quaternion.FromToRotation(arm.Lower.position - a, elbow - a) * arm.Upper.rotation;
            Vector3 hand = a + dir * dist;
            Vector3 b = arm.Lower.position;
            arm.Lower.rotation = Quaternion.FromToRotation(arm.Wrist.position - b, hand - b) * arm.Lower.rotation;
            arm.Wrist.rotation = wristTurn;

            TitanHand source = arm.Hand;
            for (int i = 0; i < arm.Fingers.Count; i++)
            {
                Finger f = arm.Fingers[i];
                float max = f.Digit == Thumb ? ThumbMax[f.Segment] : FingerMax[f.Segment];
                f.Bone.localRotation = f.Rest * Quaternion.AngleAxis(source.CurlOf(f.Digit) * max, f.Axis);
            }
        }

        static void Turn(Transform bone, float degrees, Vector3 worldAxis)
        {
            if (bone == null || Mathf.Abs(degrees) < 0.001f)
                return;
            bone.rotation = Quaternion.AngleAxis(degrees, worldAxis) * bone.rotation;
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
    }
}
