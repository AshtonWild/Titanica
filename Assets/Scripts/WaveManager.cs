using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.AI;
using Unity.AI.Navigation;

namespace Titanica
{
    /// <summary>
    /// Spawns the wave list, waits until the field is clear, then sends the next one.
    /// After the last asset it loops, and each loop adds a few more bodies.
    /// </summary>
    public class WaveManager : MonoBehaviour
    {
        public List<WaveDefinition> waves = new List<WaveDefinition>();
        public Transform titan;
        public float spawnRadius = 26f;
        public float breakSeconds = 4.5f;
        public float firstDelay = 1.6f;
        public float loopGrowth = 0.35f;
        [Tooltip("No foe appears closer than this to the titan. The spawn ring is centred on the field, and the titan can stand on it.")]
        public float minSpawnDistance = 12f;
        [Tooltip("Castle gates. When set, every foe marches out of one of these instead of appearing on the ring.")]
        public Transform[] spawnPoints;
        [Tooltip("Spread around a gate, across its width and back into the doorway.")]
        public Vector2 gateSpread = new Vector2(2.2f, 2.5f);

        [Tooltip("Hold the first wave until Begin() is called, so the tutorial can finish first.")]
        public bool waitForBegin;

        public int WaveNumber { get; private set; }
        public bool HasBegun => _begun || !waitForBegin;
        public int FoesLeft => _pending + _alive;

        public event Action<int, string> WaveAnnounced;
        public event Action<int> FoesChanged;

        int _pending;
        int _alive;
        float _multiplier = 1f;
        int _index;
        int _cycle;
        bool _begun;

        /// <summary>Opens the gates. Safe to call more than once.</summary>
        public void Begin()
        {
            _begun = true;
        }

        void Start()
        {
            if (titan == null && TitanController.Instance != null)
                titan = TitanController.Instance.transform;

            // Safety net if the scene was saved before the bake finished.
            var surface = FindAnyObjectByType<NavMeshSurface>();
            if (surface != null && surface.navMeshData == null)
                surface.BuildNavMesh();

            StartCoroutine(Run());
        }

        IEnumerator Run()
        {
            while (!HasBegun)
                yield return null;
            yield return new WaitForSeconds(firstDelay);

            while (waves.Count > 0)
            {
                if (TitanController.Instance != null && !TitanController.Instance.IsAlive)
                    yield break;

                WaveDefinition wave = waves[_index];
                WaveNumber = _cycle * waves.Count + _index + 1;
                WaveAnnounced?.Invoke(WaveNumber, wave != null ? wave.banner : "");
                yield return Spawn(wave);

                while (FoesLeft > 0)
                {
                    if (TitanController.Instance != null && !TitanController.Instance.IsAlive)
                        yield break;
                    yield return null;
                }

                _index++;
                if (_index >= waves.Count)
                {
                    _index = 0;
                    _cycle++;
                    _multiplier = Mathf.Min(2.6f, _multiplier + loopGrowth);
                }

                yield return new WaitForSeconds(breakSeconds);
            }
        }

        IEnumerator Spawn(WaveDefinition wave)
        {
            if (wave == null)
                yield break;

            // Count the whole wave up front so the HUD shows what is coming, not just what has landed.
            for (int g = 0; g < wave.groups.Count; g++)
            {
                WaveDefinition.SpawnGroup group = wave.groups[g];
                if (group != null && group.prefab != null && group.count > 0)
                    _pending += GroupCount(group);
            }
            FoesChanged?.Invoke(FoesLeft);

            for (int g = 0; g < wave.groups.Count; g++)
            {
                WaveDefinition.SpawnGroup group = wave.groups[g];
                if (group == null || group.prefab == null || group.count <= 0)
                    continue;

                int count = GroupCount(group);
                float clump = UnityEngine.Random.Range(0f, 360f);
                Transform gate = PickGate();
                for (int i = 0; i < count; i++)
                {
                    if (gate != null)
                    {
                        SpawnAtGate(group, gate);
                        yield return new WaitForSeconds(wave.spawnInterval);
                        continue;
                    }

                    float angle = group.cluster ? clump + UnityEngine.Random.Range(-16f, 16f) : UnityEngine.Random.Range(0f, 360f);
                    float radius = spawnRadius + (group.cluster ? UnityEngine.Random.Range(-1.4f, 1.4f) : UnityEngine.Random.Range(-2f, 2f));
                    float rad = angle * Mathf.Deg2Rad;
                    Vector3 pos = new Vector3(Mathf.Sin(rad) * radius, 0f, Mathf.Cos(rad) * radius);
                    if (titan != null && FlatDistance(pos, titan.position) < minSpawnDistance)
                        pos = new Vector3(-pos.x, 0f, -pos.z);
                    if (NavMesh.SamplePosition(pos, out var hit, 8f, NavMesh.AllAreas))
                        pos = hit.position;

                    Vector3 face = titan != null ? titan.position - pos : Vector3.forward;
                    face.y = 0f;
                    Quaternion rot = face.sqrMagnitude > 0.01f ? Quaternion.LookRotation(face) : Quaternion.identity;

                    Enemy enemy = Instantiate(group.prefab, pos, rot);
                    enemy.Died += OnEnemyDied;
                    _pending--;
                    _alive++;
                    FoesChanged?.Invoke(FoesLeft);

                    yield return new WaitForSeconds(wave.spawnInterval);
                }
            }
        }

        Transform PickGate()
        {
            if (spawnPoints == null || spawnPoints.Length == 0)
                return null;
            for (int tries = 0; tries < 4; tries++)
            {
                Transform gate = spawnPoints[UnityEngine.Random.Range(0, spawnPoints.Length)];
                if (gate != null)
                    return gate;
            }

            return null;
        }

        void SpawnAtGate(WaveDefinition.SpawnGroup group, Transform gate)
        {
            Vector3 pos = gate.position
                          + gate.right * UnityEngine.Random.Range(-gateSpread.x, gateSpread.x)
                          - gate.forward * UnityEngine.Random.Range(0f, gateSpread.y);
            if (NavMesh.SamplePosition(pos, out var hit, 6f, NavMesh.AllAreas))
                pos = hit.position;

            // They come out of the doorway facing the field, then the agent turns them toward the titan.
            Vector3 face = gate.forward;
            face.y = 0f;
            Quaternion rot = face.sqrMagnitude > 0.01f ? Quaternion.LookRotation(face) : Quaternion.identity;
            Enemy enemy = Instantiate(group.prefab, pos, rot);
            enemy.Died += OnEnemyDied;
            _pending--;
            _alive++;
            FoesChanged?.Invoke(FoesLeft);
        }

        int GroupCount(WaveDefinition.SpawnGroup group)
        {
            return Mathf.Max(1, Mathf.RoundToInt(group.count * _multiplier));
        }

        static float FlatDistance(Vector3 a, Vector3 b)
        {
            a.y = 0f;
            b.y = 0f;
            return Vector3.Distance(a, b);
        }

        void OnEnemyDied()
        {
            _alive = Mathf.Max(0, _alive - 1);
            FoesChanged?.Invoke(FoesLeft);
        }
    }
}
