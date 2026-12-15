using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

namespace Titanica
{
    /// <summary>
    /// The titan's roar as a little scene. He throws his head back, then screams: rings of sound burst out of
    /// his mouth, a blast of breath and spit sprays up and out, and a ring of dust rolls away across the ground.
    /// For the player who is the titan, the camera glides out in front of him for it, then back behind his eyes.
    /// </summary>
    public class RoarFX : MonoBehaviour
    {
        public const float WindUp = 0.45f;
        public const float ScreamSeconds = 1.6f;
        public const float Length = WindUp + ScreamSeconds + 0.5f;

        static Material _ringMaterial;
        static Material _breathMaterial;
        static Mesh _quad;
        static readonly int BaseColor = Shader.PropertyToID("_BaseColor");

        TitanController _titan;
        GiantBody _body;
        bool _localView;
        Action _onScream;
        readonly List<Ring> _rings = new List<Ring>();
        MaterialPropertyBlock _block;

        class Ring
        {
            public Transform T;
            public Renderer R;
            public Vector3 Velocity;
            public float Born;
            public float Life;
            public float From;
            public float To;
            public float Alpha;
        }

        /// <summary>
        /// Plays the roar on this titan. localView is true for the player who is the titan: the camera goes third person
        /// and the controls lock for the length of it. onScream fires at the moment the scream starts.
        /// </summary>
        public static void Play(TitanController titan, bool localView, Action onScream)
        {
            if (titan == null)
            {
                onScream?.Invoke();
                return;
            }

            var go = new GameObject("RoarFX");
            var fx = go.AddComponent<RoarFX>();
            fx._titan = titan;
            fx._body = titan.GetComponent<GiantBody>();
            fx._localView = localView;
            fx._onScream = onScream;
            fx._block = new MaterialPropertyBlock();
            fx.StartCoroutine(fx.Run());
        }

        IEnumerator Run()
        {
            BattleCamera cam = _localView ? _titan.battleCamera : null;
            if (cam != null)
            {
                _titan.Cinematic = true;
                cam.Cinematic(Length - 0.3f);
            }

            bool headShown = false;
            float start = Time.time;
            bool screamed = false;
            ParticleSystem breath = null;
            float nextRing = 0f;

            while (true)
            {
                float t = Time.time - start;
                if (_titan == null)
                    break;

                // Head back on the wind-up, held through the scream, then down again.
                float pose = t < WindUp ? t / WindUp : t < WindUp + ScreamSeconds ? 1f : 1f - (t - WindUp - ScreamSeconds) / 0.45f;
                if (_body != null)
                    _body.Roar01 = Mathf.Clamp01(pose);

                // In first person the head is folded away. Bring it back while the camera is outside.
                if (cam != null && _body != null)
                {
                    bool outside = cam.Cinema > 0.3f;
                    if (outside && !headShown)
                        _body.ShowFromOutside();
                    else if (!outside && headShown)
                        _body.ShowFromInside();
                    headShown = outside;
                }

                Vector3 dir = ScreamDirection();
                Vector3 mouth = Mouth(dir);

                if (!screamed && t >= WindUp)
                {
                    screamed = true;
                    _onScream?.Invoke();
                    breath = MakeBreath();
                    GroundBlast();
                }

                if (screamed && t < WindUp + ScreamSeconds)
                {
                    if (breath != null)
                    {
                        breath.transform.SetPositionAndRotation(mouth, Quaternion.LookRotation(dir));
                    }

                    if (Time.time >= nextRing)
                    {
                        // Big rings at first, smaller and quicker as the breath runs out.
                        float k = (t - WindUp) / ScreamSeconds;
                        nextRing = Time.time + Mathf.Lerp(0.08f, 0.16f, k);
                        SpawnRing(mouth, dir, Mathf.Lerp(1f, 0.6f, k));
                    }
                }
                else if (breath != null && breath.isEmitting)
                {
                    breath.Stop(true, ParticleSystemStopBehavior.StopEmitting);
                }

                UpdateRings();

                bool cameraBack = cam == null || cam.Cinema <= 0.02f;
                if (t > Length && cameraBack && _rings.Count == 0)
                    break;
                yield return null;
            }

            if (_body != null)
            {
                _body.Roar01 = 0f;
                if (headShown)
                    _body.ShowFromInside();
            }

            if (_titan != null && cam != null)
                _titan.Cinematic = false;
            if (breath != null)
                Destroy(breath.gameObject, 1.2f);
            Destroy(gameObject);
        }

        void OnDestroy()
        {
            foreach (Ring ring in _rings)
            {
                if (ring.T != null)
                    Destroy(ring.T.gameObject);
            }
        }

        Vector3 ScreamDirection()
        {
            Transform body = _titan.transform;
            float lift = 32f * (_body != null ? _body.Roar01 : 1f);
            return Quaternion.AngleAxis(-lift, body.right) * body.forward;
        }

        Vector3 Mouth(Vector3 dir)
        {
            Transform head = _body != null ? _body.Head : null;
            Vector3 basePoint = head != null ? head.position : _titan.transform.position + Vector3.up * 6.8f;
            return basePoint + Vector3.up * 0.35f + dir * 0.75f;
        }

        // ---------- Sound rings ----------

        void SpawnRing(Vector3 mouth, Vector3 dir, float scale)
        {
            var go = new GameObject("RoarRing");
            go.AddComponent<MeshFilter>().sharedMesh = Quad();
            var r = go.AddComponent<MeshRenderer>();
            r.sharedMaterial = RingMaterial();
            r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            go.transform.SetPositionAndRotation(mouth, Quaternion.LookRotation(dir) * Quaternion.Euler(0f, 0f, UnityEngine.Random.Range(0f, 360f)));
            _rings.Add(new Ring
            {
                T = go.transform,
                R = r,
                Velocity = dir * UnityEngine.Random.Range(20f, 26f),
                Born = Time.time,
                Life = 0.75f,
                From = 1.1f * scale,
                To = 9f * scale,
                Alpha = 0.75f
            });
        }

        void UpdateRings()
        {
            float dt = Time.deltaTime;
            for (int i = _rings.Count - 1; i >= 0; i--)
            {
                Ring ring = _rings[i];
                float k = (Time.time - ring.Born) / ring.Life;
                if (k >= 1f || ring.T == null)
                {
                    if (ring.T != null)
                        Destroy(ring.T.gameObject);
                    _rings.RemoveAt(i);
                    continue;
                }

                ring.T.position += ring.Velocity * dt;
                float grow = 1f - (1f - k) * (1f - k);
                ring.T.localScale = Vector3.one * Mathf.Lerp(ring.From, ring.To, grow);
                _block.SetColor(BaseColor, new Color(1f, 0.97f, 0.9f, ring.Alpha * (1f - k) * (1f - k)));
                ring.R.SetPropertyBlock(_block);
            }
        }

        // ---------- Breath, spit and dust ----------

        ParticleSystem MakeBreath()
        {
            var go = new GameObject("RoarBreath");
            var ps = go.AddComponent<ParticleSystem>();
            ps.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);

            var main = ps.main;
            main.duration = ScreamSeconds;
            main.loop = false;
            main.startLifetime = new ParticleSystem.MinMaxCurve(0.35f, 0.75f);
            main.startSpeed = new ParticleSystem.MinMaxCurve(22f, 38f);
            main.startSize = new ParticleSystem.MinMaxCurve(0.6f, 1.8f);
            main.startColor = new ParticleSystem.MinMaxGradient(new Color(1f, 1f, 1f, 0.85f), new Color(0.88f, 0.9f, 0.92f, 0.6f));
            main.simulationSpace = ParticleSystemSimulationSpace.World;
            main.gravityModifier = 0.35f;
            main.maxParticles = 900;

            var emission = ps.emission;
            emission.rateOverTime = 340f;
            emission.SetBursts(new[] { new ParticleSystem.Burst(0f, 60) });

            var shape = ps.shape;
            shape.shapeType = ParticleSystemShapeType.Cone;
            shape.angle = 17f;
            shape.radius = 0.35f;

            var size = ps.sizeOverLifetime;
            size.enabled = true;
            size.size = new ParticleSystem.MinMaxCurve(1f, AnimationCurve.EaseInOut(0f, 0.6f, 1f, 3.2f));

            var color = ps.colorOverLifetime;
            color.enabled = true;
            var fade = new Gradient();
            fade.SetKeys(
                new[] { new GradientColorKey(Color.white, 0f), new GradientColorKey(Color.white, 1f) },
                new[] { new GradientAlphaKey(1f, 0f), new GradientAlphaKey(0.6f, 0.4f), new GradientAlphaKey(0f, 1f) });
            color.color = fade;

            var drag = ps.limitVelocityOverLifetime;
            drag.enabled = true;
            drag.drag = 2.2f;
            drag.dampen = 0.08f;

            var renderer = go.GetComponent<ParticleSystemRenderer>();
            renderer.sharedMaterial = BreathMaterial();
            renderer.renderMode = ParticleSystemRenderMode.Stretch;
            renderer.velocityScale = 0.05f;
            renderer.lengthScale = 1.4f;
            renderer.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;

            Vector3 dir = ScreamDirection();
            go.transform.SetPositionAndRotation(Mouth(dir), Quaternion.LookRotation(dir));
            ps.Play();
            return ps;
        }

        /// <summary>The ground answers: dust kicked up in a ring around his feet.</summary>
        void GroundBlast()
        {
            DustCloud dust = _titan.dust;
            if (dust == null)
                return;
            Vector3 at = _titan.transform.position;
            for (int i = 0; i < 7; i++)
            {
                float a = i / 7f * Mathf.PI * 2f;
                dust.PlayAt(at + new Vector3(Mathf.Sin(a), 0f, Mathf.Cos(a)) * 4.5f);
            }
        }

        // ---------- Shared art ----------

        static Mesh Quad()
        {
            if (_quad != null)
                return _quad;
            var temp = GameObject.CreatePrimitive(PrimitiveType.Quad);
            _quad = temp.GetComponent<MeshFilter>().sharedMesh;
            Destroy(temp);
            return _quad;
        }

        static Material RingMaterial()
        {
            if (_ringMaterial != null)
                return _ringMaterial;
            _ringMaterial = GoreFX.SoftParticleMaterial(RingTexture(128), false);
            _ringMaterial.SetFloat("_Cull", 0f);
            _ringMaterial.SetColor(BaseColor, Color.white);
            return _ringMaterial;
        }

        static Material BreathMaterial()
        {
            if (_breathMaterial != null)
                return _breathMaterial;
            _breathMaterial = GoreFX.SoftParticleMaterial(GoreFX.SoftTexture(64), false);
            return _breathMaterial;
        }

        /// <summary>A bright band near the edge with a faint wash inside: a pressure wave seen face on.</summary>
        static Texture2D RingTexture(int size)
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
                    float band = Mathf.Exp(-Mathf.Pow((d - 0.78f) / 0.1f, 2f));
                    float wash = d < 0.78f ? 0.1f * d : 0f;
                    float a = Mathf.Clamp01(band + wash) * (d < 1f ? 1f : 0f);
                    tex.SetPixel(x, y, new Color(1f, 1f, 1f, a));
                }
            }

            tex.Apply();
            return tex;
        }
    }
}
