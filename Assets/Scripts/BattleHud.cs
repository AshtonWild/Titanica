using System.Collections;
using System.Collections.Generic;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.SceneManagement;

namespace Titanica
{
    /// <summary>
    /// Minimal battlefield readout. Health sits top-left, the wave sits top-right,
    /// and the banner only shows up when a wave hits the field.
    /// </summary>
    public class BattleHud : MonoBehaviour
    {
        public TitanController titan;
        public WaveManager waves;

        public RectTransform healthRoot;
        public UnityEngine.UI.Image healthFill;
        public TMP_Text healthValue;
        public RectTransform healthValueRoot;

        public TMP_Text waveValue;
        public RectTransform waveValueRoot;
        public TMP_Text foesValue;
        public RectTransform foesValueRoot;

        public TMP_Text bannerText;
        public CanvasGroup bannerGroup;
        public RectTransform bannerRoot;

        public GameObject gameOverRoot;
        public RectTransform gameOverTitle;
        public UnityEngine.UI.Button restartButton;

        static readonly Color Blood = new Color(0.62f, 0.106f, 0.106f, 1f);
        static readonly Color BloodHot = new Color(0.9f, 0.28f, 0.18f, 1f);

        Vector2 _healthHome;
        Coroutine _banner;
        Coroutine _shake;
        readonly Dictionary<RectTransform, Coroutine> _punches = new Dictionary<RectTransform, Coroutine>();
        bool _over;
        bool _restartHooked;

        void Awake()
        {
            if (healthRoot != null)
                _healthHome = healthRoot.anchoredPosition;
            if (gameOverRoot != null)
                gameOverRoot.SetActive(false);
            if (bannerGroup != null)
                bannerGroup.alpha = 0f;
        }

        void OnEnable()
        {
            if (restartButton != null && !_restartHooked)
            {
                restartButton.onClick.AddListener(Restart);
                _restartHooked = true;
            }

            if (titan != null)
            {
                titan.Damaged += OnDamaged;
                titan.Died += OnDied;
            }

            if (waves != null)
            {
                waves.WaveAnnounced += OnWave;
                waves.FoesChanged += OnFoes;
            }
        }

        void OnDisable()
        {
            if (titan != null)
            {
                titan.Damaged -= OnDamaged;
                titan.Died -= OnDied;
            }

            if (waves != null)
            {
                waves.WaveAnnounced -= OnWave;
                waves.FoesChanged -= OnFoes;
            }
        }

        void Start()
        {
            RefreshHealth();
            if (waveValue != null)
                waveValue.text = "—";
            if (foesValue != null)
                foesValue.text = "0";
        }

        void Update()
        {
            if (_over)
            {
                var keys = Keyboard.current;
                if (keys != null && (keys.enterKey.wasPressedThisFrame || keys.spaceKey.wasPressedThisFrame))
                    Restart();
                return;
            }

            if (titan == null || healthFill == null)
                return;

            if (titan.Health01 < 0.3f)
            {
                float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 8f);
                healthFill.color = Color.Lerp(Blood, BloodHot, pulse);
            }
        }

        void OnDamaged(float amount)
        {
            RefreshHealth();
            if (amount <= 0f)
                return;
            if (healthValueRoot != null)
                PunchOnce(healthValueRoot);
            if (_shake != null)
                StopCoroutine(_shake);
            _shake = StartCoroutine(ShakeHealth());
        }

        void OnFoes(int remaining)
        {
            if (foesValue != null)
                foesValue.text = remaining.ToString();
            if (foesValueRoot != null)
                PunchOnce(foesValueRoot);
        }

        void OnWave(int number, string phrase)
        {
            if (waveValue != null)
                waveValue.text = number.ToString();
            if (waveValueRoot != null)
                PunchOnce(waveValueRoot);

            string line = string.IsNullOrEmpty(phrase) ? "WAVE " + number : "WAVE " + number + " — " + phrase;
            if (_banner != null)
                StopCoroutine(_banner);
            _banner = StartCoroutine(SlamBanner(line));
        }

        void OnDied()
        {
            // Online, the versus screen calls the match. Freezing time would stall the network too.
            if (GameMode.Versus)
                return;
            _over = true;
            if (gameOverRoot != null)
                gameOverRoot.SetActive(true);
            if (gameOverTitle != null)
                PunchOnce(gameOverTitle);
            StartCoroutine(FreezeAfterBeat());
        }

        public void Restart()
        {
            Time.timeScale = 1f;
            SceneManager.LoadScene(SceneManager.GetActiveScene().name);
        }

        void RefreshHealth()
        {
            if (titan == null)
                return;
            if (healthFill != null)
                healthFill.fillAmount = titan.Health01;
            if (healthValue != null)
                healthValue.text = Mathf.CeilToInt(titan.Health).ToString();
        }

        IEnumerator ShakeHealth()
        {
            float t = 0f;
            const float duration = 0.26f;
            while (t < duration)
            {
                t += Time.unscaledDeltaTime;
                float falloff = 1f - Mathf.Clamp01(t / duration);
                if (healthRoot != null)
                    healthRoot.anchoredPosition = _healthHome + UnityEngine.Random.insideUnitCircle * (10f * falloff);
                if (healthFill != null)
                    healthFill.color = Color.Lerp(BloodHot, Blood, Mathf.Clamp01(t / duration));
                yield return null;
            }

            if (healthRoot != null)
                healthRoot.anchoredPosition = _healthHome;
            if (healthFill != null && (titan == null || titan.Health01 >= 0.3f))
                healthFill.color = Blood;
        }

        IEnumerator SlamBanner(string line)
        {
            if (bannerText != null)
                bannerText.text = line;
            if (bannerGroup != null)
                bannerGroup.alpha = 1f;

            float t = 0f;
            const float slam = 0.2f;
            while (t < slam)
            {
                t += Time.unscaledDeltaTime;
                float k = Mathf.Clamp01(t / slam);
                float scale = Mathf.Lerp(1.65f, 1f, 1f - Mathf.Pow(1f - k, 3f));
                if (bannerRoot != null)
                {
                    bannerRoot.localScale = Vector3.one * scale;
                    float wobble = Mathf.Sin(k * Mathf.PI * 3f) * 2.2f * (1f - k);
                    bannerRoot.localEulerAngles = new Vector3(0f, 0f, -2f + wobble);
                }

                yield return null;
            }

            if (bannerRoot != null)
            {
                bannerRoot.localScale = Vector3.one;
                bannerRoot.localEulerAngles = new Vector3(0f, 0f, -2f);
            }

            yield return new WaitForSecondsRealtime(1.55f);

            t = 0f;
            while (t < 0.35f)
            {
                t += Time.unscaledDeltaTime;
                if (bannerGroup != null)
                    bannerGroup.alpha = 1f - Mathf.Clamp01(t / 0.35f);
                yield return null;
            }

            if (bannerGroup != null)
                bannerGroup.alpha = 0f;
        }

        // Spawns fire this many times a second. Restart the punch instead of stacking copies that fight over the scale.
        void PunchOnce(RectTransform target)
        {
            if (_punches.TryGetValue(target, out Coroutine running) && running != null)
                StopCoroutine(running);
            _punches[target] = StartCoroutine(Punch(target));
        }

        IEnumerator Punch(RectTransform target)
        {
            float t = 0f;
            while (t < 0.18f)
            {
                t += Time.unscaledDeltaTime;
                float s = 1f + 0.22f * Mathf.Sin(Mathf.Clamp01(t / 0.18f) * Mathf.PI);
                target.localScale = Vector3.one * s;
                yield return null;
            }

            target.localScale = Vector3.one;
        }

        IEnumerator FreezeAfterBeat()
        {
            // Leave a beat so the last bodies are still in the air when the world stops.
            yield return new WaitForSecondsRealtime(0.45f);
            Time.timeScale = 0f;
        }
    }
}
