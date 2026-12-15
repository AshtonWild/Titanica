using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;

namespace Titanica
{
    /// <summary>
    /// A wobbly physics puppet. The root object is an invisible nav agent that walks the route.
    /// The visible body (the child named Placeholders) is a live ragdoll: at spawn it leaves the hierarchy,
    /// every bone becomes a real rigidbody, and soft joint motors pull the limbs toward a procedural walk.
    /// Its hips are steered toward the agent with velocity blending, so it sways, lags and stumbles.
    /// Knock() cuts the muscles for a moment and it flops, then hauls itself back up.
    /// Smash() cuts them for good.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(NavMeshAgent))]
    [RequireComponent(typeof(Animator))]
    public class Enemy : MonoBehaviour
    {
        [Header("Tune")]
        public float speed = 3.5f;
        public float maxHealth = 30f;
        public float damage = 8f;
        public float attackRange = 4.2f;
        public float attackInterval = 1.15f;

        [Header("Wobble")]
        [Tooltip("Joint motor strength per kilogram of limb. Lower is floppier.")]
        public float muscleSpring = 140f;
        public float muscleDamper = 5f;
        [Tooltip("How hard the hips chase the walking route. Lower lags and sways more.")]
        public float hipGrip = 18f;

        [Header("Field")]
        public bool peaceful;

        [Tooltip("Slams this unit shrugs off. Each one absorbed knocks it flat instead of killing it.")]
        public int armor;

        /// <summary>
        /// Online, on the mage's machine: a puppet of a unit the host simulates.
        /// It runs no AI and deals no damage. RemoteSnap steers it, RemoteDie ends it.
        /// </summary>
        public bool Remote { get; set; }

        Vector3 _netRoot;
        float _netYaw;
        Vector3 _netHips;
        Vector3 _netHipsVel;
        float _netAt;
        bool _netDown;
        Vector3 _remoteVelocity;

        public enum GoreKind
        {
            Purple,
            Bones
        }

        [Tooltip("What comes out when it is crushed. Skeletons are detected by name when this is left on Purple.")]
        public GoreKind gore;

        [Header("Swap")]
        public Transform placeholders;

        public bool IsAlive => _alive;
        public bool IsKnocked => _alive && _strength < 0.5f;
        public bool IsHeld => _held;

        /// <summary>Cowering from the titan's roar: rooted to the spot and shaking.</summary>
        public bool IsFrightened => _alive && Time.time < _fearUntil;
        float _fearUntil;
        bool _fearStopped;

        /// <summary>The roar. It stops in its tracks and trembles until it wears off.</summary>
        public void Frighten(float seconds)
        {
            if (!_alive || Remote || seconds <= 0f)
                return;
            _fearUntil = Mathf.Max(_fearUntil, Time.time + seconds * UnityEngine.Random.Range(0.85f, 1.15f));
            _inRange = false;
            _fearStopped = true;
            if (_agent != null && _agent.enabled && _agent.isOnNavMesh)
            {
                _agent.isStopped = true;
                _agent.velocity = Vector3.zero;
            }
        }
        /// <summary>Where the body actually is. After a knock it can be metres from the agent.</summary>
        public Vector3 BodyPosition => _hips != null ? _hips.position : transform.position;
        public event Action Died;

        const float CorpseLifetime = 10f;

        // Skeletons never leave a corpse: they burst into bones. One killed mid-air waits until it lands.
        bool _shattered;
        bool _shatterOnLanding;
        float _limpAt;
        float _shatterDeadline;
        const float FadeDuration = 1.3f;
        const int MaxCorpses = 30;

        static readonly List<Enemy> Corpses = new List<Enemy>();

        class Muscle
        {
            public Rigidbody Body;
            public ConfigurableJoint Joint;
            public Quaternion StartLocal;
            public Quaternion JointSpace;
            public Quaternion JointSpaceInverse;
            public float Spring;
            public float Damper;
            public float SwingDegrees;
            public float SwingPhase;
            public bool AttackArm;
        }

        /// <summary>A trunk bone (hips, spine, chest, head) steered toward its standing pose so the puppet stays upright.</summary>
        struct Core
        {
            public Rigidbody Body;
            public Vector3 LocalPos;
            public Quaternion LocalRot;
            public float Grip;
        }

        static readonly string[] TrunkWords = { "root", "hips", "pelvis", "spine", "chest", "neck", "head", "scull", "skull", "body", "torso", "rider" };

        static bool IsTrunk(string boneName)
        {
            string n = boneName.ToLowerInvariant();
            for (int i = 0; i < TrunkWords.Length; i++)
            {
                if (n.StartsWith(TrunkWords[i]))
                    return true;
            }

            return false;
        }

        struct GaitBone
        {
            public string Name;
            public float Degrees;
            public float Phase;

            public GaitBone(string name, float degrees, float phase)
            {
                Name = name;
                Degrees = degrees;
                Phase = phase;
            }
        }

        // Names match the placeholder rigs, KayKit skeletons and the animal rigs. Phase keeps opposite limbs out of step.
        static readonly GaitBone[] Gait =
        {
            new GaitBone("UpperLeg.L", 30f, 0f), new GaitBone("UpperLeg.R", 30f, Mathf.PI),
            new GaitBone("LowerLeg.L", 16f, 0.6f), new GaitBone("LowerLeg.R", 16f, Mathf.PI + 0.6f),
            new GaitBone("UpperArm.L", 22f, Mathf.PI), new GaitBone("UpperArm.R", 22f, 0f),
            new GaitBone("UpperLeg.FL", 26f, 0f), new GaitBone("UpperLeg.FR", 26f, Mathf.PI),
            new GaitBone("UpperLeg.BL", 26f, Mathf.PI), new GaitBone("UpperLeg.BR", 26f, 0f),
            new GaitBone("LowerLeg.FL", 14f, 0.5f), new GaitBone("LowerLeg.FR", 14f, Mathf.PI + 0.5f),
            new GaitBone("LowerLeg.BL", 14f, Mathf.PI + 0.5f), new GaitBone("LowerLeg.BR", 14f, 0.5f),
            new GaitBone("upperleg.l", 32f, 0f), new GaitBone("upperleg.r", 32f, Mathf.PI),
            new GaitBone("lowerleg.l", 20f, 0.6f), new GaitBone("lowerleg.r", 20f, Mathf.PI + 0.6f),
            new GaitBone("upperarm.l", 26f, Mathf.PI), new GaitBone("upperarm.r", 26f, 0f),
            new GaitBone("thigh.L", 26f, 0f), new GaitBone("thigh.R", 26f, Mathf.PI),
            new GaitBone("shin.L", 14f, 0.5f), new GaitBone("shin.R", 14f, Mathf.PI + 0.5f),
            new GaitBone("front_thigh.L", 26f, Mathf.PI), new GaitBone("front_thigh.R", 26f, 0f),
            new GaitBone("front_shin.L", 14f, Mathf.PI + 0.5f), new GaitBone("front_shin.R", 14f, 0.5f),
            new GaitBone("Wing.L", 35f, 0f), new GaitBone("Wing.R", 35f, 0f)
        };

        NavMeshAgent _agent;
        Rigidbody[] _bodies;
        Collider[] _colliders;
        readonly List<Muscle> _muscles = new List<Muscle>();
        readonly List<Core> _core = new List<Core>();
        Rigidbody _hips;
        Vector3 _hipOffset;
        Quaternion _hipRotOffset;
        bool _alive = true;
        bool _released;
        float _health;
        float _nextAttack;
        float _nextRepath;
        float _wanderPause;
        bool _hasGoal;
        bool _fading;
        bool _inRange;
        float _strength = 1f;
        float _appliedStrength = -1f;
        float _knockedUntil;
        bool _down;
        float _gaitPhase;
        float _attackT = 1f;
        float _wobbleSeed;
        bool _held;
        Vector3 _holdPos;
        Quaternion _holdRot;

        public static Enemy FromCollider(Collider collider)
        {
            if (collider == null)
                return null;
            var owner = collider.GetComponentInParent<RagdollOwner>();
            if (owner != null)
                return owner.Owner;
            return collider.GetComponentInParent<Enemy>();
        }

        void Awake()
        {
            _agent = GetComponent<NavMeshAgent>();
            _wobbleSeed = UnityEngine.Random.value * 100f;
            if (gore == GoreKind.Purple && name.IndexOf("skeleton", StringComparison.OrdinalIgnoreCase) >= 0)
                gore = GoreKind.Bones;

            if (placeholders == null)
            {
                var found = transform.Find("Placeholders");
                if (found != null)
                    placeholders = found;
            }

            // The body is driven by physics now. Animation clips would fight the motors.
            foreach (Animator anim in GetComponentsInChildren<Animator>(true))
                anim.enabled = false;

            _bodies = placeholders != null ? placeholders.GetComponentsInChildren<Rigidbody>() : new Rigidbody[0];
            _colliders = placeholders != null ? placeholders.GetComponentsInChildren<Collider>() : new Collider[0];
            for (int i = 0; i < _bodies.Length; i++)
            {
                Rigidbody body = _bodies[i];
                body.isKinematic = true;
                body.useGravity = true;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                body.solverIterations = 12;
                body.solverVelocityIterations = 4;
                body.maxAngularVelocity = 40f;
                body.linearDamping = 0.05f;
                body.angularDamping = 0.6f;
            }

            BuildMuscles();
            _health = maxHealth;
        }

        void Start()
        {
            // In a built game, animals already in the scene can wake before the ground's
            // NavMesh is loaded and fail to land on it. By Start it is loaded: try again.
            if (_agent.enabled && !_agent.isOnNavMesh)
            {
                _agent.enabled = false;
                _agent.enabled = true;
            }

            _agent.speed = speed * UnityEngine.Random.Range(0.92f, 1.08f);
            _agent.acceleration = 18f;
            _agent.angularSpeed = 360f;
            _agent.stoppingDistance = peaceful ? 0.55f : attackRange * 0.72f;
            _agent.autoBraking = true;
            if (peaceful)
                _agent.speed = Mathf.Min(_agent.speed, 2.1f);

            if (!_agent.isOnNavMesh && NavMesh.SamplePosition(transform.position, out var hit, 3f, NavMesh.AllAreas))
                _agent.Warp(hit.position);

            IgnoreSelfCollisions();
            Release();
            if (Remote)
            {
                _agent.enabled = false;
                _netRoot = transform.position;
                _netYaw = transform.eulerAngles.y;
            }
        }

        void BuildMuscles()
        {
            _muscles.Clear();
            if (placeholders == null)
                return;

            for (int i = 0; i < _bodies.Length; i++)
            {
                Rigidbody body = _bodies[i];
                var character = body.GetComponent<CharacterJoint>();
                var joint = body.GetComponent<ConfigurableJoint>();
                if (character != null)
                    joint = Convert(character);

                if (joint == null || joint.connectedBody == null)
                {
                    if (_hips == null)
                        _hips = body;
                    continue;
                }

                Vector3 right = joint.axis.normalized;
                Vector3 forward = Vector3.Cross(joint.axis, joint.secondaryAxis).normalized;
                Vector3 up = Vector3.Cross(forward, right).normalized;
                Quaternion space = Quaternion.LookRotation(forward, up);

                var muscle = new Muscle
                {
                    Body = body,
                    Joint = joint,
                    StartLocal = Quaternion.Inverse(joint.connectedBody.rotation) * body.rotation,
                    JointSpace = space,
                    JointSpaceInverse = Quaternion.Inverse(space),
                    Spring = muscleSpring * Mathf.Max(0.15f, body.mass),
                    Damper = muscleDamper * Mathf.Max(0.15f, body.mass)
                };

                string boneName = body.name;
                for (int g = 0; g < Gait.Length; g++)
                {
                    if (!string.Equals(Gait[g].Name, boneName, StringComparison.OrdinalIgnoreCase))
                        continue;
                    muscle.SwingDegrees = Gait[g].Degrees;
                    muscle.SwingPhase = Gait[g].Phase;
                    break;
                }

                muscle.AttackArm = string.Equals(boneName, "upperarm.r", StringComparison.OrdinalIgnoreCase);
                _muscles.Add(muscle);
            }

            if (_hips == null && _bodies.Length > 0)
                _hips = _bodies[0];

            if (_hips != null)
            {
                _hipOffset = Quaternion.Inverse(transform.rotation) * (_hips.position - transform.position);
                _hipRotOffset = Quaternion.Inverse(transform.rotation) * _hips.rotation;
            }

            // The root bone of these rigs sits at the feet. Holding only that would leave the whole body
            // balancing on soft joints like an upside-down pendulum, and it folds. Hold the trunk too; limbs stay loose.
            _core.Clear();
            Quaternion inverse = Quaternion.Inverse(transform.rotation);
            for (int i = 0; i < _bodies.Length; i++)
            {
                Rigidbody body = _bodies[i];
                if (body != _hips && !IsTrunk(body.name))
                    continue;
                _core.Add(new Core
                {
                    Body = body,
                    LocalPos = inverse * (body.position - transform.position),
                    LocalRot = inverse * body.rotation,
                    Grip = body == _hips ? 1f : 0.55f
                });
            }
        }

        /// <summary>Character joints have no motor. Swap each one for a configurable joint with the same limits.</summary>
        static ConfigurableJoint Convert(CharacterJoint source)
        {
            GameObject go = source.gameObject;
            Rigidbody connected = source.connectedBody;
            Vector3 anchor = source.anchor;
            Vector3 connectedAnchor = source.connectedAnchor;
            Vector3 axis = source.axis;
            Vector3 swingAxis = source.swingAxis;
            float lowTwist = source.lowTwistLimit.limit;
            float highTwist = source.highTwistLimit.limit;
            float swing1 = source.swing1Limit.limit;
            float swing2 = source.swing2Limit.limit;
            DestroyImmediate(source);

            var joint = go.AddComponent<ConfigurableJoint>();
            joint.autoConfigureConnectedAnchor = false;
            joint.connectedBody = connected;
            joint.anchor = anchor;
            joint.connectedAnchor = connectedAnchor;
            joint.axis = axis;
            joint.secondaryAxis = swingAxis;
            joint.xMotion = ConfigurableJointMotion.Locked;
            joint.yMotion = ConfigurableJointMotion.Locked;
            joint.zMotion = ConfigurableJointMotion.Locked;
            joint.angularXMotion = ConfigurableJointMotion.Limited;
            joint.angularYMotion = ConfigurableJointMotion.Limited;
            joint.angularZMotion = ConfigurableJointMotion.Limited;
            joint.lowAngularXLimit = new SoftJointLimit { limit = Mathf.Min(lowTwist, -25f) };
            joint.highAngularXLimit = new SoftJointLimit { limit = Mathf.Max(highTwist, 25f) };
            joint.angularYLimit = new SoftJointLimit { limit = Mathf.Max(swing1, 40f) };
            joint.angularZLimit = new SoftJointLimit { limit = Mathf.Max(swing2, 30f) };
            joint.rotationDriveMode = RotationDriveMode.Slerp;
            joint.enableCollision = false;
            joint.enablePreprocessing = false;
            return joint;
        }

        void IgnoreSelfCollisions()
        {
            for (int a = 0; a < _colliders.Length; a++)
            {
                for (int b = a + 1; b < _colliders.Length; b++)
                    Physics.IgnoreCollision(_colliders[a], _colliders[b], true);
            }

            // The titan is a character controller. Little bodies would stop it dead, so it walks through and kicks instead.
            var titan = TitanController.Instance;
            Collider titanCollider = titan != null ? titan.GetComponent<CharacterController>() : null;
            if (titanCollider != null)
            {
                for (int i = 0; i < _colliders.Length; i++)
                    Physics.IgnoreCollision(_colliders[i], titanCollider, true);
            }
        }

        /// <summary>Unhook the body from the agent and switch the bones to live physics.</summary>
        void Release()
        {
            if (_released || placeholders == null)
                return;
            _released = true;

            var owner = placeholders.gameObject.GetComponent<RagdollOwner>();
            if (owner == null)
                owner = placeholders.gameObject.AddComponent<RagdollOwner>();
            owner.Owner = this;

            placeholders.SetParent(null, true);
            for (int i = 0; i < _bodies.Length; i++)
            {
                _bodies[i].isKinematic = false;
                _bodies[i].linearVelocity = Vector3.zero;
                _bodies[i].angularVelocity = Vector3.zero;
            }

            ApplyStrength(1f);
        }

        void Update()
        {
            if (_shatterOnLanding)
                CheckLanding();

            if (!_alive || _held)
                return;

            if (Remote)
            {
                FollowNet();
                return;
            }

            Recover();
            if (_hips != null && _hips.position.y < -25f)
            {
                GoLimp(_hips.position, 0f, 1f, 0f);
                return;
            }

            if (_down)
                return;

            if (IsFrightened)
                return;
            if (_fearStopped)
            {
                _fearStopped = false;
                if (_agent.enabled && _agent.isOnNavMesh)
                    _agent.isStopped = false;
            }

            if (peaceful)
            {
                Wander();
                return;
            }

            var titan = TitanController.Instance;
            if (titan == null || !titan.IsAlive)
                return;

            Vector3 target = titan.transform.position;
            if (_agent.isOnNavMesh)
            {
                if (Time.time >= _nextRepath)
                {
                    _agent.SetDestination(target);
                    _nextRepath = Time.time + 0.35f;
                }
            }
            else
            {
                Vector3 next = Vector3.MoveTowards(transform.position, target, speed * Time.deltaTime);
                next.y = transform.position.y;
                Vector3 face = next - transform.position;
                face.y = 0f;
                if (face.sqrMagnitude > 0.0001f)
                    transform.rotation = Quaternion.LookRotation(face);
                transform.position = next;
            }

            float dist = Vector3.Distance(transform.position, target);
            bool inRange = dist <= attackRange;
            if (inRange && !_inRange)
            {
                // A short wind-up on arrival, so a crowd reaching the titan does not land every hit on the same frame.
                _nextAttack = Mathf.Max(_nextAttack, Time.time + attackInterval * UnityEngine.Random.Range(0.35f, 0.7f));
            }
            _inRange = inRange;

            if (inRange)
            {
                Vector3 face = target - transform.position;
                face.y = 0f;
                if (face.sqrMagnitude > 0.0001f)
                    transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(face), 540f * Time.deltaTime);

                if (Time.time >= _nextAttack)
                {
                    titan.ApplyDamage(damage);
                    _nextAttack = Time.time + attackInterval;
                    _attackT = 0f;
                }
            }
        }

        void Recover()
        {
            if (!_down)
            {
                if (_strength < 1f)
                    _strength = Mathf.MoveTowards(_strength, 1f, Time.deltaTime / 0.9f);
                return;
            }

            if (Time.time < _knockedUntil)
                return;

            // Back on its feet: move the route to where the body landed, not the body back to the route.
            _down = false;
            if (_hips != null)
            {
                Vector3 landed = _hips.position;
                if (NavMesh.SamplePosition(new Vector3(landed.x, 0f, landed.z), out var hit, 6f, NavMesh.AllAreas))
                {
                    if (_agent.enabled)
                    {
                        _agent.Warp(hit.position);
                        _agent.isStopped = false;
                    }
                    Vector3 facing = _hips.rotation * Quaternion.Inverse(_hipRotOffset) * Vector3.forward;
                    facing.y = 0f;
                    if (facing.sqrMagnitude > 0.01f)
                        transform.rotation = Quaternion.LookRotation(facing);
                }
                else
                {
                    // Thrown somewhere it cannot walk back from. Let it stay down for good.
                    GoLimp(landed, 0f, 1f, 0f);
                    return;
                }
            }

            _strength = 0.05f;
        }

        void FixedUpdate()
        {
            if (!_alive || !_released || _hips == null)
                return;

            if (!Mathf.Approximately(_strength, _appliedStrength))
                ApplyStrength(_strength);

            float dt = Time.fixedDeltaTime;
            if (_held)
            {
                // Gripped round the waist like a lollipop: torso up out of the fist, legs kicking underneath.
                _hips.MovePosition(Vector3.Lerp(_hips.position, _holdPos, 0.6f));
                _hips.MoveRotation(Quaternion.Slerp(_hips.rotation, _holdRot, 0.35f));
                DriveHeldTrunk(dt);
                _gaitPhase += dt * 24f;
                DriveLimbs(2.4f);
                return;
            }

            if (Remote && _netDown)
            {
                PullToNet();
                DriveLimbs(0f);
                return;
            }

            Vector3 agentVelocity = Remote ? _remoteVelocity : _agent.enabled ? _agent.velocity : Vector3.zero;
            agentVelocity.y = 0f;
            float move = Mathf.Clamp01(agentVelocity.magnitude / Mathf.Max(0.5f, speed));
            if (_down)
                move = 0f;

            _gaitPhase += dt * Mathf.Max(2.5f, speed) * 4.2f * Mathf.Max(move, 0.05f);
            _attackT = Mathf.Min(1f, _attackT + dt / 0.45f);

            DriveHips(agentVelocity, move, dt);
            DriveLimbs(move);
        }

        void DriveHips(Vector3 agentVelocity, float move, float dt)
        {
            if (_strength <= 0.001f)
                return;

            // Bob, waddle and a forward lean while walking. This is most of the drunk-puppet look.
            float bob = Mathf.Abs(Mathf.Sin(_gaitPhase)) * 0.07f * move;
            float noise = Mathf.PerlinNoise(_wobbleSeed, Time.time * 0.7f) - 0.5f;
            float roll = Mathf.Sin(_gaitPhase) * 7f * move + noise * 6f;
            float lean = 9f * move + Mathf.Sin(_attackT * Mathf.PI) * 18f;
            if (IsFrightened)
            {
                // Knees knocking: a fast shiver, leaning back away from the titan.
                roll += Mathf.Sin(Time.time * 52f + _wobbleSeed) * 9f;
                lean += Mathf.Sin(Time.time * 41f + _wobbleSeed * 2f) * 5f - 14f;
                bob += Mathf.Abs(Mathf.Sin(Time.time * 30f)) * 0.03f;
            }

            // The whole standing pose pivots around the root as one frame: waddle, lean, bob.
            Vector3 pivot = transform.position + transform.rotation * _hipOffset + Vector3.up * (bob + 0.04f);
            Quaternion frame = Quaternion.AngleAxis(roll, transform.forward)
                               * Quaternion.AngleAxis(lean, transform.right)
                               * transform.rotation;

            for (int i = 0; i < _core.Count; i++)
            {
                Core core = _core[i];
                Rigidbody body = core.Body;
                Vector3 targetPos = pivot + frame * (core.LocalPos - _hipOffset);
                Quaternion targetRot = frame * core.LocalRot;

                float k = 1f - Mathf.Exp(-hipGrip * core.Grip * _strength * dt);
                Vector3 wantVelocity = agentVelocity + (targetPos - body.position) * 10f;
                body.linearVelocity = Vector3.Lerp(body.linearVelocity, wantVelocity, k);

                Quaternion delta = targetRot * Quaternion.Inverse(body.rotation);
                delta.ToAngleAxis(out float angle, out Vector3 axis);
                if (angle > 180f)
                    angle -= 360f;
                Vector3 wantSpin = float.IsNaN(axis.x) || float.IsInfinity(axis.x) ? Vector3.zero : axis * (angle * Mathf.Deg2Rad * 12f);
                body.angularVelocity = Vector3.Lerp(body.angularVelocity, wantSpin, k);
            }
        }

        /// <summary>Keeps the spine and head standing up out of the fist, with a panicky wobble.</summary>
        void DriveHeldTrunk(float dt)
        {
            float t = Time.time * 2.3f;
            float sway = (Mathf.PerlinNoise(_wobbleSeed, t) - 0.5f) * 30f;
            float nod = (Mathf.PerlinNoise(t, _wobbleSeed) - 0.5f) * 24f;
            Quaternion facing = _holdRot * Quaternion.Inverse(_hipRotOffset);
            Quaternion frame = Quaternion.AngleAxis(sway, facing * Vector3.forward) * Quaternion.AngleAxis(nod, facing * Vector3.right) * facing;
            float k = 1f - Mathf.Exp(-hipGrip * 0.45f * dt);
            for (int i = 0; i < _core.Count; i++)
            {
                Core core = _core[i];
                Rigidbody body = core.Body;
                if (body == _hips || body.isKinematic)
                    continue;

                Vector3 targetPos = _holdPos + frame * (core.LocalPos - _hipOffset);
                Quaternion targetRot = frame * core.LocalRot;
                body.linearVelocity = Vector3.Lerp(body.linearVelocity, (targetPos - body.position) * 10f, k);

                Quaternion delta = targetRot * Quaternion.Inverse(body.rotation);
                delta.ToAngleAxis(out float angle, out Vector3 axis);
                if (angle > 180f)
                    angle -= 360f;
                Vector3 wantSpin = float.IsNaN(axis.x) || float.IsInfinity(axis.x) ? Vector3.zero : axis * (angle * Mathf.Deg2Rad * 12f);
                body.angularVelocity = Vector3.Lerp(body.angularVelocity, wantSpin, k);
            }
        }

        void DriveLimbs(float move)
        {
            float attack = Mathf.Sin(_attackT * Mathf.PI * 2f) * (1f - _attackT);
            for (int i = 0; i < _muscles.Count; i++)
            {
                Muscle m = _muscles[i];
                float angle = Mathf.Sin(_gaitPhase + m.SwingPhase) * m.SwingDegrees * move;
                if (m.AttackArm)
                    angle += attack * -140f;

                Quaternion target = Mathf.Abs(angle) > 0.01f
                    ? m.StartLocal * Quaternion.AngleAxis(angle, Vector3.right)
                    : m.StartLocal;
                m.Joint.targetRotation = m.JointSpaceInverse * Quaternion.Inverse(target) * m.StartLocal * m.JointSpace;
            }
        }

        void ApplyStrength(float strength)
        {
            _appliedStrength = strength;
            for (int i = 0; i < _muscles.Count; i++)
            {
                Muscle m = _muscles[i];
                m.Joint.slerpDrive = new JointDrive
                {
                    positionSpring = m.Spring * strength,
                    positionDamper = m.Damper * Mathf.Max(strength, 0.15f),
                    maximumForce = float.MaxValue
                };
            }
        }

        void Wander()
        {
            if (_agent == null || !_agent.enabled || !_agent.isOnNavMesh)
                return;

            if (_wanderPause > 0f)
            {
                _wanderPause -= Time.deltaTime;
                if (_agent.hasPath)
                    _agent.ResetPath();
            }
            else if (!_hasGoal || (!_agent.pathPending && _agent.remainingDistance <= _agent.stoppingDistance + 0.4f))
            {
                if (_hasGoal && UnityEngine.Random.value < 0.45f)
                {
                    _wanderPause = UnityEngine.Random.Range(1.2f, 3.4f);
                    _hasGoal = false;
                    if (_agent.hasPath)
                        _agent.ResetPath();
                }
                else
                {
                    PickWanderGoal();
                }
            }
        }

        void PickWanderGoal()
        {
            for (int i = 0; i < 6; i++)
            {
                Vector2 circle = UnityEngine.Random.insideUnitCircle * 14f;
                var candidate = transform.position + new Vector3(circle.x, 0f, circle.y);
                if (!NavMesh.SamplePosition(candidate, out var hit, 4f, NavMesh.AllAreas))
                    continue;

                _agent.SetDestination(hit.position);
                _hasGoal = true;
                return;
            }
        }

        /// <summary>
        /// Muscles go slack and the body takes the blow, then it gets back up.
        /// For the edge of a slam, a kick from the titan's feet, or anything else that should not kill.
        /// </summary>
        public void Knock(Vector3 point, float force, float radius, float upward, float duration)
        {
            if (!_alive || !_released || _held)
                return;

            _strength = 0f;
            _down = true;
            _knockedUntil = Mathf.Max(_knockedUntil, Time.time + duration * UnityEngine.Random.Range(0.85f, 1.25f));
            _inRange = false;
            if (_agent.enabled && _agent.isOnNavMesh)
            {
                _agent.isStopped = true;
                _agent.velocity = Vector3.zero;
            }

            ApplyStrength(0f);
            for (int i = 0; i < _bodies.Length; i++)
            {
                _bodies[i].AddExplosionForce(force, point, radius, upward, ForceMode.Impulse);
                _bodies[i].AddTorque(UnityEngine.Random.insideUnitSphere * 2f, ForceMode.Impulse);
            }
        }

        /// <summary>Called by the smashing hand. Anything in the blast becomes a ragdoll for good.</summary>
        public void Smash(Vector3 point, float force, float radius, float upward)
        {
            if (!_alive || AbsorbHit(point))
                return;

            _health = 0f;
            if (gore == GoreKind.Bones)
            {
                Vector3 away = BodyPosition - point;
                away.y = 0f;
                Shatter(away.normalized * 5f + Vector3.up * 3f);
                return;
            }

            GoreFX.Burst(BodyPosition + Vector3.up * 0.4f, gore, 0.45f);
            GoLimp(point, force, radius, upward);
        }

        /// <summary>
        /// Armor takes the hit: it costs one plate and the unit is bowled over instead of killed.
        /// </summary>
        public bool AbsorbHit(Vector3 point)
        {
            if (armor <= 0 || !_alive || _held)
                return false;

            armor--;
            Knock(point, 16f, 8f, 1.2f, 1.6f);
            GoreFX.Burst(BodyPosition + Vector3.up * 0.6f, GoreKind.Bones, 0.25f);
            return true;
        }

        // ---------- Online puppet ----------

        /// <summary>The host's latest word on this unit: where its route is, where its hips are, and whether it is down.</summary>
        public void RemoteSnap(Vector3 root, float yaw, Vector3 hips, Vector3 hipsVelocity, bool down)
        {
            _netRoot = root;
            _netYaw = yaw;
            _netHips = hips;
            _netHipsVel = hipsVelocity;
            _netAt = Time.time;
            if (down == _netDown || !_alive)
                return;

            _netDown = down;
            _down = down;
            if (down)
            {
                _strength = 0f;
                ApplyStrength(0f);
            }
            else
            {
                _strength = 0.05f;
                // Back up: the route starts from wherever the body landed.
                transform.position = new Vector3(_netRoot.x, transform.position.y, _netRoot.z);
            }
        }

        /// <summary>The host says it died. Skeletons vanish (the host sends the bone burst); the rest go limp.</summary>
        public void RemoteDie()
        {
            if (!_alive)
                return;

            if (gore == GoreKind.Bones)
            {
                _alive = false;
                _shattered = true;
                if (placeholders != null)
                    Destroy(placeholders.gameObject);
                Destroy(gameObject);
                return;
            }

            GoLimp(BodyPosition, 0f, 1f, 0f);
        }

        void FollowNet()
        {
            if (_strength < 1f && !_netDown)
                _strength = Mathf.MoveTowards(_strength, 1f, Time.deltaTime / 0.9f);

            float dt = Time.deltaTime;
            Vector3 p = transform.position;
            Vector3 goal = new Vector3(_netRoot.x, p.y, _netRoot.z);
            Vector3 next = Vector3.Lerp(p, goal, 1f - Mathf.Exp(-10f * dt));
            _remoteVelocity = dt > 0f ? (next - p) / dt : Vector3.zero;
            _remoteVelocity.y = 0f;
            transform.position = next;
            transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.Euler(0f, _netYaw, 0f), 1f - Mathf.Exp(-10f * dt));
        }

        void PullToNet()
        {
            if (_hips == null || _hips.isKinematic)
                return;
            // Lead the target by how stale it is, so a thrown body arcs instead of stepping.
            float age = Mathf.Min(Time.time - _netAt, 0.25f);
            Vector3 target = _netHips + _netHipsVel * age;
            Vector3 want = _netHipsVel + (target - _hips.position) * 8f;
            _hips.linearVelocity = Vector3.Lerp(_hips.linearVelocity, want, 0.5f);
        }

        /// <summary>Hips velocity for the network snapshot.</summary>
        public Vector3 HipsVelocity => _hips != null ? _hips.linearVelocity : Vector3.zero;

        /// <summary>Dies where it is, with no blast. The caller decides on gore and velocity.</summary>
        public void Kill()
        {
            if (_alive)
                GoLimp(BodyPosition, 0f, 1f, 0f);
        }

        /// <summary>Picked up by a hand. The hips go kinematic and follow HoldAt; everything else dangles.</summary>
        public bool Grab()
        {
            if (!_alive || !_released || _hips == null || _held)
                return false;

            _held = true;
            _down = true;
            _knockedUntil = float.MaxValue;
            _inRange = false;
            if (_agent.enabled && _agent.isOnNavMesh)
            {
                _agent.isStopped = true;
                _agent.velocity = Vector3.zero;
            }

            _strength = 0.12f;
            ApplyStrength(_strength);
            _hips.isKinematic = true;
            _holdPos = _hips.position;
            _holdRot = _hips.rotation;
            return true;
        }

        /// <summary>Puts the hips at position, standing upright and facing along facing's forward.</summary>
        public void HoldAt(Vector3 position, Quaternion facing)
        {
            _holdPos = position;
            _holdRot = facing * _hipRotOffset;
        }

        /// <summary>How far the hips sit above the feet when standing.</summary>
        public float HipHeight => _hipOffset.y;

        /// <summary>
        /// Launch the whole body. kill ends it now; otherwise it stays down for downSeconds and then gets up.
        /// projectile makes it knock over whatever it hits for a few seconds.
        /// </summary>
        public void Fling(Vector3 velocity, bool kill, bool projectile, float downSeconds = 2f)
        {
            if (_hips == null)
                return;

            _held = false;
            _hips.isKinematic = false;
            for (int i = 0; i < _bodies.Length; i++)
            {
                _bodies[i].linearVelocity = velocity + UnityEngine.Random.insideUnitSphere * 1.2f;
                _bodies[i].angularVelocity = UnityEngine.Random.insideUnitSphere * 8f;
            }

            if (projectile)
            {
                for (int i = 0; i < _bodies.Length; i++)
                {
                    var thrown = _bodies[i].GetComponent<ThrownBody>();
                    if (thrown == null)
                        thrown = _bodies[i].gameObject.AddComponent<ThrownBody>();
                    thrown.Owner = this;
                    thrown.Until = Time.time + 3f;
                }
            }

            if (!_alive)
                return;

            if (kill)
            {
                GoLimp(_hips.position, 0f, 1f, 0f);
                return;
            }

            _down = true;
            _strength = 0f;
            ApplyStrength(0f);
            _knockedUntil = Time.time + downSeconds;
            if (_agent.enabled && _agent.isOnNavMesh)
            {
                _agent.isStopped = true;
                _agent.velocity = Vector3.zero;
            }
        }

        /// <summary>Shortens or extends how long a downed body stays down.</summary>
        public void SetDownFor(float seconds)
        {
            if (_alive && _down && !_held)
                _knockedUntil = Time.time + seconds;
        }

        public void IgnoreCollisionsWith(Collider[] others)
        {
            if (others == null)
                return;
            for (int a = 0; a < _colliders.Length; a++)
            {
                for (int b = 0; b < others.Length; b++)
                {
                    if (_colliders[a] != null && others[b] != null)
                        Physics.IgnoreCollision(_colliders[a], others[b], true);
                }
            }
        }

        void GoLimp(Vector3 point, float force, float radius, float upward)
        {
            _alive = false;
            if (_held)
            {
                _held = false;
                if (_hips != null)
                    _hips.isKinematic = false;
            }

            if (_agent != null)
                _agent.enabled = false;

            if (!_released)
                Release();
            ApplyStrength(0f);

            for (int i = 0; i < _bodies.Length; i++)
            {
                Rigidbody body = _bodies[i];
                body.isKinematic = false;
                body.linearDamping = 0.15f;
                if (force > 0f)
                {
                    body.AddExplosionForce(force, point, radius, upward, ForceMode.Impulse);
                    body.AddTorque(UnityEngine.Random.insideUnitSphere * 6f, ForceMode.Impulse);
                }
            }

            Died?.Invoke();
            // The list is static, so it outlives a restart. Drop entries whose scene is gone.
            Corpses.RemoveAll(c => c == null);
            Corpses.Add(this);
            while (Corpses.Count > MaxCorpses)
            {
                Enemy oldest = Corpses[0];
                Corpses.RemoveAt(0);
                if (oldest != null)
                    oldest.StartFade();
            }

            StartCoroutine(WaitThenFade());

            if (gore == GoreKind.Bones && !_shattered && _hips != null && _hips.position.y > -5f)
            {
                _limpAt = Time.time;
                bool flying = _hips.linearVelocity.magnitude > 5f || _hips.position.y > 1.6f;
                if (flying)
                {
                    _shatterOnLanding = true;
                    _shatterDeadline = Time.time + 3f;
                }
                else
                {
                    Shatter();
                }
            }
        }

        /// <summary>
        /// A skeleton bursts into flying bones and its body is gone. Kills it if it was still alive.
        /// Does nothing for anything that bleeds.
        /// </summary>
        public void Shatter(Vector3 push = default)
        {
            if (_shattered || gore != GoreKind.Bones)
                return;

            _shattered = true;
            _shatterOnLanding = false;
            Vector3 at = BodyPosition + Vector3.up * 0.4f;
            if (_alive)
                GoLimp(at, 0f, 1f, 0f);

            GoreFX.Burst(at, gore, 1f, push);

            // Swap the body for the bones. Destroy a beat later, so anyone still holding a reference this frame is fine.
            Corpses.Remove(this);
            if (placeholders != null)
            {
                placeholders.gameObject.SetActive(false);
                Destroy(placeholders.gameObject, 0.2f);
            }

            Destroy(gameObject, 0.2f);
        }

        void CheckLanding()
        {
            if (_hips == null)
            {
                _shatterOnLanding = false;
                return;
            }

            // On the ground and no longer going up, or it got stuck on a rock or a wall.
            bool down = _hips.position.y < 1f && _hips.linearVelocity.y < 0.5f && Time.time > _limpAt + 0.1f;
            if (down || Time.time > _shatterDeadline)
                Shatter(_hips.linearVelocity * 0.3f);
        }

        IEnumerator WaitThenFade()
        {
            yield return new WaitForSeconds(CorpseLifetime);
            StartFade();
        }

        void StartFade()
        {
            if (_fading)
                return;
            _fading = true;
            StartCoroutine(FadeAndRemove());
        }

        IEnumerator FadeAndRemove()
        {
            Transform visual = placeholders != null ? placeholders : transform;
            var renderers = visual.GetComponentsInChildren<Renderer>();
            var mats = new Material[renderers.Length];
            var colors = new Color[renderers.Length];
            for (int i = 0; i < renderers.Length; i++)
            {
                mats[i] = renderers[i].material;
                MakeTransparent(mats[i]);
                colors[i] = mats[i].HasProperty("_BaseColor") ? mats[i].GetColor("_BaseColor") : Color.white;
            }

            float t = 0f;
            while (t < FadeDuration)
            {
                t += Time.deltaTime;
                float a = 1f - Mathf.Clamp01(t / FadeDuration);
                for (int i = 0; i < mats.Length; i++)
                {
                    if (mats[i] == null)
                        continue;
                    Color c = colors[i];
                    c.a = a;
                    mats[i].SetColor("_BaseColor", c);
                }

                yield return null;
            }

            Corpses.Remove(this);
            if (placeholders != null)
                Destroy(placeholders.gameObject);
            Destroy(gameObject);
        }

        void OnDestroy()
        {
            // A wave restart or scene unload can take the agent first. Do not leave a live puppet behind.
            if (_alive && placeholders != null && placeholders.parent == null)
                Destroy(placeholders.gameObject);
        }

        static void MakeTransparent(Material mat)
        {
            mat.SetFloat("_Surface", 1f);
            mat.SetOverrideTag("RenderType", "Transparent");
            mat.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetInt("_ZWrite", 0);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
        }
    }
}
