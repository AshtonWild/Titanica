using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Titanica
{
    /// <summary>
    /// Purple blood for the living, an exploding skeleton for the dead-already.
    ///
    /// A skeleton burst layers several things so it reads as a crunch rather than a puff:
    /// a bright flash, fast white streaks, a soft dust cloud that billows and fades, a spray of bouncing bone chips,
    /// and real pieces that clatter about: a spinning skull, curved ribs, long and short bones, vertebrae.
    /// A dusty scuff is left on the ground.
    ///
    /// Everything is pooled and builds itself on first use if the scene has no GoreFX.
    /// </summary>
    public class GoreFX : MonoBehaviour
    {
        public static GoreFX Instance { get; private set; }

        [Tooltip("Optional. Particle material for droplets. Built at runtime when empty.")]
        public Material dropletMaterial;
        [Tooltip("Optional. Transparent unlit material for ground splats. Built at runtime when empty.")]
        public Material splatMaterial;
        [Tooltip("Optional. Lit material for bone pieces. Built at runtime when empty.")]
        public Material boneMaterial;

        public Color bloodColor = new Color(0.56f, 0.12f, 0.78f);
        public Color bloodDark = new Color(0.27f, 0.04f, 0.4f);
        public Color boneColor = new Color(0.93f, 0.9f, 0.8f);
        public Color boneShade = new Color(0.78f, 0.72f, 0.6f);
        public Color dustColor = new Color(0.85f, 0.8f, 0.7f);

        const int SplatPool = 48;
        const int BonePool = 96;

        enum Piece
        {
            Long,
            Short,
            Rib,
            Vertebra,
            Skull
        }

        ParticleSystem _droplets;
        ParticleSystem _flash;
        ParticleSystem _streaks;
        ParticleSystem _cloud;
        ParticleSystem _chips;
        readonly List<Renderer> _splats = new List<Renderer>();
        readonly List<Rigidbody> _bones = new List<Rigidbody>();
        int _nextSplat;
        int _nextBone;
        // Each pooled piece counts its reuses, so a fade started for an older burst knows to stop.
        readonly int[] _boneGen = new int[BonePool];
        readonly int[] _splatGen = new int[SplatPool];
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        Mesh _longMesh;
        Mesh _ribMesh;
        Mesh _vertebraMesh;
        Mesh _skullMesh;
        Material _socketMaterial;
        Material[] _boneOnly;
        Material[] _skullMaterials;

        public static GoreFX Get()
        {
            if (Instance == null)
                Instance = new GameObject("GoreFX").AddComponent<GoreFX>();
            return Instance;
        }

        /// <summary>Spray at a point. Intensity 1 is a full crush, around 0.4 a slam kill.</summary>
        /// <summary>Every burst, as it happens. The host forwards these so the mage sees the same mess.</summary>
        public static event System.Action<Vector3, Enemy.GoreKind, float, Vector3> Sprayed;

        public static void Burst(Vector3 point, Enemy.GoreKind kind, float intensity, Vector3 push = default)
        {
            Get().Spray(point, kind, intensity, push);
            if (kind == Enemy.GoreKind.Bones)
                GameAudio.Bones(point);
            Sprayed?.Invoke(point, kind, intensity, push);
        }

        void Awake()
        {
            if (Instance != null && Instance != this)
            {
                Destroy(gameObject);
                return;
            }

            Instance = this;
            Texture2D round = RoundTexture(32, false);
            Texture2D blob = RoundTexture(64, true);
            Texture2D soft = SoftTexture(64);

            if (dropletMaterial == null)
                dropletMaterial = ParticleMaterial(round);
            if (splatMaterial == null)
                splatMaterial = SplatMaterial(blob);
            if (boneMaterial == null)
            {
                boneMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit"));
                boneMaterial.SetColor(BaseColor, boneColor);
                boneMaterial.SetFloat("_Smoothness", 0.35f);
            }

            _socketMaterial = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            _socketMaterial.SetColor(BaseColor, new Color(0.12f, 0.08f, 0.07f));
            _socketMaterial.SetFloat("_Smoothness", 0.1f);
            _boneOnly = new[] { boneMaterial };
            _skullMaterials = new[] { boneMaterial, _socketMaterial };

            Material softAlpha = SoftParticleMaterial(soft, false);
            Material softAdd = SoftParticleMaterial(soft, true);

            _droplets = BuildDroplets();
            _flash = BuildFlash(softAdd);
            _streaks = BuildStreaks(softAlpha);
            _cloud = BuildCloud(softAlpha);
            _chips = BuildChips();
            BuildSplats();
            BuildBones();
        }

        void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        void Spray(Vector3 point, Enemy.GoreKind kind, float intensity, Vector3 push)
        {
            intensity = Mathf.Clamp(intensity, 0.1f, 1.5f);
            if (kind == Enemy.GoreKind.Bones)
            {
                SprayBones(point, intensity, push);
                return;
            }

            Flash(point, new Color(0.85f, 0.5f, 1f, 0.8f), intensity * 0.7f);
            _droplets.transform.position = point;
            _droplets.Emit(Mathf.RoundToInt(90 * intensity));
            StartCoroutine(SplatLater(point, Mathf.RoundToInt(2 + 4 * intensity), intensity, bloodColor, bloodDark, 14f, 0.92f));
        }

        void SprayBones(Vector3 point, float intensity, Vector3 push)
        {
            Flash(point, new Color(1f, 0.97f, 0.88f, 0.9f), intensity);

            _streaks.transform.position = point;
            _streaks.Emit(Mathf.RoundToInt(28 * intensity));
            _cloud.transform.position = point;
            _cloud.Emit(Mathf.RoundToInt(24 * intensity) + 2);
            _chips.transform.position = point;
            _chips.Emit(Mathf.RoundToInt(50 * intensity) + 4);

            // The good stuff. A big crush gets the skull, which goes up high and spins.
            if (intensity >= 0.7f)
                ThrowBone(point, push, intensity, Piece.Skull);
            Throw(point, push, intensity, Piece.Rib, Mathf.RoundToInt(4 * intensity));
            Throw(point, push, intensity, Piece.Long, Mathf.RoundToInt(4 * intensity) + 1);
            Throw(point, push, intensity, Piece.Short, Mathf.RoundToInt(3 * intensity));
            Throw(point, push, intensity, Piece.Vertebra, Mathf.RoundToInt(4 * intensity));

            StartCoroutine(SplatLater(point, Mathf.RoundToInt(1 + 2 * intensity), intensity * 0.8f, dustColor, boneShade, 7f, 0.55f));
        }

        void Throw(Vector3 point, Vector3 push, float intensity, Piece piece, int count)
        {
            for (int i = 0; i < count; i++)
                ThrowBone(point, push, intensity, piece);
        }

        void Flash(Vector3 point, Color color, float intensity)
        {
            var emit = new ParticleSystem.EmitParams
            {
                position = point,
                applyShapeToPosition = false,
                startColor = color,
                startSize = Mathf.Lerp(2f, 4.5f, Mathf.Clamp01(intensity)),
                startLifetime = 0.14f
            };
            _flash.Emit(emit, 1);
        }

        void ThrowBone(Vector3 point, Vector3 push, float intensity, Piece piece)
        {
            int slot = _nextBone;
            Rigidbody bone = _bones[slot];
            _nextBone = (_nextBone + 1) % _bones.Count;
            int gen = ++_boneGen[slot];
            GameObject go = bone.gameObject;

            var filter = go.GetComponent<MeshFilter>();
            var renderer = go.GetComponent<MeshRenderer>();
            var capsule = go.GetComponent<CapsuleCollider>();
            renderer.sharedMaterials = piece == Piece.Skull ? _skullMaterials : _boneOnly;
            float scale = 1f;
            switch (piece)
            {
                case Piece.Long:
                    filter.sharedMesh = _longMesh;
                    scale = Random.Range(0.95f, 1.25f);
                    SetCapsule(capsule, 1, 0.1f, 0.9f, Vector3.zero);
                    bone.mass = 0.18f;
                    break;
                case Piece.Short:
                    filter.sharedMesh = _longMesh;
                    scale = Random.Range(0.5f, 0.7f);
                    SetCapsule(capsule, 1, 0.1f, 0.9f, Vector3.zero);
                    bone.mass = 0.1f;
                    break;
                case Piece.Rib:
                    filter.sharedMesh = _ribMesh;
                    scale = Random.Range(0.85f, 1.15f);
                    SetCapsule(capsule, 0, 0.07f, 0.8f, new Vector3(0f, 0.22f, 0f));
                    bone.mass = 0.08f;
                    break;
                case Piece.Vertebra:
                    filter.sharedMesh = _vertebraMesh;
                    scale = Random.Range(0.8f, 1.1f);
                    SetCapsule(capsule, 0, 0.11f, 0.3f, Vector3.zero);
                    bone.mass = 0.06f;
                    break;
                case Piece.Skull:
                    filter.sharedMesh = _skullMesh;
                    scale = 1.1f;
                    SetCapsule(capsule, 1, 0.22f, 0.46f, new Vector3(0f, -0.02f, 0f));
                    bone.mass = 0.4f;
                    break;
            }

            go.SetActive(true);
            go.transform.localScale = Vector3.one * scale;
            go.transform.position = point + Random.insideUnitSphere * 0.4f;
            go.transform.rotation = Random.rotation;

            Vector3 fling = Random.onUnitSphere;
            fling.y = Mathf.Abs(fling.y) + 0.5f;
            float speed = Random.Range(7f, 15f) * Mathf.Lerp(0.7f, 1.15f, intensity);
            if (piece == Piece.Skull)
            {
                // Straight up and spinning, so you get to watch it come back down.
                fling = new Vector3(Random.Range(-0.25f, 0.25f), 1f, Random.Range(-0.25f, 0.25f));
                speed = Random.Range(12f, 15f);
            }

            bone.linearVelocity = fling.normalized * speed + push * 0.35f;
            bone.angularVelocity = Random.insideUnitSphere * (piece == Piece.Skull ? 14f : 22f);
            StartCoroutine(RetireBone(slot, gen, go.transform.localScale, piece == Piece.Skull ? 10f : 7f));
        }

        static void SetCapsule(CapsuleCollider capsule, int direction, float radius, float height, Vector3 center)
        {
            capsule.direction = direction;
            capsule.radius = radius;
            capsule.height = height;
            capsule.center = center;
        }

        IEnumerator RetireBone(int slot, int gen, Vector3 scale, float life)
        {
            Rigidbody bone = _bones[slot];
            yield return new WaitForSeconds(life);
            float t = 0f;
            while (t < 0.6f)
            {
                if (_boneGen[slot] != gen)
                    yield break;
                t += Time.deltaTime;
                bone.transform.localScale = scale * (1f - t / 0.6f);
                yield return null;
            }

            if (_boneGen[slot] == gen)
                bone.gameObject.SetActive(false);
        }

        IEnumerator SplatLater(Vector3 point, int count, float intensity, Color light, Color dark, float life, float alpha)
        {
            // Give the droplets time to land before the stains appear under them.
            yield return new WaitForSeconds(Mathf.Clamp(point.y * 0.09f, 0.05f, 0.45f));
            for (int i = 0; i < count; i++)
            {
                Renderer splat = _splats[_nextSplat];
                int slot = _nextSplat;
                _nextSplat = (_nextSplat + 1) % _splats.Count;
                Vector2 spread = Random.insideUnitCircle * (0.6f + 2.2f * intensity);
                splat.transform.position = new Vector3(point.x + spread.x, 0.03f + slot * 0.0006f, point.z + spread.y);
                splat.transform.rotation = Quaternion.Euler(90f, Random.Range(0f, 360f), 0f);
                float size = Random.Range(0.8f, 2.4f) * Mathf.Lerp(0.7f, 1.2f, intensity);
                splat.transform.localScale = new Vector3(size, size * Random.Range(0.7f, 1.3f), 1f);
                splat.gameObject.SetActive(true);
                Color c = Color.Lerp(light, dark, Random.Range(0.1f, 0.6f));
                StartCoroutine(FadeSplat(slot, ++_splatGen[slot], c, life, alpha));
            }
        }

        IEnumerator FadeSplat(int slot, int gen, Color c, float life, float alpha)
        {
            Renderer splat = _splats[slot];
            float t = 0f;
            while (t < life)
            {
                if (_splatGen[slot] != gen)
                    yield break;
                t += Time.deltaTime;
                c.a = alpha * (1f - Mathf.SmoothStep(0.65f, 1f, t / life));
                splat.sharedMaterial.SetColor(BaseColor, c);
                yield return null;
            }

            if (_splatGen[slot] == gen)
                splat.gameObject.SetActive(false);
        }

        // ---------- Particle systems ----------

        ParticleSystem NewSystem(string name, out ParticleSystem.MainModule main)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            main = ps.main;
            main.playOnAwake = false;
            main.loop = false;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = ps.emission;
            emission.rateOverTime = 0f;
            return ps;
        }

        static Gradient Fade(Color color, float startAlpha, float holdUntil)
        {
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(color, 0f), new GradientColorKey(color, 1f) },
                new[] { new GradientAlphaKey(startAlpha, 0f), new GradientAlphaKey(startAlpha, holdUntil), new GradientAlphaKey(0f, 1f) });
            return gradient;
        }

        ParticleSystem BuildDroplets()
        {
            ParticleSystem ps = NewSystem("Droplets", out var main);
            main.maxParticles = 2000;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.7f, 1.4f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(3.5f, 11f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.12f, 0.42f);
            main.startColor = new ParticleSystem.MinMaxGradient(bloodColor, bloodDark);
            main.gravityModifier = 1.5f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.45f;

            var collision = ps.collision;
            collision.enabled = true;
            collision.type = ParticleSystemCollisionType.World;
            collision.quality = ParticleSystemCollisionQuality.Low;
            collision.dampen = 0.9f;
            collision.bounce = 0f;
            collision.lifetimeLoss = 0.7f;

            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = 0.06f;
            renderer.lengthScale = 1.3f;
            renderer.sharedMaterial = dropletMaterial;
            return ps;
        }

        /// <summary>One bright pop at the moment of the crunch.</summary>
        ParticleSystem BuildFlash(Material additive)
        {
            ParticleSystem ps = NewSystem("Flash", out var main);
            main.maxParticles = 32;
            main.startSpeed = 0f;

            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.6f, 1f, 1.4f));
            var color = ps.colorOverLifetime;
            color.enabled = true;
            color.color = Fade(Color.white, 1f, 0.2f);

            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = additive;
            renderer.sortingFudge = -10f;
            return ps;
        }

        /// <summary>Quick white streaks flying out: the crack of the impact.</summary>
        ParticleSystem BuildStreaks(Material soft)
        {
            ParticleSystem ps = NewSystem("Streaks", out var main);
            main.maxParticles = 400;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.12f, 0.26f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(16f, 30f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.1f, 0.2f);
            main.startColor = new ParticleSystem.MinMaxGradient(Color.white, boneColor);
            main.gravityModifier = 0.4f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.25f;

            var color = ps.colorOverLifetime;
            color.enabled = true;
            color.color = Fade(Color.white, 1f, 0.5f);

            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = 0.07f;
            renderer.lengthScale = 2.5f;
            renderer.sharedMaterial = soft;
            return ps;
        }

        /// <summary>A soft bone-dust cloud that billows out, drifts up and fades.</summary>
        ParticleSystem BuildCloud(Material soft)
        {
            ParticleSystem ps = NewSystem("BoneDust", out var main);
            main.maxParticles = 600;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.9f, 1.8f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(2f, 7f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.7f, 1.6f);
            main.startRotation = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(dustColor, boneShade);
            main.gravityModifier = -0.05f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = 0.5f;

            // Burst out fast, then hang in the air.
            var limit = ps.limitVelocityOverLifetime;
            limit.enabled = true;
            limit.limit = 0.6f;
            limit.dampen = 0.12f;

            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.5f, 1f, 2.2f));
            var color = ps.colorOverLifetime;
            color.enabled = true;
            color.color = Fade(Color.white, 0.75f, 0.25f);
            var spin = ps.rotationOverLifetime;
            spin.enabled = true;
            spin.z = new ParticleSystem.MinMaxCurve(-1f, 1f);

            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = soft;
            return ps;
        }

        /// <summary>Little 3D bone chips that spin, bounce on the ground and shrink away.</summary>
        ParticleSystem BuildChips()
        {
            ParticleSystem ps = NewSystem("BoneChips", out var main);
            main.maxParticles = 800;
            main.startLifetime = new ParticleSystem.MinMaxCurve(1.4f, 2.4f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(5f, 14f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.07f, 0.2f);
            main.startRotation3D = true;
            main.startRotationX = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationY = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startRotationZ = new ParticleSystem.MinMaxCurve(0f, Mathf.PI * 2f);
            main.startColor = new ParticleSystem.MinMaxGradient(boneColor, boneShade);
            main.gravityModifier = 2f;

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Hemisphere;
            shape.radius = 0.35f;
            shape.rotation = new Vector3(-90f, 0f, 0f);

            var spin = ps.rotationOverLifetime;
            spin.enabled = true;
            spin.separateAxes = true;
            spin.x = new ParticleSystem.MinMaxCurve(-12f, 12f);
            spin.y = new ParticleSystem.MinMaxCurve(-12f, 12f);
            spin.z = new ParticleSystem.MinMaxCurve(-12f, 12f);

            var size = ps.sizeOverLifetime;
            size.enabled = true;
            var shrink = new AnimationCurve(new Keyframe(0f, 1f), new Keyframe(0.75f, 1f), new Keyframe(1f, 0f));
            size.size = new ParticleSystem.MinMaxCurve(1f, shrink);

            var collision = ps.collision;
            collision.enabled = true;
            collision.type = ParticleSystemCollisionType.World;
            collision.quality = ParticleSystemCollisionQuality.Low;
            collision.bounce = new ParticleSystem.MinMaxCurve(0.3f, 0.55f);
            collision.dampen = 0.25f;
            collision.lifetimeLoss = 0f;

            var renderer = ps.GetComponent<ParticleSystemRenderer>();
            renderer.renderMode = ParticleSystemRenderMode.Mesh;
            renderer.mesh = ChipMesh();
            Shader lit = Shader.Find("Universal Render Pipeline/Particles/Lit");
            var material = new Material(lit != null ? lit : Shader.Find("Universal Render Pipeline/Lit"));
            material.SetColor(BaseColor, Color.white);
            renderer.sharedMaterial = material;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.On;
            return ps;
        }

        // ---------- Pools ----------

        void BuildSplats()
        {
            var root = new GameObject("Splats").transform;
            root.SetParent(transform, false);
            for (int i = 0; i < SplatPool; i++)
            {
                var quad = GameObject.CreatePrimitive(PrimitiveType.Quad);
                Destroy(quad.GetComponent<Collider>());
                quad.name = "Splat";
                quad.transform.SetParent(root, false);
                var r = quad.GetComponent<Renderer>();
                // One material per stain. A property block did not reach URP Unlit's tint here and the stains came out grey.
                r.sharedMaterial = new Material(splatMaterial);
                r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                r.receiveShadows = true;
                quad.SetActive(false);
                _splats.Add(r);
            }
        }

        void BuildBones()
        {
            _longMesh = BoneMesh();
            _ribMesh = RibMesh();
            _vertebraMesh = VertebraMesh();
            _skullMesh = SkullMesh();

            // Bones clatter: a bit of bounce, so they skip and tumble instead of thudding dead.
            var clatter = new PhysicsMaterial("BoneClatter")
            {
                bounciness = 0.45f,
                bounceCombine = PhysicsMaterialCombine.Maximum,
                dynamicFriction = 0.45f,
                staticFriction = 0.5f
            };

            var root = new GameObject("Bones").transform;
            root.SetParent(transform, false);
            for (int i = 0; i < BonePool; i++)
            {
                var go = new GameObject("Bone");
                go.transform.SetParent(root, false);
                go.AddComponent<MeshFilter>().sharedMesh = _longMesh;
                go.AddComponent<MeshRenderer>().sharedMaterials = _boneOnly;
                var capsule = go.AddComponent<CapsuleCollider>();
                capsule.sharedMaterial = clatter;
                var body = go.AddComponent<Rigidbody>();
                body.linearDamping = 0.1f;
                body.angularDamping = 0.3f;
                body.interpolation = RigidbodyInterpolation.Interpolate;
                body.collisionDetectionMode = CollisionDetectionMode.ContinuousSpeculative;
                go.SetActive(false);
                _bones.Add(body);
            }
        }

        // ---------- Meshes ----------

        /// <summary>A cartoon bone: a shaft with two knobs at each end, merged into one mesh.</summary>
        static Mesh BoneMesh()
        {
            Mesh cylinder = PrimitiveMesh(PrimitiveType.Cylinder);
            Mesh sphere = PrimitiveMesh(PrimitiveType.Sphere);
            var parts = new List<CombineInstance>
            {
                new CombineInstance { mesh = cylinder, transform = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(0.12f, 0.33f, 0.12f)) }
            };
            for (int end = -1; end <= 1; end += 2)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    parts.Add(new CombineInstance
                    {
                        mesh = sphere,
                        transform = Matrix4x4.TRS(new Vector3(side * 0.065f, end * 0.36f, 0f), Quaternion.identity, Vector3.one * 0.19f)
                    });
                }
            }

            return Combine("CartoonBone", parts);
        }

        /// <summary>A curved rib: a thin tube bent through about 150 degrees, a little thicker at the spine end.</summary>
        static Mesh RibMesh()
        {
            const int segments = 14;
            const int sides = 8;
            const float bend = 0.42f;
            var vertices = new List<Vector3>();
            var normals = new List<Vector3>();
            var triangles = new List<int>();
            for (int i = 0; i <= segments; i++)
            {
                float t = i / (float)segments;
                float a = Mathf.Lerp(-75f, 75f, t) * Mathf.Deg2Rad;
                var center = new Vector3(Mathf.Sin(a) * bend, Mathf.Cos(a) * bend - bend * 0.55f, 0f);
                var outward = new Vector3(Mathf.Sin(a), Mathf.Cos(a), 0f);
                float radius = Mathf.Lerp(0.055f, 0.035f, t);
                for (int s = 0; s <= sides; s++)
                {
                    float b = s / (float)sides * Mathf.PI * 2f;
                    Vector3 n = outward * Mathf.Cos(b) + Vector3.forward * Mathf.Sin(b);
                    vertices.Add(center + n * radius);
                    normals.Add(n);
                }
            }

            for (int i = 0; i < segments; i++)
            {
                for (int s = 0; s < sides; s++)
                {
                    int a = i * (sides + 1) + s;
                    int b = a + sides + 1;
                    triangles.Add(a);
                    triangles.Add(a + 1);
                    triangles.Add(b);
                    triangles.Add(a + 1);
                    triangles.Add(b + 1);
                    triangles.Add(b);
                }
            }

            var mesh = new Mesh { name = "Rib" };
            mesh.SetVertices(vertices);
            mesh.SetNormals(normals);
            mesh.SetTriangles(triangles, 0);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>A spine bone: a squat disc with a spike out the back and two little wings.</summary>
        static Mesh VertebraMesh()
        {
            Mesh cylinder = PrimitiveMesh(PrimitiveType.Cylinder);
            Mesh cube = PrimitiveMesh(PrimitiveType.Cube);
            var parts = new List<CombineInstance>
            {
                new CombineInstance { mesh = cylinder, transform = Matrix4x4.TRS(Vector3.zero, Quaternion.identity, new Vector3(0.2f, 0.05f, 0.2f)) },
                new CombineInstance { mesh = cube, transform = Matrix4x4.TRS(new Vector3(0f, 0f, -0.15f), Quaternion.Euler(20f, 0f, 0f), new Vector3(0.05f, 0.06f, 0.18f)) },
                new CombineInstance { mesh = cube, transform = Matrix4x4.TRS(new Vector3(0f, 0f, -0.04f), Quaternion.identity, new Vector3(0.32f, 0.045f, 0.05f)) }
            };
            return Combine("Vertebra", parts);
        }

        /// <summary>A cartoon skull: round cranium, a jaw, cheekbones, and dark eye sockets and nose as a second submesh.</summary>
        static Mesh SkullMesh()
        {
            Mesh sphere = PrimitiveMesh(PrimitiveType.Sphere);
            Mesh cube = PrimitiveMesh(PrimitiveType.Cube);
            var bone = new List<CombineInstance>
            {
                new CombineInstance { mesh = sphere, transform = Matrix4x4.TRS(new Vector3(0f, 0.05f, 0f), Quaternion.identity, new Vector3(0.42f, 0.4f, 0.44f)) },
                new CombineInstance { mesh = cube, transform = Matrix4x4.TRS(new Vector3(0f, -0.15f, 0.08f), Quaternion.identity, new Vector3(0.26f, 0.12f, 0.24f)) },
                new CombineInstance { mesh = sphere, transform = Matrix4x4.TRS(new Vector3(-0.11f, -0.05f, 0.14f), Quaternion.identity, Vector3.one * 0.14f) },
                new CombineInstance { mesh = sphere, transform = Matrix4x4.TRS(new Vector3(0.11f, -0.05f, 0.14f), Quaternion.identity, Vector3.one * 0.14f) }
            };
            var dark = new List<CombineInstance>
            {
                new CombineInstance { mesh = sphere, transform = Matrix4x4.TRS(new Vector3(-0.085f, 0.04f, 0.18f), Quaternion.identity, new Vector3(0.11f, 0.12f, 0.08f)) },
                new CombineInstance { mesh = sphere, transform = Matrix4x4.TRS(new Vector3(0.085f, 0.04f, 0.18f), Quaternion.identity, new Vector3(0.11f, 0.12f, 0.08f)) },
                new CombineInstance { mesh = sphere, transform = Matrix4x4.TRS(new Vector3(0f, -0.05f, 0.21f), Quaternion.identity, new Vector3(0.05f, 0.06f, 0.04f)) }
            };

            Mesh boneMesh = Combine("SkullBone", bone);
            Mesh darkMesh = Combine("SkullDark", dark);
            var mesh = new Mesh { name = "Skull" };
            mesh.CombineMeshes(new[]
            {
                new CombineInstance { mesh = boneMesh, transform = Matrix4x4.identity },
                new CombineInstance { mesh = darkMesh, transform = Matrix4x4.identity }
            }, false, true);
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>A chunky low-poly shard for the chip particles.</summary>
        static Mesh ChipMesh()
        {
            Mesh cube = PrimitiveMesh(PrimitiveType.Cube);
            return Combine("BoneChip", new List<CombineInstance>
            {
                new CombineInstance { mesh = cube, transform = Matrix4x4.TRS(Vector3.zero, Quaternion.Euler(15f, 30f, 10f), new Vector3(1f, 0.55f, 0.7f)) }
            });
        }

        static Mesh Combine(string name, List<CombineInstance> parts)
        {
            var mesh = new Mesh { name = name };
            mesh.CombineMeshes(parts.ToArray(), true, true);
            mesh.RecalculateBounds();
            return mesh;
        }

        static Mesh PrimitiveMesh(PrimitiveType type)
        {
            var temp = GameObject.CreatePrimitive(type);
            Mesh mesh = temp.GetComponent<MeshFilter>().sharedMesh;
            Destroy(temp);
            return mesh;
        }

        // ---------- Textures and materials ----------

        static Texture2D RoundTexture(int size, bool splotchy)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            float half = size * 0.5f;
            float seed = Random.Range(0f, 100f);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f - half) / half;
                    float dy = (y + 0.5f - half) / half;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float edge = 0.92f;
                    if (splotchy)
                    {
                        // A ragged rim and a few satellite drops, so a splat is not a perfect disc.
                        float angle = Mathf.Atan2(dy, dx);
                        edge = 0.62f + 0.22f * Mathf.PerlinNoise(seed + Mathf.Cos(angle) * 2f, seed + Mathf.Sin(angle) * 2f);
                        float drops = Mathf.PerlinNoise(seed + x * 0.35f, seed + y * 0.35f);
                        if (d > edge && d < 0.98f && drops > 0.72f)
                            edge = 1f;
                    }

                    float a = Mathf.Clamp01((edge - d) * size * 0.25f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }

            tex.Apply();
            return tex;
        }

        /// <summary>A soft round puff, a little lumpy so dust clouds don't look like stacked discs.</summary>
        internal static Texture2D SoftTexture(int size)
        {
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
            float half = size * 0.5f;
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f - half) / half;
                    float dy = (y + 0.5f - half) / half;
                    float d = Mathf.Sqrt(dx * dx + dy * dy);
                    float lump = 0.8f + 0.2f * Mathf.PerlinNoise(x * 0.12f, y * 0.12f);
                    float a = Mathf.Clamp01(1f - d);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a * lump));
                }
            }

            tex.Apply();
            return tex;
        }

        static Material ParticleMaterial(Texture2D round)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            var mat = new Material(shader != null ? shader : Shader.Find("Sprites/Default"));
            mat.SetTexture("_BaseMap", round);
            mat.SetFloat("_AlphaClip", 1f);
            mat.SetFloat("_Cutoff", 0.4f);
            mat.EnableKeyword("_ALPHATEST_ON");
            return mat;
        }

        internal static Material SoftParticleMaterial(Texture2D soft, bool additive)
        {
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            var mat = new Material(shader != null ? shader : Shader.Find("Sprites/Default"));
            mat.SetTexture("_BaseMap", soft);
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", additive ? 2f : 0f);
            mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)(additive ? UnityEngine.Rendering.BlendMode.One : UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha));
            mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            mat.SetOverrideTag("RenderType", "Transparent");
            return mat;
        }

        static Material SplatMaterial(Texture2D blob)
        {
            var mat = new Material(Shader.Find("Universal Render Pipeline/Unlit"));
            mat.SetTexture("_BaseMap", blob);
            mat.SetFloat("_Surface", 1f);
            mat.SetFloat("_Blend", 0f);
            mat.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            mat.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            mat.SetFloat("_ZWrite", 0f);
            mat.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            mat.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent - 10;
            mat.SetOverrideTag("RenderType", "Transparent");
            return mat;
        }
    }
}
