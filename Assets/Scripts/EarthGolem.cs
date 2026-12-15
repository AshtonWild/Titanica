using System;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.UI;

namespace Titanica
{
    /// <summary>
    /// The earth golem: a boss bigger than the titan, the floating-rock golem from the monster pack, scaled up.
    /// It climbs out of the ground, walks at the titan with its own walk animation, hurls rocks from range,
    /// stomps up close (dust and flying debris), and shoves the titan back if he crowds it.
    /// Smashing it does next to nothing. The only way to beat it is to aim at a part (head, body, arms, legs)
    /// and flick it off: that part of the model breaks away as a real chunk and flies. It dies when nothing is left.
    /// Rocks it throws can be blocked by looking right at them as they arrive.
    /// Solo only.
    /// </summary>
    public class EarthGolem : MonoBehaviour
    {
        public static readonly List<EarthGolem> Active = new List<EarthGolem>();

        public const float FlickReach = 18f;
        const float ModelScale = 6.4f;
        const string IdleState = "Monster36_Idle";
        const string WalkState = "Monster36_Walk_InPlace";

        public float walkSpeed = 1.6f;
        public float throwEvery = 5.5f;
        public float stompRange = 15f;
        public float stompDamage = 9f;
        public float rockDamage = 14f;
        public float stopDistance = 13.5f;
        public float shoveDistance = 10.5f;

        public event Action Died;

        enum State
        {
            Rising,
            Walking,
            Throwing,
            Stomping,
            Dying
        }

        // Which bones make up each part. Everything not listed belongs to the body.
        static readonly string[][] PartBones =
        {
            new[] { "neck.x", "c_ear_01.l", "c_ear_01.r" },
            new[] { "root.x", "root_dupli_001.x", "root_dupli_002.x", "root_dupli_003.x", "root_dupli_004.x" },
            new[] { "shoulder.l" },
            new[] { "shoulder.r" },
            new[] { "thigh_stretch.l" },
            new[] { "thigh_stretch.r" }
        };

        static readonly string[] PartLabels = { "HEAD", "BODY", "LEFT ARM", "RIGHT ARM", "LEFT LEG", "RIGHT LEG" };

        readonly List<GolemPart> _parts = new List<GolemPart>();
        Transform _model;
        Animator _anim;
        SkinnedMeshRenderer _skin;
        int[] _vertexPart;
        Light _core;
        State _state = State.Rising;
        float _stateStart;
        float _nextThrow;
        float _nextStomp;
        float _nextShove;
        float _moving;
        float _fearUntil;
        float _wobble;
        Vector3 _wobbleAxis = Vector3.right;
        float _lastBonk;
        bool _toldShove;
        bool _walkingAnim;
        GolemPart _throwArm;
        Transform _rockInHand;
        GolemPart _stompLimb;
        Vector3 _stompTarget;
        readonly Dictionary<string, Transform> _bones = new Dictionary<string, Transform>();

        TitanController Titan => TitanController.Instance;
        public bool Alive => _state != State.Dying;
        public IReadOnlyList<GolemPart> Parts => _parts;

        // ---------- Building ----------

        public static EarthGolem Spawn(Vector3 position, Quaternion rotation, GameObject model, RuntimeAnimatorController animator)
        {
            if (model == null)
            {
                Debug.LogWarning("Earth golem has no model. Run Titanica/Build Battlefield.");
                return null;
            }

            var go = new GameObject("Earth Golem");
            go.transform.SetPositionAndRotation(position, rotation);
            var golem = go.AddComponent<EarthGolem>();
            golem.Build(model, animator);
            Active.Add(golem);
            EarthGolemHud.Show();
            return golem;
        }

        void Build(GameObject modelPrefab, RuntimeAnimatorController controller)
        {
            var body = gameObject.AddComponent<Rigidbody>();
            body.isKinematic = true;

            GameObject model = Instantiate(modelPrefab, transform);
            model.name = "Model";
            _model = model.transform;
            _model.localPosition = Vector3.down * 15f;
            _model.localRotation = Quaternion.identity;
            _model.localScale = Vector3.one * ModelScale;
            foreach (Collider c in model.GetComponentsInChildren<Collider>())
                Destroy(c);

            foreach (Transform t in model.GetComponentsInChildren<Transform>(true))
                _bones[t.name] = t;
            _skin = model.GetComponentInChildren<SkinnedMeshRenderer>();
            _skin.updateWhenOffscreen = true;

            // The clips are keyed from the object above "root".
            Transform animRoot = _bones.TryGetValue("root", out Transform root) ? root.parent : _model;
            _anim = animRoot.GetComponent<Animator>();
            if (_anim == null)
                _anim = animRoot.gameObject.AddComponent<Animator>();
            _anim.runtimeAnimatorController = controller;
            _anim.applyRootMotion = false;
            _anim.cullingMode = AnimatorCullingMode.AlwaysAnimate;

            var light = new GameObject("Core").AddComponent<Light>();
            light.transform.SetParent(transform, false);
            light.transform.localPosition = new Vector3(0f, 8f, 4f);
            light.type = LightType.Point;
            light.color = new Color(0.35f, 1f, 0.55f);
            light.range = 14f;
            light.intensity = 2.5f;
            _core = light;

            MapVertices();
            for (int i = 0; i < PartLabels.Length; i++)
                _parts.Add(MakePart(i));

            _stateStart = Time.time;
        }

        /// <summary>Which part each vertex of the skin belongs to, from the bone that moves it most.</summary>
        void MapVertices()
        {
            Transform[] bones = _skin.bones;
            var bonePart = new int[bones.Length];
            for (int b = 0; b < bones.Length; b++)
            {
                bonePart[b] = 1;
                for (Transform t = bones[b]; t != null && t != _model; t = t.parent)
                {
                    int found = PartOfBone(t.name);
                    if (found >= 0)
                    {
                        bonePart[b] = found;
                        break;
                    }
                }
            }

            BoneWeight[] weights = _skin.sharedMesh.boneWeights;
            _vertexPart = new int[weights.Length];
            for (int v = 0; v < weights.Length; v++)
                _vertexPart[v] = bonePart[weights[v].boneIndex0];
        }

        static int PartOfBone(string bone)
        {
            for (int p = 0; p < PartBones.Length; p++)
            {
                if (Array.IndexOf(PartBones[p], bone) >= 0)
                    return p;
            }

            return -1;
        }

        /// <summary>A hit box for one part, fitted to its vertices and riding on its main bone.</summary>
        GolemPart MakePart(int index)
        {
            Transform anchor = _bones[PartBones[index][0]];
            var go = new GameObject(PartLabels[index]);
            go.transform.SetParent(anchor, false);

            var mesh = new Mesh();
            // With useScale off the bake comes out at full world size here, scaled model and all.
            _skin.BakeMesh(mesh, false);
            Vector3[] verts = mesh.vertices;
            Destroy(mesh);
            var min = new Vector3(float.MaxValue, float.MaxValue, float.MaxValue);
            Vector3 max = -min;
            for (int v = 0; v < verts.Length && v < _vertexPart.Length; v++)
            {
                if (_vertexPart[v] != index)
                    continue;
                Vector3 world = _skin.transform.position + _skin.transform.rotation * verts[v];
                Vector3 local = anchor.InverseTransformPoint(world);
                min = Vector3.Min(min, local);
                max = Vector3.Max(max, local);
            }

            var box = go.AddComponent<BoxCollider>();
            if (min.x <= max.x)
            {
                box.center = (min + max) * 0.5f;
                box.size = (max - min) * 0.9f;
            }

            var part = go.AddComponent<GolemPart>();
            part.Init(this, (GolemPartKind)index, PartLabels[index], box);
            return part;
        }

        // ---------- Frame ----------

        void OnDestroy()
        {
            Active.Remove(this);
            if (_rockInHand != null)
                Destroy(_rockInHand.gameObject);
        }

        void Update()
        {
            TitanController titan = Titan;
            float dt = Time.deltaTime;
            float t = Time.time - _stateStart;

            if (_state == State.Dying)
            {
                _core.intensity = Mathf.MoveTowards(_core.intensity, 0f, dt * 3f);
                if (t > 3f)
                    Destroy(gameObject);
                return;
            }

            if (_state == State.Rising)
            {
                float k = Mathf.Clamp01(t / 3f);
                float ease = 1f - (1f - k) * (1f - k);
                _model.localPosition = Vector3.down * 15f * (1f - ease) + UnityEngine.Random.insideUnitSphere * 0.12f * (1f - k);
                if (titan != null && titan.dust != null && Mathf.Repeat(t, 0.4f) < dt)
                    titan.dust.PlayAt(transform.position + UnityEngine.Random.insideUnitSphere * 5f);
                if (titan != null && titan.battleCamera != null && Mathf.Repeat(t, 0.6f) < dt)
                    titan.battleCamera.Shake(0.08f);
                if (k >= 1f)
                {
                    _model.localPosition = Vector3.zero;
                    SetState(State.Walking);
                    _nextThrow = Time.time + 2f;
                    _nextStomp = Time.time + 1.5f;
                }

                return;
            }

            if (titan == null || !titan.IsAlive)
            {
                _moving = Mathf.MoveTowards(_moving, 0f, dt * 2f);
                Animate();
                return;
            }

            Vector3 toTitan = titan.transform.position - transform.position;
            toTitan.y = 0f;
            float distance = toTitan.magnitude;
            bool frightened = Time.time < _fearUntil;

            if (!frightened && toTitan.sqrMagnitude > 0.01f && _state != State.Stomping)
            {
                Quaternion face = Quaternion.LookRotation(toTitan);
                transform.rotation = Quaternion.RotateTowards(transform.rotation, face, 40f * dt);
            }

            bool walk = !frightened && _state == State.Walking && distance > stopDistance;
            _moving = Mathf.MoveTowards(_moving, walk ? 1f : 0f, dt * 1.5f);
            if (_moving > 0f)
            {
                float speed = walkSpeed * LegFactor * _moving;
                transform.position += transform.forward * speed * dt;
                SnapToGround();
            }

            if (!frightened)
            {
                Shove(titan, distance, toTitan);
                Think(titan, distance, t);
            }

            UpdateAim(titan);
            Animate();
        }

        void Animate()
        {
            if (_anim == null)
                return;
            bool walking = _moving > 0.2f;
            if (walking != _walkingAnim)
            {
                _walkingAnim = walking;
                _anim.CrossFadeInFixedTime(walking ? WalkState : IdleState, 0.35f);
            }

            _anim.speed = walking ? 0.55f * LegFactor + 0.2f : 0.8f;
        }

        float LegFactor
        {
            get
            {
                int legs = Count(GolemPartKind.LegLeft) + Count(GolemPartKind.LegRight);
                return legs == 2 ? 1f : legs == 1 ? 0.7f : 0.45f;
            }
        }

        /// <summary>Too close: it plants a hand on the titan and pushes him back.</summary>
        void Shove(TitanController titan, float distance, Vector3 toTitan)
        {
            if (distance > shoveDistance || Time.time < _nextShove || _state == State.Rising)
                return;
            _nextShove = Time.time + 1.1f;
            Vector3 away = toTitan.sqrMagnitude > 0.01f ? toTitan.normalized : transform.forward;
            titan.Shove(away * 17f);
            titan.battleCamera?.Shake(0.22f);
            GameAudio.Stomp(titan.transform.position + Vector3.up * 3f);
            titan.dust?.PlayAt(titan.transform.position + away * 1.5f);
            _wobble = 0.6f;
            _wobbleAxis = Vector3.Cross(Vector3.up, away);
            if (!_toldShove)
            {
                _toldShove = true;
                EarthGolemHud.Say("TOO CLOSE!  IT SHOVES YOU BACK.  FLICK FROM A STEP AWAY", 2.6f);
            }
        }

        void Think(TitanController titan, float distance, float t)
        {
            switch (_state)
            {
                case State.Walking:
                    if (distance < stompRange && Time.time >= _nextStomp && (HasLeg || HasArm))
                    {
                        _stompLimb = HasLeg ? Pick(GolemPartKind.LegLeft, GolemPartKind.LegRight) : Pick(GolemPartKind.ArmLeft, GolemPartKind.ArmRight);
                        _stompTarget = titan.transform.position;
                        SetState(State.Stomping);
                    }
                    else if (distance > 14f && HasArm && Time.time >= _nextThrow)
                    {
                        _throwArm = Pick(GolemPartKind.ArmLeft, GolemPartKind.ArmRight);
                        SetState(State.Throwing);
                        MakeRockInHand();
                    }

                    break;

                case State.Throwing:
                    if (_throwArm == null || !_throwArm.Attached)
                    {
                        DropRockInHand();
                        _nextThrow = Time.time + 2f;
                        SetState(State.Walking);
                        break;
                    }

                    if (_rockInHand != null)
                        _rockInHand.localScale = Vector3.one * Mathf.Lerp(0.2f, 1.6f, Mathf.Clamp01(t / 0.9f));
                    if (t >= 1.25f)
                    {
                        Release(titan, distance);
                        _nextThrow = Time.time + throwEvery * UnityEngine.Random.Range(0.85f, 1.15f);
                        SetState(State.Walking);
                    }

                    break;

                case State.Stomping:
                    if (_stompLimb == null || !_stompLimb.Attached)
                    {
                        _nextStomp = Time.time + 1.5f;
                        SetState(State.Walking);
                        break;
                    }

                    if (t >= 0.95f)
                    {
                        Slam(titan);
                        _nextStomp = Time.time + 3.2f;
                        SetState(State.Walking);
                    }

                    break;
            }
        }

        void SetState(State state)
        {
            _state = state;
            _stateStart = Time.time;
        }

        bool HasLeg => Count(GolemPartKind.LegLeft) + Count(GolemPartKind.LegRight) > 0;
        bool HasArm => Count(GolemPartKind.ArmLeft) + Count(GolemPartKind.ArmRight) > 0;

        int Count(GolemPartKind kind)
        {
            foreach (GolemPart part in _parts)
            {
                if (part.Kind == kind && part.Attached)
                    return 1;
            }

            return 0;
        }

        GolemPart Pick(GolemPartKind a, GolemPartKind b)
        {
            GolemPart first = null, second = null;
            foreach (GolemPart part in _parts)
            {
                if (!part.Attached)
                    continue;
                if (part.Kind == a)
                    first = part;
                else if (part.Kind == b)
                    second = part;
            }

            if (first != null && second != null)
                return UnityEngine.Random.value < 0.5f ? first : second;
            return first != null ? first : second;
        }

        void SnapToGround()
        {
            if (NavMesh.SamplePosition(transform.position, out NavMeshHit hit, 6f, NavMesh.AllAreas))
            {
                Vector3 p = transform.position;
                p.y = Mathf.Lerp(p.y, hit.position.y, 0.2f);
                transform.position = p;
            }
        }

        // ---------- Attacks ----------

        Transform HandOf(GolemPart arm) => _bones.TryGetValue(arm.Kind == GolemPartKind.ArmLeft ? "hand.l" : "hand.r", out Transform h) ? h : arm.transform;
        Transform FootOf(GolemPart leg) => _bones.TryGetValue(leg.Kind == GolemPartKind.LegLeft ? "foot.l" : "foot.r", out Transform f) ? f : leg.transform;

        void MakeRockInHand()
        {
            DropRockInHand();
            var go = new GameObject("RockInHand");
            go.transform.localScale = Vector3.one * 0.2f;
            go.AddComponent<MeshFilter>().sharedMesh = Boulder.RockMesh();
            go.AddComponent<MeshRenderer>().sharedMaterial = Boulder.RockMaterial();
            _rockInHand = go.transform;
        }

        void DropRockInHand()
        {
            if (_rockInHand != null)
                Destroy(_rockInHand.gameObject);
            _rockInHand = null;
        }

        void Release(TitanController titan, float distance)
        {
            Vector3 from = _rockInHand != null ? _rockInHand.position : HandOf(_throwArm).position + Vector3.up * 2f;
            DropRockInHand();
            // At his face, so a block is a matter of looking at it.
            Vector3 target = titan.transform.position + Vector3.up * 6.6f + titan.transform.forward * 0.5f;
            float flight = Mathf.Clamp(distance / 14f, 1.5f, 2.6f);
            GolemRock.Launch(from, target, flight, rockDamage);
            GameAudio.Crack(from, 0.6f);
        }

        void Slam(TitanController titan)
        {
            bool arm = _stompLimb.Kind == GolemPartKind.ArmLeft || _stompLimb.Kind == GolemPartKind.ArmRight;
            Vector3 foot = arm ? HandOf(_stompLimb).position : FootOf(_stompLimb).position;
            foot.y = transform.position.y;
            GameAudio.Stomp(foot);
            Debris(foot);

            float d = Vector3.Distance(Flat(foot), Flat(titan.transform.position));
            if (titan.battleCamera != null)
                titan.battleCamera.Shake(Mathf.Lerp(0.35f, 0.05f, Mathf.Clamp01(d / 30f)));
            // The stomp lands where the titan was when it lifted its foot. Step aside to dodge it.
            if (Vector3.Distance(Flat(_stompTarget), Flat(titan.transform.position)) < 5.5f)
                titan.ApplyDamage(stompDamage);

            foreach (Enemy e in FindObjectsByType<Enemy>())
            {
                if (e.IsAlive && !e.Remote && Vector3.Distance(Flat(e.BodyPosition), Flat(foot)) < 6f)
                    e.Knock(foot, 10f, 8f, 1.2f, 1.5f);
            }
        }

        /// <summary>A stomp throws up a ring of dust and a spray of stones.</summary>
        static void Debris(Vector3 at)
        {
            DustCloud dust = TitanController.Instance != null ? TitanController.Instance.dust : null;
            if (dust != null)
            {
                dust.PlayAt(at);
                for (int i = 0; i < 6; i++)
                {
                    float a = i / 6f * Mathf.PI * 2f;
                    dust.PlayAt(at + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * 3.2f);
                }
            }

            for (int i = 0; i < 10; i++)
            {
                var go = new GameObject("Debris");
                Vector3 flat = UnityEngine.Random.insideUnitCircle.normalized;
                Vector3 outward = new Vector3(flat.x, 0f, flat.y);
                go.transform.position = at + outward * UnityEngine.Random.Range(0.5f, 2.5f) + Vector3.up * 0.6f;
                go.transform.rotation = UnityEngine.Random.rotation;
                go.transform.localScale = Vector3.one * UnityEngine.Random.Range(0.25f, 0.7f);
                go.AddComponent<MeshFilter>().sharedMesh = Boulder.RockMesh();
                go.AddComponent<MeshRenderer>().sharedMaterial = Boulder.RockMaterial();
                var sphere = go.AddComponent<SphereCollider>();
                sphere.radius = 0.9f;
                Vector3 v = outward * UnityEngine.Random.Range(5f, 12f) + Vector3.up * UnityEngine.Random.Range(7f, 14f);
                RockSink.Loosen(go, v, 30f, UnityEngine.Random.Range(2f, 3.5f));
            }
        }

        static Vector3 Flat(Vector3 v) => new Vector3(v.x, 0f, v.z);

        // ---------- Getting hit ----------

        /// <summary>Smashes, claps, boulders and leaps only rock it a little. It says so.</summary>
        public void Bonk(Vector3 point)
        {
            if (!Alive || _state == State.Rising)
                return;
            _wobble = 1f;
            Vector3 away = transform.position - point;
            away.y = 0f;
            _wobbleAxis = away.sqrMagnitude > 0.01f ? Vector3.Cross(Vector3.up, away.normalized) : transform.right;
            if (Time.time - _lastBonk > 0.3f)
            {
                _lastBonk = Time.time;
                GameAudio.Crack(point, 0.5f);
                Titan?.dust?.PlayAt(point);
                EarthGolemHud.Say("IT BARELY FELT THAT!  AIM AT A PART AND FLICK IT OFF  [F]", 2.6f);
            }
        }

        /// <summary>Every golem near a slam or a clap gets bonked once.</summary>
        public static void BonkNear(Vector3 point, float radius)
        {
            for (int i = Active.Count - 1; i >= 0; i--)
            {
                EarthGolem golem = Active[i];
                foreach (GolemPart part in golem._parts)
                {
                    if (part.Attached && Vector3.Distance(part.ClosestPoint(point), point) < radius + 0.5f)
                    {
                        golem.Bonk(point);
                        break;
                    }
                }
            }
        }

        /// <summary>The titan's roar makes even the golem flinch, and shatters rocks in the air.</summary>
        public static void RoaredAt(Vector3 at)
        {
            foreach (EarthGolem golem in Active)
            {
                if (golem.Alive && Vector3.Distance(Flat(golem.transform.position), Flat(at)) < 45f)
                {
                    golem._fearUntil = Time.time + 2.5f;
                    if (golem._state == State.Throwing)
                    {
                        golem.DropRockInHand();
                        golem._nextThrow = Time.time + 3f;
                        golem.SetState(State.Walking);
                    }
                }
            }

            GolemRock.ShatterNear(at, 45f);
        }

        /// <summary>A flick connected. That piece of the model breaks away as a chunk and flies.</summary>
        public void LosePart(GolemPart part, Vector3 direction)
        {
            if (!part.Attached || !Alive)
                return;
            part.Detach();
            if (part == _throwArm)
                DropRockInHand();

            Vector3 flat = direction;
            flat.y = Mathf.Max(0f, flat.y);
            flat = flat.sqrMagnitude > 0.01f ? flat.normalized : transform.forward;
            GameObject chunk = Chunk((int)part.Kind);
            if (chunk != null)
                RockSink.Loosen(chunk, flat * 22f + Vector3.up * 10f, 900f, 10f);

            TitanController titan = Titan;
            Vector3 at = chunk != null ? chunk.transform.position : part.transform.position;
            GameAudio.Crack(at, 1f);
            if (titan != null)
            {
                titan.dust?.PlayAt(at);
                titan.battleCamera?.Shake(0.15f);
            }

            int left = 0;
            foreach (GolemPart p in _parts)
            {
                if (p.Attached)
                    left++;
            }

            if (left == 0)
            {
                Die();
                return;
            }

            EarthGolemHud.Say(part.Label + " OFF!  " + left + (left == 1 ? " PART LEFT" : " PARTS LEFT"), 1.8f);
        }

        /// <summary>
        /// Cuts this part's triangles out of the skin, posed as it is right now, into a loose mesh of its own.
        /// The part on the golem is then shrunk away, so it looks like the very same rock broke off.
        /// </summary>
        GameObject Chunk(int index)
        {
            var baked = new Mesh();
            _skin.BakeMesh(baked, false);
            Vector3[] verts = baked.vertices;
            Vector3[] normals = baked.normals;
            Vector2[] uvs = baked.uv;
            int[] tris = baked.triangles;

            var map = new Dictionary<int, int>();
            var outVerts = new List<Vector3>();
            var outNormals = new List<Vector3>();
            var outUvs = new List<Vector2>();
            var outTris = new List<int>();
            for (int i = 0; i + 2 < tris.Length; i += 3)
            {
                int a = tris[i], b = tris[i + 1], c = tris[i + 2];
                if (_vertexPart[a] != index || _vertexPart[b] != index || _vertexPart[c] != index)
                    continue;
                foreach (int v in new[] { a, b, c })
                {
                    if (!map.TryGetValue(v, out int n))
                    {
                        n = outVerts.Count;
                        map[v] = n;
                        outVerts.Add(verts[v]);
                        outNormals.Add(v < normals.Length ? normals[v] : Vector3.up);
                        outUvs.Add(v < uvs.Length ? uvs[v] : Vector2.zero);
                    }

                    outTris.Add(n);
                }
            }

            Destroy(baked);
            if (outTris.Count == 0)
                return null;

            // Centre the chunk on itself so it tumbles about its own middle.
            Vector3 centre = Vector3.zero;
            foreach (Vector3 v in outVerts)
                centre += v;
            centre /= outVerts.Count;
            for (int i = 0; i < outVerts.Count; i++)
                outVerts[i] -= centre;

            var mesh = new Mesh { name = "Golem " + PartLabels[index] };
            mesh.indexFormat = outVerts.Count > 65000 ? UnityEngine.Rendering.IndexFormat.UInt32 : UnityEngine.Rendering.IndexFormat.UInt16;
            mesh.SetVertices(outVerts);
            mesh.SetNormals(outNormals);
            mesh.SetUVs(0, outUvs);
            mesh.SetTriangles(outTris, 0);
            mesh.RecalculateBounds();

            var go = new GameObject("Golem " + PartLabels[index]);
            go.transform.SetPositionAndRotation(_skin.transform.position + _skin.transform.rotation * centre, _skin.transform.rotation);
            go.AddComponent<MeshFilter>().sharedMesh = mesh;
            go.AddComponent<MeshRenderer>().sharedMaterials = _skin.sharedMaterials;
            var box = go.AddComponent<BoxCollider>();
            box.center = mesh.bounds.center;
            box.size = mesh.bounds.size * 0.85f;
            return go;
        }

        void Die()
        {
            SetState(State.Dying);
            DropRockInHand();
            Active.Remove(this);
            EarthGolemHud.Say("THE EARTH GOLEM CRUMBLES!", 3f);
            GameAudio.Stomp(transform.position + Vector3.up * 3f);
            Titan?.dust?.PlayAt(transform.position);
            if (_skin != null)
                _skin.enabled = false;
            Died?.Invoke();
        }

        // ---------- Aim ----------

        void UpdateAim(TitanController titan)
        {
            Camera cam = Camera.main;
            if (cam == null || titan.Cinematic || GameMode.TitanIsBot)
                return;
            GolemPart aimed = GolemPart.Aimed(cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f)), titan.transform.position, out bool tooFar, true);
            if (aimed == null || aimed.Golem != this)
                return;
            EarthGolemHud.Aim(tooFar ? "TOO FAR!  WALK CLOSER" : "[F] FLICK THE " + aimed.Label, aimed.Centre, !tooFar);
        }

        // ---------- Pose, on top of the animation ----------

        void LateUpdate()
        {
            if (_model == null)
                return;

            // Parts that came off stay off, whatever the animation says.
            foreach (GolemPart part in _parts)
            {
                if (part.Attached)
                    continue;
                foreach (string bone in PartBones[(int)part.Kind])
                {
                    if (_bones.TryGetValue(bone, out Transform gone))
                        gone.localScale = Vector3.one * 0.0001f;
                }
            }

            if (_state == State.Rising || _state == State.Dying)
                return;

            float dt = Time.deltaTime;
            _wobble = Mathf.MoveTowards(_wobble, 0f, dt * 2.5f);
            bool frightened = Time.time < _fearUntil;
            _model.localRotation = Quaternion.AngleAxis(Mathf.Sin(Time.time * 18f) * 3f * _wobble, transform.InverseTransformDirection(_wobbleAxis));
            _model.localPosition = frightened ? UnityEngine.Random.insideUnitSphere * 0.1f : Vector3.zero;

            Vector3 right = transform.right;
            float t = Time.time - _stateStart;
            if (_state == State.Throwing && _throwArm != null && _throwArm.Attached)
            {
                // Up and back over the head while the rock grows, then a fast heave forward.
                float k = Mathf.Clamp01(t / 0.9f);
                float angle = t < 1.1f ? Mathf.Lerp(0f, -150f, k * k * (3f - 2f * k)) : Mathf.Lerp(-150f, -50f, (t - 1.1f) / 0.15f);
                Turn(PartBones[(int)_throwArm.Kind][0], angle, right);
                if (_rockInHand != null)
                    _rockInHand.position = HandOf(_throwArm).position + Vector3.up * 1.2f;
            }
            else if (_state == State.Stomping && _stompLimb != null && _stompLimb.Attached)
            {
                bool arm = _stompLimb.Kind == GolemPartKind.ArmLeft || _stompLimb.Kind == GolemPartKind.ArmRight;
                float k = Mathf.Clamp01(t / 0.95f);
                float up = k < 0.75f ? k / 0.75f : 1f - (k - 0.75f) / 0.25f;
                up = up * up * (3f - 2f * up);
                Turn(PartBones[(int)_stompLimb.Kind][0], (arm ? -140f : -40f) * up, right);
            }
        }

        void Turn(string bone, float degrees, Vector3 axis)
        {
            if (_bones.TryGetValue(bone, out Transform t))
                t.rotation = Quaternion.AngleAxis(degrees, axis) * t.rotation;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Active.Clear();
        }
    }

    public enum GolemPartKind
    {
        Head,
        Body,
        ArmLeft,
        ArmRight,
        LegLeft,
        LegRight
    }

    /// <summary>One part of the earth golem: a hit box on its bone, and whether it is still on.</summary>
    public class GolemPart : MonoBehaviour
    {
        static readonly RaycastHit[] _hits = new RaycastHit[32];

        public EarthGolem Golem { get; private set; }
        public GolemPartKind Kind { get; private set; }
        public string Label { get; private set; }
        public bool Attached { get; private set; } = true;

        BoxCollider _box;

        public void Init(EarthGolem golem, GolemPartKind kind, string label, BoxCollider box)
        {
            Golem = golem;
            Kind = kind;
            Label = label;
            _box = box;
        }

        public Vector3 Centre => _box != null ? _box.bounds.center : transform.position;

        public static GolemPart From(Collider c)
        {
            if (c == null)
                return null;
            GolemPart part = c.GetComponent<GolemPart>();
            return part != null && part.Attached && part.Golem != null ? part : null;
        }

        public Vector3 ClosestPoint(Vector3 point)
        {
            return _box != null && _box.enabled ? _box.ClosestPoint(point) : transform.position;
        }

        public static GolemPart Aimed(Ray ray, Vector3 titanPosition)
        {
            GolemPart part = Aimed(ray, titanPosition, out bool tooFar, false);
            return tooFar ? null : part;
        }

        /// <summary>
        /// The golem part under the crosshair, if nothing solid is in front of it.
        /// A thin miss still counts, so it does not take pixel-perfect aim.
        /// </summary>
        public static GolemPart Aimed(Ray ray, Vector3 titanPosition, out bool tooFar, bool includeFar)
        {
            tooFar = false;
            if (EarthGolem.Active.Count == 0)
                return null;
            GolemPart part = FirstHit(ray, 0f) ?? FirstHit(ray, 1.1f);
            if (part == null)
                return null;
            Vector3 near = part.ClosestPoint(titanPosition);
            near.y = titanPosition.y;
            tooFar = Vector3.Distance(near, titanPosition) > EarthGolem.FlickReach;
            return tooFar && !includeFar ? null : part;
        }

        static GolemPart FirstHit(Ray ray, float radius)
        {
            int count = radius > 0f
                ? Physics.SphereCastNonAlloc(ray, radius, _hits, 90f, ~0, QueryTriggerInteraction.Ignore)
                : Physics.RaycastNonAlloc(ray, _hits, 90f, ~0, QueryTriggerInteraction.Ignore);
            Transform titan = TitanController.Instance != null ? TitanController.Instance.transform : null;
            float best = float.MaxValue;
            GolemPart found = null;
            bool blocked = false;
            for (int i = 0; i < count; i++)
            {
                RaycastHit hit = _hits[i];
                if (hit.distance >= best || (titan != null && hit.collider.transform.IsChildOf(titan)))
                    continue;
                GolemPart part = From(hit.collider);
                // Small things (enemies, loose bones, thrown rocks) never hide the golem.
                if (part == null && hit.collider.attachedRigidbody != null && !hit.collider.attachedRigidbody.isKinematic)
                    continue;
                if (part == null && Enemy.FromCollider(hit.collider) != null)
                    continue;
                best = hit.distance;
                found = part;
                blocked = part == null;
            }

            return blocked ? null : found;
        }

        public void KnockOff(Vector3 direction)
        {
            if (Golem != null)
                Golem.LosePart(this, direction);
        }

        public void Detach()
        {
            Attached = false;
            if (_box != null)
                _box.enabled = false;
        }
    }

    /// <summary>A rock that has come loose: physics for a while, then it sinks into the ground and goes.</summary>
    public class RockSink : MonoBehaviour
    {
        float _sinkAt;
        Rigidbody _body;

        public static void Loosen(GameObject go, Vector3 velocity, float mass, float sinkAfter)
        {
            var body = go.GetComponent<Rigidbody>();
            if (body == null)
                body = go.AddComponent<Rigidbody>();
            body.isKinematic = false;
            body.mass = mass;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.linearVelocity = velocity;
            body.angularVelocity = UnityEngine.Random.insideUnitSphere * 3f;

            TitanController titan = TitanController.Instance;
            if (titan != null)
            {
                foreach (Collider mine in go.GetComponentsInChildren<Collider>())
                {
                    foreach (Collider his in titan.GetComponentsInChildren<Collider>())
                        Physics.IgnoreCollision(mine, his, true);
                }
            }

            var sink = go.AddComponent<RockSink>();
            sink._body = body;
            sink._sinkAt = Time.time + sinkAfter;
        }

        void Update()
        {
            if (Time.time < _sinkAt)
                return;
            if (_body != null && !_body.isKinematic)
            {
                _body.isKinematic = true;
                foreach (Collider c in GetComponentsInChildren<Collider>())
                    c.enabled = false;
            }

            transform.position += Vector3.down * Time.deltaTime * 0.9f;
            if (Time.time > _sinkAt + 4f)
                Destroy(gameObject);
        }
    }

    /// <summary>
    /// A rock the golem throws. It flies a fixed arc at the titan's face. Look straight at it as it arrives and the
    /// titan swats it away; otherwise it hits. The titan's roar shatters any in the air.
    /// </summary>
    public class GolemRock : MonoBehaviour
    {
        public static readonly List<GolemRock> Flying = new List<GolemRock>();

        const float Radius = 1.5f;
        const float BlockDistance = 10f;

        Vector3 _from;
        Vector3 _velocity;
        float _born;
        float _damage;
        Vector3 _spin;

        public Vector3 Position => transform.position;

        public static void Launch(Vector3 from, Vector3 target, float flight, float damage)
        {
            var go = new GameObject("Golem Rock");
            go.transform.position = from;
            go.transform.localScale = Vector3.one * Radius;
            go.AddComponent<MeshFilter>().sharedMesh = Boulder.RockMesh();
            go.AddComponent<MeshRenderer>().sharedMaterial = Boulder.RockMaterial();

            var trail = go.AddComponent<TrailRenderer>();
            trail.time = 0.35f;
            trail.startWidth = 2.2f;
            trail.endWidth = 0f;
            trail.sharedMaterial = TrailMaterial();
            trail.startColor = new Color(0.55f, 0.48f, 0.4f, 0.55f);
            trail.endColor = new Color(0.55f, 0.48f, 0.4f, 0f);
            trail.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            var rock = go.AddComponent<GolemRock>();
            rock._from = from;
            float g = Boulder.Gravity;
            Vector3 v = (target - from) / flight;
            v.y += 0.5f * g * flight;
            rock._velocity = v;
            rock._born = Time.time;
            rock._damage = damage;
            rock._spin = UnityEngine.Random.onUnitSphere * 220f;
            Flying.Add(rock);
        }

        static Material _trail;

        static Material TrailMaterial()
        {
            if (_trail == null)
                _trail = GoreFX.SoftParticleMaterial(GoreFX.SoftTexture(64), false);
            return _trail;
        }

        void OnDestroy()
        {
            Flying.Remove(this);
        }

        void Update()
        {
            float t = Time.time - _born;
            Vector3 p = _from + _velocity * t + 0.5f * Physics.gravity * t * t;
            transform.position = p;
            transform.Rotate(_spin * Time.deltaTime, Space.World);

            TitanController titan = TitanController.Instance;
            if (titan != null && titan.IsAlive)
            {
                Camera cam = Camera.main;
                Vector3 eye = cam != null && !titan.Cinematic ? cam.transform.position : titan.transform.position + Vector3.up * 7f;
                float distance = Vector3.Distance(p, eye);
                if (distance < BlockDistance && cam != null && !titan.Cinematic && LookingAt(cam, p, distance))
                {
                    Block(titan, cam);
                    return;
                }

                Vector3 flat = p - titan.transform.position;
                flat.y = 0f;
                if (flat.magnitude < 2.6f + Radius * 0.5f && p.y > titan.transform.position.y && p.y < titan.transform.position.y + 9f)
                {
                    Hit(titan);
                    return;
                }
            }

            float ground = 0f;
            if (NavMesh.SamplePosition(p, out NavMeshHit hit, 12f, NavMesh.AllAreas))
                ground = hit.position.y;
            if ((p.y < ground + Radius * 0.6f && t > 0.3f) || t > 7f)
                Land();
        }

        /// <summary>The crosshair is on it, give or take its size.</summary>
        public static bool LookingAt(Camera cam, Vector3 point, float distance)
        {
            float allowed = Mathf.Max(11f, Mathf.Atan2(Radius * 2.2f, Mathf.Max(1f, distance)) * Mathf.Rad2Deg);
            return Vector3.Angle(cam.transform.forward, point - cam.transform.position) < allowed;
        }

        void Block(TitanController titan, Camera cam)
        {
            Vector3 p = transform.position;
            titan.ActiveHand?.Bat(p);
            GameAudio.Crack(p, 0.9f);
            titan.dust?.PlayAt(p);
            titan.battleCamera?.Shake(0.08f);
            EarthGolemHud.Say("BLOCKED!", 0.9f);
            Vector3 side = Vector3.Cross(Vector3.up, cam.transform.forward).normalized * (UnityEngine.Random.value < 0.5f ? -1f : 1f);
            Loose(side * 16f + Vector3.up * 7f + cam.transform.forward * 3f);
        }

        void Hit(TitanController titan)
        {
            GameAudio.Crack(transform.position, 1f);
            titan.dust?.PlayAt(transform.position);
            titan.ApplyDamage(_damage);
            EarthGolemHud.Say("OOF!  LOOK AT THE ROCKS TO BLOCK THEM", 2f);
            Vector3 back = transform.position - titan.transform.position;
            back.y = 0f;
            Loose(back.normalized * 4f + Vector3.up * 2f);
        }

        void Land()
        {
            GameAudio.Thud(transform.position);
            TitanController.Instance?.dust?.PlayAt(transform.position);
            Loose(_velocity * 0.15f);
        }

        void Loose(Vector3 velocity)
        {
            Flying.Remove(this);
            var trail = GetComponent<TrailRenderer>();
            if (trail != null)
                trail.emitting = false;
            var sphere = gameObject.AddComponent<SphereCollider>();
            sphere.radius = 0.9f;
            RockSink.Loosen(gameObject, velocity, 300f, 6f);
            Destroy(this);
        }

        public static void ShatterNear(Vector3 at, float radius)
        {
            for (int i = Flying.Count - 1; i >= 0; i--)
            {
                GolemRock rock = Flying[i];
                if (rock == null || Vector3.Distance(rock.transform.position, at) > radius)
                    continue;
                GameAudio.Crack(rock.transform.position, 0.7f);
                TitanController.Instance?.dust?.PlayAt(rock.transform.position);
                Vector3 away = rock.transform.position - at;
                rock.Loose(away.normalized * 12f + Vector3.up * 8f);
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Flying.Clear();
        }
    }

    /// <summary>
    /// The boss's corner of the screen: its name and which parts are still on, a line of advice,
    /// the "[F] FLICK THE HEAD" prompt, and a ring around every rock in the air (an arrow at the edge if it is off screen).
    /// </summary>
    public class EarthGolemHud : MonoBehaviour
    {
        static EarthGolemHud _instance;

        Canvas _canvas;
        TMP_Text _title;
        TMP_Text _parts;
        TMP_Text _say;
        TMP_Text _aim;
        readonly List<RectTransform> _rings = new List<RectTransform>();
        readonly List<TMP_Text> _ringLabels = new List<TMP_Text>();
        float _sayUntil;
        float _aimUntil;
        Vector3 _aimPoint;
        bool _aimGood;
        RectTransform _aimRing;
        float _introUntil;
        static Sprite _ringSprite;
        readonly System.Text.StringBuilder _text = new System.Text.StringBuilder();

        public static void Show()
        {
            if (_instance == null)
                _instance = new GameObject("EarthGolemHud").AddComponent<EarthGolemHud>();
            _instance._introUntil = Time.time + 9f;
            Say("THE EARTH GOLEM!  SMASHING WON'T HURT IT.  AIM AT ITS PARTS AND FLICK [F] THEM OFF", 6f);
        }

        public static void Say(string line, float seconds)
        {
            if (_instance == null)
                return;
            _instance.Build();
            _instance._say.text = line;
            _instance._sayUntil = Time.time + seconds;
        }

        public static void Aim(string line, Vector3 point, bool inReach)
        {
            if (_instance == null)
                return;
            _instance.Build();
            _instance._aim.text = line;
            _instance._aim.color = inReach ? UiKit.Gold : UiKit.Parchment;
            _instance._aimPoint = point;
            _instance._aimGood = inReach;
            _instance._aimUntil = Time.time + 0.1f;
        }

        void Build()
        {
            if (_canvas != null)
                return;
            _canvas = UiKit.Canvas("EarthGolemCanvas", 14);
            _canvas.transform.SetParent(transform, false);
            Transform root = _canvas.transform;

            // Along the bottom, above the power bar, clear of the health bar and Pip at the top.
            RectTransform title = UiKit.Rect(root, "Title", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 300f), new Vector2(900f, 56f));
            _title = UiKit.Label(title, "THE EARTH GOLEM", 42f, UiKit.Gold, TextAlignmentOptions.Center, true);
            RectTransform parts = UiKit.Rect(root, "Parts", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 256f), new Vector2(1200f, 40f));
            _parts = UiKit.Label(parts, "", 26f, UiKit.Parchment, TextAlignmentOptions.Center, true);
            RectTransform say = UiKit.Rect(root, "Say", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 205f), new Vector2(1600f, 46f));
            _say = UiKit.Label(say, "", 28f, UiKit.Parchment, TextAlignmentOptions.Center, true);
            RectTransform aim = UiKit.Rect(root, "Aim", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -70f), new Vector2(900f, 50f));
            _aim = UiKit.Label(aim, "", 34f, UiKit.Gold, TextAlignmentOptions.Center, true);

            _aimRing = UiKit.Rect(root, "AimRing", new Vector2(0f, 0f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(170f, 170f));
            var aimImage = _aimRing.gameObject.AddComponent<Image>();
            aimImage.sprite = RingSprite();
            aimImage.raycastTarget = false;
            _aimRing.gameObject.SetActive(false);

            for (int i = 0; i < 4; i++)
            {
                RectTransform ring = UiKit.Rect(root, "Rock" + i, new Vector2(0f, 0f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(120f, 120f));
                var image = ring.gameObject.AddComponent<Image>();
                image.sprite = RingSprite();
                image.raycastTarget = false;
                RectTransform labelRect = UiKit.Rect(ring, "Label", new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), new Vector2(0f, -4f), new Vector2(300f, 40f));
                TMP_Text label = UiKit.Label(labelRect, "", 28f, UiKit.Blood, TextAlignmentOptions.Center, true);
                ring.gameObject.SetActive(false);
                _rings.Add(ring);
                _ringLabels.Add(label);
            }
        }

        void LateUpdate()
        {
            bool any = EarthGolem.Active.Count > 0 || GolemRock.Flying.Count > 0 || Time.time < _sayUntil;
            bool show = any && !GameMode.InMenu && !GiantCards.Open;
            if (_canvas == null)
            {
                if (!show)
                    return;
                Build();
            }

            _canvas.gameObject.SetActive(show);
            if (!show)
                return;

            EarthGolem golem = EarthGolem.Active.Count > 0 ? EarthGolem.Active[0] : null;
            _title.gameObject.SetActive(golem != null);
            _parts.gameObject.SetActive(golem != null);
            if (golem != null)
            {
                _text.Clear();
                foreach (GolemPart part in golem.Parts)
                {
                    if (_text.Length > 0)
                        _text.Append("    ");
                    if (part.Attached)
                        _text.Append(part.Label);
                    else
                        _text.Append("<color=#6E655C><s>").Append(part.Label).Append("</s></color>");
                }

                _parts.text = _text.ToString();
            }

            _say.gameObject.SetActive(Time.time < _sayUntil);
            bool aiming = Time.time < _aimUntil;
            _aim.gameObject.SetActive(aiming);

            Camera cam = Camera.main;
            // A gold ring on the part the flick would hit.
            bool ringOn = aiming && cam != null;
            if (ringOn)
            {
                Vector3 vp = cam.WorldToViewportPoint(_aimPoint);
                ringOn = vp.z > 0f;
                if (ringOn)
                {
                    Vector2 cs = ((RectTransform)_canvas.transform).rect.size;
                    _aimRing.anchoredPosition = new Vector2(vp.x * cs.x, vp.y * cs.y);
                    _aimRing.localScale = Vector3.one * (1f + 0.08f * Mathf.Sin(Time.time * 9f));
                    _aimRing.GetComponent<Image>().color = _aimGood ? UiKit.Gold : new Color(1f, 1f, 1f, 0.4f);
                }
            }

            _aimRing.gameObject.SetActive(ringOn);
            TitanController titan = TitanController.Instance;
            int used = 0;
            if (cam != null && titan != null && !titan.Cinematic)
            {
                RectTransform canvasRect = (RectTransform)_canvas.transform;
                Vector2 size = canvasRect.rect.size;
                foreach (GolemRock rock in GolemRock.Flying)
                {
                    if (used >= _rings.Count || rock == null)
                        break;
                    RectTransform ring = _rings[used];
                    TMP_Text label = _ringLabels[used];
                    used++;
                    ring.gameObject.SetActive(true);

                    Vector3 sp = cam.WorldToViewportPoint(rock.Position);
                    bool behind = sp.z < 0f;
                    bool onScreen = !behind && sp.x > 0.04f && sp.x < 0.96f && sp.y > 0.06f && sp.y < 0.94f;
                    float distance = Vector3.Distance(cam.transform.position, rock.Position);
                    bool locked = !behind && GolemRock.LookingAt(cam, rock.Position, distance);
                    Vector2 v = new Vector2(sp.x, sp.y);
                    if (behind)
                        v = new Vector2(1f - v.x, 1f - v.y);
                    if (!onScreen)
                    {
                        // Pin to the edge, in the direction of the rock.
                        Vector2 d = v - new Vector2(0.5f, 0.5f);
                        if (behind && d.sqrMagnitude < 0.0001f)
                            d = Vector2.down;
                        float scale = 0.44f / Mathf.Max(Mathf.Abs(d.x), Mathf.Abs(d.y) * 1.05f);
                        v = new Vector2(0.5f, 0.5f) + d * scale;
                    }

                    ring.anchoredPosition = new Vector2(v.x * size.x, v.y * size.y);
                    float pulse = 1f + 0.12f * Mathf.Sin(Time.time * 14f);
                    float near = Mathf.Clamp01(1f - distance / 60f);
                    ring.localScale = Vector3.one * (0.7f + near * 0.8f) * pulse;
                    var image = ring.GetComponent<Image>();
                    image.color = locked ? new Color(0.45f, 1f, 0.5f) : UiKit.Blood;
                    label.color = image.color;
                    label.text = locked ? "BLOCK!" : onScreen ? "LOOK AT IT!" : "ROCK!";
                }
            }

            for (int i = used; i < _rings.Count; i++)
                _rings[i].gameObject.SetActive(false);
        }

        static Sprite RingSprite()
        {
            if (_ringSprite != null)
                return _ringSprite;
            const int size = 128;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f - half) / half;
                    float dy = (y + 0.5f - half) / half;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float a = Mathf.Clamp01(1f - Mathf.Abs(d - 0.82f) / 0.09f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }

            tex.Apply();
            _ringSprite = Sprite.Create(tex, new Rect(0, 0, size, size), new Vector2(0.5f, 0.5f));
            return _ringSprite;
        }
    }
}
