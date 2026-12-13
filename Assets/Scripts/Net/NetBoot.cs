using System;
using System.Net;
using System.Net.Sockets;
using System.Threading.Tasks;
using TMPro;
using Unity.Netcode;
using Unity.Netcode.Transports.UTP;
using Unity.Services.Authentication;
using Unity.Services.Core;
using Unity.Services.Multiplayer;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

namespace Titanica
{
    /// <summary>
    /// The front door. SOLO starts the wave game with Pip. HOST makes an online match and shows a join code.
    /// JOIN takes a code (or a LAN address) and puts this player in as the mage.
    /// Codes go through Unity Relay, so no port forwarding is needed. When the project is not linked to
    /// Unity Cloud, hosting falls back to a direct LAN game on port 7777 and shows the address to type instead.
    /// </summary>
    public class NetBoot : MonoBehaviour
    {
        NetworkManager network;
        public GameObject netGamePrefab;
        public GameObject magePrefab;
        public TMP_FontAsset displayFont;
        public TMP_FontAsset bodyFont;

        const ushort DirectPort = 7777;
        const ushort PracticePort = 7787;

        static ISession _session;
        static bool _registered;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
        static void ResetStatics()
        {
            _session = null;
            _registered = false;
        }

        Canvas _canvas;
        RectTransform _menu;
        RectTransform _lobby;
        TMP_Text _status;
        TMP_Text _code;
        TMP_Text _lobbyHint;
        TMP_InputField _input;
        Button[] _buttons;
        bool _busy;

        void Awake()
        {
            UiKit.Display = displayFont;
            UiKit.Body = bodyFont;
            // The NetworkManager is made on the first HOST or JOIN, so a solo game never starts (or tears down) networking.
            network = NetworkManager.Singleton;
            if (network != null)
                network.OnClientStopped += OnStopped;

            BuildMenu();
            // A solo restart skips straight back into the game.
            _menu.gameObject.SetActive(GameMode.InMenu);
            Time.timeScale = 1f;
            if (GameMode.InMenu)
                FreeCursor();
        }

        void Start()
        {
            // For testing two copies on one machine: "-host" or "-join 127.0.0.1" on the command line skips the menu.
            if (!GameMode.InMenu)
                return;
            string[] args = Environment.GetCommandLineArgs();
            for (int i = 0; i < args.Length; i++)
            {
                if (args[i] == "-shots" && i + 1 < args.Length && Debug.isDebugBuild)
                    StartCoroutine(Shots(args[i + 1]));
                if (args[i] == "-host")
                    _ = Host();
                else if (args[i] == "-join" && i + 1 < args.Length)
                {
                    _input.text = args[i + 1];
                    _ = Join();
                }
            }
        }

        /// <summary>Development builds only: a screenshot every few seconds, for checking the mage's view from outside.</summary>
        static System.Collections.IEnumerator Shots(string folder)
        {
            System.IO.Directory.CreateDirectory(folder);
            int n = 0;
            while (true)
            {
                yield return new WaitForSecondsRealtime(3f);
                ScreenCapture.CaptureScreenshot(System.IO.Path.Combine(folder, "shot" + (n++ % 40).ToString("00") + ".png"));
            }
        }

        /// <summary>One NetworkManager for the whole run. It outlives scene reloads, so it is made here once, not saved in the scene.</summary>
        void EnsureNetwork()
        {
            if (network != null)
                return;
            network = NetworkManager.Singleton;
            if (network == null)
            {
                var go = new GameObject("NetworkManager");
                var transport = go.AddComponent<UnityTransport>();
                network = go.AddComponent<NetworkManager>();
                network.NetworkConfig ??= new NetworkConfig();
                network.NetworkConfig.NetworkTransport = transport;
                network.NetworkConfig.ConnectionApproval = false;
                network.NetworkConfig.EnableSceneManagement = false;
                network.NetworkConfig.TickRate = 30;
            }

            if (!_registered)
            {
                _registered = true;
                if (netGamePrefab != null)
                    network.AddNetworkPrefab(netGamePrefab);
                if (magePrefab != null)
                    network.AddNetworkPrefab(magePrefab);
            }

            network.OnClientStopped += OnStopped;
        }

        void OnDestroy()
        {
            if (network != null)
                network.OnClientStopped -= OnStopped;
        }

        static void FreeCursor()
        {
            Cursor.lockState = CursorLockMode.None;
            Cursor.visible = true;
        }

        // ---------- Menu ----------

        void BuildMenu()
        {
            _canvas = UiKit.Canvas("MenuCanvas", 50);
            _canvas.transform.SetParent(transform, false);

            _menu = UiKit.Fill(_canvas.transform, "Menu");
            // A dark wash on the left only, so the fight on the right stays in full view.
            RectTransform wash = UiKit.Fill(_menu, "Wash");
            var washImage = wash.gameObject.AddComponent<Image>();
            washImage.sprite = UiKit.LeftFade;
            washImage.color = new Color(0.02f, 0.015f, 0.01f, 0.88f);
            washImage.raycastTarget = false;
            wash.anchorMax = new Vector2(0.62f, 1f);

            var left = new Vector2(0f, 0.5f);
            const float x = 400f;
            RectTransform title = UiKit.Rect(_menu, "Title", left, new Vector2(0.5f, 0.5f), new Vector2(x, 300f), new Vector2(760f, 190f));
            UiKit.Label(title, "TITANICA", 150f, UiKit.Parchment, TextAlignmentOptions.Center, true);
            RectTransform sub = UiKit.Rect(_menu, "Sub", left, new Vector2(0.5f, 0.5f), new Vector2(x, 196f), new Vector2(760f, 46f));
            UiKit.Label(sub, "be the giant  ·  or the mage who sends the army", 28f, UiKit.Gold, TextAlignmentOptions.Center);

            Button solo = UiKit.Button(_menu, "SOLO", left, new Vector2(x, 100f), new Vector2(600f, 96f), new Color(0.36f, 0.22f, 0.12f), PlaySolo, 46f);
            Button practice = UiKit.Button(_menu, "PRACTICE AS MAGE  ·  VS COMPUTER", left, new Vector2(x, 2f), new Vector2(600f, 76f), new Color(0.24f, 0.2f, 0.4f), Practice, 28f);
            Button host = UiKit.Button(_menu, "HOST ONLINE  ·  BE THE TITAN", left, new Vector2(x, -86f), new Vector2(600f, 76f), new Color(0.42f, 0.16f, 0.12f), () => _ = Host(), 28f);

            _input = UiKit.Input(_menu, "JOIN CODE", left, new Vector2(x - 145f, -180f), new Vector2(310f, 84f));
            _input.onSubmit.AddListener(text => _ = Join());
            _input.onValueChanged.AddListener(v =>
            {
                string upper = v.ToUpperInvariant();
                if (upper != v)
                    _input.SetTextWithoutNotify(upper);
            });
            Button join = UiKit.Button(_menu, "JOIN AS MAGE", left, new Vector2(x + 155f, -180f), new Vector2(290f, 84f), new Color(0.3f, 0.18f, 0.45f), () => _ = Join(), 28f);
            _buttons = new[] { solo, practice, host, join };

            RectTransform status = UiKit.Rect(_menu, "Status", left, new Vector2(0.5f, 0.5f), new Vector2(x, -282f), new Vector2(720f, 110f));
            _status = UiKit.Label(status, "", 26f, UiKit.Parchment, TextAlignmentOptions.Center);

            RectTransform help = UiKit.Rect(_menu, "Help", new Vector2(0f, 0f), new Vector2(0f, 0f), new Vector2(60f, 34f), new Vector2(1500f, 80f));
            UiKit.Label(help, "TITAN: WASD walk · R / click slam · G grab · E throw · F flick · Q poke · C clap\nMAGE: WASD run · Space hop · click bolt · right click fireball (once a round) · dodge the hands",
                21f, new Color(1f, 1f, 1f, 0.6f), TextAlignmentOptions.BottomLeft);

            // The host's waiting room.
            _lobby = UiKit.Fill(_canvas.transform, "Lobby");
            UiKit.Panel(_lobby, new Color(0.03f, 0.02f, 0.02f, 0.55f), false);
            RectTransform card = UiKit.Rect(_lobby, "Card", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(900f, 460f));
            UiKit.Panel(card, UiKit.Ink);
            RectTransform head = UiKit.Rect(card, "Head", new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0f, -40f), new Vector2(820f, 50f));
            UiKit.Label(head, "SEND THIS CODE TO THE MAGE", 30f, UiKit.Gold, TextAlignmentOptions.Center);
            RectTransform code = UiKit.Rect(card, "Code", new Vector2(0.5f, 0.5f), new Vector2(0.5f, 0.5f), new Vector2(0f, 40f), new Vector2(860f, 160f));
            _code = UiKit.Label(code, "······", 120f, UiKit.Parchment, TextAlignmentOptions.Center, true);
            RectTransform hint = UiKit.Rect(card, "Hint", new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0f, 120f), new Vector2(820f, 70f));
            _lobbyHint = UiKit.Label(hint, "Waiting for the mage…", 26f, new Color(1f, 1f, 1f, 0.7f), TextAlignmentOptions.Center);
            UiKit.Button(card, "CANCEL", new Vector2(0.5f, 0f), new Vector2(0f, 56f), new Vector2(240f, 64f), new Color(0.3f, 0.12f, 0.1f), BackToMenu, 26f);
            _lobby.gameObject.SetActive(false);
        }

        void SetBusy(bool busy, string line)
        {
            _busy = busy;
            foreach (Button b in _buttons)
                b.interactable = !busy;
            _input.interactable = !busy;
            _status.text = line;
        }

        void PlaySolo()
        {
            if (_busy)
                return;
            _menu.gameObject.SetActive(false);
            GameMode.Set(PlayMode.Solo);
            Cursor.lockState = CursorLockMode.Locked;
            Cursor.visible = false;
        }

        // ---------- Practice ----------

        /// <summary>The mage's game against a computer giant. A host that only listens on this machine: no code, no internet.</summary>
        void Practice()
        {
            EnsureNetwork();
            if (_busy || network == null)
                return;
            var transport = network.GetComponent<UnityTransport>();
            transport.SetConnectionData("127.0.0.1", PracticePort, "127.0.0.1");
            GameMode.Set(PlayMode.Practice);
            if (!network.StartHost())
            {
                GameMode.Set(PlayMode.Menu);
                _status.text = "Could not start practice.";
                return;
            }

            _menu.gameObject.SetActive(false);
            SpawnGame();
            if (NetGame.Instance != null)
                NetGame.Instance.StartPractice();
        }

        // ---------- Host ----------

        async Task Host()
        {
            EnsureNetwork();
            if (_busy || network == null)
                return;
            SetBusy(true, "Opening the gates…");

            string code = null;
            string note = null;
            try
            {
                await SignIn();
                var options = new SessionOptions { MaxPlayers = 2, IsPrivate = true }.WithRelayNetwork();
                _session = await MultiplayerService.Instance.CreateSessionAsync(options);
                code = _session.Code;
            }
            catch (Exception e)
            {
                Debug.LogWarning("Online hosting unavailable, falling back to LAN: " + e.Message);
                _session = null;
                var transport = network.GetComponent<UnityTransport>();
                transport.SetConnectionData("127.0.0.1", DirectPort, "0.0.0.0");
                if (!network.StartHost())
                {
                    SetBusy(false, "Could not host. Is another copy of the game already hosting?");
                    return;
                }

                code = LocalAddress();
                note = "Online codes need the project linked to Unity Cloud (see README). Hosting on your network instead: the mage types this address.";
            }

            if (this == null)
                return;
            SpawnGame();
            _menu.gameObject.SetActive(false);
            _lobby.gameObject.SetActive(true);
            _code.text = code;
            _code.fontSize = code != null && code.Length > 8 ? 84f : 120f;
            _lobbyHint.text = note ?? "Waiting for the mage… (you can walk around meanwhile)";
            SetBusy(false, "");
            GUIUtility.systemCopyBuffer = code;
        }

        void SpawnGame()
        {
            if (!network.IsServer || netGamePrefab == null)
                return;
            GameObject game = Instantiate(netGamePrefab);
            game.GetComponent<NetworkObject>().Spawn();
        }

        void Update()
        {
            // Hide the code card once the mage is in.
            if (_lobby != null && _lobby.gameObject.activeSelf && NetGame.Instance != null && NetGame.Instance.Phase.Value != VersusPhase.Waiting)
                _lobby.gameObject.SetActive(false);
        }

        // ---------- Join ----------

        async Task Join()
        {
            EnsureNetwork();
            if (_busy || network == null)
                return;
            string code = _input.text.Trim();
            if (code.Length == 0)
            {
                _status.text = "Type the code the titan sent you.";
                return;
            }

            SetBusy(true, "Looking for the titan…");
            try
            {
                if (IPAddress.TryParse(code, out _))
                {
                    var transport = network.GetComponent<UnityTransport>();
                    transport.SetConnectionData(code, DirectPort);
                    if (!network.StartClient())
                        throw new Exception("could not start the client");
                }
                else
                {
                    await SignIn();
                    _session = await MultiplayerService.Instance.JoinSessionByCodeAsync(code);
                }
            }
            catch (Exception e)
            {
                Debug.LogWarning("Join failed: " + e.Message);
                if (this != null)
                    SetBusy(false, "Could not join: " + Friendly(e));
                return;
            }

            if (this == null)
                return;
            SetBusy(true, "Connected. Summoning the mage…");
            // The host's NetGame arrives over the network and flips the mode. Wait for it, or give up.
            float until = Time.realtimeSinceStartup + 15f;
            while (NetGame.Instance == null && Time.realtimeSinceStartup < until && network.IsClient)
                await Task.Yield();
            if (this == null)
                return;
            if (NetGame.Instance == null)
            {
                SetBusy(false, "The titan didn't answer. Check the code and try again.");
                network.Shutdown();
                return;
            }

            _menu.gameObject.SetActive(false);
            SetBusy(false, "");
        }

        static string Friendly(Exception e)
        {
            string m = e.Message ?? "";
            if (m.IndexOf("not found", StringComparison.OrdinalIgnoreCase) >= 0 || m.IndexOf("404", StringComparison.Ordinal) >= 0)
                return "no match with that code.";
            if (m.IndexOf("project", StringComparison.OrdinalIgnoreCase) >= 0)
                return "online play needs the project linked to Unity Cloud. On a LAN, type the host's address instead.";
            return m;
        }

        static async Task SignIn()
        {
            if (UnityServices.State != ServicesInitializationState.Initialized)
            {
                // A fresh profile per launch, so two copies on one computer are two different players.
                var options = new InitializationOptions();
                options.SetProfile("p" + UnityEngine.Random.Range(0, 1_000_000));
                await UnityServices.InitializeAsync(options);
            }

            if (!AuthenticationService.Instance.IsSignedIn)
                await AuthenticationService.Instance.SignInAnonymouslyAsync();
        }

        static string LocalAddress()
        {
            try
            {
                using var socket = new Socket(AddressFamily.InterNetwork, SocketType.Dgram, 0);
                socket.Connect("8.8.8.8", 65530);
                if (socket.LocalEndPoint is IPEndPoint end)
                    return end.Address.ToString();
            }
            catch (Exception)
            {
                // Offline. Loopback still works for two copies on this machine.
            }

            return "127.0.0.1";
        }

        // ---------- Leaving ----------

        void OnStopped(bool wasHost)
        {
            if (this == null || GameMode.Mode == PlayMode.Solo)
                return;
            // The other side left or the link dropped. VersusHud shows the result; a menu reload clears the field.
            if (GameMode.Mode == PlayMode.Client && NetGame.Instance == null)
                BackToMenu();
        }

        /// <summary>Leaves any match and reloads the battlefield at the menu.</summary>
        public void BackToMenu()
        {
            _ = LeaveSession();
            if (network != null && (network.IsListening || network.ShutdownInProgress == false && network.IsClient))
                network.Shutdown();
            GameMode.Set(PlayMode.Menu);
            GameMode.CursorFree = false;
            Time.timeScale = 1f;
            SceneManager.LoadScene(SceneManager.GetActiveScene().name);
        }

        static async Task LeaveSession()
        {
            ISession session = _session;
            _session = null;
            if (session == null)
                return;
            try
            {
                await session.LeaveAsync();
            }
            catch (Exception)
            {
                // Already gone.
            }
        }
    }
}
