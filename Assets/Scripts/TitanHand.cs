using System;
using System.Collections.Generic;
using UnityEngine;

namespace Titanica
{
    /// <summary>
    /// One giant hand. While active it hangs over the cursor point; the other one rests by the titan's chest.
    ///
    /// Moves (the controller routes keys here):
    ///   Slam   (R / left click)  fist drops on the point. Inside smashRadius dies, a wider ring is knocked down.
    ///   Grab   (G)               reach in thumb-up and close the fist round someone's waist, like a lollipop.
    ///     then G                 crush: squeeze, gore burst, the corpse is tossed away.
    ///     then E / right click   throw where you look. The body bowls over anyone it hits.
    ///     then R                 juggle: toss it up, R bats it back up each time it comes down, G catches it.
    ///     then Q                 hammer spin: whirl it overhead and let go, much further than a throw.
    ///   Flick  (F)               thumb loads the middle finger behind someone, then snaps it out.
    ///   Poke   (Q)               index finger jab. Knocks them flying without killing them.
    ///   Clap   (C, both hands)   see StartClap.
    ///
    /// The hand is animated, not keyframed: each finger has its own curl that eases toward a pose, the wrist rides on
    /// a spring so it overshoots and settles, and the hands bob and swing with the titan's walk.
    /// </summary>
    public class TitanHand : MonoBehaviour
    {
        public Transform restAnchor;
        [Tooltip("The hand model. Its finger bones are posed every frame.")]
        public Transform visual;
        public float hoverHeight = 3.6f;
        [Tooltip("The resting hover sits this far back from the slam point, toward the giant, so it doesn't need a deep bow.")]
        public float hoverPullback = 1.2f;
        public float followSmoothTime = 0.22f;
        public float restSmoothTime = 0.3f;
        public float slamSpeed = 38f;
        public float smashRadius = 4.6f;
        public float smashForce = 22f;
        public float smashUpward = 1.35f;
        public float smashCooldown = 0.5f;
        [Tooltip("Enemies out to this multiple of smashRadius are knocked down but survive.")]
        public float shockwaveScale = 2.4f;
        [Tooltip("Flip if the fingers curl toward the back of the hand.")]
        public float curlSign = -1f;
        [Tooltip("Flip if the thumb folds up instead of under the palm.")]
        public float thumbSign = 1f;

        [Header("Grab and friends")]
        public float grabRadius = 4f;
        public float throwSpeed = 32f;
        public float flickSpeed = 30f;
        public float juggleLift = 13f;
        public float pokeSpeed = 14f;
        public float clapRadius = 2.8f;


        public bool IsActive { get; private set; }
        // Recovering counts as free: a new move can start before the hand is fully back. No cooldowns.
        public bool IsBusy => _phase != Phase.Follow && _phase != Phase.Recover;
        public bool IsHolding => _phase == Phase.Hold;
        public bool IsJuggling => _phase == Phase.Juggle;

        public event Action<Vector3> Impacted;

        enum Phase
        {
            Follow,
            Windup,
            Slam,
            Recover,
            Reach,
            Hold,
            Spin,
            Juggle,
            Flick,
            Poke,
            ClapOpen,
            ClapShut
        }

        // ---------- Finger posing ----------

        const int Thumb = 0, Index = 1, Middle = 2, Ring = 3, Little = 4;

        /// <summary>A curl per digit (thumb, index, middle, ring, little) plus how far the fingers fan apart.</summary>
        struct Pose
        {
            public float T, I, M, R, L, Spread;

            public Pose(float t, float i, float m, float r, float l, float spread)
            {
                T = t;
                I = i;
                M = m;
                R = r;
                L = l;
                Spread = spread;
            }

            public float this[int digit] => digit == Thumb ? T : digit == Index ? I : digit == Middle ? M : digit == Ring ? R : L;
        }

        // Real hands never rest flat: each finger toward the little one curls a bit more.
        static readonly Pose Relaxed = new Pose(0.25f, 0.18f, 0.26f, 0.34f, 0.42f, 0.25f);
        static readonly Pose Ready = new Pose(0.1f, 0.06f, 0.1f, 0.15f, 0.2f, 0.65f);
        static readonly Pose Open = new Pose(-0.15f, -0.04f, -0.04f, -0.02f, 0f, 1f);
        static readonly Pose Fist = new Pose(1f, 1f, 1f, 1f, 1f, 0f);
        static readonly Pose Grip = new Pose(0.85f, 0.8f, 0.82f, 0.84f, 0.86f, 0f);
        static readonly Pose FlickLoaded = new Pose(1f, 0.3f, 1f, 0.4f, 0.48f, 0.3f);
        static readonly Pose FlickSnapped = new Pose(0.3f, 0.3f, -0.12f, 0.4f, 0.48f, 0.3f);
        static readonly Pose Point = new Pose(0.75f, -0.05f, 1f, 1f, 1f, 0f);
        static readonly Pose Flat = new Pose(0f, 0f, 0f, 0.02f, 0.04f, 0.15f);
        static readonly Pose Cup = new Pose(0.3f, 0.3f, 0.32f, 0.34f, 0.36f, 0.1f);

        // Degrees at full curl, per segment from the knuckle out.
        static readonly float[] FingerDegrees = { 72f, 92f, 60f };
        static readonly float[] ThumbDegrees = { 40f, 55f, 0f };
        // Fan angle at full spread. Index leans toward the thumb, the little finger away.
        static readonly float[] SpreadDegrees = { 0f, 9f, 2f, -5f, -12f };
        // Closing speeds. The little finger leads, so a fist rolls shut instead of snapping like a trap.
        static readonly float[] CurlSpeeds = { 7f, 8.5f, 9.5f, 10.5f, 11.5f };

        struct Joint
        {
            public Transform Bone;
            public Quaternion Rest;
            public Vector3 CurlAxis;
            public Vector3 SpreadAxis;
            public int Digit;
            public int Segment;
        }

        readonly List<Joint> _joints = new List<Joint>();
        readonly float[] _curl = new float[5];
        Pose _pose = Relaxed;
        float _spread;
        float _curlRate = 1f;
        Transform _middleKnuckle;
        Transform _indexTip;
        readonly List<Transform> _gripBones = new List<Transform>();

        // ---------- State ----------

        Phase _phase = Phase.Follow;
        Vector3 _groundPoint;
        Vector3 _velocity;
        Vector3 _restScale;
        float _windupUntil;
        float _slamUntil;
        float _cooldownUntil;
        bool _hasPoint;
        float _queuedUntil;
        Vector3 _lastPos;
        Vector3 _smoothedMotion;
        float _side = 1f;
        float _seed;
        float _walkPhase;
        Collider[] _myColliders;
        Camera _camera;

        // Wrist angles (pitch, yaw, roll) on an underdamped spring, so moves overshoot a little and settle.
        Vector3 _wrist;
        Vector3 _wristVelocity;

        Enemy _target;
        GolemPart _part;
        float _phaseStarted;
        float _phaseUntil;
        bool _snapped;
        int _juggles;
        float _juggleStarted;
        float _nextBat;
        Vector3 _from;
        Vector3 _clapCenter;
        bool _clapLeader;

        const float InputBuffer = 0.22f;

        // Each ragdoll carries about fifteen bone colliders, plus corpses and scenery.
        static readonly Collider[] Hits = new Collider[512];
        static readonly List<Enemy> Struck = new List<Enemy>(32);

        void Awake()
        {
            _restScale = transform.localScale;
            _myColliders = GetComponentsInChildren<Collider>();
            _seed = UnityEngine.Random.value * 100f;
            CacheFingers();
        }

        void Start()
        {
            if (restAnchor != null)
                transform.position = restAnchor.position;
            _lastPos = transform.position;

            Transform body = transform.parent;
            if (restAnchor != null && body != null)
                _side = Mathf.Sign(body.InverseTransformPoint(restAnchor.position).x);
            _wrist = new Vector3(4f, -_side * 12f, -_side * 32f);
            for (int i = 0; i < 5; i++)
                _curl[i] = Relaxed[i];

            // The hand is a solid that shoves bodies around, but it must never snag the titan that carries it.
            var titan = GetComponentInParent<CharacterController>();
            if (titan != null)
            {
                foreach (Collider mine in _myColliders)
                    Physics.IgnoreCollision(mine, titan, true);
            }
        }

        void CacheFingers()
        {
            _joints.Clear();
            _gripBones.Clear();
            if (visual == null)
                return;

            foreach (Transform bone in visual.GetComponentsInChildren<Transform>(true))
            {
                string n = bone.name;
                int digit = n.StartsWith("Thumb") ? Thumb
                    : n.StartsWith("Index") ? Index
                    : n.StartsWith("Middle") ? Middle
                    : n.StartsWith("Ring") ? Ring
                    : n.StartsWith("Little") ? Little
                    : -1;
                if (digit < 0 || bone.parent == null)
                    continue;

                int segment = n.EndsWith("2") ? 1 : n.EndsWith("3") ? 2 : 0;

                // Axes are written in the hand model's own space, which is the same for both hands
                // (the left one is mirrored by its scale), then carried into this bone's parent space.
                Quaternion toParent = Quaternion.Inverse(visual.rotation) * bone.parent.rotation;
                Quaternion fromVisual = Quaternion.Inverse(toParent);
                Vector3 curlAxis = digit == Thumb
                    ? new Vector3(0f, -0.35f, 1f).normalized * thumbSign
                    : Vector3.right * curlSign;

                _joints.Add(new Joint
                {
                    Bone = bone,
                    Rest = bone.localRotation,
                    CurlAxis = fromVisual * curlAxis,
                    SpreadAxis = fromVisual * Vector3.up,
                    Digit = digit,
                    Segment = segment
                });

                if (digit == Middle && segment == 0)
                    _middleKnuckle = bone;
                if (digit == Index && segment == 2)
                    _indexTip = bone;
                if (digit != Thumb && segment >= 1)
                    _gripBones.Add(bone);
            }
        }

        public void SetActive(bool active)
        {
            IsActive = active;
            if (!active)
                _queuedUntil = 0f;
        }

        public void SetGroundPoint(Vector3 groundPoint)
        {
            _groundPoint = groundPoint;
            _hasPoint = true;
        }

        // ---------- Input entry points ----------

        /// <summary>R or left click. Slam normally, juggle a held body, bat a juggled one.</summary>
        public void PressSmash()
        {
            if (IsHolding)
                StartJuggle();
            else if (IsJuggling)
                Bat();
            else
                TrySmash();
        }

        /// <summary>E or right click. Throws a held body. Returns false when there is nothing to throw, so the controller can swap hands.</summary>
        public bool PressSwap()
        {
            if (!IsHolding)
                return false;
            Throw();
            return true;
        }

        /// <summary>G. Grab, crush what is held, or catch a juggled body.</summary>
        public void PressGrab()
        {
            if (IsHolding)
                Crush();
            else if (IsJuggling)
                Catch();
            else if (_phase == Phase.Follow && IsActive)
                TryGrab();
        }

        /// <summary>F. A middle-finger flick at whoever is under the hand.</summary>
        public void PressFlick()
        {
            if (_phase != Phase.Follow || !IsActive || !_hasPoint)
                return;

            // A golem part under the crosshair wins: the flick is the only thing that knocks them loose.
            _part = GolemPart.Aimed(AimRay(), transform.parent != null ? transform.parent.position : transform.position);
            _target = _part != null ? null : FindTarget(_groundPoint, grabRadius);
            Begin(Phase.Flick, _part != null ? 0.9f : _target != null ? 0.55f : 0.3f);
            _snapped = false;
        }

        /// <summary>Q. Poke with the index finger, or whirl a held body overhead and let it fly.</summary>
        public void PressPoke()
        {
            if (IsHolding)
            {
                Begin(Phase.Spin, 0.75f);
                _from = transform.position;
                return;
            }

            if (_phase != Phase.Follow || !IsActive || !_hasPoint)
                return;
            _target = FindTarget(_groundPoint, grabRadius);
            Begin(Phase.Poke, 0.4f);
            _from = transform.position;
            _snapped = false;
        }

        public bool CanClap => _phase == Phase.Follow || _phase == Phase.Recover;

        /// <summary>
        /// C. Both hands swing out to either side of the point, palms facing, then slap together.
        /// The leader does the damage, so a clap only counts once.
        /// </summary>
        public void StartClap(Vector3 groundPoint, bool leader)
        {
            if (!CanClap)
                return;
            _queuedUntil = 0f;
            _clapCenter = groundPoint + Vector3.up * 1.7f;
            _clapLeader = leader;
            _from = transform.position;
            Begin(Phase.ClapOpen, 0.26f);
        }

        public bool TrySmash()
        {
            if (!IsActive || IsBusy || !_hasPoint || Time.time < _cooldownUntil)
            {
                // Remember a press that lands a little early, so mashing never eats a slam.
                if (IsActive && !IsHolding && !IsJuggling)
                    _queuedUntil = Time.time + InputBuffer;
                return false;
            }

            _queuedUntil = 0f;
            _phase = Phase.Windup;
            _windupUntil = Time.time + 0.14f;
            _velocity = Vector3.zero;
            return true;
        }

        void Begin(Phase phase, float duration)
        {
            _phase = phase;
            _phaseStarted = Time.time;
            _phaseUntil = Time.time + duration;
            _velocity = Vector3.zero;
        }

        // ---------- Grab family ----------

        void TryGrab()
        {
            if (!_hasPoint)
                return;
            _target = FindTarget(_groundPoint, grabRadius);
            if (_target == null)
                return;
            Begin(Phase.Reach, 0.4f);
        }

        void Crush()
        {
            Enemy victim = _target;
            _target = null;
            EndMove(0.3f);
            if (victim == null)
                return;

            // Squeeze shut in one go, then spring open as the goo flies.
            SnapCurl(1f);
            SetPose(Open, 0.6f);
            transform.localScale = new Vector3(_restScale.x * 0.85f, _restScale.y * 1.3f, _restScale.z * 0.85f);
            _wristVelocity += new Vector3(0f, 0f, _side * 160f);
            if (victim.gore == Enemy.GoreKind.Bones)
            {
                // A skeleton bursts right there in the fist.
                victim.Shatter(FlatForward() * 6f);
                CombatEvents.RaiseCrushed(victim);
                return;
            }

            Vector3 at = victim.BodyPosition;
            GoreFX.Burst(at, victim.gore, 1f, FlatForward() * 6f);
            // What is left gets tossed off to the side, and still bowls over whatever it lands on.
            Vector3 toss = Quaternion.AngleAxis(UnityEngine.Random.Range(-35f, 35f), Vector3.up) * FlatForward() * 11f + Vector3.up * 7f;
            victim.Fling(toss, true, true);
            CombatEvents.RaiseCrushed(victim);
        }

        void Throw()
        {
            Enemy victim = _target;
            _target = null;
            EndMove(0.25f);
            if (victim == null)
                return;

            Vector3 aim = AimDirection();
            aim.y = Mathf.Max(aim.y, -0.15f);
            victim.Fling(aim.normalized * throwSpeed + Vector3.up * 5f, true, true);
            // Fingers fly open and the wrist follows through.
            SnapCurl(0f);
            SetPose(Open, 1f);
            _wristVelocity += new Vector3(520f, 0f, 0f);
            _velocity = (aim.normalized + Vector3.up * 0.2f) * 14f;
            CombatEvents.RaiseThrown(victim);
        }

        void SpinRelease()
        {
            Enemy victim = _target;
            _target = null;
            EndMove(0.35f);
            if (victim == null)
                return;

            Vector3 aim = AimDirection();
            aim.y = Mathf.Max(aim.y, 0.05f);
            victim.Fling(aim.normalized * throwSpeed * 1.5f + Vector3.up * 7f, true, true);
            SnapCurl(0f);
            SetPose(Open, 1f);
            _wristVelocity += new Vector3(600f, 0f, 0f);
            CombatEvents.RaiseSpinThrown(victim);
        }

        void StartJuggle()
        {
            if (_target == null)
            {
                EndMove(0.2f);
                return;
            }

            _target.Fling(Vector3.up * juggleLift + FlatForward() * 1.2f, false, false, 30f);
            _phase = Phase.Juggle;
            _juggles = 0;
            _juggleStarted = Time.time;
            _nextBat = Time.time + 0.35f;
            _velocity = Vector3.zero;
            SnapCurl(0f);
            _wristVelocity += new Vector3(-420f, 0f, 0f);
        }

        void Bat()
        {
            if (_target == null || !_target.IsAlive || Time.time < _nextBat)
                return;

            float above = _target.BodyPosition.y - transform.position.y;
            if (above < -1.8f || above > 6f)
                return;

            _juggles++;
            Vector2 drift = UnityEngine.Random.insideUnitCircle * 1.6f;
            float lift = juggleLift + Mathf.Min(_juggles, 8) * 0.6f;
            _target.Fling(Vector3.up * lift + new Vector3(drift.x, 0f, drift.y), false, false, 30f);
            _nextBat = Time.time + 0.3f;
            _wristVelocity += new Vector3(-480f, 0f, 0f);
            transform.localScale = new Vector3(_restScale.x * 1.15f, _restScale.y * 0.85f, _restScale.z * 1.15f);
            CombatEvents.RaiseJuggleHit(_juggles);
        }

        void Catch()
        {
            if (_target == null || !_target.IsAlive)
                return;
            if (Vector3.Distance(_target.BodyPosition, GripPoint()) > 5.5f)
                return;
            if (_target.Grab())
            {
                _target.IgnoreCollisionsWith(_myColliders);
                _phase = Phase.Hold;
                CombatEvents.RaiseGrabbed(_target);
            }
        }

        void DropJuggle()
        {
            Enemy victim = _target;
            int count = _juggles;
            _target = null;
            EndMove(0.25f);
            if (victim == null)
                return;

            if (count >= 1 && victim.IsAlive)
            {
                // A skeleton shatters by itself as it dies.
                if (victim.gore != Enemy.GoreKind.Bones)
                    GoreFX.Burst(victim.BodyPosition, victim.gore, 0.6f);
                victim.Kill();
            }
            else
            {
                victim.SetDownFor(1.2f);
            }

            CombatEvents.RaiseJuggleDropped(count);
        }

        /// <summary>Moves have no cooldown: the next one can start the moment this one is done.</summary>
        void EndMove(float cooldown)
        {
            _phase = Phase.Recover;
            _cooldownUntil = Time.time;
            _velocity = Vector3.zero;
        }

        Enemy FindTarget(Vector3 center, float radius)
        {
            int count = Physics.OverlapSphereNonAlloc(center + Vector3.up, radius, Hits, ~0, QueryTriggerInteraction.Ignore);
            Enemy best = null;
            float bestDistance = float.MaxValue;
            var flat = new Vector2(center.x, center.z);
            for (int i = 0; i < count; i++)
            {
                Enemy enemy = Enemy.FromCollider(Hits[i]);
                if (enemy == null || !enemy.IsAlive || enemy.IsHeld)
                    continue;
                Vector3 body = enemy.BodyPosition;
                float d = Vector2.Distance(flat, new Vector2(body.x, body.z));
                if (d < bestDistance)
                {
                    bestDistance = d;
                    best = enemy;
                }
            }

            return best;
        }

        Ray AimRay()
        {
            if (_camera == null)
                _camera = Camera.main;
            return _camera != null
                ? _camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f))
                : new Ray(transform.position, FlatForward());
        }

        /// <summary>
        /// A rock coming at the titan's face: the hand whips up to the spot and swats it.
        /// Pure show; the rock decides for itself that it was blocked.
        /// </summary>
        public void Bat(Vector3 point)
        {
            if (_phase == Phase.Hold || _phase == Phase.Juggle)
                return;
            transform.position = Vector3.Lerp(transform.position, point, 0.75f);
            _velocity = (point - transform.position) * 4f;
            _wristVelocity += new Vector3(-300f, 0f, 0f);
        }

        Vector3 AimDirection()
        {
            if (_camera == null)
                _camera = Camera.main;
            return _camera != null ? _camera.transform.forward : FlatForward();
        }

        Vector3 FlatForward()
        {
            Vector3 f = transform.parent != null ? transform.parent.forward : Vector3.forward;
            f.y = 0f;
            return f.sqrMagnitude > 0.001f ? f.normalized : Vector3.forward;
        }

        /// <summary>The hollow inside the curled fingers: where a held body's waist goes.</summary>
        Vector3 GripPoint()
        {
            if (_gripBones.Count == 0)
                return transform.position;
            Vector3 sum = Vector3.zero;
            for (int i = 0; i < _gripBones.Count; i++)
                sum += _gripBones[i].position;
            return sum / _gripBones.Count;
        }

        // ---------- Frame ----------

        /// <summary>Drops whatever the hand was doing and goes back to following, for when the stage is cleared under it.</summary>
        public void ResetHand()
        {
            _target = null;
            _phase = Phase.Follow;
            _velocity = Vector3.zero;
            SetPose(IsActive ? Ready : Relaxed);
        }

                // ---------- Online ----------

        /// <summary>On the mage's machine the hand only mirrors the host: SetNetState feeds it.</summary>
        public bool Puppet { get; set; }

        /// <summary>Stunned by a fireball: the hand sags and goes slack until the titan shakes it off.</summary>
        public bool Dazed { get; set; }

        Vector3 _netPos;
        Quaternion _netRot = Quaternion.identity;
        bool _netFresh;

        public float CurlOf(int digit) => _curl[digit];
        public float SpreadAmount => _spread;

        public void SetNetState(Vector3 position, Quaternion rotation, float thumb, float index, float middle, float ring, float little, float spread)
        {
            _netPos = position;
            _netRot = rotation;
            _curl[Thumb] = thumb;
            _curl[Index] = index;
            _curl[Middle] = middle;
            _curl[Ring] = ring;
            _curl[Little] = little;
            _spread = spread;
            if (!_netFresh)
            {
                transform.position = position;
                transform.rotation = rotation;
                _netFresh = true;
            }
        }

        void UpdatePuppet(float dt)
        {
            float k = 1f - Mathf.Exp(-18f * dt);
            transform.position = Vector3.Lerp(transform.position, _netPos, k);
            transform.rotation = Quaternion.Slerp(transform.rotation, _netRot, k);
            PoseFingers(dt);
        }

        void Update()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f)
                return;

            if (Puppet)
            {
                UpdatePuppet(dt);
                return;
            }

            if (_queuedUntil > 0f && Time.time <= _queuedUntil && !IsBusy && Time.time >= _cooldownUntil)
                TrySmash();
            else if (Time.time > _queuedUntil)
                _queuedUntil = 0f;

            Vector3 hover = _groundPoint + Vector3.up * hoverHeight - FlatForward() * hoverPullback;
            Vector3 home = restAnchor != null ? restAnchor.position : hover;
            Quaternion yaw = transform.parent != null
                ? Quaternion.Euler(0f, transform.parent.eulerAngles.y, 0f)
                : Quaternion.identity;
            Vector3 sway = Sway(yaw, dt);

            // Wrist angles for this frame: pitch (+ tips the fingers down), yaw (+ turns them right), roll.
            // A negative roll times _side brings the thumb up, the way a resting hand sits.
            float pitch = 10f;
            float turn = -_side * 6f;
            float roll = -_side * 18f;
            float stiffness = 140f;

            switch (_phase)
            {
                case Phase.Follow:
                    if (Dazed)
                    {
                        // Slack and sagging, swaying like the titan is seeing stars.
                        float t = Time.time * 2.2f + _seed;
                        Vector3 woozy = yaw * new Vector3(Mathf.Sin(t) * 0.8f, Mathf.Sin(t * 1.3f) * 0.3f, 0f);
                        Drift(home + Vector3.down * 1.8f + woozy, 0.35f);
                        SetPose(Relaxed, 0.5f);
                        pitch = 38f;
                        roll = -_side * 50f + Mathf.Sin(t * 0.7f) * 15f;
                    }
                    else if (IsActive)
                    {
                        Drift(hover + sway, followSmoothTime);
                        SetPose(Ready);
                    }
                    else
                    {
                        Drift(home + sway, restSmoothTime);
                        SetPose(Relaxed);
                        pitch = 4f;
                        turn = -_side * 12f;
                        roll = -_side * 32f;
                    }
                    break;

                case Phase.Windup:
                    // Draw back and up, wrist cocked, fist rolling shut.
                    Drift(hover + Vector3.up * 1.6f - FlatForward() * 0.6f, 0.07f);
                    SetPose(Fist, 1.6f);
                    pitch = -34f;
                    roll = -_side * 8f;
                    stiffness = 420f;
                    if (Time.time >= _windupUntil)
                    {
                        _phase = Phase.Slam;
                        _slamUntil = Time.time + 0.32f;
                        _velocity = Vector3.zero;
                    }
                    break;

                case Phase.Slam:
                    Vector3 slamTarget = _groundPoint + Vector3.up * 0.55f;
                    transform.position = Vector3.MoveTowards(transform.position, slamTarget, slamSpeed * dt);
                    SetPose(Fist, 1.6f);
                    pitch = 26f;
                    roll = -_side * 6f;
                    stiffness = 520f;
                    if (Vector3.Distance(transform.position, slamTarget) < 0.45f || Time.time >= _slamUntil)
                        Land();
                    break;

                case Phase.Recover:
                    Vector3 back = IsActive ? hover + sway : home + sway;
                    Drift(back, 0.16f);
                    // The fist eases open again, little finger first.
                    SetPose(IsActive ? Ready : Relaxed, 0.45f);
                    pitch = 6f;
                    if (Vector3.Distance(transform.position, back) < 0.5f)
                        _phase = Phase.Follow;
                    break;

                case Phase.Reach:
                    UpdateReach(ref pitch, ref turn, ref roll, ref stiffness);
                    break;

                case Phase.Hold:
                    UpdateHold(yaw, sway, ref pitch, ref turn, ref roll);
                    break;

                case Phase.Spin:
                    UpdateSpin(yaw, ref pitch, ref turn, ref roll, ref stiffness);
                    break;

                case Phase.Juggle:
                    UpdateJuggle(ref pitch, ref turn, ref roll);
                    break;

                case Phase.Flick:
                    UpdateFlick(hover, ref pitch, ref turn, ref roll, ref stiffness);
                    break;

                case Phase.Poke:
                    UpdatePoke(hover, ref pitch, ref turn, ref roll, ref stiffness);
                    break;

                case Phase.ClapOpen:
                case Phase.ClapShut:
                    UpdateClap(yaw, ref pitch, ref turn, ref roll, ref stiffness);
                    break;
            }

            // The fingers trail the motion a little: dragging the hand down tips them up, sideways rolls the wrist.
            Vector3 motion = (transform.position - _lastPos) / dt;
            _lastPos = transform.position;
            _smoothedMotion = Vector3.Lerp(_smoothedMotion, motion, 1f - Mathf.Exp(-10f * dt));
            Vector3 local = Quaternion.Inverse(yaw) * _smoothedMotion;
            pitch += Mathf.Clamp(local.y * 0.9f - local.z * 0.35f, -22f, 22f);
            roll += Mathf.Clamp(-local.x * 1.3f, -20f, 20f);
            turn += Mathf.Clamp(-local.x * 0.5f, -12f, 12f);

            // An underdamped spring: quick, a touch of overshoot, then it settles. That's what reads as a wrist.
            float step = Mathf.Min(dt, 1f / 30f);
            float damping = 2f * Mathf.Sqrt(stiffness) * 0.62f;
            Vector3 want = new Vector3(pitch, turn, roll);
            _wristVelocity += ((want - _wrist) * stiffness - _wristVelocity * damping) * step;
            _wrist += _wristVelocity * step;
            transform.rotation = yaw * Quaternion.Euler(_wrist.x, _wrist.y, 0f) * Quaternion.Euler(0f, 0f, _wrist.z);

            transform.localScale = Vector3.Lerp(transform.localScale, _restScale, 1f - Mathf.Exp(-12f * dt));
            PoseFingers(dt);
        }

        /// <summary>Breathing bob, plus an arm swing in step with the titan's stride. Hands opposite, like real walking.</summary>
        Vector3 Sway(Quaternion yaw, float dt)
        {
            TitanController titan = TitanController.Instance;
            float walk = titan != null && titan.moveSpeed > 0f ? Mathf.Clamp01(titan.PlanarSpeed / titan.moveSpeed) : 0f;
            _walkPhase += dt * walk * Mathf.PI * 2f / 1.05f;
            float breathe = Mathf.Sin(Time.time * 1.7f + _seed) * 0.09f;
            float swing = Mathf.Sin(_walkPhase + (_side > 0f ? Mathf.PI : 0f)) * 0.5f * walk;
            float bob = Mathf.Abs(Mathf.Sin(_walkPhase)) * 0.22f * walk;
            return yaw * new Vector3(0f, breathe - bob, swing);
        }

        void UpdateReach(ref float pitch, ref float turn, ref float roll, ref float stiffness)
        {
            // Come in from the side, thumb up and fingers wide, the way you'd grab a bottle.
            SetPose(Open, 1.4f);
            pitch = 2f;
            turn = -_side * 14f;
            roll = -_side * 84f;
            stiffness = 320f;
            if (_target == null || !_target.IsAlive || _target.IsHeld)
            {
                _target = null;
                EndMove(0.1f);
                return;
            }

            Vector3 offset = GripPoint() - transform.position;
            Vector3 aim = _target.BodyPosition + Vector3.up * 0.3f - offset;
            transform.position = Vector3.MoveTowards(transform.position, aim, 48f * Time.deltaTime);
            bool there = Vector3.Distance(transform.position, aim) < 0.8f;
            if (!there && Time.time < _phaseUntil)
                return;

            if (_target.Grab())
            {
                _target.IgnoreCollisionsWith(_myColliders);
                _phase = Phase.Hold;
                SetPose(Grip, 2.2f);
                transform.localScale = new Vector3(_restScale.x * 0.9f, _restScale.y * 1.12f, _restScale.z * 0.9f);
                _wristVelocity += new Vector3(-120f, 0f, 0f);
                CombatEvents.RaiseGrabbed(_target);
            }
            else
            {
                _target = null;
                EndMove(0.1f);
            }
        }

        void UpdateHold(Quaternion yaw, Vector3 sway, ref float pitch, ref float turn, ref float roll)
        {
            // A fist held up thumb-side on top: the body sticks up out of it like a lollipop.
            SetPose(Grip, 2.2f);
            pitch = -4f;
            turn = -_side * 22f;
            roll = -_side * 90f;
            if (_target == null || !_target.IsAlive || !_target.IsHeld)
            {
                _target = null;
                EndMove(0.2f);
                return;
            }

            // Up in front of the titan's face on this hand's side, whatever the camera is aimed at.
            Transform body = transform.parent;
            Vector3 front = body != null
                ? body.position + yaw * new Vector3(_side * 1.6f, 4.6f, 3.3f)
                : transform.position;
            Drift(front + sway * 0.5f, 0.16f);

            // Little squeezes now and then, so it looks like you're actually holding on.
            float squeeze = Mathf.PerlinNoise(_seed, Time.time * 1.3f) > 0.7f ? 0.12f : 0f;
            _curl[Index] = Mathf.Max(_curl[Index], Grip.I + squeeze);
            _curl[Middle] = Mathf.Max(_curl[Middle], Grip.M + squeeze);

            _target.HoldAt(GripPoint(), yaw * Quaternion.Euler(0f, 180f, 0f));
        }

        void UpdateSpin(Quaternion yaw, ref float pitch, ref float turn, ref float roll, ref float stiffness)
        {
            SetPose(Grip, 2.2f);
            stiffness = 360f;
            if (_target == null || !_target.IsAlive || !_target.IsHeld)
            {
                _target = null;
                EndMove(0.2f);
                return;
            }

            // Two and a half laps, speeding up, then let go toward where you aim.
            float t = Mathf.Clamp01((Time.time - _phaseStarted) / (_phaseUntil - _phaseStarted));
            float laps = 2.5f * t * t;
            float angle = laps * 360f * _side;
            Transform body = transform.parent;
            // Out in front and a little above eye level, so you can watch it whirl.
            Vector3 center = body != null ? body.position + yaw * new Vector3(_side * 0.5f, 7.3f, 2.9f) : _from;
            Vector3 around = yaw * (Quaternion.Euler(0f, angle, 0f) * new Vector3(_side * 1.7f, 0f, 0f));
            transform.position = Vector3.Lerp(transform.position, center + around, Mathf.Min(1f, t * 6f + 0.25f));
            pitch = -10f;
            turn = angle;
            roll = -_side * 90f;

            _target.HoldAt(GripPoint(), yaw * Quaternion.Euler(0f, angle + 180f, 0f));
            if (t >= 1f)
                SpinRelease();
        }

        void UpdateJuggle(ref float pitch, ref float turn, ref float roll)
        {
            // Palm up, flat, under the falling body.
            SetPose(Cup);
            pitch = -8f;
            turn = 0f;
            roll = -_side * 175f;
            if (_target == null || !_target.IsAlive)
            {
                _target = null;
                EndMove(0.2f);
                return;
            }

            // Slide under the falling body so a well-timed R always connects.
            Vector3 body = _target.BodyPosition;
            Vector3 under = new Vector3(body.x, Mathf.Max(3.2f, Mathf.Min(body.y - 2.2f, 5f)), body.z);
            transform.position = Vector3.SmoothDamp(transform.position, under, ref _velocity, 0.09f, 40f);

            bool landed = body.y < 1.1f && Time.time > _nextBat;
            if (landed || Time.time - _juggleStarted > 14f)
                DropJuggle();
        }

        void UpdateFlick(Vector3 hover, ref float pitch, ref float turn, ref float roll, ref float stiffness)
        {
            stiffness = 380f;
            pitch = 4f;
            roll = -_side * 8f;

            if (_snapped)
            {
                // Hold the follow-through for a beat so the flick reads.
                SetPose(FlickSnapped);
                pitch = -12f;
                if (Time.time >= _phaseUntil)
                    EndMove(0.15f);
                return;
            }

            SetPose(FlickLoaded, 1.8f);
            Vector3 forward = FlatForward();
            bool hasTarget = _target != null && _target.IsAlive && !_target.IsHeld;
            bool hasPart = _part != null && _part.Attached;
            if (hasPart)
            {
                // Aim the flick along the line of sight, from just in front of the part.
                forward = AimDirection();
            }

            // Line the middle knuckle up just behind the target, low, so the nail swings straight through it.
            Vector3 knuckle = _middleKnuckle != null ? _middleKnuckle.position : transform.position;
            Vector3 wanted = hasPart
                ? _part.ClosestPoint(transform.position) - forward * 1.2f
                : hasTarget
                ? _target.BodyPosition - forward * 0.7f + Vector3.up * 0.15f
                : hover - Vector3.up * 1.2f;
            Vector3 aim = wanted - (knuckle - transform.position);
            transform.position = Vector3.MoveTowards(transform.position, aim, (hasPart ? 80f : 55f) * Time.deltaTime);

            // The thumb has to be loaded for a moment before it can let go. The tremble sells the tension.
            float loaded = Time.time - _phaseStarted;
            if (loaded > 0.12f)
                transform.position += UnityEngine.Random.insideUnitSphere * 0.04f;
            bool ready = loaded > 0.22f && Vector3.Distance(transform.position, aim) < 0.6f;
            if (!ready && Time.time < _phaseUntil)
                return;

            _snapped = true;
            _phaseUntil = Time.time + 0.28f;
            SnapCurl(Middle, -0.25f);
            SnapCurl(Thumb, 0.3f);
            _wristVelocity += new Vector3(-260f, 0f, 0f);

            if (hasPart)
            {
                GolemPart part = _part;
                _part = null;
                part.KnockOff(forward);
                return;
            }

            _part = null;
            if (!hasTarget)
            {
                _target = null;
                return;
            }

            Vector3 direction = Quaternion.AngleAxis(UnityEngine.Random.Range(-10f, 10f), Vector3.up) * forward;
            Enemy victim = _target;
            _target = null;
            victim.Fling(direction * flickSpeed + Vector3.up * 9f, true, true);
            GoreFX.Burst(victim.BodyPosition, victim.gore, 0.3f, direction * 8f);
            CombatEvents.RaiseFlicked(victim);
        }

        void UpdatePoke(Vector3 hover, ref float pitch, ref float turn, ref float roll, ref float stiffness)
        {
            SetPose(Point, 2f);
            pitch = 24f;
            turn = -_side * 4f;
            roll = -_side * 30f;
            stiffness = 420f;

            bool hasTarget = _target != null && _target.IsAlive && !_target.IsHeld;
            Vector3 forward = FlatForward();
            Vector3 spot = hasTarget ? _target.BodyPosition + Vector3.up * 0.2f : hover - Vector3.up * 2.5f;
            Vector3 tip = _indexTip != null ? _indexTip.position : transform.position;
            Vector3 tipOffset = tip - transform.position;
            float t = Time.time - _phaseStarted;

            if (_snapped)
            {
                // Hold the point for a beat, like you're making sure.
                if (Time.time >= _phaseUntil)
                    EndMove(0.12f);
                return;
            }

            if (t < 0.12f)
            {
                // Draw back.
                Drift(spot - forward * 1.6f + Vector3.up * 1.0f - tipOffset, 0.05f);
                return;
            }

            // Jab through the spot.
            Vector3 through = spot + forward * 0.5f - tipOffset;
            transform.position = Vector3.MoveTowards(transform.position, through, 60f * Time.deltaTime);
            if (Vector3.Distance(transform.position, through) > 0.3f && Time.time < _phaseUntil)
                return;

            _snapped = true;
            _phaseUntil = Time.time + 0.2f;
            transform.localScale = new Vector3(_restScale.x * 0.92f, _restScale.y * 0.92f, _restScale.z * 1.12f);
            if (!hasTarget)
            {
                _target = null;
                return;
            }

            Enemy victim = _target;
            _target = null;
            // A poke doesn't kill. It just sends them tumbling, and bowls over whoever they land on.
            victim.Fling(forward * pokeSpeed + Vector3.up * 6f, false, true, 2.5f);
            GoreFX.Burst(victim.BodyPosition, victim.gore, 0.12f, forward * 4f);
            CombatEvents.RaisePoked(victim);
        }

        void UpdateClap(Quaternion yaw, ref float pitch, ref float turn, ref float roll, ref float stiffness)
        {
            SetPose(Flat, 1.6f);
            pitch = -10f;
            turn = 0f;
            roll = -_side * 90f;
            stiffness = 520f;

            Vector3 side = yaw * Vector3.right * _side;
            Vector3 open = _clapCenter + side * 2.3f + Vector3.up * 0.4f;
            Vector3 shut = _clapCenter + side * 0.45f;
            float t = Mathf.Clamp01((Time.time - _phaseStarted) / (_phaseUntil - _phaseStarted));

            if (_phase == Phase.ClapOpen)
            {
                transform.position = Vector3.Lerp(_from, open, Mathf.SmoothStep(0f, 1f, t));
                if (t >= 1f)
                    Begin(Phase.ClapShut, 0.09f);
                return;
            }

            transform.position = Vector3.Lerp(open, shut, t * t);
            if (t < 1f)
                return;

            transform.localScale = new Vector3(_restScale.x * 0.8f, _restScale.y * 1.15f, _restScale.z * 1.15f);
            _wristVelocity += new Vector3(0f, -_side * 120f, 0f);
            EndMove(0.35f);
            if (_clapLeader)
                ClapHit();
        }

        void ClapHit()
        {
            Struck.Clear();
            float ring = clapRadius * 3.2f;
            EarthGolem.BonkNear(_clapCenter, ring);
            int count = Physics.OverlapSphereNonAlloc(_clapCenter, ring, Hits, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Enemy enemy = Enemy.FromCollider(Hits[i]);
                if (enemy == null || !enemy.IsAlive || enemy.IsHeld || Struck.Contains(enemy))
                    continue;
                Struck.Add(enemy);
            }

            int kills = 0;
            var center = new Vector2(_clapCenter.x, _clapCenter.z);
            for (int i = 0; i < Struck.Count; i++)
            {
                Enemy enemy = Struck[i];
                Vector3 at = enemy.BodyPosition;
                if (Vector2.Distance(center, new Vector2(at.x, at.z)) <= clapRadius)
                {
                    if (enemy.AbsorbHit(_clapCenter))
                        continue;
                    if (enemy.gore == Enemy.GoreKind.Bones)
                    {
                        enemy.Shatter(Vector3.up * 5f);
                    }
                    else
                    {
                        GoreFX.Burst(at, enemy.gore, 0.85f, Vector3.up * 5f);
                        enemy.Fling(Vector3.up * 5f + UnityEngine.Random.insideUnitSphere * 2f, true, false);
                    }

                    kills++;
                }
                else
                {
                    // The air between the palms has to go somewhere.
                    enemy.Knock(_clapCenter, smashForce * 0.3f, ring, 0.5f, 1.4f);
                }
            }

            Impacted?.Invoke(_clapCenter);
            CombatEvents.RaiseClapped(kills);
        }

        // ---------- Fingers ----------

        void SetPose(Pose pose, float rate = 1f)
        {
            _pose = pose;
            _curlRate = rate;
        }

        void SnapCurl(float value)
        {
            for (int i = 0; i < 5; i++)
                _curl[i] = value;
        }

        void SnapCurl(int digit, float value) => _curl[digit] = value;

        void PoseFingers(float dt)
        {
            if (!Puppet)
            {
                for (int d = 0; d < 5; d++)
                    _curl[d] = Mathf.MoveTowards(_curl[d], _pose[d], CurlSpeeds[d] * 0.42f * _curlRate * dt);
                _spread = Mathf.MoveTowards(_spread, _pose.Spread, 3f * _curlRate * dt);
            }

            // Resting fingers are never perfectly still.
            bool idle = _phase == Phase.Follow || _phase == Phase.Recover;
            float t = Time.time * 0.6f;

            for (int i = 0; i < _joints.Count; i++)
            {
                Joint j = _joints[i];
                if (j.Bone == null)
                    continue;

                float curl = _curl[j.Digit];
                if (idle)
                    curl += (Mathf.PerlinNoise(_seed + j.Digit * 3.1f, t) - 0.5f) * 0.12f;

                float degrees = j.Digit == Thumb ? ThumbDegrees[j.Segment] : FingerDegrees[j.Segment];
                // Thumbs spread by swinging out, against their curl.
                if (j.Digit == Thumb && j.Segment == 0)
                    curl -= _spread * 0.35f;

                Quaternion rotation = Quaternion.AngleAxis(degrees * curl, j.CurlAxis);
                if (j.Segment == 0 && j.Digit != Thumb)
                    rotation = rotation * Quaternion.AngleAxis(SpreadDegrees[j.Digit] * _spread, j.SpreadAxis);
                j.Bone.localRotation = rotation * j.Rest;
            }
        }

        void Drift(Vector3 target, float smoothTime)
        {
            transform.position = Vector3.SmoothDamp(transform.position, target, ref _velocity, smoothTime, 40f);
        }

        void Land()
        {
            _phase = Phase.Recover;
            _cooldownUntil = Time.time;
            _velocity = Vector3.zero;
            transform.localScale = new Vector3(_restScale.x * 1.3f, _restScale.y * 0.6f, _restScale.z * 1.3f);
            _wristVelocity += new Vector3(-260f, 0f, 0f);

            Struck.Clear();
            float outer = smashRadius * shockwaveScale;
            int count = Physics.OverlapSphereNonAlloc(_groundPoint, outer, Hits, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Enemy enemy = Enemy.FromCollider(Hits[i]);
                if (enemy == null || !enemy.IsAlive || enemy.IsHeld || Struck.Contains(enemy))
                    continue;
                Struck.Add(enemy);
            }

            int kills = 0;
            for (int i = 0; i < Struck.Count; i++)
            {
                Enemy enemy = Struck[i];
                Vector3 at = enemy.BodyPosition;
                at.y = 0f;
                float dist = Vector3.Distance(at, new Vector3(_groundPoint.x, 0f, _groundPoint.z));
                if (dist <= smashRadius)
                {
                    enemy.Smash(_groundPoint, smashForce, smashRadius, smashUpward);
                    kills++;
                }
                else
                {
                    enemy.Knock(_groundPoint, smashForce * 0.35f, outer, 0.9f, 1.7f);
                }
            }

            // Corpses already on the ground get bounced again. Cheap and very satisfying.
            for (int i = 0; i < count; i++)
            {
                Rigidbody body = Hits[i].attachedRigidbody;
                if (body == null || body.isKinematic)
                    continue;
                Enemy owner = Enemy.FromCollider(Hits[i]);
                if (owner != null && owner.IsAlive)
                    continue;
                body.AddExplosionForce(smashForce * 0.25f, _groundPoint, outer, 1.2f, ForceMode.Impulse);
            }

            EarthGolem.BonkNear(_groundPoint, outer);
            Impacted?.Invoke(_groundPoint);
            CombatEvents.RaiseSlammed(kills);
        }
    }
}
