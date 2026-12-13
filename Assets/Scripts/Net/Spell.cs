using System;
using UnityEngine;

namespace Titanica
{
    public enum SpellKind : byte
    {
        Bolt,
        Fireball
    }

    /// <summary>
    /// A mage spell in flight. Every machine draws it; only the host's copy (Authoritative) checks hits.
    /// The titan's body takes the hit. A hand in the way swats it out of the air.
    /// </summary>
    public class Spell : MonoBehaviour
    {
        public const float BoltSpeed = 46f;
        public const float FireballSpeed = 30f;

        public SpellKind Kind;
        public int Id;
        public bool Authoritative;

        /// <summary>Host only: where it ended and whether it hit the titan's body (false = blocked or missed).</summary>
        public Action<Spell, Vector3, bool> Ended;

        Vector3 _velocity;
        float _dieAt;
        bool _done;
        Light _light;
        ParticleSystem _trail;
        Transform _core;

        static Material _additive;

        public static Spell Launch(SpellKind kind, int id, Vector3 origin, Vector3 direction, bool authoritative)
        {
            var go = new GameObject(kind == SpellKind.Fireball ? "Fireball" : "Bolt");
            go.transform.position = origin;
            var spell = go.AddComponent<Spell>();
            spell.Kind = kind;
            spell.Id = id;
            spell.Authoritative = authoritative;
            spell._velocity = direction.normalized * (kind == SpellKind.Fireball ? FireballSpeed : BoltSpeed);
            spell._dieAt = Time.time + 3f;
            spell.Build();
            return spell;
        }

        void Build()
        {
            bool fire = Kind == SpellKind.Fireball;
            Color hot = fire ? new Color(1f, 0.55f, 0.12f) : new Color(0.75f, 0.5f, 1f);

            var core = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Destroy(core.GetComponent<Collider>());
            core.transform.SetParent(transform, false);
            core.transform.localScale = Vector3.one * (fire ? 1.3f : 0.45f);
            var renderer = core.GetComponent<Renderer>();
            renderer.sharedMaterial = Additive();
            renderer.material.SetColor("_BaseColor", hot * 2.2f);
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _core = core.transform;

            _light = gameObject.AddComponent<Light>();
            _light.type = LightType.Point;
            _light.color = hot;
            _light.range = fire ? 12f : 6f;
            _light.intensity = fire ? 6f : 3f;

            _trail = MakeTrail(hot, fire);
        }

        ParticleSystem MakeTrail(Color hot, bool fire)
        {
            var go = new GameObject("Trail");
            go.transform.SetParent(transform, false);
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = true;
            main.startLifetime = fire ? 0.55f : 0.25f;
            main.startSpeed = fire ? 1.5f : 0.4f;
            main.startSize = fire ? new ParticleSystem.MinMaxCurve(0.7f, 1.5f) : new ParticleSystem.MinMaxCurve(0.2f, 0.4f);
            main.startColor = new ParticleSystem.MinMaxGradient(hot, fire ? new Color(1f, 0.85f, 0.3f) : Color.white);
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.maxParticles = 300;
            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.rateOverDistance = fire ? 9f : 7f;
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = fire ? 0.45f : 0.1f;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.Linear(0f, 1f, 1f, 0f));
            var color = ps.colorOverLifetime;
            color.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(fire ? new Color(0.4f, 0.1f, 0.05f) : hot, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0f, 1f) });
            color.color = gradient;
            var r = go.GetComponent<ParticleSystemRenderer>();
            r.sharedMaterial = Additive();
            ps.Play();
            return ps;
        }

        void Update()
        {
            if (_done)
                return;

            float dt = Time.deltaTime;
            Vector3 from = transform.position;
            // Fireballs droop a little, so a lob over the hands is a real option.
            if (Kind == SpellKind.Fireball)
                _velocity += Vector3.down * 4f * dt;
            Vector3 to = from + _velocity * dt;
            transform.position = to;
            if (_core != null)
                _core.localScale = Vector3.one * (Kind == SpellKind.Fireball ? 1.3f : 0.45f) * (1f + Mathf.Sin(Time.time * 40f) * 0.08f);

            if (Authoritative)
            {
                if (HitsTitan(from, to, out Vector3 point, out bool body))
                {
                    End(point, body);
                    return;
                }
            }

            if (to.y < 0.1f || Time.time > _dieAt)
            {
                if (Authoritative)
                    End(new Vector3(to.x, Mathf.Max(0.1f, to.y), to.z), false);
                else
                    Pop(to);
            }
        }

        bool HitsTitan(Vector3 from, Vector3 to, out Vector3 point, out bool body)
        {
            point = to;
            body = false;
            TitanController titan = TitanController.Instance;
            if (titan == null || !titan.IsAlive)
                return false;

            float reach = Kind == SpellKind.Fireball ? 0.65f : 0.2f;
            // Hands first: a palm in the way blocks the shot.
            TitanHand[] hands = { titan.leftHand, titan.rightHand };
            foreach (TitanHand hand in hands)
            {
                if (hand == null)
                    continue;
                Vector3 c = hand.transform.position;
                if (SegmentPointDistance(from, to, c, out Vector3 near) < 1.15f + reach * 0.5f)
                {
                    point = near;
                    return true;
                }
            }

            Vector3 feet = titan.transform.position + Vector3.up * 1f;
            Vector3 head = titan.transform.position + Vector3.up * 8.6f;
            if (SegmentSegmentDistance(from, to, feet, head, out Vector3 onShot) < 1.9f + reach)
            {
                point = onShot;
                body = true;
                return true;
            }

            return false;
        }

        void End(Vector3 point, bool body)
        {
            if (_done)
                return;
            Ended?.Invoke(this, point, body);
            Pop(point);
        }

        /// <summary>Bursts where it stands and cleans up. Called on every machine.</summary>
        public void Pop(Vector3 point)
        {
            if (_done)
                return;
            _done = true;
            transform.position = point;
            Explode(point, Kind);
            if (_core != null)
                _core.gameObject.SetActive(false);
            if (_light != null)
                _light.enabled = false;
            if (_trail != null)
                _trail.Stop(true, ParticleSystemStopBehavior.StopEmitting);
            Destroy(gameObject, 1f);
        }

        public static void Explode(Vector3 point, SpellKind kind)
        {
            bool fire = kind == SpellKind.Fireball;
            var go = new GameObject("SpellBurst");
            go.transform.position = point;
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var main = ps.main;
            main.loop = false;
            main.duration = 0.2f;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.25f, fire ? 0.8f : 0.4f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(fire ? 6f : 3f, fire ? 16f : 8f);
            main.startSize = new ParticleSystem.MinMaxCurve(fire ? 0.6f : 0.2f, fire ? 1.8f : 0.5f);
            Color hot = fire ? new Color(1f, 0.5f, 0.1f) : new Color(0.75f, 0.5f, 1f);
            main.startColor = new ParticleSystem.MinMaxGradient(hot, fire ? new Color(1f, 0.9f, 0.4f) : Color.white);
            main.gravityModifier = fire ? -0.2f : 0f;
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            var emission = ps.emission;
            emission.rateOverTime = 0f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, (short)(fire ? 70 : 24)) });
            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Sphere;
            shape.radius = fire ? 0.6f : 0.15f;
            var limit = ps.limitVelocityOverLifetime;
            limit.enabled = true;
            limit.limit = 1f;
            limit.dampen = 0.12f;
            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.6f, 1f, 1.6f));
            var color = ps.colorOverLifetime;
            color.enabled = true;
            var gradient = new Gradient();
            gradient.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(hot, 0.3f), new GradientColorKey(fire ? new Color(0.25f, 0.1f, 0.08f) : hot, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.8f, 0.4f), new GradientAlphaKey(0f, 1f) });
            color.color = gradient;
            go.GetComponent<ParticleSystemRenderer>().sharedMaterial = Additive();
            ps.Play();

            var flash = go.AddComponent<Light>();
            flash.type = LightType.Point;
            flash.color = hot;
            flash.range = fire ? 18f : 7f;
            flash.intensity = fire ? 14f : 4f;
            go.AddComponent<FadeLight>();
            Destroy(go, 2f);
        }

        static Material Additive()
        {
            if (_additive != null)
                return _additive;
            Shader shader = Shader.Find("Universal Render Pipeline/Particles/Unlit");
            _additive = new Material(shader);
            _additive.SetFloat("_Surface", 1f);
            _additive.SetFloat("_Blend", 2f);
            _additive.SetInt("_SrcBlend", (int)UnityEngine.Rendering.BlendMode.SrcAlpha);
            _additive.SetInt("_DstBlend", (int)UnityEngine.Rendering.BlendMode.One);
            _additive.SetInt("_ZWrite", 0);
            _additive.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            _additive.EnableKeyword("_BLENDMODE_ADD");
            _additive.renderQueue = 3100;
            _additive.SetTexture("_BaseMap", SoftDot());
            return _additive;
        }

        static Texture2D SoftDot()
        {
            const int size = 64;
            var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float d = Vector2.Distance(new Vector2(x + 0.5f, y + 0.5f), new Vector2(size * 0.5f, size * 0.5f)) / (size * 0.5f);
                    float a = Mathf.Clamp01(1f - d);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a * a));
                }
            }

            tex.Apply();
            return tex;
        }

        static float SegmentPointDistance(Vector3 a, Vector3 b, Vector3 p, out Vector3 nearest)
        {
            Vector3 ab = b - a;
            float t = ab.sqrMagnitude > 1e-6f ? Mathf.Clamp01(Vector3.Dot(p - a, ab) / ab.sqrMagnitude) : 0f;
            nearest = a + ab * t;
            return Vector3.Distance(nearest, p);
        }

        static float SegmentSegmentDistance(Vector3 p1, Vector3 q1, Vector3 p2, Vector3 q2, out Vector3 onFirst)
        {
            Vector3 d1 = q1 - p1, d2 = q2 - p2, r = p1 - p2;
            float a = Vector3.Dot(d1, d1), e = Vector3.Dot(d2, d2), f = Vector3.Dot(d2, r);
            float s, t;
            if (a <= 1e-6f)
            {
                s = 0f;
                t = Mathf.Clamp01(f / e);
            }
            else
            {
                float c = Vector3.Dot(d1, r);
                float b = Vector3.Dot(d1, d2);
                float denom = a * e - b * b;
                s = denom > 1e-6f ? Mathf.Clamp01((b * f - c * e) / denom) : 0f;
                t = (b * s + f) / e;
                if (t < 0f)
                {
                    t = 0f;
                    s = Mathf.Clamp01(-c / a);
                }
                else if (t > 1f)
                {
                    t = 1f;
                    s = Mathf.Clamp01((b - c) / a);
                }
            }

            onFirst = p1 + d1 * s;
            return Vector3.Distance(onFirst, p2 + d2 * t);
        }
    }

    /// <summary>Fades a flash light out over a quarter second.</summary>
    public class FadeLight : MonoBehaviour
    {
        Light _light;
        float _start;

        void Awake()
        {
            _light = GetComponent<Light>();
            _start = _light != null ? _light.intensity : 0f;
        }

        void Update()
        {
            if (_light == null)
                return;
            _light.intensity = Mathf.MoveTowards(_light.intensity, 0f, _start * 4f * Time.deltaTime);
        }
    }
}
