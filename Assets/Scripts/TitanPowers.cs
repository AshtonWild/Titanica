using System.Text;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Titanica
{
    public enum GiantPower
    {
        Roar,
        Rage,
        Jump,
        Boulder
    }

    /// <summary>
    /// The powers the titan wins from the goblin cards, and the screen effects that go with being the titan:
    /// lightning glare, rage red, bleeding, and the letter to press when a werewolf hangs on.
    /// Each power has a cooldown, shown on the bar at the bottom of the screen.
    ///   Space  Jump      leap forward and crash down, flattening the landing spot
    ///   V      Roar      the camera swings out, he throws his head back and screams; every enemy nearby
    ///                    freezes and shakes, hangers-on are thrown off
    ///   B      Boulder   hurl a rock at the spot under the crosshair
    ///   T      Rage      for a while: twice as fast, tramples what it walks through, sees red
    /// </summary>
    [RequireComponent(typeof(TitanController))]
    public class TitanPowers : MonoBehaviour
    {
        public static TitanPowers Instance { get; private set; }

        public const int PowerCount = 4;
        public static readonly string[] PowerNames = { "ROAR", "RAGE", "GIANT LEAP", "BOULDER" };
        public static readonly string[] PowerKeys = { "V", "T", "SPACE", "B" };
        public static readonly string[] PowerBlurbs =
        {
            "Press V. SCREAM. Enemies freeze and shake in fear. Throws werewolves off.",
            "Press T. Twice as fast, trample everything, see red. Lasts 9 seconds.",
            "Press SPACE. Leap forward and crash down on them.",
            "Press B. Rip up a rock and hurl it at the crosshair."
        };

        /// <summary>Seconds before each power can be used again: roar, rage, leap, boulder.</summary>
        public static readonly float[] Cooldowns = { 14f, 20f, 5f, 3f };
        public const float RageSeconds = 9f;

        public float roarRadius = 38f;
        public float roarFear = 4.5f;
        public float leapDistance = 15f;
        public float leapHeight = 6.5f;
        public float leapSeconds = 1.05f;
        public float leapKillRadius = 6f;
        public float leapKnockRadius = 14f;

        readonly bool[] _owned = new bool[PowerCount];
        readonly float[] _readyAt = new float[PowerCount];
        float _rageEnds;
        TitanController _titan;
        float _roarEnds;
        float _speedBoon = 1f;
        float _bleedFlash;

        public bool Raging { get; private set; }
        public bool Roaring => Time.time < _roarEnds;
        public bool Has(GiantPower power) => _owned[(int)power];
        public float CooldownLeft(GiantPower power) => Mathf.Max(0f, _readyAt[(int)power] - Time.time);
        public bool Ready(GiantPower power) => Has(power) && CooldownLeft(power) <= 0f;
        void StartCooldown(GiantPower power) => _readyAt[(int)power] = Time.time + Cooldowns[(int)power];

        public bool HasAll
        {
            get
            {
                foreach (bool owned in _owned)
                {
                    if (!owned)
                        return false;
                }

                return true;
            }
        }

        void Awake()
        {
            Instance = this;
            _titan = GetComponent<TitanController>();
        }

        void OnEnable()
        {
            _titan.Damaged += OnDamaged;
        }

        void OnDisable()
        {
            _titan.Damaged -= OnDamaged;
            if (Raging)
                GameAudio.RageLoop(false, transform);
        }

        void OnDestroy()
        {
            if (Instance == this)
                Instance = null;
        }

        public void Grant(GiantPower power)
        {
            _owned[(int)power] = true;
        }

        // ---------- Boons from the queen ----------

        public void StoneSkin() => _titan.DamageTaken *= 0.75f;

        public void BigHands()
        {
            foreach (TitanHand hand in new[] { _titan.leftHand, _titan.rightHand })
            {
                if (hand == null)
                    continue;
                hand.smashRadius *= 1.3f;
                hand.grabRadius *= 1.2f;
                hand.clapRadius *= 1.3f;
            }
        }

        public void LongLegs() => _speedBoon *= 1.15f;

        // ---------- Frame ----------

        void Update()
        {
            if (_titan.Puppet)
                return;

            _titan.SpeedMultiplier = _speedBoon * (Raging ? 2.1f : 1f);
            _titan.Trample = Raging;
            if (Raging && (!_titan.IsAlive || GameMode.InMenu || Time.time >= _rageEnds))
                SetRage(false);

            UpdateScreen();

            if (!PlayerHasControl)
                return;

            Keyboard keys = Keyboard.current;
            if (keys == null)
                return;

            // Werewolves first: their letters are not used by anything else.
            for (int i = Werewolf.Latched.Count - 1; i >= 0; i--)
            {
                Werewolf wolf = Werewolf.Latched[i];
                if (wolf != null && keys[wolf.Key].wasPressedThisFrame)
                    wolf.Press();
            }

            if (_titan.IsStunned)
                return;
            if (keys.vKey.wasPressedThisFrame)
                Roar();
            if (keys.tKey.wasPressedThisFrame)
                SetRage(!Raging);
            if (keys.spaceKey.wasPressedThisFrame)
                Leap();
            if (keys.bKey.wasPressedThisFrame)
                ThrowBoulder(AimPoint());
        }

        bool PlayerHasControl =>
            !GameMode.InMenu && !GameMode.TitanIsBot && _titan.IsAlive && !GiantCards.Open
            && Cursor.lockState == CursorLockMode.Locked;

        // ---------- Powers (the bot calls these too) ----------

        public bool Roar()
        {
            if (!Ready(GiantPower.Roar) || Roaring || !_titan.IsAlive || _titan.Airborne)
                return false;
            _roarEnds = Time.time + RoarFX.Length;
            StartCooldown(GiantPower.Roar);
            NetGame.Instance?.HostRoar(transform.position);
            // Only the person playing the titan gets the camera move; the bot's roar is watched from the mage's seat.
            bool localView = !GameMode.TitanIsBot && !GameMode.IsMage;
            RoarFX.Play(_titan, localView, Scream);
            return true;
        }

        /// <summary>The top of the roar, when the sound comes out and everything near him flinches.</summary>
        void Scream()
        {
            if (_titan == null || !_titan.IsAlive)
                return;
            Vector3 at = transform.position;
            GameAudio.Roar(at + Vector3.up * 7f);
            if (_titan.battleCamera != null)
                _titan.battleCamera.Shake(0.2f);

            Werewolf.ShakeOffAll(true);
            foreach (Enemy e in FindObjectsByType<Enemy>())
            {
                if (!e.IsAlive || e.Remote || e.peaceful)
                    continue;
                Vector3 d = e.BodyPosition - at;
                d.y = 0f;
                if (d.magnitude <= roarRadius)
                    e.Frighten(roarFear);
            }

            NetGame.Instance?.KnockMageFrom(at, 16f, 12f);
            EarthGolem.RoaredAt(at);
            CombatEvents.RaiseRoared();
        }

        public void SetRage(bool on)
        {
            if (on && (!Ready(GiantPower.Rage) || !_titan.IsAlive))
                return;
            if (on == Raging)
                return;
            Raging = on;
            if (on)
                _rageEnds = Time.time + RageSeconds;
            else
                StartCooldown(GiantPower.Rage);
            GameAudio.RageLoop(on, transform);
            NetGame.Instance?.HostRage(on);
        }

        public bool Leap()
        {
            if (!Ready(GiantPower.Jump) || _titan.Airborne || !_titan.IsAlive || _titan.Cinematic)
                return false;
            StartCooldown(GiantPower.Jump);
            Werewolf.ShakeOffAll(false);
            Vector3 target = transform.position + transform.forward * (Raging ? leapDistance * 1.3f : leapDistance);
            _titan.Leap(target, leapSeconds, leapHeight, Landed);
            return true;
        }

        void Landed(Vector3 at)
        {
            int kills = 0;
            foreach (Enemy e in FindObjectsByType<Enemy>())
            {
                if (!e.IsAlive || e.Remote || e.IsHeld)
                    continue;
                Vector3 d = e.BodyPosition - at;
                d.y = 0f;
                float dist = d.magnitude;
                if (dist <= leapKillRadius)
                {
                    e.Smash(at, 26f, leapKillRadius, 1.5f);
                    kills++;
                }
                else if (dist <= leapKnockRadius)
                {
                    e.Knock(at, 14f, leapKnockRadius + 3f, 1.3f, 1.8f);
                }
            }

            NetGame.Instance?.KnockMageFrom(at, 10f, 16f);
            EarthGolem.BonkNear(at, leapKnockRadius);
            CombatEvents.RaiseLeapt(kills);
        }

        public bool ThrowBoulder(Vector3 target)
        {
            if (!Ready(GiantPower.Boulder) || !_titan.IsAlive || _titan.Airborne || _titan.Cinematic)
                return false;
            StartCooldown(GiantPower.Boulder);
            TitanHand hand = _titan.ActiveHand;
            Vector3 from = hand != null ? hand.transform.position + Vector3.up * 1.2f : transform.position + Vector3.up * 6f + transform.forward * 2f;
            // Never into the titan's own feet.
            Vector3 flat = target - transform.position;
            flat.y = 0f;
            if (flat.magnitude < 6f)
                target = transform.position + transform.forward * 6f;
            Vector3 velocity = Boulder.ThrowVelocity(from, target);
            Boulder.Launch(from, velocity, true);
            NetGame.Instance?.HostBoulder(from, velocity);
            if (_titan.battleCamera != null)
                _titan.battleCamera.Shake(0.12f);
            CombatEvents.RaiseBoulderThrown();
            return true;
        }

        /// <summary>The ground under the crosshair, or a long way off if it points at the sky.</summary>
        Vector3 AimPoint()
        {
            Camera cam = Camera.main;
            if (cam == null)
                return transform.position + transform.forward * 30f;
            Ray ray = cam.ViewportPointToRay(new Vector3(0.5f, 0.5f, 0f));
            RaycastHit[] hits = Physics.RaycastAll(ray, 160f, ~0, QueryTriggerInteraction.Ignore);
            float best = float.MaxValue;
            Vector3 point = ray.origin + ray.direction * 70f;
            foreach (RaycastHit hit in hits)
            {
                if (hit.distance >= best || hit.collider.transform.IsChildOf(transform) || hit.collider.GetComponent<Boulder>() != null)
                    continue;
                best = hit.distance;
                point = hit.point;
            }

            if (best == float.MaxValue)
                point.y = 0f;
            return point;
        }

        /// <summary>Gives back a share of the titan's full health and says so on screen.</summary>
        public void HealPercent(float share, string why)
        {
            if (_titan == null || !_titan.IsAlive || share <= 0f)
                return;
            float amount = _titan.maxHealth * share;
            float before = _titan.Health;
            _titan.Heal(amount);
            int gained = Mathf.RoundToInt(_titan.Health - before);
            if (gained <= 0)
                return;
            _healLine = "+" + gained + " HEALTH" + (string.IsNullOrEmpty(why) ? "" : "  <size=26>" + why + "</size>");
            _healUntil = Time.unscaledTime + 2.2f;
        }

        string _healLine;
        float _healUntil;

        void OnDamaged(float amount)
        {
            if (Werewolf.Latched.Count > 0)
                _bleedFlash = 1f;
        }

        // ---------- Screen ----------

        Canvas _canvas;
        Image _glare;
        Image _red;
        Image _bleed;
        TMP_Text _bar;
        TMP_Text _wolves;
        TMP_Text _heal;
        readonly StringBuilder _text = new StringBuilder();

        bool ShowsScreen => !GameMode.InMenu && !GameMode.IsMage;

        void UpdateScreen()
        {
            if (!ShowsScreen)
            {
                if (_canvas != null)
                    _canvas.gameObject.SetActive(false);
                return;
            }

            if (_canvas == null)
                BuildScreen();
            _canvas.gameObject.SetActive(true);

            float dt = Time.unscaledDeltaTime;
            _glare.color = new Color(0.92f, 0.95f, 1f, _titan.Blindness);
            float redTarget = Raging ? 0.26f + Mathf.Sin(Time.time * 3f) * 0.03f : 0f;
            Color red = _red.color;
            red.a = Mathf.MoveTowards(red.a, redTarget, dt * 0.8f);
            _red.color = red;
            _bleedFlash = Mathf.MoveTowards(_bleedFlash, Werewolf.Latched.Count > 0 ? 0.35f : 0f, dt * 1.5f);
            _bleed.color = new Color(0.55f, 0f, 0f, _bleedFlash * (0.8f + 0.2f * Mathf.Sin(Time.time * 9f)));

            _text.Clear();
            for (int i = 0; i < PowerCount; i++)
            {
                if (!_owned[i])
                    continue;
                if (_text.Length > 0)
                    _text.Append("     ");
                bool lit = i == (int)GiantPower.Rage && Raging;
                float wait = CooldownLeft((GiantPower)i);
                if (lit)
                {
                    _text.Append("<color=#FF5A3C>[").Append(PowerKeys[i]).Append("] ").Append(PowerNames[i])
                        .Append(' ').Append(Mathf.CeilToInt(_rageEnds - Time.time)).Append("</color>");
                }
                else if (wait > 0f)
                {
                    _text.Append("<color=#8A8178>[").Append(PowerKeys[i]).Append("] ").Append(PowerNames[i])
                        .Append(' ').Append(Mathf.CeilToInt(wait)).Append("s</color>");
                }
                else
                {
                    _text.Append("<color=#FAC24C>[").Append(PowerKeys[i]).Append("]</color> ").Append(PowerNames[i]);
                }
            }

            _bar.text = _text.ToString();

            _text.Clear();
            if (Werewolf.Latched.Count > 0)
            {
                _text.Append("<size=40>WEREWOLF ON YOU!  SHAKE IT OFF</size>\n");
                foreach (Werewolf wolf in Werewolf.Latched)
                {
                    if (wolf == null)
                        continue;
                    _text.Append("PRESS <color=#FFFFFF>[").Append(wolf.Letter).Append("]</color> <size=36>x").Append(wolf.PressesLeft).Append("</size>     ");
                }
            }

            _wolves.text = _text.ToString();

            float healLeft = _healUntil - Time.unscaledTime;
            _heal.gameObject.SetActive(healLeft > 0f);
            if (healLeft > 0f)
            {
                _heal.text = _healLine;
                _heal.alpha = Mathf.Clamp01(healLeft / 0.6f);
                _heal.rectTransform.anchoredPosition = new Vector2(0f, 120f + (2.2f - healLeft) * 18f);
            }
            float pulse = 1f + 0.06f * Mathf.Sin(Time.unscaledTime * 12f);
            _wolves.rectTransform.localScale = Vector3.one * pulse;
        }

        void BuildScreen()
        {
            _canvas = UiKit.Canvas("TitanPowersCanvas", 15);
            Transform root = _canvas.transform;

            _red = UiKit.Panel(UiKit.Fill(root, "Rage"), new Color(0.75f, 0.02f, 0f, 0f), false);
            _red.sprite = UiKit.Vignette;
            _bleed = UiKit.Panel(UiKit.Fill(root, "Bleed"), new Color(0.55f, 0f, 0f, 0f), false);
            _bleed.sprite = UiKit.Vignette;
            _glare = UiKit.Panel(UiKit.Fill(root, "Glare"), new Color(1f, 1f, 1f, 0f), false);
            foreach (Image image in new[] { _red, _bleed, _glare })
                image.raycastTarget = false;

            RectTransform bar = UiKit.Rect(root, "Powers", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 150f), new Vector2(1400f, 50f));
            _bar = UiKit.Label(bar, "", 30f, UiKit.Parchment, TextAlignmentOptions.Center, true);

            RectTransform wolves = UiKit.Rect(root, "Wolves", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -250f), new Vector2(1500f, 180f));
            _wolves = UiKit.Label(wolves, "", 64f, UiKit.Blood, TextAlignmentOptions.Center, true);

            RectTransform heal = UiKit.Rect(root, "Heal", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 120f), new Vector2(1000f, 70f));
            _heal = UiKit.Label(heal, "", 48f, new Color(0.5f, 1f, 0.55f), TextAlignmentOptions.Center, true);
            _heal.gameObject.SetActive(false);
        }
    }
}
