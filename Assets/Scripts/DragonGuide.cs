using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.AI;
using UnityEngine.InputSystem;
using UnityEngine.UI;

namespace Titanica
{
    /// <summary>
    /// Pip, the little pixel dragon in the corner. Walks the player through the controls on the first run,
    /// then heckles. P skips the tutorial and starts the waves; after that P mutes and unmutes Pip.
    /// Every timer here runs on unscaled time so Pip still talks over the game-over freeze.
    /// </summary>
    public class DragonGuide : MonoBehaviour
    {
        public TitanController titan;
        public WaveManager waves;
        [Tooltip("Spawned as harmless practice targets if the field has nothing left to grab during the tutorial.")]
        public Enemy practicePrefab;

        [Header("Look")]
        public RectTransform dragonRoot;
        public Image dragonImage;
        [Tooltip("Eight frames, index = wingDown * 4 + blink * 2 + mouthOpen.")]
        public Sprite[] frames;
        public RectTransform bubbleRoot;
        public CanvasGroup bubbleGroup;
        public TMP_Text lineText;
        public TMP_Text hintText;

        [Header("Voice")]
        public float charactersPerSecond = 46f;

        static bool _tutorialSeen;

        bool _tutorial;
        bool _muted;
        Coroutine _tutorialRoutine;
        Coroutine _typing;
        bool _isTyping;
        float _hideAt = float.MaxValue;
        float _nextQuip;
        Vector2 _dragonHome;
        float _blinkUntil;
        float _nextBlink;
        bool _warnedLow;

        float _moved;
        Vector3 _lastTitanPos;
        int _slams;
        int _swaps;
        int _grabs;
        int _finishes;
        int _flicks;
        int _claps;
        readonly Dictionary<Enemy, HashSet<Enemy>> _bowling = new Dictionary<Enemy, HashSet<Enemy>>();

        static readonly string[] CrushGoo =
        {
            "SQUISH! Purple everywhere.",
            "Ew. EW. Do it again.",
            "Popped like a grape!",
            "That's going to stain."
        };

        static readonly string[] CrushBones =
        {
            "Bones! Bones everywhere!",
            "Crunchy. Very crunchy.",
            "Calcium explosion!",
            "Somebody call a skeleton doctor."
        };

        static readonly string[] Throws =
        {
            "Nice throw for a chump!",
            "YEET!",
            "Look at that one fly!",
            "Into orbit you go!",
            "Nice throw for a chump! I mean that warmly."
        };

        static readonly string[] Flicks =
        {
            "Flicked into next week!",
            "Flick! Rude. I love it.",
            "Bye-bye, tiny person!"
        };

        static readonly string[] Pokes =
        {
            "Boop!",
            "Poke! Rude. Do it again.",
            "Hey you. Yes you. *poke*"
        };

        static readonly string[] Spins =
        {
            "HAMMER THROW! Olympic gold!",
            "Round and round and... gone.",
            "Wheeeee! Bye!"
        };

        static readonly string[] Claps =
        {
            "CLAP! {0} squished. Applause!",
            "A round of applause for {0} pancakes!",
            "Clap clap! That's {0} fewer chumps."
        };

        static readonly string[] BigSlams =
        {
            "{0} in one slap!",
            "Pancakes! {0} of them!",
            "{0} flattened. Chef's kiss."
        };

        static readonly string[] WaveLines =
        {
            "Wave {0}! More chumps incoming.",
            "Here comes wave {0}. Try not to die.",
            "Wave {0}. They never learn, do they?"
        };

        void Awake()
        {
            if (dragonRoot != null)
                _dragonHome = dragonRoot.anchoredPosition;
            if (bubbleGroup != null)
                bubbleGroup.alpha = 0f;
            _nextBlink = Time.unscaledTime + 2f;
        }

        void OnEnable()
        {
            CombatEvents.Slammed += OnSlammed;
            CombatEvents.HandSwapped += OnSwapped;
            CombatEvents.Grabbed += OnGrabbed;
            CombatEvents.Crushed += OnCrushed;
            CombatEvents.Thrown += OnThrown;
            CombatEvents.Flicked += OnFlicked;
            CombatEvents.Poked += OnPoked;
            CombatEvents.SpinThrown += OnSpinThrown;
            CombatEvents.Clapped += OnClapped;
            CombatEvents.JuggleHit += OnJuggleHit;
            CombatEvents.JuggleDropped += OnJuggleDropped;
            CombatEvents.Bowled += OnBowled;
            if (waves != null)
                waves.WaveAnnounced += OnWave;
            if (titan != null)
            {
                titan.Damaged += OnDamaged;
                titan.Died += OnDied;
            }
        }

        void OnDisable()
        {
            CombatEvents.Slammed -= OnSlammed;
            CombatEvents.HandSwapped -= OnSwapped;
            CombatEvents.Grabbed -= OnGrabbed;
            CombatEvents.Crushed -= OnCrushed;
            CombatEvents.Thrown -= OnThrown;
            CombatEvents.Flicked -= OnFlicked;
            CombatEvents.Poked -= OnPoked;
            CombatEvents.SpinThrown -= OnSpinThrown;
            CombatEvents.Clapped -= OnClapped;
            CombatEvents.JuggleHit -= OnJuggleHit;
            CombatEvents.JuggleDropped -= OnJuggleDropped;
            CombatEvents.Bowled -= OnBowled;
            if (waves != null)
                waves.WaveAnnounced -= OnWave;
            if (titan != null)
            {
                titan.Damaged -= OnDamaged;
                titan.Died -= OnDied;
            }
        }

        IEnumerator Start()
        {
            // The menu picks the game first. Pip only teaches the solo one.
            if (dragonRoot != null)
                dragonRoot.gameObject.SetActive(!GameMode.InMenu);
            while (GameMode.InMenu)
                yield return null;
            if (GameMode.Versus)
            {
                if (dragonRoot != null)
                    dragonRoot.gameObject.SetActive(false);
                if (bubbleRoot != null)
                    bubbleRoot.gameObject.SetActive(false);
                if (hintText != null)
                    hintText.gameObject.SetActive(false);
                enabled = false;
                yield break;
            }

            if (dragonRoot != null)
                dragonRoot.gameObject.SetActive(true);
            if (titan != null)
                _lastTitanPos = titan.transform.position;

            if (_tutorialSeen)
            {
                // A restart in the same session skips the lesson.
                SetHint();
                Say("Round two! Go squish 'em, big feet.", 3f);
                waves?.Begin();
                yield break;
            }

            _tutorial = true;
            SetHint();
            _tutorialRoutine = StartCoroutine(Tutorial());
        }

        // ---------- Tutorial ----------

        IEnumerator Tutorial()
        {
            yield return SayAndWait("Oi, big feet! I'm Pip, your personal dragon. Press P any time and I'll pipe down.", 4.5f);
            yield return Step("WASD to stomp around. Mouse to look. Go on, stretch those enormous legs.", () => _moved > 14f);
            yield return Praise("Majestic. Like a building that walks.");
            yield return Step("Left click or R slams your hand down. Squish the grass. Or a chicken. I won't tell.", () => _slams > 0);
            yield return Praise("BOOM! Nice.");
            yield return Step("Right click or E swaps hands. Ambidextrous AND enormous.", () => _swaps > 0);
            yield return Praise("Smooth.");

            EnsurePractice();
            yield return Step("See those critters? Walk up until your hand is over one, then press G to grab it.", () => _grabs > 0);
            yield return Step("Got one! Now pick: G to CRUSH it. E to THROW it. R to JUGGLE it. Q to SPIN it round your head!", () => _finishes > 0);
            yield return Praise("Beautiful. Disgusting, but beautiful.");

            EnsurePractice();
            yield return Step("F loads up your middle finger and FLICKS whatever is under your hand. Flick something!", () => _flicks > 0);
            EnsurePractice();
            yield return Step("Last one: C claps both hands together. Clap something flat! (Q on its own gives them a poke.)", () => _claps > 0);
            yield return SayAndWait("You're a natural. Sort of. The castle gates are opening... HERE THEY COME!", 3.5f);
            FinishTutorial();
        }

        IEnumerator Step(string line, Func<bool> done)
        {
            Say(line, -1f);
            while (!done())
            {
                if (_grabs > 0 || _finishes > 0)
                    EnsurePracticeQuietly();
                yield return null;
            }
        }

        IEnumerator Praise(string line)
        {
            Say(line, 1.4f);
            yield return WaitTyped(1.1f);
        }

        IEnumerator SayAndWait(string line, float hold)
        {
            Say(line, hold);
            yield return WaitTyped(hold);
        }

        IEnumerator WaitTyped(float hold)
        {
            while (_isTyping)
                yield return null;
            float until = Time.unscaledTime + hold;
            while (Time.unscaledTime < until)
                yield return null;
        }

        void FinishTutorial()
        {
            _tutorial = false;
            _tutorialSeen = true;
            SetHint();
            waves?.Begin();
        }

        void SkipTutorial()
        {
            if (_tutorialRoutine != null)
                StopCoroutine(_tutorialRoutine);
            _tutorialRoutine = null;
            FinishTutorial();
            Say("Fine, FINE. Piping down. Go smash stuff.", 2.5f);
            _nextQuip = Time.unscaledTime + 6f;
        }

        float _lastPracticeCheck;

        void EnsurePracticeQuietly()
        {
            if (Time.unscaledTime - _lastPracticeCheck < 2f)
                return;
            _lastPracticeCheck = Time.unscaledTime;
            EnsurePractice();
        }

        /// <summary>The tutorial needs something to grab. If the herd is gone, put a few harmless dummies in front of the titan.</summary>
        void EnsurePractice()
        {
            if (titan == null || practicePrefab == null)
                return;

            int nearby = 0;
            foreach (Enemy e in FindObjectsByType<Enemy>())
            {
                if (e.IsAlive && !e.IsHeld && Vector3.Distance(e.BodyPosition, titan.transform.position) < 45f)
                    nearby++;
            }

            for (int i = nearby; i < 3; i++)
            {
                Vector3 forward = titan.transform.forward;
                Vector3 right = titan.transform.right;
                Vector3 spot = titan.transform.position + forward * UnityEngine.Random.Range(13f, 17f) + right * UnityEngine.Random.Range(-4f, 4f);
                if (NavMesh.SamplePosition(spot, out var hit, 6f, NavMesh.AllAreas))
                    spot = hit.position;
                Enemy dummy = Instantiate(practicePrefab, spot, Quaternion.LookRotation(-forward));
                dummy.peaceful = true;
                dummy.damage = 0f;
                dummy.name = "PracticeDummy";
            }
        }

        // ---------- Reactions ----------

        void OnSlammed(int kills)
        {
            _slams++;
            if (kills >= 3)
                Quip(BigSlams, kills);
        }

        void OnSwapped() => _swaps++;
        void OnGrabbed(Enemy e) => _grabs++;

        void OnCrushed(Enemy e)
        {
            _finishes++;
            Quip(e != null && e.gore == Enemy.GoreKind.Bones ? CrushBones : CrushGoo);
        }

        void OnThrown(Enemy e)
        {
            _finishes++;
            Quip(Throws);
        }

        void OnFlicked(Enemy e)
        {
            _flicks++;
            Quip(Flicks);
        }

        void OnPoked(Enemy e) => Quip(Pokes);

        void OnSpinThrown(Enemy e)
        {
            _finishes++;
            Quip(Spins);
        }

        void OnClapped(int kills)
        {
            _claps++;
            if (kills >= 1)
                Quip(Claps, kills, true);
        }

        void OnJuggleHit(int count)
        {
            if (count == 3 || count == 5 || count == 8 || count == 12)
                Quip(new[] { "Juggle x{0}! Join the circus!", "x{0}! Keep it up! Literally!", "{0} juggles! Is this a talent show?" }, count, true);
        }

        void OnJuggleDropped(int count)
        {
            _finishes++;
            if (count >= 2)
                Quip(new[] { "{0} juggles and a splat. Ten out of ten.", "A {0}-hit combo! I'm telling my mum." }, count, true);
        }

        void OnBowled(Enemy projectile, Enemy hit)
        {
            if (projectile == null)
                return;
            if (!_bowling.TryGetValue(projectile, out var victims))
            {
                if (_bowling.Count > 16)
                    _bowling.Clear();
                victims = new HashSet<Enemy>();
                _bowling[projectile] = victims;
            }

            if (victims.Add(hit) && victims.Count == 2)
                Quip(new[] { "STRIKE! Bowling with bodies!", "Two for one! I love efficiency.", "Human bowling! New sport!" }, 0, true);
        }

        void OnWave(int number, string phrase)
        {
            _warnedLow = false;
            if (number > 1)
                Quip(WaveLines, number, true);
        }

        void OnDamaged(float amount)
        {
            if (titan == null || _warnedLow || titan.Health01 > 0.3f || !titan.IsAlive)
                return;
            _warnedLow = true;
            Quip(new[] { "You're looking crunchy. Maybe smash back?", "Uh, your health is doing the red thing." }, 0, true);
        }

        void OnDied()
        {
            if (!_muted)
                Say("Well. That was embarrassing. Click Rise Again, I believe in you.", -1f);
        }

        void Quip(string[] pool, int number = 0, bool important = false)
        {
            if (_muted || _tutorial || pool == null || pool.Length == 0)
                return;
            if (Time.unscaledTime < _nextQuip && !important)
                return;
            string line = string.Format(pool[UnityEngine.Random.Range(0, pool.Length)], number);
            Say(line, 2.6f);
            _nextQuip = Time.unscaledTime + 4f;
        }

        // ---------- Speech ----------

        /// <summary>Show a line in the bubble. hold below zero keeps it up until the next line.</summary>
        public void Say(string line, float hold)
        {
            if (lineText == null)
                return;
            if (_typing != null)
                StopCoroutine(_typing);
            _typing = StartCoroutine(Type(line, hold));
        }

        IEnumerator Type(string line, float hold)
        {
            _isTyping = true;
            _hideAt = float.MaxValue;
            lineText.text = line;
            lineText.maxVisibleCharacters = 0;
            if (bubbleGroup != null)
                bubbleGroup.alpha = 1f;
            if (bubbleRoot != null)
                StartCoroutine(Pop(bubbleRoot, 0.85f));
            if (dragonRoot != null)
                StartCoroutine(Pop(dragonRoot, 1.12f));

            float shown = 0f;
            while (shown < line.Length)
            {
                shown += Time.unscaledDeltaTime * charactersPerSecond;
                lineText.maxVisibleCharacters = Mathf.Min(line.Length, Mathf.FloorToInt(shown));
                yield return null;
            }

            lineText.maxVisibleCharacters = line.Length;
            _isTyping = false;
            _hideAt = hold < 0f ? float.MaxValue : Time.unscaledTime + hold;
            _typing = null;
        }

        IEnumerator Pop(RectTransform target, float from)
        {
            float t = 0f;
            while (t < 0.14f)
            {
                t += Time.unscaledDeltaTime;
                float k = Mathf.Clamp01(t / 0.14f);
                target.localScale = Vector3.one * Mathf.Lerp(from, 1f, 1f - (1f - k) * (1f - k));
                yield return null;
            }

            target.localScale = Vector3.one;
        }

        void SetHint()
        {
            if (hintText == null)
                return;
            hintText.text = _tutorial ? "P  skip tutorial" : _muted ? "P  let Pip talk" : "P  pipe down";
        }

        // ---------- Frame ----------

        void Update()
        {
            if (GameMode.InMenu)
                return;
            var keys = Keyboard.current;
            if (keys != null && keys.pKey.wasPressedThisFrame)
            {
                if (_tutorial)
                {
                    SkipTutorial();
                }
                else
                {
                    _muted = !_muted;
                    if (_muted)
                    {
                        Say("Fine. Zipping it. Press P if you miss me.", 1.8f);
                    }
                    else
                    {
                        Say("I'M BACK. Did you miss me?", 2f);
                    }
                }

                SetHint();
            }

            if (titan != null)
            {
                Vector3 p = titan.transform.position;
                _moved += new Vector2(p.x - _lastTitanPos.x, p.z - _lastTitanPos.z).magnitude;
                _lastTitanPos = p;
            }

            if (bubbleGroup != null && Time.unscaledTime > _hideAt)
                bubbleGroup.alpha = Mathf.MoveTowards(bubbleGroup.alpha, 0f, Time.unscaledDeltaTime * 4f);

            Animate();
        }

        void Animate()
        {
            float t = Time.unscaledTime;
            if (dragonRoot != null)
                dragonRoot.anchoredPosition = _dragonHome + new Vector2(0f, Mathf.Sin(t * 2.3f) * 7f);

            if (t > _nextBlink)
            {
                _blinkUntil = t + 0.13f;
                _nextBlink = t + UnityEngine.Random.Range(2.2f, 4.8f);
            }

            if (dragonImage == null || frames == null || frames.Length < 8)
                return;

            int wing = Mathf.FloorToInt(t / (_isTyping ? 0.11f : 0.18f)) % 2;
            int blink = t < _blinkUntil ? 1 : 0;
            int mouth = _isTyping && Mathf.FloorToInt(t / 0.08f) % 2 == 0 ? 1 : 0;
            Sprite frame = frames[wing * 4 + blink * 2 + mouth];
            if (dragonImage.sprite != frame)
                dragonImage.sprite = frame;

            Color c = dragonImage.color;
            c.a = Mathf.MoveTowards(c.a, _muted ? 0.4f : 1f, Time.unscaledDeltaTime * 3f);
            dragonImage.color = c;
        }
    }
}
