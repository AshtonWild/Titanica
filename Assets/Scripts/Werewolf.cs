using System.Collections.Generic;
using UnityEngine;
using UnityEngine.InputSystem;

namespace Titanica
{
    /// <summary>
    /// Sprints at the titan and, once it is close, leaps on and hangs off the giant's arms, bleeding it.
    /// The titan gets it off by pressing the letter shown for it (a key no move uses) a few times,
    /// by roaring, or by jumping. Runs on the host or in solo; on the mage's machine it is only a puppet.
    /// </summary>
    [RequireComponent(typeof(Enemy))]
    public class Werewolf : MonoBehaviour
    {
        /// <summary>Wolves hanging off the titan right now, in the order they jumped on.</summary>
        public static readonly List<Werewolf> Latched = new List<Werewolf>();

        /// <summary>Online, the mage's Pack Hunters upgrade raises this.</summary>
        public static float BleedScale = 1f;

        /// <summary>Letters no move or power uses. W A S D R E G F Q C V B T are taken.</summary>
        const string Letters = "HJKLUIOPZXNMY";
        const int MaxLatched = 4;

        // Where on the giant each wolf hangs, in the titan's own space: forearms and the belly, in view from the eyes.
        static readonly Vector3[] Spots =
        {
            new Vector3(-1.5f, 5.0f, 2.5f),
            new Vector3(1.5f, 5.0f, 2.5f),
            new Vector3(0f, 4.6f, 2.2f),
            new Vector3(-0.8f, 5.6f, 2.8f)
        };

        public float bleedPerSecond = 2.4f;
        public float latchRange = 3.6f;
        public int pressesToShake = 3;

        public UnityEngine.InputSystem.Key Key { get; private set; }
        public char Letter { get; private set; }
        public int PressesLeft { get; private set; }
        public bool IsLatched => _latched;

        Enemy _enemy;
        bool _latched;
        int _spot;
        float _nextBleed;
        float _latchedAt;
        float _noLatchUntil;

        void Awake()
        {
            _enemy = GetComponent<Enemy>();
        }

        void OnDisable()
        {
            Latched.Remove(this);
        }

        void Update()
        {
            if (_enemy.Remote)
                return;

            TitanController titan = TitanController.Instance;
            if (!_latched)
            {
                TryLatch(titan);
                return;
            }

            if (!_enemy.IsAlive || titan == null || !titan.IsAlive || GameMode.InMenu)
            {
                Drop(Vector3.zero);
                return;
            }

            Transform t = titan.transform;
            Vector3 spot = Spots[_spot];
            // A little scrabbling so it never sits dead still.
            spot += new Vector3(Mathf.Sin(Time.time * 7f + _spot) * 0.12f, Mathf.Sin(Time.time * 11f + _spot * 2f) * 0.1f, 0f);
            Vector3 face = -t.forward;
            _enemy.HoldAt(t.TransformPoint(spot) - Vector3.up * _enemy.HipHeight * 0.3f, Quaternion.LookRotation(face));

            if (Time.time >= _nextBleed)
            {
                _nextBleed = Time.time + 0.5f;
                titan.Bleed(bleedPerSecond * BleedScale * 0.5f);
            }
        }

        void TryLatch(TitanController titan)
        {
            if (titan == null || !titan.IsAlive || titan.Airborne || titan.Puppet || GameMode.InMenu || Time.time < _noLatchUntil)
                return;
            if (!_enemy.IsAlive || _enemy.IsHeld || _enemy.IsKnocked || _enemy.IsFrightened || Latched.Count >= MaxLatched)
                return;

            Vector3 a = _enemy.BodyPosition;
            Vector3 b = titan.transform.position;
            if (new Vector2(a.x - b.x, a.z - b.z).magnitude > latchRange)
                return;
            if (!_enemy.Grab())
                return;

            _latched = true;
            _latchedAt = Time.time;
            _nextBleed = Time.time + 0.4f;
            _spot = FreeSpot();
            PressesLeft = pressesToShake;
            PickLetter();
            Latched.Add(this);
            CombatEvents.RaiseWolfLatched(_enemy);
        }

        int FreeSpot()
        {
            for (int i = 0; i < Spots.Length; i++)
            {
                bool used = false;
                foreach (Werewolf w in Latched)
                {
                    if (w._spot == i)
                        used = true;
                }

                if (!used)
                    return i;
            }

            return 0;
        }

        void PickLetter()
        {
            // A letter no other wolf on the titan is using, so one press never counts twice.
            for (int tries = 0; tries < 20; tries++)
            {
                char c = Letters[Random.Range(0, Letters.Length)];
                bool taken = false;
                foreach (Werewolf w in Latched)
                {
                    if (w.Letter == c)
                        taken = true;
                }

                if (taken && tries < 19)
                    continue;
                Letter = c;
                Key = (UnityEngine.InputSystem.Key)System.Enum.Parse(typeof(UnityEngine.InputSystem.Key), c.ToString());
                return;
            }
        }

        /// <summary>One press of this wolf's letter. The last one throws it off.</summary>
        public void Press()
        {
            if (!_latched)
                return;
            PressesLeft--;
            TitanController titan = TitanController.Instance;
            if (titan != null && titan.battleCamera != null)
                titan.battleCamera.Shake(0.15f);
            if (PressesLeft <= 0)
                ShakeOff(true);
        }

        /// <summary>Flung off the giant. kill sends it flying for good.</summary>
        public void ShakeOff(bool kill)
        {
            if (!_latched)
                return;
            TitanController titan = TitanController.Instance;
            Vector3 away = titan != null ? (transform.position - titan.transform.position) : Random.onUnitSphere;
            if (titan != null)
                away = titan.transform.TransformDirection(new Vector3(Spots[_spot].x >= 0f ? 1f : -1f, 0f, 1.4f));
            away.y = 0f;
            away = away.sqrMagnitude > 0.01f ? away.normalized : Vector3.forward;
            Drop(away * 16f + Vector3.up * 9f, kill);
        }

        void Drop(Vector3 velocity, bool kill = false)
        {
            _latched = false;
            Latched.Remove(this);
            _noLatchUntil = Time.time + 3f;
            if (_enemy != null && _enemy.IsHeld)
                _enemy.Fling(velocity, kill, kill, 2.5f);
            if (kill)
                CombatEvents.RaiseWolfShaken(_enemy);
        }

        /// <summary>Roar or leap: every wolf lets go at once.</summary>
        public static void ShakeOffAll(bool kill)
        {
            for (int i = Latched.Count - 1; i >= 0; i--)
            {
                if (Latched[i] != null)
                    Latched[i].ShakeOff(kill);
            }

            Latched.Clear();
        }

        /// <summary>How long the oldest wolf has been hanging on. The practice bot uses this to react.</summary>
        public static float LongestHold
        {
            get
            {
                float longest = 0f;
                foreach (Werewolf w in Latched)
                {
                    if (w != null)
                        longest = Mathf.Max(longest, Time.time - w._latchedAt);
                }

                return longest;
            }
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Latched.Clear();
            BleedScale = 1f;
        }
    }
}
