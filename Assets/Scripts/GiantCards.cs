using System;
using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Titanica
{
    public enum CardFace
    {
        King,
        Queen,
        Jack
    }

    /// <summary>What a goblin card turned out to be.</summary>
    public struct CardDraw
    {
        public CardFace Face;
        public bool HasPower;
        public GiantPower Power;
        /// <summary>-1 for none. 0 Stone Skin, 1 Big Hands, 2 Second Wind, 3 Long Legs.</summary>
        public int Boon;
        /// <summary>-1 for none. 0 Goblin Horde, 1 Werewolf Night.</summary>
        public int Curse;

        public bool Bad => Curse >= 0;

        public string Title
        {
            get
            {
                if (Curse >= 0)
                    return GiantCards.CurseNames[Curse];
                if (HasPower && Boon >= 0)
                    return "JACKPOT!  " + TitanPowers.PowerNames[(int)Power] + " + " + GiantCards.BoonNames[Boon];
                if (HasPower)
                    return TitanPowers.PowerNames[(int)Power];
                return Boon >= 0 ? GiantCards.BoonNames[Boon] : "";
            }
        }

        public string Blurb
        {
            get
            {
                if (Curse >= 0)
                    return GiantCards.CurseBlurbs[Curse];
                string power = HasPower ? TitanPowers.PowerBlurbs[(int)Power] : "";
                string boon = Boon >= 0 ? GiantCards.BoonBlurbs[Boon] : "";
                return power.Length > 0 && boon.Length > 0 ? power + "\n" + boon : power + boon;
            }
        }
    }

    /// <summary>
    /// Every round the goblin court deals the titan three cards face down: a king, a queen and a jack, shuffled.
    /// Kings grant a new power. Queens grant a blessing. Jacks are tricksters: usually a curse on the next round
    /// (five times the enemies, or a werewolf pack), now and then a jackpot.
    /// The titan picks one blind. All three turn over so it can see what it missed.
    /// </summary>
    public class GiantCards : MonoBehaviour
    {
        public static readonly string[] BoonNames = { "STONE SKIN", "BIG HANDS", "SECOND WIND", "LONG LEGS" };
        public static readonly string[] BoonBlurbs =
        {
            "Take 25% less damage.",
            "Slams and claps hit 30% wider.",
            "Heal 35 health right now.",
            "Walk 15% faster."
        };
        public static readonly string[] CurseNames = { "GOBLIN HORDE", "WEREWOLF NIGHT" };
        public static readonly string[] CurseBlurbs =
        {
            "Unlucky! FIVE TIMES the enemies next round.",
            "Unlucky! A werewolf pack joins the next round."
        };
        static readonly string[] FaceNames = { "GOBLIN KING", "GOBLIN QUEEN", "GOBLIN JACK" };
        static readonly string[] FaceLetters = { "K", "Q", "J" };

        /// <summary>A card screen is up. The titan's hands and feet wait.</summary>
        public static bool Open { get; private set; }

        /// <summary>Share of full health every card gives back, on top of what it says.</summary>
        public const float CardHeal = 0.1f;

        /// <summary>Host side: the next round brings this many times the enemies (Goblin Horde).</summary>
        public static int PendingMultiplier { get; private set; } = 1;
        /// <summary>Host side: extra werewolves for the next round (Werewolf Night).</summary>
        public static int PendingWolves { get; private set; }

        /// <summary>Raised on the machine that drew, once the card is applied.</summary>
        public static event Action<CardDraw> Drawn;

        static GiantCards _instance;

        /// <summary>Takes the pending curses for the round that is starting.</summary>
        public static void ConsumeCurses(out int multiplier, out int wolves)
        {
            multiplier = PendingMultiplier;
            wolves = PendingWolves;
            PendingMultiplier = 1;
            PendingWolves = 0;
        }

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            Open = false;
            PendingMultiplier = 1;
            PendingWolves = 0;
            Drawn = null;
            _instance = null;
        }

        // ---------- Drawing ----------

        static CardDraw DrawCard(CardFace face)
        {
            var draw = new CardDraw { Face = face, Boon = -1, Curse = -1 };
            TitanPowers powers = TitanPowers.Instance;
            switch (face)
            {
                case CardFace.King:
                    if (!TryNewPower(powers, ref draw))
                        draw.Boon = UnityEngine.Random.Range(0, BoonNames.Length);
                    break;
                case CardFace.Queen:
                    draw.Boon = UnityEngine.Random.Range(0, BoonNames.Length);
                    break;
                case CardFace.Jack:
                    if (UnityEngine.Random.value < 0.65f)
                    {
                        draw.Curse = UnityEngine.Random.Range(0, CurseNames.Length);
                    }
                    else
                    {
                        TryNewPower(powers, ref draw);
                        draw.Boon = UnityEngine.Random.Range(0, BoonNames.Length);
                    }
                    break;
            }

            return draw;
        }

        static bool TryNewPower(TitanPowers powers, ref CardDraw draw)
        {
            var missing = new List<int>();
            for (int i = 0; i < TitanPowers.PowerCount; i++)
            {
                if (powers == null || !powers.Has((GiantPower)i))
                    missing.Add(i);
            }

            if (missing.Count == 0)
                return false;
            draw.HasPower = true;
            draw.Power = (GiantPower)missing[UnityEngine.Random.Range(0, missing.Count)];
            return true;
        }

        static void Apply(CardDraw draw)
        {
            TitanPowers powers = TitanPowers.Instance;
            TitanController titan = TitanController.Instance;
            // Every card heals a little, even the jack's curses.
            powers?.HealPercent(CardHeal, "GOBLIN GIFT");
            if (draw.HasPower && powers != null)
                powers.Grant(draw.Power);
            switch (draw.Boon)
            {
                case 0:
                    powers?.StoneSkin();
                    break;
                case 1:
                    powers?.BigHands();
                    break;
                case 2:
                    titan?.Heal(35f);
                    break;
                case 3:
                    powers?.LongLegs();
                    break;
            }

            switch (draw.Curse)
            {
                case 0:
                    PendingMultiplier = 5;
                    break;
                case 1:
                    PendingWolves += 4;
                    break;
            }

            Drawn?.Invoke(draw);
        }

        static CardDraw[] Deal3()
        {
            var faces = new List<CardFace> { CardFace.King, CardFace.Queen, CardFace.Jack };
            var hand = new CardDraw[3];
            for (int i = 0; i < 3; i++)
            {
                int pick = UnityEngine.Random.Range(0, faces.Count);
                hand[i] = DrawCard(faces[pick]);
                faces.RemoveAt(pick);
            }

            return hand;
        }

        /// <summary>The practice bot picks one at random, no screen.</summary>
        public static CardDraw AutoPick()
        {
            CardDraw[] hand = Deal3();
            CardDraw draw = hand[UnityEngine.Random.Range(0, 3)];
            Apply(draw);
            return draw;
        }

        /// <summary>Shows the three cards. pause stops the world while the titan chooses (solo).</summary>
        public static void Deal(bool pause)
        {
            if (Open)
                return;
            if (_instance == null)
                _instance = new GameObject("GiantCards").AddComponent<GiantCards>();
            _instance.Show(Deal3(), pause);
        }

        // ---------- Screen ----------

        Canvas _canvas;
        CanvasGroup _group;
        TMP_Text _title;
        TMP_Text _sub;
        readonly RectTransform[] _cards = new RectTransform[3];
        readonly Image[] _art = new Image[3];
        readonly TMP_Text[] _corner = new TMP_Text[3];
        readonly TMP_Text[] _name = new TMP_Text[3];
        readonly TMP_Text[] _reward = new TMP_Text[3];
        readonly Button[] _buttons = new Button[3];
        CardDraw[] _hand;
        bool _chosen;
        bool _pause;
        float _openedAt;

        static Sprite _back;
        static readonly Sprite[] Faces = new Sprite[3];

        void Show(CardDraw[] hand, bool pause)
        {
            if (_canvas == null)
                Build();
            _hand = hand;
            _chosen = false;
            _pause = pause;
            _openedAt = Time.unscaledTime;
            Open = true;
            _canvas.gameObject.SetActive(true);
            _title.text = "THE GOBLIN COURT DEALS";
            _sub.text = "Pick a card. A king, a queen and a jack… but which is which?";

            for (int i = 0; i < 3; i++)
            {
                _cards[i].localScale = Vector3.one;
                _cards[i].localRotation = Quaternion.identity;
                _art[i].sprite = Back();
                _art[i].color = Color.white;
                _corner[i].text = "?";
                _corner[i].gameObject.SetActive(false);
                _name[i].text = "";
                _reward[i].text = "";
                _buttons[i].interactable = true;
            }

            if (pause)
                Time.timeScale = 0f;
            GameMode.CursorFree = true;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
            StartCoroutine(DealIn());
        }

        IEnumerator DealIn()
        {
            float t = 0f;
            var dealt = new bool[3];
            while (t < 1f)
            {
                t = Mathf.Min(1f, t + Time.unscaledDeltaTime / 0.45f);
                _group.alpha = t;
                for (int i = 0; i < 3; i++)
                {
                    float k = Mathf.Clamp01(t * 1.6f - i * 0.3f);
                    // Each card snaps off the deck with its own flick.
                    if (!dealt[i] && t * 1.6f - i * 0.3f > 0f)
                    {
                        dealt[i] = true;
                        GameAudio.CardDeal();
                    }
                    float ease = 1f - (1f - k) * (1f - k) * (1f - k);
                    _cards[i].anchoredPosition = new Vector2((i - 1) * 380f, Mathf.Lerp(-700f, -20f, ease));
                    _cards[i].localRotation = Quaternion.Euler(0f, 0f, (1 - i) * 4f * ease);
                }

                yield return null;
            }

            StartCoroutine(Fidget());
        }

        /// <summary>
        /// The goblins are restless. While the titan decides, a random card twitches now and then,
        /// sometimes the same one twice. It means nothing; it is there to put doubt in.
        /// </summary>
        IEnumerator Fidget()
        {
            int last = -1;
            while (Open && !_chosen)
            {
                yield return new WaitForSecondsRealtime(UnityEngine.Random.Range(0.55f, 1.5f));
                if (!Open || _chosen)
                    yield break;
                int slot = UnityEngine.Random.Range(0, 3);
                if (slot == last && UnityEngine.Random.value < 0.5f)
                    slot = (slot + 1) % 3;
                last = slot;
                StartCoroutine(Wiggle(slot, UnityEngine.Random.Range(0.7f, 1.3f)));
                if (UnityEngine.Random.value < 0.25f)
                    StartCoroutine(Wiggle((slot + UnityEngine.Random.Range(1, 3)) % 3, UnityEngine.Random.Range(0.4f, 0.8f)));
            }
        }

        IEnumerator Wiggle(int slot, float strength)
        {
            RectTransform card = _cards[slot];
            Vector2 home = new Vector2((slot - 1) * 380f, -20f);
            float tilt = (1 - slot) * 4f;
            GameAudio.CardDeal(0.25f * strength);
            float t = 0f;
            while (t < 1f && !_chosen)
            {
                t = Mathf.Min(1f, t + Time.unscaledDeltaTime / 0.5f);
                float fade = 1f - t;
                float shake = Mathf.Sin(t * 42f) * 7f * strength * fade;
                float hop = Mathf.Sin(t * Mathf.PI) * 14f * strength * fade;
                card.localRotation = Quaternion.Euler(0f, 0f, tilt + shake);
                card.anchoredPosition = home + new Vector2(Mathf.Sin(t * 31f) * 4f * strength * fade, hop);
                yield return null;
            }

            card.localRotation = Quaternion.Euler(0f, 0f, tilt);
            card.anchoredPosition = home;
        }

        void Choose(int slot)
        {
            // A click that was meant for a slam must not pick a card the instant they appear.
            if (_chosen || Time.unscaledTime - _openedAt < 0.6f)
                return;
            _chosen = true;
            foreach (Button b in _buttons)
                b.interactable = false;
            StartCoroutine(Reveal(slot));
        }

        IEnumerator Reveal(int slot)
        {
            Apply(_hand[slot]);
            GameAudio.CardDeal(0.9f);
            GameAudio.CardFlip();
            yield return Flip(slot, true);
            _title.text = _hand[slot].Bad ? "UNLUCKY!" : "THE " + FaceNames[(int)_hand[slot].Face] + " SMILES";
            _title.color = _hand[slot].Bad ? UiKit.Blood : UiKit.Gold;
            _sub.text = "";
            yield return new WaitForSecondsRealtime(0.6f);
            for (int i = 0; i < 3; i++)
            {
                if (i != slot)
                {
                    GameAudio.CardDeal(0.45f);
                    StartCoroutine(Flip(i, false));
                    yield return new WaitForSecondsRealtime(0.12f);
                }
            }

            yield return new WaitForSecondsRealtime(2.6f);
            float t = 1f;
            while (t > 0f)
            {
                t -= Time.unscaledDeltaTime / 0.35f;
                _group.alpha = Mathf.Max(0f, t);
                yield return null;
            }

            Close();
        }

        IEnumerator Flip(int slot, bool chosen)
        {
            RectTransform card = _cards[slot];
            Vector3 big = Vector3.one * (chosen ? 1.12f : 0.92f);
            float t = 0f;
            while (t < 1f)
            {
                t = Mathf.Min(1f, t + Time.unscaledDeltaTime / 0.16f);
                card.localScale = new Vector3(1f - t, 1f, 1f);
                yield return null;
            }

            CardDraw draw = _hand[slot];
            _art[slot].sprite = Face(draw.Face);
            _art[slot].color = chosen ? Color.white : new Color(0.55f, 0.55f, 0.55f);
            _corner[slot].text = FaceLetters[(int)draw.Face];
            _corner[slot].gameObject.SetActive(true);
            _name[slot].text = FaceNames[(int)draw.Face];
            string color = draw.Bad ? "#FF6A50" : "#FAC24C";
            _reward[slot].text = "<color=" + color + "><b>" + draw.Title + "</b></color>\n<size=22>" + draw.Blurb + "</size>"
                                 + "\n<size=22><color=#7CFF8A>+10% HEALTH</color></size>";
            _reward[slot].alpha = chosen ? 1f : 0.55f;

            t = 0f;
            while (t < 1f)
            {
                t = Mathf.Min(1f, t + Time.unscaledDeltaTime / 0.2f);
                float s = Mathf.Lerp(0f, 1f, t);
                card.localScale = new Vector3(s * big.x, Mathf.Lerp(1f, big.y, t), 1f);
                yield return null;
            }
        }

        void Close()
        {
            Open = false;
            _canvas.gameObject.SetActive(false);
            _title.color = UiKit.Parchment;
            if (_pause && !GameMode.InMenu)
                Time.timeScale = 1f;
            GameMode.CursorFree = false;
            TitanController.LockCursor();
        }

        void OnDestroy()
        {
            if (_instance == this)
            {
                _instance = null;
                if (Open && _pause)
                    Time.timeScale = 1f;
                Open = false;
            }
        }

        void Build()
        {
            _canvas = UiKit.Canvas("GiantCardsCanvas", 40);
            _canvas.transform.SetParent(transform, false);
            Transform root = _canvas.transform;
            _group = _canvas.gameObject.AddComponent<CanvasGroup>();

            RectTransform dim = UiKit.Fill(root, "Dim");
            UiKit.Panel(dim, new Color(0.02f, 0.01f, 0.03f, 0.72f), false);

            RectTransform title = UiKit.Rect(root, "Title", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -40f), new Vector2(1600f, 100f));
            _title = UiKit.Label(title, "", 72f, UiKit.Parchment, TextAlignmentOptions.Center, true);
            RectTransform sub = UiKit.Rect(root, "Sub", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -135f), new Vector2(1500f, 50f));
            _sub = UiKit.Label(sub, "", 30f, UiKit.Gold, TextAlignmentOptions.Center);

            for (int i = 0; i < 3; i++)
            {
                int slot = i;
                RectTransform card = UiKit.Rect(root, "Card" + i, new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2((i - 1) * 380f, -20f), new Vector2(300f, 420f));
                Image art = card.gameObject.AddComponent<Image>();
                art.sprite = Back();
                art.preserveAspect = false;
                var button = card.gameObject.AddComponent<Button>();
                button.targetGraphic = art;
                ColorBlock colors = button.colors;
                colors.highlightedColor = new Color(1.12f, 1.08f, 0.95f);
                colors.disabledColor = Color.white;
                colors.colorMultiplier = 1.3f;
                button.colors = colors;
                button.onClick.AddListener(() => Choose(slot));
                card.gameObject.AddComponent<ButtonSquash>();

                RectTransform corner = UiKit.Rect(card, "Corner", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(14f, -8f), new Vector2(70f, 70f));
                _corner[i] = UiKit.Label(corner, "", 54f, new Color(0.35f, 0.08f, 0.06f), TextAlignmentOptions.Center, true);

                RectTransform name = UiKit.Rect(card, "Name", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 14f), new Vector2(280f, 44f));
                _name[i] = UiKit.Label(name, "", 28f, new Color(0.25f, 0.1f, 0.05f), TextAlignmentOptions.Center, true);

                RectTransform reward = UiKit.Rect(card, "Reward", new Vector2(0.5f, 0f), new Vector2(0.5f, 1f), new Vector2(0f, -16f), new Vector2(360f, 180f));
                _reward[i] = UiKit.Label(reward, "", 30f, UiKit.Parchment, TextAlignmentOptions.Top, true);

                _cards[i] = card;
                _art[i] = art;
                _buttons[i] = button;
            }

            _canvas.gameObject.SetActive(false);
        }

        // ---------- Art ----------

        const int W = 200;
        const int H = 280;

        static Sprite Back()
        {
            if (_back != null)
                return _back;
            var px = new Color32[W * H];
            var deep = new Color32(92, 18, 22, 255);
            var dark = new Color32(60, 10, 14, 255);
            var gold = new Color32(230, 180, 80, 255);
            for (int y = 0; y < H; y++)
            {
                for (int x = 0; x < W; x++)
                {
                    // A diamond lattice inside a gold frame.
                    bool lattice = ((x + y) / 14 + (x - y + 1000) / 14) % 2 == 0;
                    px[y * W + x] = lattice ? deep : dark;
                }
            }

            Frame(px, gold, 8);
            Frame(px, new Color32(250, 220, 140, 255), 14, 2);
            Disc(px, W / 2, H / 2, 44, gold);
            Disc(px, W / 2, H / 2, 38, dark);
            // A goblin eye peeking out of the middle.
            Ellipse(px, W / 2, H / 2, 26, 15, new Color32(245, 220, 90, 255));
            Ellipse(px, W / 2, H / 2, 7, 13, new Color32(20, 10, 5, 255));
            _back = ToSprite(px);
            return _back;
        }

        static Sprite Face(CardFace face)
        {
            int f = (int)face;
            if (Faces[f] != null)
                return Faces[f];

            var px = new Color32[W * H];
            var paper = new Color32(244, 230, 196, 255);
            for (int i = 0; i < px.Length; i++)
                px[i] = paper;
            Frame(px, new Color32(176, 40, 34, 255), 6);
            Frame(px, new Color32(230, 180, 80, 255), 10, 2);

            Color32 robe = face == CardFace.King ? new Color32(170, 30, 36, 255) : face == CardFace.Queen ? new Color32(110, 50, 150, 255) : new Color32(30, 120, 110, 255);
            var skin = new Color32(118, 168, 66, 255);
            var skinDark = new Color32(84, 128, 44, 255);
            var ink = new Color32(25, 20, 12, 255);
            int cx = W / 2;
            int cy = 150;

            // Shoulders and robe.
            Ellipse(px, cx, 54, 80, 52, robe);
            Ellipse(px, cx, 92, 24, 14, new Color32(240, 228, 200, 255));

            if (face == CardFace.Queen)
            {
                // Hair behind the head.
                Ellipse(px, cx, cy - 10, 64, 70, new Color32(60, 30, 70, 255));
            }

            // Ears, then the head over them.
            Triangle(px, cx - 46, cy + 4, cx - 46, cy - 18, cx - 96, cy + 22, skinDark);
            Triangle(px, cx + 46, cy + 4, cx + 46, cy - 18, cx + 96, cy + 22, skinDark);
            Ellipse(px, cx, cy, 50, 56, skin);

            // Eyes: yellow with slit pupils, under a heavy brow.
            Ellipse(px, cx - 20, cy + 10, 13, 10, new Color32(250, 230, 90, 255));
            Ellipse(px, cx + 20, cy + 10, 13, 10, new Color32(250, 230, 90, 255));
            Ellipse(px, cx - 20, cy + 10, 3, 8, ink);
            Ellipse(px, cx + 20, cy + 10, 3, 8, ink);
            Triangle(px, cx - 36, cy + 24, cx - 6, cy + 18, cx - 34, cy + 30, skinDark);
            Triangle(px, cx + 36, cy + 24, cx + 6, cy + 18, cx + 34, cy + 30, skinDark);

            // Big nose, wide grin, two fangs.
            Ellipse(px, cx, cy - 6, 10, 14, skinDark);
            Ellipse(px, cx, cy - 30, 26, 10, ink);
            Ellipse(px, cx, cy - 26, 26, 7, skin);
            Triangle(px, cx - 14, cy - 28, cx - 8, cy - 28, cx - 11, cy - 38, new Color32(250, 245, 230, 255));
            Triangle(px, cx + 14, cy - 28, cx + 8, cy - 28, cx + 11, cy - 38, new Color32(250, 245, 230, 255));

            var gold = new Color32(240, 190, 60, 255);
            var gem = new Color32(200, 30, 40, 255);
            switch (face)
            {
                case CardFace.King:
                    Box(px, cx - 42, cy + 44, 84, 16, gold);
                    Triangle(px, cx - 42, cy + 58, cx - 22, cy + 58, cx - 32, cy + 88, gold);
                    Triangle(px, cx - 12, cy + 58, cx + 12, cy + 58, cx, cy + 96, gold);
                    Triangle(px, cx + 22, cy + 58, cx + 42, cy + 58, cx + 32, cy + 88, gold);
                    Disc(px, cx, cy + 52, 6, gem);
                    Disc(px, cx - 28, cy + 52, 4, new Color32(40, 90, 200, 255));
                    Disc(px, cx + 28, cy + 52, 4, new Color32(40, 90, 200, 255));
                    break;
                case CardFace.Queen:
                    Box(px, cx - 34, cy + 46, 68, 7, gold);
                    Triangle(px, cx - 10, cy + 52, cx + 10, cy + 52, cx, cy + 74, gold);
                    Triangle(px, cx - 30, cy + 52, cx - 16, cy + 52, cx - 23, cy + 64, gold);
                    Triangle(px, cx + 16, cy + 52, cx + 30, cy + 52, cx + 23, cy + 64, gold);
                    Disc(px, cx, cy + 60, 5, new Color32(240, 110, 190, 255));
                    // Earrings.
                    Disc(px, cx - 82, cy + 10, 6, gold);
                    Disc(px, cx + 82, cy + 10, 6, gold);
                    break;
                case CardFace.Jack:
                    // A jester's cap: two floppy horns with bells.
                    Ellipse(px, cx, cy + 46, 50, 16, new Color32(200, 60, 40, 255));
                    Triangle(px, cx - 46, cy + 46, cx, cy + 56, cx - 74, cy + 100, new Color32(200, 60, 40, 255));
                    Triangle(px, cx + 46, cy + 46, cx, cy + 56, cx + 74, cy + 100, new Color32(30, 120, 110, 255));
                    Disc(px, cx - 74, cy + 100, 8, gold);
                    Disc(px, cx + 74, cy + 100, 8, gold);
                    break;
            }

            Faces[f] = ToSprite(px);
            return Faces[f];
        }

        static Sprite ToSprite(Color32[] px)
        {
            var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Clamp };
            tex.SetPixels32(px);
            tex.Apply();
            return Sprite.Create(tex, new Rect(0, 0, W, H), new Vector2(0.5f, 0.5f));
        }

        static void Put(Color32[] px, int x, int y, Color32 c)
        {
            if (x >= 0 && x < W && y >= 0 && y < H)
                px[y * W + x] = c;
        }

        static void Frame(Color32[] px, Color32 c, int inset, int thickness = 4)
        {
            for (int y = 0; y < H; y++)
            {
                for (int x = 0; x < W; x++)
                {
                    int d = Mathf.Min(Mathf.Min(x, W - 1 - x), Mathf.Min(y, H - 1 - y));
                    if (d >= inset - thickness && d < inset)
                        px[y * W + x] = c;
                }
            }
        }

        static void Ellipse(Color32[] px, int cx, int cy, int rx, int ry, Color32 c)
        {
            for (int y = cy - ry; y <= cy + ry; y++)
            {
                for (int x = cx - rx; x <= cx + rx; x++)
                {
                    float dx = (x - cx) / (float)rx;
                    float dy = (y - cy) / (float)ry;
                    if (dx * dx + dy * dy <= 1f)
                        Put(px, x, y, c);
                }
            }
        }

        static void Disc(Color32[] px, int cx, int cy, int r, Color32 c) => Ellipse(px, cx, cy, r, r, c);

        static void Box(Color32[] px, int x0, int y0, int w, int h, Color32 c)
        {
            for (int y = y0; y < y0 + h; y++)
            {
                for (int x = x0; x < x0 + w; x++)
                    Put(px, x, y, c);
            }
        }

        static void Triangle(Color32[] px, int ax, int ay, int bx, int by, int qx, int qy, Color32 c)
        {
            int minX = Mathf.Min(ax, Mathf.Min(bx, qx));
            int maxX = Mathf.Max(ax, Mathf.Max(bx, qx));
            int minY = Mathf.Min(ay, Mathf.Min(by, qy));
            int maxY = Mathf.Max(ay, Mathf.Max(by, qy));
            for (int y = minY; y <= maxY; y++)
            {
                for (int x = minX; x <= maxX; x++)
                {
                    float d1 = (x - bx) * (ay - by) - (ax - bx) * (y - by);
                    float d2 = (x - qx) * (by - qy) - (bx - qx) * (y - qy);
                    float d3 = (x - ax) * (qy - ay) - (qx - ax) * (y - ay);
                    bool neg = d1 < 0 || d2 < 0 || d3 < 0;
                    bool pos = d1 > 0 || d2 > 0 || d3 > 0;
                    if (!(neg && pos))
                        Put(px, x, y, c);
                }
            }
        }
    }
}
