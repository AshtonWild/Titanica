using UnityEngine;

namespace Titanica
{
    /// <summary>
    /// Music and the few sound effects. Builds itself once and survives scene reloads.
    /// The title screen plays Run With Kalle; a match alternates Caketown and The Dark Amulet.
    /// Clips live in Resources/Audio.
    /// </summary>
    public class GameAudio : MonoBehaviour
    {
        const float MusicVolume = 0.45f;
        const float FadeSeconds = 1.5f;

        static GameAudio _instance;

        AudioClip _menuSong;
        AudioClip[] _battleSongs;
        AudioClip _boom;
        AudioClip _bones;
        AudioClip _roar;
        AudioClip _growl;
        AudioClip _flick;
        // The roar file holds several roars back to back: start and length of each, in seconds.
        readonly System.Collections.Generic.List<Vector2> _roars = new System.Collections.Generic.List<Vector2>();
        AudioSource _roarSource;
        AudioSource _growlSource;
        Transform _growlFollow;

        // Two music players so one can fade out while the other fades in.
        AudioSource _musicA;
        AudioSource _musicB;
        AudioSource _sfx2D;
        AudioSource[] _sfx3D;
        int _nextSfx;

        bool _wasMenu;
        int _battleIndex;
        float _bonesWindowStart;
        int _bonesInWindow;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (_instance != null)
                return;
            var go = new GameObject("GameAudio");
            DontDestroyOnLoad(go);
            _instance = go.AddComponent<GameAudio>();
        }

        void Awake()
        {
            _menuSong = Resources.Load<AudioClip>("Audio/run_with_kalle");
            _battleSongs = new[]
            {
                Resources.Load<AudioClip>("Audio/Caketown 1"),
                Resources.Load<AudioClip>("Audio/The Dark Amulet")
            };
            _boom = Resources.Load<AudioClip>("Audio/smash_boom");
            _bones = Resources.Load<AudioClip>("Audio/bones-2");
            _roar = Resources.Load<AudioClip>("Audio/troll-roars");
            _growl = Resources.Load<AudioClip>("Audio/troll-idle-noises");
            FindRoars();
            _flick = MakeFlick();

            _musicA = MakeSource(0f);
            _musicB = MakeSource(0f);
            _sfx2D = MakeSource(0f);
            _sfx3D = new AudioSource[8];
            for (int i = 0; i < _sfx3D.Length; i++)
            {
                var go = new GameObject("Sfx" + i);
                go.transform.SetParent(transform, false);
                var s = go.AddComponent<AudioSource>();
                s.playOnAwake = false;
                s.spatialBlend = 0.75f;
                s.rolloffMode = AudioRolloffMode.Logarithmic;
                s.minDistance = 8f;
                s.maxDistance = 250f;
                s.dopplerLevel = 0f;
                _sfx3D[i] = s;
            }

            _roarSource = MakeSpatial("Roar", 20f);
            _growlSource = MakeSpatial("Growl", 14f);
            _growlSource.loop = true;

            _wasMenu = GameMode.InMenu;
            _battleIndex = Random.Range(0, _battleSongs.Length);
            StartSong(_wasMenu ? _menuSong : NextBattleSong());
        }

        AudioSource MakeSpatial(string name, float minDistance)
        {
            var go = new GameObject(name);
            go.transform.SetParent(transform, false);
            var s = go.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.spatialBlend = 0.6f;
            s.rolloffMode = AudioRolloffMode.Logarithmic;
            s.minDistance = minDistance;
            s.maxDistance = 300f;
            s.dopplerLevel = 0f;
            return s;
        }

        /// <summary>Splits the roar recording at its quiet gaps, so each press plays one whole roar.</summary>
        void FindRoars()
        {
            if (_roar == null || _roar.loadType != AudioClipLoadType.DecompressOnLoad)
                return;
            int channels = _roar.channels;
            var data = new float[_roar.samples * channels];
            if (!_roar.GetData(data, 0))
                return;

            int window = _roar.frequency / 20;
            int windows = _roar.samples / window;
            var level = new float[windows];
            float peak = 0f;
            for (int w = 0; w < windows; w++)
            {
                float sum = 0f;
                for (int i = w * window * channels; i < (w + 1) * window * channels; i++)
                    sum += data[i] * data[i];
                level[w] = Mathf.Sqrt(sum / (window * channels));
                peak = Mathf.Max(peak, level[w]);
            }

            float loud = peak * 0.12f;
            int start = -1;
            int quiet = 0;
            for (int w = 0; w <= windows; w++)
            {
                bool on = w < windows && level[w] > loud;
                if (on)
                {
                    if (start < 0)
                        start = w;
                    quiet = 0;
                    continue;
                }

                if (start < 0)
                    continue;
                // A short dip inside a roar is a breath, not the end of it.
                quiet++;
                if (quiet < 5 && w < windows)
                    continue;
                int end = w - quiet + 1;
                float seconds = (end - start) / 20f;
                if (seconds > 0.6f)
                    _roars.Add(new Vector2(Mathf.Max(0f, start / 20f - 0.05f), seconds + 0.25f));
                start = -1;
                quiet = 0;
            }
        }

        AudioSource MakeSource(float blend)
        {
            var s = gameObject.AddComponent<AudioSource>();
            s.playOnAwake = false;
            s.spatialBlend = blend;
            return s;
        }

        void Update()
        {
            bool menu = GameMode.InMenu;
            if (menu != _wasMenu)
            {
                _wasMenu = menu;
                StartSong(menu ? _menuSong : NextBattleSong());
            }
            else if (!menu && !Current.isPlaying && !Current.loop)
            {
                // A battle song finished: on to the other one.
                StartSong(NextBattleSong());
            }

            float step = Time.unscaledDeltaTime / FadeSeconds;
            _musicA.volume = Mathf.MoveTowards(_musicA.volume, _musicA == Current ? MusicVolume : 0f, step * MusicVolume);
            _musicB.volume = Mathf.MoveTowards(_musicB.volume, _musicB == Current ? MusicVolume : 0f, step * MusicVolume);
            if (Other.isPlaying && Other.volume <= 0f)
                Other.Stop();
        }

        AudioSource Current => _musicAIsCurrent ? _musicA : _musicB;
        AudioSource Other => Current == _musicA ? _musicB : _musicA;
        bool _musicAIsCurrent = true;

        AudioClip NextBattleSong()
        {
            AudioClip clip = _battleSongs[_battleIndex % _battleSongs.Length];
            _battleIndex++;
            return clip;
        }

        void StartSong(AudioClip clip)
        {
            if (clip == null)
                return;
            _musicAIsCurrent = !_musicAIsCurrent;
            AudioSource next = _musicAIsCurrent ? _musicA : _musicB;
            next.clip = clip;
            // The menu song loops; battle songs play through and hand over to the next.
            next.loop = clip == _menuSong;
            next.volume = 0f;
            next.Play();
        }

        /// <summary>The fist (or a clap) hits. Loud and close when this player is the giant.</summary>
        public static void Boom(Vector3 point)
        {
            if (_instance == null || _instance._boom == null)
                return;
            float volume = GameMode.InMenu ? 0.45f : 1f;
            float pitch = Random.Range(0.9f, 1.05f);
            if (GameMode.IsMage)
                _instance.PlayAt(_instance._boom, point, volume, pitch);
            else
            {
                _instance._sfx2D.pitch = pitch;
                _instance._sfx2D.PlayOneShot(_instance._boom, volume);
            }
        }

        /// <summary>A skeleton bursts into bones.</summary>
        public static void Bones(Vector3 point)
        {
            if (_instance == null || _instance._bones == null)
                return;
            // One slam can shatter a dozen at once. A few rattles sell it; a dozen stack into noise.
            float now = Time.unscaledTime;
            if (now - _instance._bonesWindowStart > 0.12f)
            {
                _instance._bonesWindowStart = now;
                _instance._bonesInWindow = 0;
            }
            if (_instance._bonesInWindow >= 3)
                return;
            _instance._bonesInWindow++;
            float volume = GameMode.InMenu ? 0.4f : 0.85f;
            _instance.PlayAt(_instance._bones, point, volume, Random.Range(0.85f, 1.15f));
        }

        /// <summary>The titan's roar: one whole roar from the recording, loud everywhere on the field.</summary>
        public static void Roar(Vector3 point)
        {
            if (_instance == null || _instance._roar == null)
                return;
            AudioSource s = _instance._roarSource;
            s.transform.position = point;
            s.clip = _instance._roar;
            s.volume = 1f;
            s.pitch = Random.Range(0.92f, 1.02f);
            var roars = _instance._roars;
            if (roars.Count == 0)
            {
                s.time = 0f;
                s.Play();
                s.SetScheduledEndTime(AudioSettings.dspTime + 2.2f);
                return;
            }

            Vector2 pick = roars[Random.Range(0, roars.Count)];
            s.time = pick.x;
            s.Play();
            s.SetScheduledEndTime(AudioSettings.dspTime + pick.y / s.pitch);
        }

        /// <summary>The rage growl loops on the titan until rage ends.</summary>
        public static void RageLoop(bool on, Transform follow)
        {
            if (_instance == null || _instance._growl == null)
                return;
            AudioSource s = _instance._growlSource;
            _instance._growlFollow = on ? follow : null;
            if (on)
            {
                s.clip = _instance._growl;
                s.volume = 0.8f;
                if (!s.isPlaying)
                    s.Play();
            }
            else
            {
                s.Stop();
            }
        }

        /// <summary>A card turning over: a small, high knock.</summary>
        public static void CardFlip()
        {
            if (_instance == null || _instance._boom == null)
                return;
            _instance._sfx2D.pitch = 2.4f;
            _instance._sfx2D.PlayOneShot(_instance._boom, 0.35f);
        }

        /// <summary>A card snapped off the deck and skidding onto the table.</summary>
        public static void CardDeal(float volume = 0.7f)
        {
            if (_instance == null || _instance._flick == null)
                return;
            _instance._sfx2D.pitch = Random.Range(0.9f, 1.12f);
            _instance._sfx2D.PlayOneShot(_instance._flick, volume);
        }

        /// <summary>
        /// A card flick, made here so there is no file to find: a sharp snap, then a short papery whoosh that
        /// rises and falls in brightness as the card slides.
        /// </summary>
        static AudioClip MakeFlick()
        {
            const int rate = 44100;
            int length = (int)(rate * 0.16f);
            var data = new float[length];
            var noise = new System.Random(7);
            float low = 0f, prev = 0f;
            for (int i = 0; i < length; i++)
            {
                float t = i / (float)rate;
                float white = (float)(noise.NextDouble() * 2.0 - 1.0);
                // Band-limit the hiss: a soft low-pass, then take the high part off it so it sounds like paper, not wind.
                low += (white - low) * 0.35f;
                float band = low - prev;
                prev = low;
                float snap = t < 0.004f ? (1f - t / 0.004f) * white : 0f;
                float swish = Mathf.Exp(-t * 32f) * (0.6f + 0.4f * Mathf.Sin(t * 90f));
                float attack = Mathf.Clamp01(t / 0.003f);
                data[i] = Mathf.Clamp(snap * 0.9f + band * 2.6f * swish * attack, -1f, 1f);
            }

            AudioClip clip = AudioClip.Create("CardFlick", length, 1, rate, false);
            clip.SetData(data, 0);
            return clip;
        }

        /// <summary>Rock on rock: a block, a cracked-off limb, the golem's stomp.</summary>
        public static void Crack(Vector3 point, float volume = 0.9f)
        {
            if (_instance == null || _instance._boom == null)
                return;
            _instance.PlayAt(_instance._boom, point, volume, Random.Range(1.5f, 1.8f));
            if (_instance._flick != null)
                _instance.PlayAt(_instance._flick, point, volume, Random.Range(0.35f, 0.5f));
        }

        /// <summary>A heavy footfall from something bigger than the titan.</summary>
        public static void Stomp(Vector3 point)
        {
            if (_instance == null || _instance._boom == null)
                return;
            _instance.PlayAt(_instance._boom, point, 1f, Random.Range(0.6f, 0.7f));
        }

        /// <summary>A boulder hitting the ground: the boom, smaller and higher.</summary>
        public static void Thud(Vector3 point)
        {
            if (_instance == null || _instance._boom == null)
                return;
            _instance.PlayAt(_instance._boom, point, GameMode.InMenu ? 0.3f : 0.7f, Random.Range(1.15f, 1.35f));
        }

        void LateUpdate()
        {
            if (_growlFollow != null)
                _growlSource.transform.position = _growlFollow.position + Vector3.up * 7f;
            else if (_growlSource != null && _growlSource.isPlaying)
                _growlSource.Stop();
        }

        void PlayAt(AudioClip clip, Vector3 point, float volume, float pitch)
        {
            AudioSource s = _sfx3D[_nextSfx];
            _nextSfx = (_nextSfx + 1) % _sfx3D.Length;
            s.transform.position = point;
            s.pitch = pitch;
            s.clip = clip;
            s.volume = volume;
            s.Play();
        }
    }
}
