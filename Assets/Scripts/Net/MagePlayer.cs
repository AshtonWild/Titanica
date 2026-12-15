using System.Collections.Generic;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Titanica
{
    /// <summary>
    /// The second player: a small skeleton mage riding a cloud above the titan. It cannot die;
    /// a titan hit only sends the cloud tumbling. The owner moves it (NetworkTransform is owner-authoritative) and casts.
    /// WASD flies, Space climbs, Shift sinks, mouse aims. Left click throws lightning (it blinds the titan).
    /// Right click (or F) throws the round's one fireball.
    /// </summary>
    public class MagePlayer : NetworkBehaviour
    {
        public static MagePlayer Instance { get; private set; }

        /// <summary>The mage this machine controls, if any.</summary>
        public static MagePlayer Local { get; private set; }

        public Transform model;
        public Transform staffTip;
        public float runSpeed = 8.5f;
        public float flySpeed = 11f;
        public float climbSpeed = 7f;
        public float minAltitude = 2.5f;
        public float maxAltitude = 30f;
        public float jumpSpeed = 8f;
        public float gravity = 24f;
        public float cameraDistance = 8f;
        public float cameraHeight = 2.6f;
        public float lookSensitivity = 0.12f;

        public readonly NetworkVariable<bool> Alive = new NetworkVariable<bool>(true);

        public float BoltReadyIn => Mathf.Max(0f, _nextBolt - Time.time);

        CharacterController _controller;
        Camera _camera;
        float _yaw;
        float _pitch = 12f;
        float _vertical;
        float _nextBolt;
        Vector3 _shake;
        Vector3 _lastPos;
        float _speed;
        float _gait;
        float _cast;
        bool _cursorFree;
        Light _glow;
        Vector3 _knock;
        Transform _cloud;
        float _tumble;

        struct Limb
        {
            public Transform Bone;
            public Quaternion Rest;
            public float Degrees;
            public float Phase;
        }

        readonly List<Limb> _limbs = new List<Limb>();
        Transform _spine;
        Quaternion _spineRest;
        Transform _armR;
        Quaternion _armRRest;

        public override void OnNetworkSpawn()
        {
            Instance = this;
            _controller = GetComponent<CharacterController>();
            _yaw = transform.eulerAngles.y;
            _lastPos = transform.position;
            FindLimbs();
            AddGlow();
            BuildCloud();
            Alive.OnValueChanged += OnAliveChanged;
            OnAliveChanged(true, Alive.Value);

            if (IsOwner)
            {
                Local = this;
                TakeCamera();
            }
            else if (_controller != null)
            {
                // Only the owner moves it. Everyone else just watches the replicated transform.
                _controller.enabled = false;
            }
        }

        public override void OnNetworkDespawn()
        {
            Alive.OnValueChanged -= OnAliveChanged;
            if (Instance == this)
                Instance = null;
            if (Local == this)
                Local = null;
        }

        void TakeCamera()
        {
            _camera = Camera.main;
            if (_camera == null)
                return;
            var first = _camera.GetComponent<BattleCamera>();
            if (first != null)
                first.enabled = false;
            _camera.transform.SetParent(null, true);
            _camera.fieldOfView = 62f;
        }

        void AddGlow()
        {
            var go = new GameObject("Glow");
            go.transform.SetParent(staffTip != null ? staffTip : transform, false);
            go.transform.localPosition = staffTip != null ? Vector3.zero : Vector3.up * 2.2f;
            _glow = go.AddComponent<Light>();
            _glow.type = LightType.Point;
            _glow.color = UiKit.Arcane;
            _glow.range = 5f;
            _glow.intensity = 2.5f;
        }

        void FindLimbs()
        {
            if (model == null)
                return;
            foreach (Transform t in model.GetComponentsInChildren<Transform>(true))
            {
                switch (t.name)
                {
                    case "upperleg.l": AddLimb(t, 34f, 0f); break;
                    case "upperleg.r": AddLimb(t, 34f, Mathf.PI); break;
                    case "lowerleg.l": AddLimb(t, 22f, 0.7f); break;
                    case "lowerleg.r": AddLimb(t, 22f, Mathf.PI + 0.7f); break;
                    case "upperarm.l": AddLimb(t, 26f, Mathf.PI); break;
                    case "upperarm.r":
                        _armR = t;
                        _armRRest = t.localRotation;
                        break;
                    case "spine":
                        _spine = t;
                        _spineRest = t.localRotation;
                        break;
                }
            }
        }

        void AddLimb(Transform bone, float degrees, float phase)
        {
            _limbs.Add(new Limb { Bone = bone, Rest = bone.localRotation, Degrees = degrees, Phase = phase });
        }

        void OnAliveChanged(bool was, bool now)
        {
            if (model != null)
                model.gameObject.SetActive(now);
            if (_glow != null)
                _glow.enabled = now;
        }

        // ---------- Owner ----------

        void Update()
        {
            if (!IsSpawned)
                return;
            if (IsOwner)
                OwnerUpdate();
            Animate();
        }

        void OwnerUpdate()
        {
            NetGame game = NetGame.Instance;
            var keys = Keyboard.current;
            var mouse = Mouse.current;
            bool drafting = game != null && (game.Phase.Value == VersusPhase.Draft || game.Phase.Value == VersusPhase.Over);
            SetCursorFree(drafting);

            if (!_cursorFree && mouse != null)
            {
                Vector2 look = mouse.delta.ReadValue();
                _yaw += look.x * lookSensitivity;
                _pitch = Mathf.Clamp(_pitch - look.y * lookSensitivity, -25f, 60f);
            }

            if (!Alive.Value)
                return;

            Vector2 stick = Vector2.zero;
            if (keys != null)
            {
                if (keys.wKey.isPressed || keys.upArrowKey.isPressed) stick.y += 1f;
                if (keys.sKey.isPressed || keys.downArrowKey.isPressed) stick.y -= 1f;
                if (keys.dKey.isPressed || keys.rightArrowKey.isPressed) stick.x += 1f;
                if (keys.aKey.isPressed || keys.leftArrowKey.isPressed) stick.x -= 1f;
            }

            if (stick.sqrMagnitude > 1f)
                stick.Normalize();

            bool auto = Autopilot && game != null && game.Phase.Value == VersusPhase.Battle;
            if (auto)
                stick = AutoSteer();

            Quaternion heading = Quaternion.Euler(0f, _yaw, 0f);
            Vector3 wish = heading * new Vector3(stick.x, 0f, stick.y) * flySpeed;
            if (wish.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(wish), 1f - Mathf.Exp(-12f * Time.deltaTime));

            // The cloud floats: Space climbs, Shift or Ctrl sinks, and it holds its height in between.
            float climb = 0f;
            if (keys != null)
            {
                if (keys.spaceKey.isPressed) climb += 1f;
                if (keys.leftShiftKey.isPressed || keys.leftCtrlKey.isPressed || keys.cKey.isPressed) climb -= 1f;
            }

            float altitude = Altitude();
            if (altitude < minAltitude && climb <= 0f)
                climb = Mathf.Clamp01((minAltitude - altitude) * 0.8f);
            if (altitude > maxAltitude && climb > 0f)
                climb = 0f;
            _vertical = Mathf.MoveTowards(_vertical, climb * climbSpeed, 24f * Time.deltaTime);

            Vector3 motion = wish + Vector3.up * _vertical + _knock;
            _knock = Vector3.MoveTowards(_knock, Vector3.zero, 18f * Time.deltaTime);
            motion += PushOffTitan();
            if (_controller != null && _controller.enabled)
                _controller.Move(motion * Time.deltaTime);

            if (transform.position.y < -20f)
                Teleport(game != null ? game.MageSpawnPoint() : Vector3.up * 6f, _yaw);

            if (_cursorFree || game == null)
                return;

            bool bolt = mouse != null && mouse.leftButton.isPressed;
            bool fireball = (mouse != null && mouse.rightButton.wasPressedThisFrame) || (keys != null && keys.fKey.wasPressedThisFrame);
            if (auto)
            {
                TitanController t = TitanController.Instance;
                float d = t != null ? Vector3.Distance(t.transform.position, transform.position) : 999f;
                bolt = d < 45f;
                fireball = d < 30f;
            }
            if (fireball && game.FireballReady.Value)
                Cast(game, SpellKind.Fireball);
            else if (bolt && Time.time >= _nextBolt)
                Cast(game, SpellKind.Bolt);
        }

        // ---------- Dev autopilot (development builds, "-autocast") ----------

        static bool? _autopilot;

        static bool Autopilot
        {
            get
            {
                if (_autopilot == null)
                    _autopilot = Debug.isDebugBuild && System.Array.IndexOf(System.Environment.GetCommandLineArgs(), "-autocast") >= 0;
                return _autopilot.Value;
            }
        }

        /// <summary>Walks to about 22 m from the titan, then circles it, facing it the whole time.</summary>
        Vector2 AutoSteer()
        {
            TitanController titan = TitanController.Instance;
            if (titan == null)
                return Vector2.zero;
            Vector3 to = titan.transform.position + Vector3.up * 4.5f - (transform.position + Vector3.up * cameraHeight);
            _yaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;
            _pitch = Mathf.Clamp(-Mathf.Atan2(to.y, new Vector2(to.x, to.z).magnitude) * Mathf.Rad2Deg, -25f, 60f);
            float d = new Vector2(to.x, to.z).magnitude;
            return new Vector2(Mathf.Sin(Time.time * 0.5f) > 0f ? 0.7f : -0.7f, d > 24f ? 1f : d < 18f ? -1f : 0f);
        }

        Vector3 PushOffTitan()
        {
            TitanController titan = TitanController.Instance;
            if (titan == null)
                return Vector3.zero;
            Vector3 away = transform.position - titan.transform.position;
            away.y = 0f;
            float d = away.magnitude;
            const float body = 2.2f;
            return d < body && d > 0.01f ? away / d * (body - d) * 12f : Vector3.zero;
        }

        void Cast(NetGame game, SpellKind kind)
        {
            Vector3 origin = staffTip != null ? staffTip.position : transform.position + Vector3.up * 2f;
            Vector3 aim = AimPoint();
            Vector3 dir = (aim - origin).normalized;
            if (kind == SpellKind.Fireball)
            {
                // Aim a touch high: the fireball droops.
                dir = (dir + Vector3.up * 0.06f).normalized;
            }

            game.Cast(kind, origin, dir);
            _nextBolt = Time.time + Versus.BoltDelay(game.Upgrades.Value);
            _cast = 1f;
            // Face the shot.
            Vector3 flat = dir;
            flat.y = 0f;
            if (flat.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.LookRotation(flat);
        }

        /// <summary>What the crosshair is over: the first thing under the middle of the screen that is not this mage.</summary>
        Vector3 AimPoint()
        {
            if (_camera == null)
                return transform.position + transform.forward * 30f;
            Ray ray = _camera.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            RaycastHit[] hits = Physics.RaycastAll(ray, 250f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            Vector3 point = ray.origin + ray.direction * 120f;
            foreach (RaycastHit hit in hits)
            {
                if (hit.collider == _controller || hit.distance < cameraDistance * 0.8f || hit.distance >= best)
                    continue;
                best = hit.distance;
                point = hit.point;
            }

            // The titan is a puppet with no colliders on this machine. Aim at its body if the ray passes it.
            TitanController titan = TitanController.Instance;
            if (titan != null)
            {
                Vector3 axis = titan.transform.position + Vector3.up * 5f;
                Vector3 toAxis = axis - ray.origin;
                float along = Vector3.Dot(toAxis, ray.direction);
                if (along > 0f && along < best)
                {
                    Vector3 near = ray.origin + ray.direction * along;
                    Vector3 off = near - axis;
                    if (new Vector2(off.x, off.z).magnitude < 2f && Mathf.Abs(off.y) < 4.5f)
                        point = near;
                }
            }

            return point;
        }

        void SetCursorFree(bool free)
        {
            if (free == _cursorFree && Cursor.lockState == (free ? CursorLockMode.None : CursorLockMode.Locked))
                return;
            _cursorFree = free;
            Cursor.lockState = free ? CursorLockMode.None : CursorLockMode.Locked;
            Cursor.visible = free;
        }

        void LateUpdate()
        {
            if (!IsSpawned || !IsOwner || _camera == null)
                return;

            Vector3 focus = transform.position + Vector3.up * cameraHeight;
            Quaternion view = Quaternion.Euler(_pitch, _yaw, 0f);
            // Over the right shoulder, so the crosshair is not covered by the mage.
            Vector3 shoulder = view * new Vector3(1.1f, 0f, 0f);
            Vector3 back = view * Vector3.back;
            float distance = cameraDistance;
            if (Physics.SphereCast(focus + shoulder, 0.3f, back, out RaycastHit hit, cameraDistance, ~0, QueryTriggerInteraction.Ignore) && hit.collider != _controller)
                distance = Mathf.Max(1.2f, hit.distance - 0.2f);

            _shake = Vector3.Lerp(_shake, Vector3.zero, 1f - Mathf.Exp(-9f * Time.deltaTime));
            _camera.transform.position = focus + shoulder + back * distance + _shake;
            _camera.transform.rotation = view;
        }

        /// <summary>A slam nearby rattles the camera, more the closer it lands.</summary>
        public void ShakeNear(Vector3 point)
        {
            float d = Vector3.Distance(point, transform.position);
            float amount = Mathf.Clamp01(1f - d / 30f) * 0.9f;
            _shake += Random.insideUnitSphere * amount;
        }

        void Teleport(Vector3 position, float yaw)
        {
            if (_controller != null)
                _controller.enabled = false;
            transform.position = position;
            transform.rotation = Quaternion.Euler(0f, yaw, 0f);
            _yaw = yaw;
            _vertical = 0f;
            if (_controller != null && IsOwner)
                _controller.enabled = true;
        }

        [Rpc(SendTo.Owner)]
        public void RespawnRpc(Vector3 position, float yaw)
        {
            Teleport(position, yaw);
        }

        /// <summary>The titan swatted the cloud. It goes tumbling, then settles.</summary>
        [Rpc(SendTo.Everyone)]
        public void KnockRpc(Vector3 velocity)
        {
            _tumble = 1f;
            if (IsOwner)
            {
                _knock += velocity;
                _shake += Random.insideUnitSphere * 0.5f;
            }
        }

        /// <summary>Height of the cloud over whatever is below it.</summary>
        float Altitude()
        {
            Vector3 from = transform.position + Vector3.up * 0.5f;
            foreach (RaycastHit hit in Physics.RaycastAll(from, Vector3.down, 80f, ~0, QueryTriggerInteraction.Ignore))
            {
                if (hit.collider == _controller || hit.collider.attachedRigidbody != null)
                    continue;
                return hit.distance - 0.5f;
            }

            return transform.position.y;
        }

        // ---------- The cloud ----------

        static Material _cloudMaterial;

        void BuildCloud()
        {
            if (_cloudMaterial == null)
            {
                _cloudMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                _cloudMaterial.SetColor("_BaseColor", new Color(0.96f, 0.97f, 1f));
                _cloudMaterial.SetFloat("_Smoothness", 0f);
                _cloudMaterial.EnableKeyword("_EMISSION");
                _cloudMaterial.SetColor("_EmissionColor", new Color(0.32f, 0.33f, 0.4f));
            }

            _cloud = new GameObject("Cloud").transform;
            _cloud.SetParent(transform, false);
            _cloud.localPosition = new Vector3(0f, -0.15f, 0f);
            // A fat puff in the middle, smaller ones around it.
            Vector4[] puffs =
            {
                new Vector4(0f, 0f, 0f, 1.9f),
                new Vector4(0.95f, -0.05f, 0.3f, 1.3f),
                new Vector4(-0.95f, -0.05f, -0.2f, 1.35f),
                new Vector4(0.2f, -0.1f, 0.95f, 1.2f),
                new Vector4(-0.3f, -0.05f, -0.95f, 1.25f),
                new Vector4(0.7f, 0.25f, -0.6f, 0.9f),
                new Vector4(-0.65f, 0.25f, 0.7f, 0.95f)
            };
            foreach (Vector4 p in puffs)
            {
                var puff = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                Destroy(puff.GetComponent<Collider>());
                puff.transform.SetParent(_cloud, false);
                puff.transform.localPosition = new Vector3(p.x, p.y, p.z);
                puff.transform.localScale = new Vector3(p.w, p.w * 0.55f, p.w);
                var renderer = puff.GetComponent<MeshRenderer>();
                renderer.sharedMaterial = _cloudMaterial;
                renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
        }

        // ---------- Everyone: procedural walk ----------

        void Animate()
        {
            float dt = Time.deltaTime;
            if (dt <= 0f)
                return;
            Vector3 delta = transform.position - _lastPos;
            _lastPos = transform.position;
            delta.y = 0f;
            _speed = Mathf.Lerp(_speed, delta.magnitude / dt, 1f - Mathf.Exp(-10f * dt));
            // Legs stay still on the cloud; only the arms and body move.
            float move = 0f;
            _gait += dt * (4f + 8f * move);
            _cast = Mathf.MoveTowards(_cast, 0f, dt * 3f);

            foreach (Limb limb in _limbs)
            {
                float swing = Mathf.Sin(_gait + limb.Phase) * limb.Degrees * move;
                limb.Bone.localRotation = limb.Rest * Quaternion.Euler(swing, 0f, 0f);
            }

            if (_spine != null)
                _spine.localRotation = _spineRest * Quaternion.Euler(8f * move + Mathf.Sin(Time.time * 2f) * 2f, Mathf.Sin(_gait) * 6f * move, 0f);
            if (_armR != null)
                _armR.localRotation = _armRRest * Quaternion.Euler(-90f * _cast + Mathf.Sin(_gait + Mathf.PI) * 18f * move, 0f, 0f);

            // Riding, not walking: the cloud bobs and the mage sways on it.
            float bob = Mathf.Sin(Time.time * 1.7f) * 0.12f;
            _tumble = Mathf.MoveTowards(_tumble, 0f, dt * 1.2f);
            if (_cloud != null)
            {
                _cloud.localPosition = new Vector3(0f, -0.15f + bob, 0f);
                _cloud.localRotation = Quaternion.Euler(Mathf.Sin(Time.time * 1.1f) * 3f + _tumble * 25f * Mathf.Sin(Time.time * 14f), Time.time * 8f, 0f);
            }

            if (model != null)
                model.localPosition = new Vector3(0f, 0.35f + bob, 0f);
            if (_glow != null)
                _glow.intensity = 2.5f + _cast * 6f + Mathf.Sin(Time.time * 5f) * 0.4f;
        }
    }
}
