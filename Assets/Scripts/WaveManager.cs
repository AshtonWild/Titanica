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

        [Tooltip("Sent in by the Werewolf Night curse.")]
        public Enemy werewolfPrefab;
        [Tooltip("The earth golem boss: the model and its animator controller.")]
        public GameObject earthGolemModel;
        public RuntimeAnimatorController earthGolemAnimator;
        [Tooltip("Share of the titan's health given back after every cleared wave.")]
        public float roundHeal = 0.1f;

        [Tooltip("The most foes on the field at once. A Goblin Horde waits at the gate for room.")]
        public int maxAlive = 40;
        [Tooltip("Deal the goblin cards after each cleared wave.")]
        public bool dealCards = true;

        public int WaveNumber { get; private set; }
        public bool HasBegun => _begun || !waitForBegin;
        public int FoesLeft => _pending + _alive;

        public event Action<int, string> WaveAnnounced;
        public event Action<int> FoesChanged;

        int _pending;
        int _alive;
        float _multiplier = 1f;
        int _curse = 1;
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
                GiantCards.ConsumeCurses(out _curse, out int wolves);
                string banner = wave != null ? wave.banner : "";
                if (_curse > 1)
                    banner = "GOBLIN HORDE!  " + _curse + "X THE ENEMIES";
                else if (wolves > 0)
                    banner = "WEREWOLF NIGHT!";
                WaveAnnounced?.Invoke(WaveNumber, banner);
                if (wolves > 0 && werewolfPrefab != null)
                    StartCoroutine(SpawnWolves(wolves));
                if (wave != null && wave.earthGolem)
                    SpawnEarthGolem();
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

                // Every cleared wave gives some health back.
                if (TitanController.Instance != null && TitanController.Instance.IsAlive)
                    TitanPowers.Instance?.HealPercent(roundHeal, "WAVE CLEARED");

                yield return new WaitForSeconds(breakSeconds * 0.5f);
                if (dealCards && TitanController.Instance != null && TitanController.Instance.IsAlive)
                {
                    GiantCards.Deal(true);
                    while (GiantCards.Open)
                        yield return null;
                }

                yield return new WaitForSeconds(breakSeconds * 0.5f);
            }
        }

        IEnumerator SpawnWolves(int count)
        {
            _pending += count;
            FoesChanged?.Invoke(FoesLeft);
            var group = new WaveDefinition.SpawnGroup { prefab = werewolfPrefab, count = count };
            for (int i = 0; i < count; i++)
            {
                yield return new WaitForSeconds(1.2f);
                Transform gate = PickGate();
                if (gate != null)
                {
                    SpawnAtGate(group, gate);
                }
                else
                {
                    _pending--;
                    FoesChanged?.Invoke(FoesLeft);
                }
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
                    while (_alive >= maxAlive)
                        yield return null;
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

        /// <summary>The boss climbs out of the ground between the castle and the titan, a fair walk away.</summary>
        void SpawnEarthGolem()
        {
            Vector3 titanPos = titan != null ? titan.position : Vector3.zero;
            Transform gate = PickGate();
            Vector3 from = gate != null ? gate.position : titanPos + Vector3.forward * 40f;
            Vector3 toward = titanPos - from;
            toward.y = 0f;
            if (toward.sqrMagnitude < 0.01f)
                toward = Vector3.back;
            Vector3 pos = from + toward.normalized * Mathf.Min(12f, toward.magnitude * 0.5f);
            if (FlatDistance(pos, titanPos) < 24f)
                pos = titanPos - toward.normalized * 24f;
            if (NavMesh.SamplePosition(pos, out var hit, 12f, NavMesh.AllAreas))
                pos = hit.position;

            EarthGolem golem = EarthGolem.Spawn(pos, Quaternion.LookRotation(toward.normalized), earthGolemModel, earthGolemAnimator);
            if (golem == null)
                return;
            golem.Died += OnEnemyDied;
            _alive++;
            FoesChanged?.Invoke(FoesLeft);
        }

        int GroupCount(WaveDefinition.SpawnGroup group)
        {
            return Mathf.Max(1, Mathf.RoundToInt(group.count * _multiplier)) * _curse;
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
