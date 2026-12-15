using System.Collections.Generic;
using UnityEngine;

namespace Titanica
{
    /// <summary>
    /// A rock the titan rips out of the ground and hurls. It flattens whatever it hits while it is moving fast,
    /// bounces, rolls on, and sinks away after a while. The live copy (host or solo) does the killing;
    /// the mage's machine flies a look-alike that only looks the part.
    /// </summary>
    public class Boulder : MonoBehaviour
    {
        const int MaxBoulders = 10;
        const float Radius = 1.25f;
        const float Lifetime = 9f;

        static readonly List<Boulder> Alive = new List<Boulder>();
        static readonly Collider[] Hits = new Collider[64];
        static Mesh _mesh;
        static Material _material;

        public bool Live { get; private set; }

        Rigidbody _body;
        float _born;
        bool _landed;
        readonly HashSet<Enemy> _struck = new HashSet<Enemy>();

        /// <summary>Gravity on the boulder. Throw maths uses the same number.</summary>
        public static float Gravity => -Physics.gravity.y;

        public static Boulder Launch(Vector3 from, Vector3 velocity, bool live)
        {
            if (Alive.Count >= MaxBoulders && Alive[0] != null)
                Destroy(Alive[0].gameObject);

            var go = new GameObject(live ? "Boulder" : "Boulder (mirror)");
            go.transform.position = from;
            go.transform.rotation = Random.rotation;
            go.transform.localScale = Vector3.one * Radius * Random.Range(0.9f, 1.15f);
            go.AddComponent<MeshFilter>().sharedMesh = RockMesh();
            go.AddComponent<MeshRenderer>().sharedMaterial = RockMaterial();
            var sphere = go.AddComponent<SphereCollider>();
            sphere.radius = 0.92f;

            var body = go.AddComponent<Rigidbody>();
            body.mass = 400f;
            body.interpolation = RigidbodyInterpolation.Interpolate;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            body.angularDamping = 0.4f;
            body.linearVelocity = velocity;
            body.angularVelocity = Random.insideUnitSphere * 6f;

            var boulder = go.AddComponent<Boulder>();
            boulder.Live = live;
            boulder._body = body;
            boulder._born = Time.time;

            // The titan walks through its own rocks.
            TitanController titan = TitanController.Instance;
            if (titan != null)
            {
                foreach (Collider c in titan.GetComponentsInChildren<Collider>())
                    Physics.IgnoreCollision(sphere, c, true);
            }

            Alive.Add(boulder);
            return boulder;
        }

        /// <summary>The velocity that lands a throw from 'from' on 'to', flying faster the further it goes.</summary>
        public static Vector3 ThrowVelocity(Vector3 from, Vector3 to)
        {
            Vector3 flat = to - from;
            flat.y = 0f;
            float time = Mathf.Clamp(flat.magnitude / 32f, 0.45f, 2.2f);
            Vector3 v = (to - from) / time;
            v.y += 0.5f * Gravity * time;
            return v;
        }

        void OnDestroy()
        {
            Alive.Remove(this);
        }

        void FixedUpdate()
        {
            float age = Time.time - _born;
            if (age > Lifetime)
            {
                // Sink into the ground instead of popping out of existence.
                _body.isKinematic = true;
                transform.position += Vector3.down * Time.fixedDeltaTime * 0.8f;
                if (age > Lifetime + 3f)
                    Destroy(gameObject);
                return;
            }

            if (!Live)
                return;

            float speed = _body.linearVelocity.magnitude;
            if (speed < 3.5f)
                return;

            int count = Physics.OverlapSphereNonAlloc(transform.position, Radius * 1.35f, Hits, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Enemy enemy = Enemy.FromCollider(Hits[i]);
                if (enemy == null || !enemy.IsAlive || enemy.Remote || _struck.Contains(enemy))
                    continue;
                _struck.Add(enemy);
                enemy.Smash(transform.position - _body.linearVelocity.normalized, 18f + speed, 4f, 1.2f);
            }

            NetGame.Instance?.KnockMageFrom(transform.position, 3.2f, 14f);
        }

        void OnCollisionEnter(Collision collision)
        {
            if (_landed || collision.relativeVelocity.magnitude < 9f)
                return;
            if (Enemy.FromCollider(collision.collider) != null)
                return;
            if (Live && GolemPart.From(collision.collider) is GolemPart part)
                part.Golem.Bonk(collision.GetContact(0).point);

            // First real bounce: a thump and a ring of bodies knocked flat.
            _landed = true;
            Vector3 point = collision.GetContact(0).point;
            GameAudio.Thud(point);
            TitanController titan = TitanController.Instance;
            if (titan != null && titan.dust != null)
                titan.dust.PlayAt(point);
            if (!Live)
                return;

            int count = Physics.OverlapSphereNonAlloc(point, 6f, Hits, ~0, QueryTriggerInteraction.Ignore);
            for (int i = 0; i < count; i++)
            {
                Enemy enemy = Enemy.FromCollider(Hits[i]);
                if (enemy == null || !enemy.IsAlive || enemy.Remote || _struck.Contains(enemy))
                    continue;
                enemy.Knock(point, 9f, 7f, 1.1f, 1.4f);
            }
        }

        internal static Mesh RockMesh()
        {
            if (_mesh != null)
                return _mesh;

            // A lumpy rock: a sphere pushed in and out by noise, flat-shaded so the facets catch the light.
            var temp = GameObject.CreatePrimitive(PrimitiveType.Sphere);
            Mesh sphere = temp.GetComponent<MeshFilter>().sharedMesh;
            Destroy(temp);

            Vector3[] source = sphere.vertices;
            int[] tris = sphere.triangles;
            var verts = new Vector3[tris.Length];
            var indices = new int[tris.Length];
            var shift = new Dictionary<Vector3, Vector3>();
            for (int i = 0; i < tris.Length; i++)
            {
                Vector3 v = source[tris[i]];
                if (!shift.TryGetValue(v, out Vector3 moved))
                {
                    Vector3 n = v.normalized;
                    float lump = Mathf.PerlinNoise(n.x * 2.1f + 3f, n.y * 2.1f + n.z * 1.7f + 7f);
                    float squash = 1f - 0.18f * Mathf.Abs(n.y);
                    moved = n * (0.5f * (0.78f + 0.42f * lump) * squash) * 2f;
                    shift[v] = moved;
                }

                verts[i] = moved;
                indices[i] = i;
            }

            _mesh = new Mesh { name = "Boulder" };
            _mesh.vertices = verts;
            _mesh.triangles = indices;
            _mesh.RecalculateNormals();
            _mesh.RecalculateBounds();
            return _mesh;
        }

        internal static Material RockMaterial()
        {
            if (_material != null)
                return _material;
            _material = new Material(Shader.Find("Universal Render Pipeline/Lit"));
            _material.SetColor("_BaseColor", new Color(0.46f, 0.43f, 0.4f));
            _material.SetFloat("_Smoothness", 0.08f);
            return _material;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Alive.Clear();
        }
    }
}
