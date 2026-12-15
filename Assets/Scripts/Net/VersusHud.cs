using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace Titanica
{
    /// <summary>
    /// The online screen, on both machines. The top line shows the round. Banners call out what happened.
    /// The mage gets the draft shop between rounds and a spell bar during them. Both get the result at the end.
    /// </summary>
    public class VersusHud : MonoBehaviour
    {
        Canvas _canvas;
        TMP_Text _round;
        TMP_Text _banner;
        CanvasGroup _bannerGroup;
        TMP_Text _toast;
        CanvasGroup _toastGroup;
        TMP_Text _center;

        RectTransform _draft;
        TMP_Text _slots;
        TMP_Text[] _counts = new TMP_Text[Versus.Units.Length];
        TMP_Text[] _costs = new TMP_Text[Versus.Units.Length];
        Button[] _cards = new Button[Versus.OfferCount];
        TMP_Text[] _cardText = new TMP_Text[Versus.OfferCount];
        Image[] _cardImage = new Image[Versus.OfferCount];
        TMP_Text _pickLabel;
        Button _ready;
        TMP_Text _draftTimer;

        RectTransform _spells;
        TMP_Text _boltText;
        TMP_Text _fireText;
        Image _fireBack;
        RectTransform _crosshair;

        RectTransform _over;
        TMP_Text _overTitle;
        TMP_Text _overSub;

        readonly int[] _army = new int[Versus.Units.Length];
        int _sentRound = -1;
        bool _readySent;
        Coroutine _bannerRoutine;
        Coroutine _toastRoutine;
        NetGame _game;
        BattleHud _battleHud;

        public static VersusHud Create()
        {
            var go = new GameObject("VersusHud");
            return go.AddComponent<VersusHud>();
        }

        void Awake()
        {
            // Built before OnEnable hooks the banners, so the first announcement already has somewhere to go.
            _battleHud = FindAnyObjectByType<BattleHud>();
            Build();
        }

        void Build()
        {
            _canvas = UiKit.Canvas("VersusCanvas", 20);
            _canvas.transform.SetParent(transform, false);
            Transform root = _canvas.transform;

            RectTransform top = UiKit.Rect(root, "Round", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -28f), new Vector2(760f, 64f));
            UiKit.Panel(top, UiKit.InkSoft);
            _round = UiKit.Label(top, "", 30f, UiKit.Parchment, TextAlignmentOptions.Center, true);

            RectTransform banner = UiKit.Rect(root, "Banner", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 230f), new Vector2(1700f, 150f));
            _bannerGroup = banner.gameObject.AddComponent<CanvasGroup>();
            _bannerGroup.alpha = 0f;
            _banner = UiKit.Label(banner, "", 96f, UiKit.Parchment, TextAlignmentOptions.Center, true);

            RectTransform toast = UiKit.Rect(root, "Toast", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 140f), new Vector2(1200f, 70f));
            _toastGroup = toast.gameObject.AddComponent<CanvasGroup>();
            _toastGroup.alpha = 0f;
            _toast = UiKit.Label(toast, "", 44f, UiKit.Gold, TextAlignmentOptions.Center, true);

            RectTransform center = UiKit.Rect(root, "Center", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -120f), new Vector2(1200f, 120f));
            _center = UiKit.Label(center, "", 60f, UiKit.Gold, TextAlignmentOptions.Center, true);

            if (GameMode.IsMage)
            {
                BuildCrosshair(root);
                BuildSpells(root);
                BuildDraft(root);
            }

            BuildOver(root);
        }

        void BuildCrosshair(Transform root)
        {
            _crosshair = UiKit.Rect(root, "Crosshair", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(14f, 14f));
            UiKit.Panel(_crosshair, new Color(1f, 1f, 1f, 0.85f));
            RectTransform ring = UiKit.Rect(_crosshair, "Ring", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(40f, 40f));
            UiKit.Panel(ring, new Color(0.66f, 0.42f, 1f, 0.35f));
        }

        void BuildSpells(Transform root)
        {
            _spells = UiKit.Rect(root, "Spells", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 36f), new Vector2(760f, 110f));
            RectTransform bolt = UiKit.Rect(_spells, "Bolt", new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(0f, 0f), new Vector2(360f, 100f));
            UiKit.Panel(bolt, UiKit.Ink);
            _boltText = UiKit.Label(bolt, "", 26f, UiKit.Parchment, TextAlignmentOptions.Center, true);
            RectTransform fire = UiKit.Rect(_spells, "Fire", new Vector2(1f, 0.5f), new Vector2(1f, 0.5f), new Vector2(0f, 0f), new Vector2(380f, 100f));
            _fireBack = UiKit.Panel(fire, UiKit.Ink);
            _fireText = UiKit.Label(fire, "", 26f, UiKit.Parchment, TextAlignmentOptions.Center, true);
        }

        void BuildDraft(Transform root)
        {
            _draft = UiKit.Rect(root, "Draft", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -30f), new Vector2(1560f, 900f));
            UiKit.Panel(_draft, UiKit.Ink);

            RectTransform title = UiKit.Rect(_draft, "Title", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -24f), new Vector2(1400f, 70f));
            UiKit.Label(title, "RAISE YOUR ARMY", 56f, UiKit.Parchment, TextAlignmentOptions.Center, true);
            RectTransform timer = UiKit.Rect(_draft, "Timer", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-40f, -34f), new Vector2(240f, 56f));
            _draftTimer = UiKit.Label(timer, "", 40f, UiKit.Gold, TextAlignmentOptions.Right, true);
            RectTransform slots = UiKit.Rect(_draft, "Slots", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(40f, -34f), new Vector2(360f, 56f));
            _slots = UiKit.Label(slots, "", 34f, UiKit.Gold, TextAlignmentOptions.Left, true);

            // Units, left column.
            for (int i = 0; i < Versus.Units.Length; i++)
            {
                int kind = i;
                Versus.Unit unit = Versus.Units[i];
                RectTransform row = UiKit.Rect(_draft, unit.Name, new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(40f, -112f - i * 106f), new Vector2(840f, 96f));
                UiKit.Panel(row, new Color(1f, 1f, 1f, 0.06f));
                RectTransform name = UiKit.Rect(row, "Name", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(24f, -6f), new Vector2(400f, 46f));
                UiKit.Label(name, unit.Name, 34f, kind >= Versus.Werewolf ? UiKit.Gold : UiKit.Parchment, TextAlignmentOptions.Left, true);
                RectTransform blurb = UiKit.Rect(row, "Blurb", new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(24f, 6f), new Vector2(500f, 40f));
                UiKit.Label(blurb, unit.Blurb, 21f, new Color(1f, 1f, 1f, 0.65f), TextAlignmentOptions.Left);
                RectTransform cost = UiKit.Rect(row, "Cost", new Vector2(0f, 1f), new Vector2(0f, 1f), new Vector2(270f, -12f), new Vector2(290f, 40f));
                _costs[i] = UiKit.Label(cost, "", 24f, UiKit.Gold, TextAlignmentOptions.Left);
                _costs[i].textWrappingMode = TextWrappingModes.NoWrap;

                UiKit.Button(row, "−", new Vector2(1f, 0.5f), new Vector2(-250f, 0f), new Vector2(76f, 76f), new Color(0.3f, 0.12f, 0.1f), () => Change(kind, -1), 52f);
                RectTransform count = UiKit.Rect(row, "Count", new Vector2(1f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(-160f, 0f), new Vector2(100f, 76f));
                _counts[i] = UiKit.Label(count, "0", 52f, UiKit.Parchment, TextAlignmentOptions.Center, true);
                UiKit.Button(row, "+", new Vector2(1f, 0.5f), new Vector2(-70f, 0f), new Vector2(76f, 76f), new Color(0.2f, 0.32f, 0.14f), () => Change(kind, 1), 52f);
            }

            // Upgrade cards, right column.
            RectTransform pick = UiKit.Rect(_draft, "PickLabel", new Vector2(1f, 1f), new Vector2(1f, 1f), new Vector2(-40f, -104f), new Vector2(580f, 44f));
            _pickLabel = UiKit.Label(pick, "PICK TWO UPGRADES", 28f, UiKit.Gold, TextAlignmentOptions.Center, true);
            for (int i = 0; i < Versus.OfferCount; i++)
            {
                int slot = i;
                Button card = UiKit.Button(_draft, "", new Vector2(1f, 1f), new Vector2(-330f, -200f - i * 132f), new Vector2(580f, 118f), new Color(0.3f, 0.18f, 0.45f), () => Pick(slot), 26f);
                _cards[i] = card;
                _cardImage[i] = card.GetComponent<Image>();
                _cardText[i] = card.GetComponentInChildren<TMP_Text>();
                _cardText[i].margin = new Vector4(20f, 8f, 20f, 8f);
            }

            _ready = UiKit.Button(_draft, "MARCH!", new Vector2(0.5f, 0f), new Vector2(0f, 58f), new Vector2(460f, 88f), new Color(0.5f, 0.18f, 0.1f), Ready, 48f);
            _draft.gameObject.SetActive(false);
        }

        void BuildOver(Transform root)
        {
            _over = UiKit.Fill(root, "Over");
            UiKit.Panel(_over, new Color(0f, 0f, 0f, 0.55f), false);
            RectTransform title = UiKit.Rect(_over, "Title", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 120f), new Vector2(1600f, 180f));
            _overTitle = UiKit.Label(title, "", 140f, UiKit.Parchment, TextAlignmentOptions.Center, true);
            RectTransform sub = UiKit.Rect(_over, "Sub", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, -10f), new Vector2(1400f, 70f));
            _overSub = UiKit.Label(sub, "", 40f, UiKit.Gold, TextAlignmentOptions.Center);
            UiKit.Button(_over, "BACK TO MENU", new Vector2(0.5f, 0.5f), new Vector2(0f, -150f), new Vector2(460f, 90f), new Color(0.36f, 0.22f, 0.12f), Leave, 38f);
            _over.gameObject.SetActive(false);
        }

        void OnEnable()
        {
            StartCoroutine(Hook());
        }

        IEnumerator Hook()
        {
            while (NetGame.Instance == null)
                yield return null;
            _game = NetGame.Instance;
            _game.Announced += OnAnnounced;
        }

        void OnDisable()
        {
            if (_game != null)
                _game.Announced -= OnAnnounced;
        }

        // ---------- Frame ----------

        void Update()
        {
            if (_game == null || _round == null)
            {
                if (_game != null || NetGame.Instance == null)
                    LinkLost();
                return;
            }

            VersusPhase phase = _game.Phase.Value;
            int round = Mathf.Max(1, _game.Round.Value);
            switch (phase)
            {
                case VersusPhase.Waiting:
                    _round.text = GameMode.IsMage ? "JOINING…" : "WAITING FOR THE MAGE";
                    break;
                case VersusPhase.Draft:
                    _round.text = "ROUND " + round + " / " + Versus.Rounds + "   ·   DRAFT " + Clock(_game.PhaseLeft);
                    break;
                case VersusPhase.Battle:
                    _round.text = "ROUND " + round + " / " + Versus.Rounds + "   ·   " + _game.UnitsLeft.Value + " LEFT";
                    break;
                case VersusPhase.Over:
                    _round.text = "MATCH OVER";
                    break;
            }

            if (_battleHud != null)
            {
                if (_battleHud.waveValue != null)
                    _battleHud.waveValue.text = phase == VersusPhase.Waiting ? "—" : round.ToString();
                if (_battleHud.foesValue != null)
                    _battleHud.foesValue.text = phase == VersusPhase.Battle ? _game.UnitsLeft.Value.ToString() : "—";
            }

            TitanController titan = TitanController.Instance;
            MagePlayer mage = MagePlayer.Local;
            string center = "";
            if (titan != null && titan.IsStunned && phase != VersusPhase.Over)
                center = GameMode.IsMage ? "TITAN STUNNED — " + titan.StunLeft.ToString("0.0") : "STUNNED!  " + titan.StunLeft.ToString("0.0");
            if (!GameMode.IsMage && phase == VersusPhase.Draft && !GiantCards.Open)
                center = "the mage is drafting…";
            _center.text = center;

            if (GameMode.IsMage)
                MageFrame(phase, round, mage);

            if (phase == VersusPhase.Over && !_over.gameObject.activeSelf)
                ShowOver();
        }

        void MageFrame(VersusPhase phase, int round, MagePlayer mage)
        {
            bool drafting = phase == VersusPhase.Draft;
            _draft.gameObject.SetActive(drafting);
            _spells.gameObject.SetActive(phase == VersusPhase.Battle);
            _crosshair.gameObject.SetActive(phase == VersusPhase.Battle && mage != null && mage.Alive.Value);

            if (drafting)
            {
                if (_sentRound != round)
                {
                    _sentRound = round;
                    _readySent = false;
                    _draftOpened = Time.unscaledTime;
                    Fit();
                    Send();
                }

                long ups = _game.Upgrades.Value;
                int used = Versus.DraftCost(_army, ups);
                _slots.text = "SLOTS  " + used + " / " + _game.Slots;
                _draftTimer.text = Clock(_game.PhaseLeft);
                for (int i = 0; i < Versus.Units.Length; i++)
                {
                    _counts[i].text = _army[i].ToString();
                    int armor = Versus.Armor(i, ups);
                    _costs[i].text = Versus.Cost(i, ups) + (Versus.Cost(i, ups) == 1 ? " slot" : " slots") + (armor > 0 ? "  ·  " + armor + " armor" : "");
                }

                int left = _game.PicksLeft.Value;
                int mask = _game.PickedMask.Value;
                _pickLabel.text = left > 0 ? "PICK " + (left == 1 ? "ONE MORE UPGRADE" : left + " UPGRADES") : "UPGRADES CHOSEN";
                for (int i = 0; i < Versus.OfferCount; i++)
                {
                    int id = _game.OfferAt(i);
                    _cards[i].gameObject.SetActive(id >= 0);
                    if (id < 0)
                        continue;
                    bool taken = (mask & (1 << i)) != 0;
                    int level = Versus.Level(ups, (Versus.Upgrade)id);
                    _cardText[i].text = (taken ? "<color=#FAC24C>TAKEN · </color>" : "") + "<b>" + Versus.UpgradeNames[id] + (level > 0 ? "  " + new string('I', Mathf.Min(level + 1, 5)) : "") + "</b>\n<size=22>" + Versus.UpgradeBlurbs[id] + "</size>";
                    _cards[i].interactable = left > 0 && !taken;
                    _cardImage[i].color = taken ? new Color(0.55f, 0.4f, 0.12f) : new Color(0.3f, 0.18f, 0.45f);
                }

                _ready.interactable = !_readySent;
                UiKit.SetText(_ready, _readySent ? "MARCHING…" : "MARCH!");
            }

            if (phase == VersusPhase.Battle && mage != null)
            {
                float wait = mage.BoltReadyIn;
                _boltText.text = wait > 0.05f ? "LIGHTNING  ·  " + wait.ToString("0.0") : "<color=#C9A8FF>LIGHTNING</color>  ·  left click\n<size=18>blinds the titan</size>";
                bool ready = _game.FireballReady.Value;
                _fireText.text = ready ? "<color=#FFB040>FIREBALL READY</color>\n<size=20>right click · stuns the titan</size>" : "FIREBALL USED\n<size=20>back next round</size>";
                _fireBack.color = ready ? new Color(0.45f, 0.16f, 0.05f, 0.92f) : UiKit.Ink;
            }
        }

        static string Clock(float seconds)
        {
            int s = Mathf.CeilToInt(seconds);
            return (s / 60) + ":" + (s % 60).ToString("00");
        }

        // ---------- Draft ----------

        void Change(int kind, int delta)
        {
            if (_readySent)
                return;
            _army[kind] = Mathf.Max(0, _army[kind] + delta);
            if (Versus.DraftCost(_army, _game.Upgrades.Value) > _game.Slots)
                _army[kind] = Mathf.Max(0, _army[kind] - delta);
            Send();
        }

        /// <summary>Last round's army is the starting point. Spare slots fill up with minions.</summary>
        void Fit()
        {
            long ups = _game.Upgrades.Value;
            int budget = _game.Slots;
            while (Versus.DraftCost(_army, ups) > budget)
            {
                for (int k = _army.Length - 1; k >= 0; k--)
                {
                    if (_army[k] > 0)
                    {
                        _army[k]--;
                        break;
                    }
                }
            }

            _army[0] += budget - Versus.DraftCost(_army, ups);
        }

        void Send()
        {
            if (_game != null)
                _game.DraftRpc(Versus.PackArmy(_army));
        }

        float _draftOpened = -10f;

        /// <summary>
        /// The panel pops up under the mouse while the mage may still be clicking off bolts.
        /// For a moment after it opens, clicks are the fight's, not the draft's.
        /// </summary>
        bool JustOpened => Time.unscaledTime - _draftOpened < 0.8f;

        void Pick(int slot)
        {
            if (JustOpened)
                return;
            if (_game == null || _game.PicksLeft.Value <= 0)
                return;
            _game.PickUpgradeRpc(slot);
        }

        void Ready()
        {
            if (_game == null || _readySent || JustOpened)
                return;
            _readySent = true;
            Send();
            _game.ReadyRpc();
        }

        // ---------- Banners ----------

        void OnAnnounced(string line, bool small)
        {
            if (small)
            {
                if (_toastRoutine != null)
                    StopCoroutine(_toastRoutine);
                _toastRoutine = StartCoroutine(Flash(_toast, _toastGroup, line, 1.6f));
            }
            else
            {
                if (_bannerRoutine != null)
                    StopCoroutine(_bannerRoutine);
                _bannerRoutine = StartCoroutine(Flash(_banner, _bannerGroup, line, 2.4f));
            }
        }

        static IEnumerator Flash(TMP_Text text, CanvasGroup group, string line, float hold)
        {
            text.text = line;
            RectTransform rt = (RectTransform)group.transform;
            float t = 0f;
            while (t < 0.18f)
            {
                t += Time.unscaledDeltaTime;
                float k = t / 0.18f;
                group.alpha = k;
                rt.localScale = Vector3.one * Mathf.Lerp(1.4f, 1f, 1f - (1f - k) * (1f - k));
                yield return null;
            }

            group.alpha = 1f;
            rt.localScale = Vector3.one;
            yield return new WaitForSecondsRealtime(hold);
            t = 0f;
            while (t < 0.4f)
            {
                t += Time.unscaledDeltaTime;
                group.alpha = 1f - t / 0.4f;
                yield return null;
            }

            group.alpha = 0f;
        }

        // ---------- End ----------

        void ShowOver()
        {
            _over.gameObject.SetActive(true);
            if (_draft != null)
                _draft.gameObject.SetActive(false);
            bool titanWon = _game.Winner.Value == 1;
            bool iWon = titanWon != GameMode.IsMage;
            _overTitle.text = titanWon ? "THE TITAN WINS" : "THE MAGE WINS";
            _overTitle.color = iWon ? UiKit.Gold : UiKit.Parchment;
            _overSub.text = iWon ? "Victory. Well squashed." : "Defeat. Best of the next one?";
            GameMode.CursorFree = true;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        bool _lost;

        void LinkLost()
        {
            if (_lost || _over == null)
                return;
            _lost = true;
            _over.gameObject.SetActive(true);
            _overTitle.text = "DISCONNECTED";
            _overTitle.color = UiKit.Parchment;
            _overSub.text = GameMode.IsMage ? "The titan left the match." : "The match ended.";
            GameMode.CursorFree = true;
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        void Leave()
        {
            var boot = FindAnyObjectByType<NetBoot>();
            if (boot != null)
                boot.BackToMenu();
        }
    }
}
