using System;
using System.Collections;
using System.Collections.Generic;
using Unity.Collections;
using Unity.Netcode;
using UnityEngine;
using UnityEngine.AI;

namespace Titanica
{
    public enum VersusPhase : byte
    {
        Waiting,
        Draft,
        Battle,
        Over
    }

    public struct HandSnap : INetworkSerializable
    {
        public Vector3 Pos;
        public Quaternion Rot;
        public byte T, I, M, R, L, S;

        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        {
            s.SerializeValue(ref Pos);
            s.SerializeValue(ref Rot);
            s.SerializeValue(ref this.T);
            s.SerializeValue(ref I);
            s.SerializeValue(ref M);
            s.SerializeValue(ref R);
            s.SerializeValue(ref L);
            s.SerializeValue(ref S);
        }

        // Curls run a little past 0..1 (open past flat, flick snapped back), so the byte covers -0.5..1.5.
        public static byte Pack(float v) => (byte)Mathf.Clamp(Mathf.RoundToInt((v + 0.5f) * 0.5f * 255f), 0, 255);
        public static float Unpack(byte b) => b / 255f * 2f - 0.5f;

        public static HandSnap From(TitanHand hand)
        {
            if (hand == null)
                return default;
            return new HandSnap
            {
                Pos = hand.transform.position,
                Rot = hand.transform.rotation,
                T = Pack(hand.CurlOf(0)),
                I = Pack(hand.CurlOf(1)),
                M = Pack(hand.CurlOf(2)),
                R = Pack(hand.CurlOf(3)),
                L = Pack(hand.CurlOf(4)),
                S = Pack(hand.SpreadAmount)
            };
        }

        public void ApplyTo(TitanHand hand)
        {
            if (hand != null)
                hand.SetNetState(Pos, Rot, Unpack(T), Unpack(I), Unpack(M), Unpack(R), Unpack(L), Unpack(S));
        }
    }

    public struct TitanSnap : INetworkSerializable
    {
        public Vector3 Pos;
        public float Yaw, Pitch, Speed, Health, Stun;
        public HandSnap Left, Right;

        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        {
            s.SerializeValue(ref Pos);
            s.SerializeValue(ref Yaw);
            s.SerializeValue(ref Pitch);
            s.SerializeValue(ref Speed);
            s.SerializeValue(ref Health);
            s.SerializeValue(ref Stun);
            Left.NetworkSerialize(s);
            Right.NetworkSerialize(s);
        }
    }

    public struct UnitSnap : INetworkSerializable
    {
        public ushort Id;
        public byte Kind;
        public bool Down;
        public Vector3 Root;
        public short Yaw;
        public Vector3 Hips;
        public Vector3 HipsVel;

        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        {
            s.SerializeValue(ref Id);
            s.SerializeValue(ref Kind);
            s.SerializeValue(ref Down);
            s.SerializeValue(ref Root);
            s.SerializeValue(ref Yaw);
            s.SerializeValue(ref Hips);
            s.SerializeValue(ref HipsVel);
        }
    }

    public struct UnitBatch : INetworkSerializable
    {
        public UnitSnap[] Items;

        public void NetworkSerialize<T>(BufferSerializer<T> s) where T : IReaderWriter
        {
            int count = Items != null ? Items.Length : 0;
            s.SerializeValue(ref count);
            if (s.IsReader)
                Items = new UnitSnap[count];
            for (int i = 0; i < count; i++)
                Items[i].NetworkSerialize(s);
        }
    }

    /// <summary>
    /// The online match. The host is the titan and runs everything for real: physics, hits, the rounds.
    /// The mage's machine mirrors it. The titan and the units become puppets fed by snapshots, and gore and impacts are replayed.
    /// The mage owns only its own body and sends spells and its draft to the host.
    /// </summary>
    public class NetGame : NetworkBehaviour
    {
        public static NetGame Instance { get; private set; }

        [Tooltip("Index matches Versus.Units: minion, rogue, warrior, brute, werewolf, golem.")]
        public Enemy[] unitPrefabs;
        public GameObject magePrefab;

        public readonly NetworkVariable<VersusPhase> Phase = new NetworkVariable<VersusPhase>(VersusPhase.Waiting);
        public readonly NetworkVariable<int> Round = new NetworkVariable<int>(0);
        public readonly NetworkVariable<double> PhaseEnds = new NetworkVariable<double>(0);
        public readonly NetworkVariable<long> Upgrades = new NetworkVariable<long>(0);
        /// <summary>Four upgrade ids packed a byte each; 0xFF where the card is empty.</summary>
        public readonly NetworkVariable<int> Offer = new NetworkVariable<int>(-1);
        /// <summary>Upgrade cards the mage may still take this round.</summary>
        public readonly NetworkVariable<int> PicksLeft = new NetworkVariable<int>(0);
        /// <summary>Which of the four cards were taken, a bit each.</summary>
        public readonly NetworkVariable<int> PickedMask = new NetworkVariable<int>(0);
        public readonly NetworkVariable<int> UnitsLeft = new NetworkVariable<int>(0);
        public readonly NetworkVariable<bool> FireballReady = new NetworkVariable<bool>(false);
        /// <summary>0 still playing, 1 the titan won, 2 the mage won.</summary>
        public readonly NetworkVariable<byte> Winner = new NetworkVariable<byte>(0);

        /// <summary>Big banner text, on both machines. The bool is true for a small toast instead.</summary>
        public event Action<string, bool> Announced;

        public double Now => NetworkManager != null ? NetworkManager.ServerTime.Time : Time.timeAsDouble;
        public float PhaseLeft => Mathf.Max(0f, (float)(PhaseEnds.Value - Now));
        public int Slots => Versus.Slots(Mathf.Max(1, Round.Value), Upgrades.Value);

        public int OfferAt(int slot)
        {
            int packed = Offer.Value;
            if (packed == -1)
                return -1;
            int id = (packed >> (slot * 8)) & 0xFF;
            return id == 0xFF ? -1 : id;
        }

        // ---------- Host state ----------

        readonly Dictionary<ushort, Enemy> _units = new Dictionary<ushort, Enemy>();
        readonly List<int> _queue = new List<int>();
        readonly int[] _draft = new int[Versus.Units.Length];
        float _nextMageKnock;
        ushort _nextUnitId = 1;
        float _nextSpawn;
        float _nextTitanSnap;
        float _nextUnitSnap;
        float _lastBolt;
        bool _mageReady;
        bool _roundEnding;
        ulong _mageClient = ulong.MaxValue;
        Transform _gate;

        // ---------- Mirror state ----------

        readonly Dictionary<ushort, Enemy> _puppets = new Dictionary<ushort, Enemy>();
        readonly Dictionary<ushort, float> _seen = new Dictionary<ushort, float>();
        readonly HashSet<ushort> _gone = new HashSet<ushort>();
        readonly Dictionary<int, Spell> _mySpells = new Dictionary<int, Spell>();

        TitanController Titan => TitanController.Instance;

        public override void OnNetworkSpawn()
        {
            Instance = this;
            var waves = FindAnyObjectByType<WaveManager>();
            if (waves != null)
            {
                if (waves.spawnPoints != null && waves.spawnPoints.Length > 0)
                    _gate = waves.spawnPoints[0];
                waves.enabled = false;
            }

            // The wandering herd is a solo thing. Online, the field belongs to the mage's army.
            ClearField();

            if (IsServer)
            {
                if (GameMode.Mode != PlayMode.Practice)
                    GameMode.Set(PlayMode.Host);
                GoreFX.Sprayed += OnGore;
                GiantCards.Drawn += OnCardDrawn;
                if (Titan != null)
                {
                    Titan.Died += OnTitanDied;
                    Titan.BigImpact += OnImpact;
                    if (Titan.leftHand != null)
                        Titan.leftHand.Impacted += OnImpact;
                    if (Titan.rightHand != null)
                        Titan.rightHand.Impacted += OnImpact;
                }

                NetworkManager.OnClientConnectedCallback += OnClientConnected;
                NetworkManager.OnClientDisconnectCallback += OnClientDisconnected;
                foreach (ulong id in NetworkManager.ConnectedClientsIds)
                {
                    if (id != NetworkManager.ServerClientId)
                        OnClientConnected(id);
                }
            }
            else
            {
                GameMode.Set(PlayMode.Client);
                if (Titan != null)
                {
                    Titan.MakePuppet();
                    var body = Titan.GetComponent<GiantBody>();
                    if (body != null)
                        body.ShowFromOutside();
                }
            }

            // After the mode is set: the HUD builds the mage's panels only on the mage's machine.
            VersusHud.Create();
        }

        public override void OnNetworkDespawn()
        {
            if (IsServer)
            {
                GoreFX.Sprayed -= OnGore;
                GiantCards.Drawn -= OnCardDrawn;
                if (Titan != null)
                {
                    Titan.Died -= OnTitanDied;
                    Titan.BigImpact -= OnImpact;
                    if (Titan.leftHand != null)
                        Titan.leftHand.Impacted -= OnImpact;
                    if (Titan.rightHand != null)
                        Titan.rightHand.Impacted -= OnImpact;
                }

                if (NetworkManager != null)
                {
                    NetworkManager.OnClientConnectedCallback -= OnClientConnected;
                    NetworkManager.OnClientDisconnectCallback -= OnClientDisconnected;
                }
            }

            if (Instance == this)
                Instance = null;
        }

        static void ClearField()
        {
            foreach (Enemy enemy in FindObjectsByType<Enemy>())
            {
                if (enemy.placeholders != null)
                    Destroy(enemy.placeholders.gameObject);
                Destroy(enemy.gameObject);
            }
        }

        public Vector3 MageSpawnPoint()
        {
            if (_gate == null)
                return new Vector3(0f, 6f, 30f);
            Vector3 p = _gate.position + _gate.forward * 6f + _gate.right * UnityEngine.Random.Range(-3f, 3f);
            if (NavMesh.SamplePosition(p, out var hit, 8f, NavMesh.AllAreas))
                p = hit.position;
            // The mage rides a cloud: start it in the air above the gate.
            return p + Vector3.up * 6f;
        }

        public Quaternion GateFacing()
        {
            if (_gate == null)
                return Quaternion.Euler(0f, 180f, 0f);
            Vector3 f = _gate.forward;
            f.y = 0f;
            return f.sqrMagnitude > 0.01f ? Quaternion.LookRotation(f) : Quaternion.identity;
        }

        // ---------- Connections (host) ----------

        void OnClientConnected(ulong clientId)
        {
            if (clientId == NetworkManager.ServerClientId)
                return;
            // One titan, one mage.
            if (_mageClient != ulong.MaxValue && _mageClient != clientId)
            {
                NetworkManager.DisconnectClient(clientId, "This match already has a mage.");
                return;
            }

            if (_mageClient == clientId)
                return;
            _mageClient = clientId;
            if (magePrefab != null)
            {
                GameObject mage = Instantiate(magePrefab, MageSpawnPoint(), GateFacing());
                mage.GetComponent<NetworkObject>().SpawnAsPlayerObject(clientId, true);
            }

            StartCoroutine(BeginMatch());
        }

        /// <summary>Offline practice: this machine is both the server and the mage, and a bot drives the giant.</summary>
        public void StartPractice()
        {
            if (!IsServer || _mageClient != ulong.MaxValue)
                return;
            _mageClient = NetworkManager.ServerClientId;
            if (Titan != null)
            {
                var body = Titan.GetComponent<GiantBody>();
                if (body != null)
                    body.ShowFromOutside();
                if (Titan.GetComponent<TitanBot>() == null)
                    Titan.gameObject.AddComponent<TitanBot>();
            }

            if (magePrefab != null)
            {
                GameObject mage = Instantiate(magePrefab, MageSpawnPoint(), GateFacing());
                mage.GetComponent<NetworkObject>().SpawnAsPlayerObject(_mageClient, true);
            }

            StartCoroutine(BeginMatch());
        }

        IEnumerator BeginMatch()
        {
            Say("THE MAGE HAS ARRIVED", false);
            yield return new WaitForSeconds(2.5f);
            StartDraft();
        }

        void OnClientDisconnected(ulong clientId)
        {
            if (clientId != _mageClient || Phase.Value == VersusPhase.Over)
                return;
            EndMatch(1, "THE MAGE FLED");
        }

        // ---------- Rounds (host) ----------

        void StartDraft()
        {
            Round.Value = Round.Value + 1;
            Phase.Value = VersusPhase.Draft;
            PhaseEnds.Value = Now + (Round.Value == 1 ? Versus.FirstDraftSeconds : Versus.DraftSeconds);
            FireballReady.Value = false;
            PicksLeft.Value = Versus.PicksPerRound;
            PickedMask.Value = 0;
            _mageReady = false;

            // Four different upgrade cards each round; the mage takes two.
            var pool = new List<int>();
            for (int i = 0; i < Versus.UpgradeCount; i++)
                pool.Add(i);
            int packed = 0;
            for (int slot = 0; slot < Versus.OfferCount; slot++)
            {
                int pick = UnityEngine.Random.Range(0, pool.Count);
                packed |= pool[pick] << (slot * 8);
                pool.RemoveAt(pick);
            }

            Offer.Value = packed;
            FitDraft();
            Say("ROUND " + Round.Value + "  ·  THE MAGE IS DRAFTING", false);

            // Meanwhile the titan draws from the goblin court. The bot draws blind and at once.
            if (GameMode.TitanIsBot)
                StartCoroutine(BotDraws());
            else
                GiantCards.Deal(false);
        }

        IEnumerator BotDraws()
        {
            yield return new WaitForSeconds(3f);
            GiantCards.AutoPick();
        }

        void OnCardDrawn(CardDraw draw)
        {
            string face = draw.Face == CardFace.King ? "KING" : draw.Face == CardFace.Queen ? "QUEEN" : "JACK";
            Say("THE TITAN DREW THE GOBLIN " + face + ":  " + draw.Title, true);
        }

        void StartBattle()
        {
            FitDraft();
            if (Versus.DraftCost(_draft, Upgrades.Value) == 0)
                _draft[0] = Slots;

            GiantCards.ConsumeCurses(out int multiplier, out int cursedWolves);
            var army = (int[])_draft.Clone();
            army[Versus.Werewolf] += Versus.FreeWolves(Upgrades.Value) + cursedWolves;

            // Weave the army so the big ones are spread through it, not all at the back.
            // A Goblin Horde curse marches the whole thing out several times over.
            _queue.Clear();
            for (int copy = 0; copy < multiplier; copy++)
            {
                var left = (int[])army.Clone();
                bool any = true;
                while (any)
                {
                    any = false;
                    for (int kind = left.Length - 1; kind >= 0; kind--)
                    {
                        if (left[kind] <= 0)
                            continue;
                        _queue.Add(kind);
                        left[kind]--;
                        any = true;
                    }
                }
            }

            Phase.Value = VersusPhase.Battle;
            PhaseEnds.Value = 0;
            FireballReady.Value = true;
            _nextSpawn = Time.time + 1f;
            UnitsLeft.Value = _queue.Count;
            Werewolf.BleedScale = Versus.Bleed(Upgrades.Value);
            if (multiplier > 1)
                Say("GOBLIN HORDE!  " + multiplier + "X THE ARMY", false);
            else if (cursedWolves > 0)
                Say("WEREWOLF NIGHT!  THE PACK IS LOOSE", false);
            else
                Say("ROUND " + Round.Value + "  ·  HERE THEY COME", false);
        }

        /// <summary>Trims the draft to what the slots allow, dropping the priciest units first.</summary>
        void FitDraft()
        {
            int budget = Slots;
            while (Versus.DraftCost(_draft, Upgrades.Value) > budget)
            {
                for (int kind = _draft.Length - 1; kind >= 0; kind--)
                {
                    if (_draft[kind] > 0)
                    {
                        _draft[kind]--;
                        break;
                    }
                }
            }
        }

        IEnumerator EndRound()
        {
            _roundEnding = true;
            if (Round.Value >= Versus.Rounds)
            {
                EndMatch(1, "THE TITAN STANDS");
                yield break;
            }

            Say("ROUND " + Round.Value + " SURVIVED", false);
            if (Titan != null)
            {
                if (TitanPowers.Instance != null)
                    TitanPowers.Instance.HealPercent(Versus.RoundHeal / Mathf.Max(1f, Titan.maxHealth), "ROUND SURVIVED");
                else
                    Titan.Heal(Versus.RoundHeal);
            }
            yield return new WaitForSeconds(3f);
            _roundEnding = false;
            if (Phase.Value == VersusPhase.Battle)
                StartDraft();
        }

        void EndMatch(byte winner, string line)
        {
            if (Phase.Value == VersusPhase.Over)
                return;
            Winner.Value = winner;
            Phase.Value = VersusPhase.Over;
            FireballReady.Value = false;
            Say(line, false);
        }

        void OnTitanDied()
        {
            EndMatch(2, "THE TITAN FALLS");
        }

        void Update()
        {
            if (!IsSpawned)
                return;
            if (IsServer)
                HostUpdate();
            else
                MirrorUpdate();
        }

        void HostUpdate()
        {
            switch (Phase.Value)
            {
                case VersusPhase.Draft:
                    if (_mageReady || Now >= PhaseEnds.Value)
                        StartBattle();
                    break;

                case VersusPhase.Battle:
                    int alive = 0;
                    foreach (var pair in _units)
                    {
                        if (pair.Value != null && pair.Value.IsAlive)
                            alive++;
                    }

                    // A horde waits at the gate rather than flooding the field all at once.
                    if (_queue.Count > 0 && Time.time >= _nextSpawn && alive < Versus.MaxAlive)
                    {
                        SpawnFromGate(_queue[0]);
                        _queue.RemoveAt(0);
                        _nextSpawn = Time.time + 0.4f;
                    }

                    UnitsLeft.Value = alive + _queue.Count;
                    if (UnitsLeft.Value == 0 && !_roundEnding)
                        StartCoroutine(EndRound());
                    break;
            }

            CheckMageHits();
            SendSnapshots();
        }

        // ---------- Units ----------

        void SpawnFromGate(int kind)
        {
            Vector3 pos = _gate != null
                ? _gate.position + _gate.right * UnityEngine.Random.Range(-2.4f, 2.4f) - _gate.forward * UnityEngine.Random.Range(0f, 2.5f)
                : new Vector3(UnityEngine.Random.Range(-6f, 6f), 0f, 40f);
            if (NavMesh.SamplePosition(pos, out var hit, 6f, NavMesh.AllAreas))
                pos = hit.position;

            Enemy enemy = SpawnUnit(kind, pos, GateFacing(), false);
            if (enemy == null)
                return;

            ushort id = _nextUnitId++;
            if (_nextUnitId == 0)
                _nextUnitId = 1;
            _units[id] = enemy;
            enemy.Died += () => OnUnitDied(id);
        }

        /// <summary>
        /// Makes a unit at its drafted size and strength. It is built under an inactive parent,
        /// so scale and stats are in place before Awake measures the ragdoll.
        /// </summary>
        Enemy SpawnUnit(int kind, Vector3 pos, Quaternion rot, bool remote)
        {
            if (unitPrefabs == null || kind < 0 || kind >= unitPrefabs.Length || unitPrefabs[kind] == null)
                return null;

            var holder = new GameObject("Spawning");
            holder.SetActive(false);
            Enemy enemy = Instantiate(unitPrefabs[kind], pos, rot, holder.transform);
            enemy.transform.localScale = Vector3.one * Versus.Units[kind].Scale;
            enemy.name = UnitName(kind);
            enemy.gore = Versus.Units[kind].Skeleton ? Enemy.GoreKind.Bones : Enemy.GoreKind.Purple;
            enemy.Remote = remote;
            if (!remote)
            {
                long up = Upgrades.Value;
                enemy.speed *= Versus.SpeedScale(kind, up);
                enemy.damage *= Versus.DamageScale(kind, up);
                enemy.armor = Versus.Armor(kind, up);
                enemy.maxHealth *= Versus.Units[kind].Scale;
            }

            enemy.transform.SetParent(null, true);
            Destroy(holder);
            return enemy;
        }

        void OnUnitDied(ushort id)
        {
            _units.Remove(id);
            UnitDiedRpc(id);
        }

        static readonly List<UnitSnap> SnapBuffer = new List<UnitSnap>();

        void SendSnapshots()
        {
            if (_mageClient == ulong.MaxValue)
                return;

            if (Time.time >= _nextTitanSnap && Titan != null)
            {
                _nextTitanSnap = Time.time + 1f / 20f;
                TitanSnapRpc(new TitanSnap
                {
                    Pos = Titan.transform.position,
                    Yaw = Titan.Yaw,
                    Pitch = Titan.pitch,
                    Speed = Titan.PlanarSpeed,
                    Health = Titan.Health,
                    Stun = Titan.StunLeft,
                    Left = HandSnap.From(Titan.leftHand),
                    Right = HandSnap.From(Titan.rightHand)
                });
            }

            if (Time.time >= _nextUnitSnap)
            {
                _nextUnitSnap = Time.time + 1f / 15f;
                SnapBuffer.Clear();
                foreach (var pair in _units)
                {
                    Enemy e = pair.Value;
                    if (e == null || !e.IsAlive)
                        continue;
                    SnapBuffer.Add(new UnitSnap
                    {
                        Id = pair.Key,
                        Kind = (byte)KindOf(e),
                        Down = e.IsKnocked || e.IsHeld,
                        Root = e.transform.position,
                        Yaw = (short)Mathf.RoundToInt(e.transform.eulerAngles.y),
                        Hips = e.BodyPosition,
                        HipsVel = e.HipsVelocity
                    });
                }

                // A batch per 24 keeps each message well under one packet.
                for (int start = 0; start < SnapBuffer.Count; start += 24)
                {
                    int n = Mathf.Min(24, SnapBuffer.Count - start);
                    var batch = new UnitBatch { Items = SnapBuffer.GetRange(start, n).ToArray() };
                    UnitsRpc(batch);
                }
            }
        }

        static string UnitName(int kind) => "Unit " + Versus.Units[kind].Name;

        int KindOf(Enemy e)
        {
            for (int i = 0; i < Versus.Units.Length; i++)
            {
                if (e.name == UnitName(i))
                    return i;
            }

            return 0;
        }

        [Rpc(SendTo.NotServer, Delivery = RpcDelivery.Unreliable)]
        void TitanSnapRpc(TitanSnap snap)
        {
            TitanController titan = Titan;
            if (titan == null)
                return;
            titan.SetNetState(snap.Pos, snap.Yaw, snap.Pitch, snap.Speed, snap.Health);
            titan.SetNetStun(snap.Stun);
            snap.Left.ApplyTo(titan.leftHand);
            snap.Right.ApplyTo(titan.rightHand);
        }

        [Rpc(SendTo.NotServer, Delivery = RpcDelivery.Unreliable)]
        void UnitsRpc(UnitBatch batch)
        {
            if (batch.Items == null)
                return;
            float now = Time.time;
            foreach (UnitSnap snap in batch.Items)
            {
                if (_gone.Contains(snap.Id))
                    continue;
                if (!_puppets.TryGetValue(snap.Id, out Enemy puppet) || puppet == null)
                {
                    puppet = SpawnUnit(snap.Kind, snap.Root, Quaternion.Euler(0f, snap.Yaw, 0f), true);
                    if (puppet == null)
                        continue;
                    _puppets[snap.Id] = puppet;
                }

                _seen[snap.Id] = now;
                puppet.RemoteSnap(snap.Root, snap.Yaw, snap.Hips, snap.HipsVel, snap.Down);
            }
        }

        [Rpc(SendTo.NotServer)]
        void UnitDiedRpc(ushort id)
        {
            _gone.Add(id);
            if (_puppets.TryGetValue(id, out Enemy puppet) && puppet != null)
                puppet.RemoteDie();
            _puppets.Remove(id);
            _seen.Remove(id);
        }

        static readonly List<ushort> Stale = new List<ushort>();

        void MirrorUpdate()
        {
            // A unit the host stopped mentioning (a lost death message) goes quietly.
            Stale.Clear();
            foreach (var pair in _seen)
            {
                if (Time.time - pair.Value > 3f)
                    Stale.Add(pair.Key);
            }

            foreach (ushort id in Stale)
                UnitDiedRpc_Local(id);
        }

        void UnitDiedRpc_Local(ushort id)
        {
            _gone.Add(id);
            if (_puppets.TryGetValue(id, out Enemy puppet) && puppet != null)
                puppet.RemoteDie();
            _puppets.Remove(id);
            _seen.Remove(id);
        }

        // ---------- Gore and impacts ----------

        void OnGore(Vector3 point, Enemy.GoreKind kind, float intensity, Vector3 push)
        {
            if (_mageClient != ulong.MaxValue)
                GoreRpc(point, (byte)kind, intensity, push);
        }

        [Rpc(SendTo.NotServer)]
        void GoreRpc(Vector3 point, byte kind, float intensity, Vector3 push)
        {
            GoreFX.Burst(point, (Enemy.GoreKind)kind, intensity, push);
        }

        void OnImpact(Vector3 point)
        {
            if (_mageClient == ulong.MaxValue)
                return;
            ImpactRpc(point);
            KnockMageFrom(point, 6f, 15f);
        }

        [Rpc(SendTo.NotServer)]
        void ImpactRpc(Vector3 point)
        {
            if (Titan != null && Titan.dust != null)
                Titan.dust.PlayAt(point);
            GameAudio.Boom(point);
            MagePlayer.Local?.ShakeNear(point);
        }

        // ---------- The mage (host) ----------

        // The mage rides a cloud and cannot die. A titan hit only sends the cloud tumbling away.
        void CheckMageHits()
        {
            MagePlayer mage = MagePlayer.Instance;
            if (mage == null)
                return;
            if (!mage.Alive.Value)
                mage.Alive.Value = true;

            // Walked into: shoved aside.
            TitanController titan = Titan;
            if (titan != null && titan.IsAlive && titan.PlanarSpeed > 1f)
                KnockMageFrom(titan.transform.position, 2.8f, 9f);
        }

        /// <summary>Host: if the mage is within radius of point, its cloud is knocked away from it.</summary>
        public void KnockMageFrom(Vector3 point, float radius, float force)
        {
            if (!IsSpawned || !IsServer || Time.time < _nextMageKnock)
                return;
            MagePlayer mage = MagePlayer.Instance;
            if (mage == null)
                return;
            Vector3 away = mage.transform.position - point;
            if (away.magnitude > radius)
                return;
            away.y = 0f;
            away = away.sqrMagnitude > 0.01f ? away.normalized : Vector3.forward;
            _nextMageKnock = Time.time + 0.4f;
            mage.KnockRpc(away * force + Vector3.up * force * 0.35f);
            Say("SWATTED!", true);
        }

        // ---------- Titan powers, shown on the mage's screen ----------

        public void HostRoar(Vector3 at)
        {
            if (IsSpawned && IsServer && _mageClient != ulong.MaxValue)
                RoarRpc(at);
        }

        [Rpc(SendTo.NotServer)]
        void RoarRpc(Vector3 at)
        {
            // The mage sees the whole scream from outside: head back, sound rings, breath.
            RoarFX.Play(Titan, false, () =>
            {
                GameAudio.Roar(at + Vector3.up * 7f);
                MagePlayer.Local?.ShakeNear(at);
            });
        }

        public void HostRage(bool on)
        {
            if (IsSpawned && IsServer && _mageClient != ulong.MaxValue)
                RageRpc(on);
        }

        [Rpc(SendTo.NotServer)]
        void RageRpc(bool on)
        {
            if (Titan != null)
                GameAudio.RageLoop(on, Titan.transform);
        }

        public void HostBoulder(Vector3 from, Vector3 velocity)
        {
            if (IsSpawned && IsServer && _mageClient != ulong.MaxValue)
                BoulderRpc(from, velocity);
        }

        [Rpc(SendTo.NotServer)]
        void BoulderRpc(Vector3 from, Vector3 velocity)
        {
            Boulder.Launch(from, velocity, false);
        }

        // ---------- Mage → host ----------

        [Rpc(SendTo.Server)]
        public void DraftRpc(ulong army)
        {
            if (Phase.Value != VersusPhase.Draft)
                return;
            for (int i = 0; i < _draft.Length; i++)
                _draft[i] = Versus.UnpackArmy(army, i);
            FitDraft();
        }

        [Rpc(SendTo.Server)]
        public void ReadyRpc()
        {
            if (Phase.Value == VersusPhase.Draft)
                _mageReady = true;
        }

        [Rpc(SendTo.Server)]
        public void PickUpgradeRpc(int slot)
        {
            if (Phase.Value != VersusPhase.Draft || PicksLeft.Value <= 0 || slot < 0 || slot >= Versus.OfferCount)
                return;
            if ((PickedMask.Value & (1 << slot)) != 0)
                return;
            int id = OfferAt(slot);
            if (id < 0)
                return;
            Upgrades.Value = Versus.AddLevel(Upgrades.Value, (Versus.Upgrade)id);
            PickedMask.Value |= 1 << slot;
            PicksLeft.Value--;
            Say(Versus.UpgradeNames[id], true);
        }

        [Rpc(SendTo.Server)]
        public void CastRpc(SpellKind kind, int spellId, Vector3 origin, Vector3 direction)
        {
            MagePlayer mage = MagePlayer.Instance;
            if (mage == null || Phase.Value == VersusPhase.Over || direction.sqrMagnitude < 0.01f)
            {
                SpellEndRpc(spellId, origin);
                return;
            }

            // The shot has to start near the mage. Nothing else is trusted.
            if (Vector3.Distance(origin, mage.transform.position) > 6f)
                origin = mage.transform.position + Vector3.up * 2f;

            if (kind == SpellKind.Fireball)
            {
                if (!FireballReady.Value)
                {
                    SpellEndRpc(spellId, origin);
                    return;
                }

                FireballReady.Value = false;
            }
            else
            {
                if (Time.time - _lastBolt < Versus.BoltDelay(Upgrades.Value) * 0.7f)
                {
                    SpellEndRpc(spellId, origin);
                    return;
                }

                _lastBolt = Time.time;
            }

            Spell spell = Spell.Launch(kind, spellId, origin, direction, true);
            spell.Ended = OnSpellEnded;
        }

        void OnSpellEnded(Spell spell, Vector3 point, bool body)
        {
            SpellEndRpc(spell.Id, point);
            TitanController titan = Titan;
            if (titan == null)
                return;

            if (!body)
            {
                if (spell.Kind == SpellKind.Fireball && Vector3.Distance(point, titan.transform.position) < 14f)
                    Say("FIREBALL BLOCKED", true);
                return;
            }

            if (spell.Kind == SpellKind.Fireball)
            {
                titan.ApplyDamage(Versus.FireballDamage);
                titan.Stun(Versus.Stun(Upgrades.Value));
                Say("TITAN STUNNED", true);
            }
            else
            {
                // Lightning: no damage, just a flash in the titan's eyes.
                titan.ApplyDamage(Versus.BoltDamage);
                titan.Blind(Versus.Blind(Upgrades.Value));
            }
        }

        [Rpc(SendTo.NotServer)]
        void SpellEndRpc(int spellId, Vector3 point)
        {
            if (_mySpells.TryGetValue(spellId, out Spell spell) && spell != null)
                spell.Pop(point);
            _mySpells.Remove(spellId);
        }

        /// <summary>Mage side: the spell flies on this screen at once; the host's copy decides what it hits.</summary>
        public void Cast(SpellKind kind, Vector3 origin, Vector3 direction)
        {
            int id = UnityEngine.Random.Range(1, int.MaxValue);
            // On the server (practice) the real spell is already on screen; a second copy would double up.
            if (IsServer)
            {
                CastRpc(kind, id, origin, direction);
                return;
            }

            Spell local = Spell.Launch(kind, id, origin, direction, false);
            _mySpells[id] = local;
            CastRpc(kind, id, origin, direction);
        }

        // ---------- Banners ----------

        void Say(string line, bool small)
        {
            SayRpc(new FixedString128Bytes(line), small);
        }

        [Rpc(SendTo.Everyone)]
        void SayRpc(FixedString128Bytes line, bool small)
        {
            Announced?.Invoke(line.ToString(), small);
        }
    }
}
