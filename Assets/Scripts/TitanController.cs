using System;
using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Titanica
{
    /// <summary>
    /// First-person giant. Yaw lives on this body. The camera is a child and only pitches.
    /// WASD and the arrows move along that yaw. R or left click slams the active hand. E or right click swaps hands.
    /// G grabs, then G crushes, E throws, R juggles, Q spins. F flicks, Q pokes, C claps. See TitanHand for the details.
    /// </summary>
    public class TitanController : MonoBehaviour
    {
        public static TitanController Instance { get; private set; }

        public float maxHealth = 100f;
        public float moveSpeed = 7.2f;
        public float lookSensitivity = 0.11f;
        public float pitch = 26f;
        public TitanHand leftHand;
        public TitanHand rightHand;
        public BattleCamera battleCamera;
        public DustCloud dust;
        public Renderer bodyRenderer;
        public float fieldHalfExtent = 30f;
        [Tooltip("How far in front of the titan the active hand works. Fixed, so looking up or down never moves the hands.")]
        public float handReach = 4.1f;
        [Tooltip("Walking into enemies knocks them over. Radius around the feet.")]
        public float kickRadius = 2.6f;
        public float kickForce = 7f;

        public bool IsAlive => !_dead;

        /// <summary>Rage and the Long Legs card speed the walk up.</summary>
        public float SpeedMultiplier { get; set; } = 1f;
        /// <summary>Incoming damage is multiplied by this (Stone Skin lowers it).</summary>
        public float DamageTaken { get; set; } = 1f;
        /// <summary>Walking through enemies kills them instead of bowling them over (rage).</summary>
        public bool Trample { get; set; }

        /// <summary>Mid-leap. No walking, and nothing can latch on.</summary>
        public bool Airborne { get; private set; }

        /// <summary>0 to 1: how washed out the view is from the mage's lightning.</summary>
        public float Blindness { get; private set; }
        /// <summary>A short scene the player watches, like the roar: no walking, looking or hands until it ends.</summary>
        public bool Cinematic { get; set; }

        Vector3 _shove;

        /// <summary>Pushed bodily, like the earth golem shoving him back. Slides him and fades out.</summary>
        public void Shove(Vector3 velocity)
        {
            velocity.y = 0f;
            _shove += velocity;
        }
        float _blindHold;

        /// <summary>A landing or other big hit that is not a hand: shake, dust and a boom. The host passes it on.</summary>
        public event Action<Vector3> BigImpact;
        public float Health => _health;
        public float Health01 => maxHealth <= 0f ? 0f : _health / maxHealth;

        /// <summary>Horizontal speed after the controller step. The camera uses this for footfalls.</summary>
        public float PlanarSpeed { get; private set; }

        public event Action<float> Damaged;
        public event Action Died;
        public event Action<float> Stunned;

        /// <summary>Knocked silly by the mage's fireball: no walking, no hands, until it wears off.</summary>
        public bool IsStunned => Time.time < _stunnedUntil;
        public float StunLeft => Mathf.Max(0f, _stunnedUntil - Time.time);

        /// <summary>On the mage's machine the titan only mirrors the host. SetNetState feeds it.</summary>
        public bool Puppet { get; private set; }

        public float Yaw => _yaw;
        public TitanHand ActiveHand => _active;

        /// <summary>
        /// The title screen drives the titan itself: it walks toward DemoGoal and turns to face DemoFace.
        /// Nothing hurts it while this is on.
        /// </summary>
        public bool DemoActive { get; set; }
        public Vector3 DemoGoal { get; set; }
        public Vector3 DemoFace { get; set; }
        float _stunnedUntil;
        Vector3 _netPos;
        float _netYaw;
        float _netPitch;
        float _netSpeed;

        InputAction _smash;
        InputAction _swap;
        InputAction _grab;
        InputAction _flick;
        InputAction _poke;
        InputAction _clap;
        InputAction _move;
        InputAction _arrows;
        InputAction _look;
        TitanHand _active;
        CharacterController _controller;
        float _health;
        float _yaw;
        bool _dead;
        Material _bodyMat;
        Color _bodyColor;
        float _nextKick;

        static readonly Collider[] KickHits = new Collider[256];

        void Awake()
        {
            Instance = this;
            // The scene reference has been known to come unhooked; the camera is always a child.
            if (battleCamera == null)
                battleCamera = GetComponentInChildren<BattleCamera>(true);
            if (GetComponent<TitanPowers>() == null)
                gameObject.AddComponent<TitanPowers>();
            _health = maxHealth;
            _controller = GetComponent<CharacterController>();
            _yaw = transform.eulerAngles.y;

            _smash = new InputAction(type: InputActionType.Button, binding: "<Keyboard>/r");
            _smash.AddBinding("<Mouse>/leftButton");
            _swap = new InputAction(type: InputActionType.Button, binding: "<Keyboard>/e");
            _swap.AddBinding("<Mouse>/rightButton");
            _grab = new InputAction(type: InputActionType.Button, binding: "<Keyboard>/g");
            _grab.AddBinding("<Mouse>/middleButton");
            _flick = new InputAction(type: InputActionType.Button, binding: "<Keyboard>/f");
            _poke = new InputAction(type: InputActionType.Button, binding: "<Keyboard>/q");
            _clap = new InputAction(type: InputActionType.Button, binding: "<Keyboard>/c");
            _look = new InputAction(type: InputActionType.Value, binding: "<Mouse>/delta");
            _move = new InputAction(type: InputActionType.Value);
            _move.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/w")
                .With("Down", "<Keyboard>/s")
                .With("Left", "<Keyboard>/a")
                .With("Right", "<Keyboard>/d");
            _arrows = new InputAction(type: InputActionType.Value);
            _arrows.AddCompositeBinding("2DVector")
                .With("Up", "<Keyboard>/upArrow")
                .With("Down", "<Keyboard>/downArrow")
                .With("Left", "<Keyboard>/leftArrow")
                .With("Right", "<Keyboard>/rightArrow");
            _smash.Enable();
            _swap.Enable();
            _grab.Enable();
            _flick.Enable();
            _poke.Enable();
            _clap.Enable();
            _look.Enable();
            _move.Enable();
            _arrows.Enable();

            if (bodyRenderer != null)
            {
                _bodyMat = bodyRenderer.material;
                _bodyColor = _bodyMat.HasProperty("_BaseColor") ? _bodyMat.GetColor("_BaseColor") : Color.white;
            }
        }

        void OnEnable()
        {
            if (leftHand != null)
                leftHand.Impacted += OnImpact;
            if (rightHand != null)
                rightHand.Impacted += OnImpact;
            if (!_dead)
                LockCursor();
        }

        void OnDisable()
        {
            if (leftHand != null)
                leftHand.Impacted -= OnImpact;
            if (rightHand != null)
                rightHand.Impacted -= OnImpact;
        }

        void Start()
        {
            _active = rightHand != null ? rightHand : leftHand;
            if (rightHand != null)
                rightHand.SetActive(rightHand == _active);
            if (leftHand != null)
                leftHand.SetActive(leftHand == _active);
            if (!_dead)
                LockCursor();
        }

        void Update()
        {
            if (Puppet)
            {
                FollowNet();
                return;
            }

            if (_blindHold > 0f)
                _blindHold -= Time.deltaTime;
            else
                Blindness = Mathf.MoveTowards(Blindness, 0f, Time.deltaTime * 0.55f);

            if (_shove.sqrMagnitude > 0.01f)
            {
                float dt = Time.deltaTime;
                if (!_dead && !Airborne)
                {
                    if (_controller != null && _controller.enabled)
                        _controller.Move((_shove + Vector3.down * 3f) * dt);
                    else
                        transform.position += _shove * dt;
                    ClampToField();
                }

                _shove = Vector3.MoveTowards(_shove, Vector3.zero, 30f * dt);
            }

            bool dazed = IsStunned;
            if (leftHand != null)
                leftHand.Dazed = dazed;
            if (rightHand != null)
                rightHand.Dazed = dazed;

            if (!_dead && !GameMode.InMenu && !GameMode.TitanIsBot)
                LookAndMove();
            else if (DemoActive && !_dead)
                DemoMove();
            else
                PlanarSpeed = 0f;

            Vector3 ground = ReadGroundPoint();
            if (leftHand != null)
                leftHand.SetGroundPoint(ground);
            if (rightHand != null)
                rightHand.SetGroundPoint(ground);

            if (_dead || _active == null || GameMode.InMenu || GameMode.TitanIsBot || dazed || GiantCards.Open || Cinematic)
                return;

            // A click after alt-tab or Escape only grabs the mouse again. It should not also slam.
            if (Cursor.lockState != CursorLockMode.Locked)
            {
                if (_smash.WasPressedThisFrame() || _swap.WasPressedThisFrame() || _grab.WasPressedThisFrame())
                    LockCursor();
                return;
            }

            // E throws whatever is held. With empty hands it swaps them instead.
            if (_swap.WasPressedThisFrame() && !_active.PressSwap() && !_active.IsBusy)
            {
                TitanHand other = _active == rightHand ? leftHand : rightHand;
                if (other != null)
                {
                    _active.SetActive(false);
                    _active = other;
                    _active.SetActive(true);
                    CombatEvents.RaiseHandSwapped();
                }
            }

            if (_grab.WasPressedThisFrame())
                _active.PressGrab();
            if (_flick.WasPressedThisFrame())
                _active.PressFlick();
            if (_poke.WasPressedThisFrame())
                _active.PressPoke();
            // A clap needs both hands free. The active hand leads, so it counts once.
            if (_clap.WasPressedThisFrame() && leftHand != null && rightHand != null && leftHand.CanClap && rightHand.CanClap)
            {
                Vector3 point = ReadGroundPoint();
                leftHand.StartClap(point, _active == leftHand);
                rightHand.StartClap(point, _active == rightHand);
            }
            if (_smash.WasPressedThisFrame())
                _active.PressSmash();
        }

        void LookAndMove()
        {
            if (Cinematic)
            {
                PlanarSpeed = 0f;
                return;
            }

            if (Cursor.lockState == CursorLockMode.Locked)
            {
                Vector2 look = _look.ReadValue<Vector2>();
                _yaw += look.x * lookSensitivity;
                pitch -= look.y * lookSensitivity;
                pitch = Mathf.Clamp(pitch, -35f, 55f);
            }

            if (IsStunned)
            {
                // Seeing stars: the view lolls and the feet stay put.
                float t = Time.time * 1.6f;
                _yaw += Mathf.Sin(t) * 18f * Time.deltaTime;
                pitch = Mathf.Lerp(pitch, 30f + Mathf.Sin(t * 1.3f) * 8f, 2f * Time.deltaTime);
                transform.rotation = Quaternion.Euler(0f, _yaw, 0f);
                PlanarSpeed = 0f;
                return;
            }

            // One heading. Movement reads this body's forward, which is +Z after the yaw.
            transform.rotation = Quaternion.Euler(0f, _yaw, 0f);
            if (Airborne || GiantCards.Open)
            {
                PlanarSpeed = 0f;
                return;
            }

            Vector2 stick = _move.ReadValue<Vector2>() + _arrows.ReadValue<Vector2>();
            if (stick.sqrMagnitude > 1f)
                stick.Normalize();

            Vector3 wish = transform.right * stick.x + transform.forward * stick.y;
            Vector3 motion = wish * moveSpeed * SpeedMultiplier;
            if (_controller != null && _controller.enabled)
            {
                motion.y = _controller.isGrounded ? -3f : -18f;
                _controller.Move(motion * Time.deltaTime);
                Vector3 planar = _controller.velocity;
                planar.y = 0f;
                PlanarSpeed = planar.magnitude;
            }
            else
            {
                transform.position += motion * Time.deltaTime;
                PlanarSpeed = wish.magnitude * moveSpeed * SpeedMultiplier;
            }

            ClampToField();
            Kick();
        }

        void DemoMove()
        {
            float dt = Time.deltaTime;
            if (Airborne)
                return;
            Vector3 face = DemoFace - transform.position;
            face.y = 0f;
            if (face.sqrMagnitude > 0.01f)
                _yaw = Mathf.MoveTowardsAngle(_yaw, Mathf.Atan2(face.x, face.z) * Mathf.Rad2Deg, 110f * dt);
            transform.rotation = Quaternion.Euler(0f, _yaw, 0f);

            Vector3 go = DemoGoal - transform.position;
            go.y = 0f;
            Vector3 wish = go.magnitude > 0.6f ? go.normalized * Mathf.Clamp01(go.magnitude / 3f) : Vector3.zero;
            Vector3 motion = wish * moveSpeed * 0.75f * SpeedMultiplier;
            if (_controller != null && _controller.enabled)
            {
                motion.y = _controller.isGrounded ? -3f : -18f;
                _controller.Move(motion * dt);
                Vector3 planar = _controller.velocity;
                planar.y = 0f;
                PlanarSpeed = planar.magnitude;
            }

            ClampToField();
            Kick();
        }

        /// <summary>Back to the start line at full health, for when the title screen hands over to a real game.</summary>
        public void ResetTo(Vector3 position, float yaw)
        {
            DemoActive = false;
            if (_controller != null)
                _controller.enabled = false;
            transform.position = position;
            _yaw = yaw;
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            if (_controller != null)
                _controller.enabled = true;
            _health = maxHealth;
            _stunnedUntil = 0f;
            PlanarSpeed = 0f;
            if (leftHand != null)
                leftHand.ResetHand();
            if (rightHand != null)
                rightHand.ResetHand();
            Damaged?.Invoke(0f);
        }

        /// <summary>Little bodies in front of the feet get bowled over. They survive and stagger back up.</summary>
        void Kick()
        {
            if (PlanarSpeed < 1f || Time.time < _nextKick)
                return;
            _nextKick = Time.time + 0.08f;

            Vector3 feet = transform.position + transform.forward * 1.4f + Vector3.up * 0.8f;
            int count = Physics.OverlapSphereNonAlloc(feet, kickRadius, KickHits, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Enemy enemy = Enemy.FromCollider(KickHits[i]);
                if (enemy == null || !enemy.IsAlive || enemy.IsKnocked)
                    continue;
                Vector3 from = transform.position - transform.forward * 1.5f + Vector3.up * 0.1f;
                if (Trample)
                    enemy.Smash(from, kickForce * 2.5f + PlanarSpeed, kickRadius + 4f, 1.6f);
                else
                    enemy.Knock(from, kickForce + PlanarSpeed * 0.6f, kickRadius + 4f, 1.4f, 1.4f);
            }
        }

        void ClampToField()
        {
            Vector3 p = transform.position;
            float x = Mathf.Clamp(p.x, -fieldHalfExtent, fieldHalfExtent);
            float z = Mathf.Clamp(p.z, -fieldHalfExtent, fieldHalfExtent);
            if (Mathf.Abs(x - p.x) < 0.001f && Mathf.Abs(z - p.z) < 0.001f)
                return;

            if (_controller != null)
                _controller.enabled = false;
            transform.position = new Vector3(x, p.y, z);
            if (_controller != null)
                _controller.enabled = true;
        }

        /// <summary>A breather between online rounds.</summary>
        public void Heal(float amount)
        {
            if (_dead || amount <= 0f)
                return;
            _health = Mathf.Min(maxHealth, _health + amount);
            Damaged?.Invoke(0f);
        }

                /// <summary>The fireball. Stacks to the longer of the two stuns.</summary>
        public void Stun(float seconds)
        {
            if (_dead || seconds <= 0f)
                return;
            _stunnedUntil = Mathf.Max(_stunnedUntil, Time.time + seconds);
            if (battleCamera != null)
                battleCamera.Shake(0.7f);
            Stunned?.Invoke(seconds);
        }

        /// <summary>Turns this titan into a mirror of the host's. Input, physics and the first-person camera all stop.</summary>
        public void MakePuppet()
        {
            Puppet = true;
            _netPos = transform.position;
            _netYaw = _yaw;
            if (_controller != null)
                _controller.enabled = false;
            if (leftHand != null)
                leftHand.Puppet = true;
            if (rightHand != null)
                rightHand.Puppet = true;
        }

        public void SetNetState(Vector3 position, float yaw, float viewPitch, float planarSpeed, float health)
        {
            _netPos = position;
            _netYaw = yaw;
            _netPitch = viewPitch;
            _netSpeed = planarSpeed;
            if (!Mathf.Approximately(health, _health))
            {
                float lost = _health - health;
                _health = health;
                if (lost > 0f)
                {
                    Damaged?.Invoke(lost);
                    if (_bodyMat != null)
                        StartCoroutine(FlashBody());
                }
                if (_health <= 0f && !_dead)
                {
                    _dead = true;
                    Died?.Invoke();
                }
            }
        }

        public void SetNetStun(float secondsLeft)
        {
            bool was = IsStunned;
            _stunnedUntil = Time.time + secondsLeft;
            if (!was && secondsLeft > 0f)
                Stunned?.Invoke(secondsLeft);
        }

        void FollowNet()
        {
            float k = 1f - Mathf.Exp(-14f * Time.deltaTime);
            transform.position = Vector3.Lerp(transform.position, _netPos, k);
            _yaw = Mathf.LerpAngle(_yaw, _netYaw, k);
            pitch = Mathf.Lerp(pitch, _netPitch, k);
            transform.rotation = Quaternion.Euler(0f, _yaw, 0f);
            PlanarSpeed = _netSpeed;
        }

        public void ApplyDamage(float amount)
        {
            ApplyDamage(amount, false);
        }

        /// <summary>Bleeding: the health goes, but no shake or flash on every tick.</summary>
        public void Bleed(float amount)
        {
            ApplyDamage(amount, true);
        }

        void ApplyDamage(float amount, bool quiet)
        {
            // The title-screen giant can't be hurt; the practice bot can.
            if (_dead || amount <= 0f || (DemoActive && GameMode.InMenu))
                return;

            amount *= DamageTaken;
            _health = Mathf.Max(0f, _health - amount);
            Damaged?.Invoke(quiet ? 0f : amount);
            // The body is mostly out of view in first person, so the hit has to reach the camera.
            if (!quiet && battleCamera != null)
                battleCamera.Shake(Mathf.Clamp(amount * 0.025f, 0.12f, 0.4f));
            if (!quiet && _bodyMat != null)
                StartCoroutine(FlashBody());

            if (_health <= 0f)
            {
                _dead = true;
                PlanarSpeed = 0f;
                Cursor.lockState = CursorLockMode.None;
                Cursor.visible = true;
                Died?.Invoke();
            }
        }

        /// <summary>The mage's lightning. Each strike washes the view out a bit more; it clears in a couple of seconds.</summary>
        public void Blind(float amount)
        {
            if (_dead || amount <= 0f)
                return;
            Blindness = Mathf.Min(0.88f, Blindness + amount);
            _blindHold = 0.5f;
        }

        /// <summary>
        /// Leaps to target in a smooth arc and calls landed at the bottom. The view rises and falls
        /// with the body but never rolls.
        /// </summary>
        public void Leap(Vector3 target, float seconds, float height, Action<Vector3> landed)
        {
            if (_dead || Airborne)
                return;
            StartCoroutine(LeapRoutine(target, seconds, height, landed));
        }

        IEnumerator LeapRoutine(Vector3 target, float seconds, float height, Action<Vector3> landed)
        {
            Airborne = true;
            if (_controller != null)
                _controller.enabled = false;
            Vector3 start = transform.position;
            target.x = Mathf.Clamp(target.x, -fieldHalfExtent, fieldHalfExtent);
            target.z = Mathf.Clamp(target.z, -fieldHalfExtent, fieldHalfExtent);
            target.y = start.y;
            float t = 0f;
            while (t < 1f && !_dead)
            {
                t = Mathf.Min(1f, t + Time.deltaTime / seconds);
                // Ease the horizontal so take-off and landing are soft; the height is a plain parabola.
                float along = t * t * (3f - 2f * t);
                Vector3 p = Vector3.Lerp(start, target, along);
                p.y = start.y + 4f * height * t * (1f - t);
                transform.position = p;
                PlanarSpeed = 0f;
                yield return null;
            }

            if (_controller != null)
                _controller.enabled = true;
            Airborne = false;
            Impact(transform.position + transform.forward * 1.2f);
            landed?.Invoke(transform.position);
        }

        /// <summary>A big hit that is not a hand: shake, dust and a boom, and the host tells the mage.</summary>
        public void Impact(Vector3 point)
        {
            OnImpact(point);
            if (battleCamera != null)
                battleCamera.Shake(0.6f);
            BigImpact?.Invoke(point);
        }

        void OnImpact(Vector3 point)
        {
            if (battleCamera != null)
                battleCamera.Shake(0.45f);
            if (dust != null)
                dust.PlayAt(point);
            GameAudio.Boom(point);
        }

        void OnApplicationFocus(bool focus)
        {
            if (focus && !_dead)
                LockCursor();
        }

        public static void LockCursor()
        {
            // The menu and the mage both want the mouse for themselves.
            if (GameMode.InMenu || GameMode.CursorFree || GameMode.TitanIsBot || (Instance != null && Instance.Puppet))
                return;
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        /// <summary>
        /// The spot the hands work on: straight ahead of the titan at arm's reach. It turns with the body but ignores
        /// the camera's pitch, so the hands stay put however far away you look.
        /// </summary>
        Vector3 ReadGroundPoint()
        {
            Vector3 forward = transform.forward;
            forward.y = 0f;
            forward = forward.sqrMagnitude > 0.001f ? forward.normalized : Vector3.forward;

            Vector3 point = transform.position + forward * handReach;
            point.x = Mathf.Clamp(point.x, -fieldHalfExtent, fieldHalfExtent);
            point.z = Mathf.Clamp(point.z, -fieldHalfExtent, fieldHalfExtent);
            point.y = 0f;
            return point;
        }

        IEnumerator FlashBody()
        {
            _bodyMat.SetColor("_BaseColor", Color.Lerp(_bodyColor, new Color(0.85f, 0.3f, 0.22f), 0.7f));
            yield return new WaitForSeconds(0.12f);
            if (_bodyMat != null)
                _bodyMat.SetColor("_BaseColor", _bodyColor);
        }

        void OnDestroy()
        {
            _smash?.Dispose();
            _swap?.Dispose();
            _grab?.Dispose();
            _flick?.Dispose();
            _poke?.Dispose();
            _clap?.Dispose();
            _move?.Dispose();
            _arrows?.Dispose();
            _look?.Dispose();
            if (Instance == this)
                Instance = null;
        }
    }
}
