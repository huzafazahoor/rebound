using System.Collections.Generic;
using TankArena.Sim;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TankArena.Game
{
    /// <summary>
    /// Plays the game's sounds (all synthesised by Tools/make_sounds.py) from simulation events and
    /// phase changes. A small pool of voices, a per-sound cooldown and pitch jitter keep a busy 8-tank
    /// fight at 4x speed from turning into noise. M or the HUD's sound button mutes everything.
    /// </summary>
    public sealed class GameSfx : MonoBehaviour
    {
        private const string MutedKey = "rebound.muted";
        private const int VoiceCount = 12;

        public GameController Game;
        public AudioClip Fire, Bounce, Hit, Explode, Crate, Clash, Fizzle, Go, Round, Match, Take, Click;

        public static bool Muted { get; private set; }

        private static GameSfx _instance;
        private AudioSource[] _voices;
        private int _next;
        private readonly Dictionary<AudioClip, float> _lastPlayed = new Dictionary<AudioClip, float>();
        private Phase _phase;
        private bool _wasDriving;

        private void Awake()
        {
            _instance = this;
            _voices = new AudioSource[VoiceCount];
            for (int i = 0; i < VoiceCount; i++)
            {
                AudioSource s = gameObject.AddComponent<AudioSource>();
                s.playOnAwake = false;
                s.spatialBlend = 0f;
                _voices[i] = s;
            }
            Muted = PlayerPrefs.GetInt(MutedKey, 0) == 1;
            AudioListener.volume = Muted ? 0f : 1f;
        }

        private void OnEnable() { if (Game != null) Game.SimEventRaised += OnSimEvent; }
        private void OnDisable() { if (Game != null) Game.SimEventRaised -= OnSimEvent; }

        public static void ToggleMute()
        {
            Muted = !Muted;
            AudioListener.volume = Muted ? 0f : 1f;
            PlayerPrefs.SetInt(MutedKey, Muted ? 1 : 0);
            PlayerPrefs.Save();
            if (!Muted) UiClick();
        }

        /// <summary>The soft tick every button makes when pressed.</summary>
        public static void UiClick()
        {
            if (_instance != null) _instance.Play(_instance.Click, 0.5f, 1f, 0f, 0.03f);
        }

        private void Update()
        {
            if (Game == null || Game.World == null) return;
            Keyboard kb = Keyboard.current;
            if (kb != null && kb.mKey.wasPressedThisFrame && !Game.UiModal()) ToggleMute();

            if (Game.Phase != _phase)
            {
                Phase from = _phase;
                _phase = Game.Phase;
                if (_phase == Phase.Playing && from == Phase.Intro) Play(Go, 0.55f, 1f, 0f, 0.2f);
                else if (_phase == Phase.RoundOver) Play(Round, 0.6f, 1f, 0f, 0.2f);
                else if (_phase == Phase.MatchOver) Play(Match, 0.7f, 1f, 0f, 0.2f);
            }

            bool driving = Game.PlayerDriving;
            if (driving && !_wasDriving) Play(Take, 0.6f, 1f, 0f, 0.1f);
            _wasDriving = driving;
        }

        private void OnSimEvent(SimEvent e)
        {
            World w = Game.World;
            float pan = Mathf.Clamp(e.Pos.X / Mathf.Max(1f, w.Map.Width) * 2f - 1f, -1f, 1f) * 0.6f;
            switch (e.Type)
            {
                case SimEventType.ShellFired:
                    bool mine = Game.IsDriven(w.Tanks[e.A]);
                    pan = Mathf.Clamp(w.Tanks[e.A].Pos.X / Mathf.Max(1f, w.Map.Width) * 2f - 1f, -1f, 1f) * 0.6f;
                    Play(Fire, mine ? 0.9f : 0.5f, Jitter(0.08f), pan, 0.04f);
                    break;
                case SimEventType.ShellBounced: Play(Bounce, 0.3f, Jitter(0.12f), pan, 0.03f); break;
                case SimEventType.ShellExpired: Play(Fizzle, 0.25f, Jitter(0.1f), pan, 0.05f); break;
                case SimEventType.CrateBroken: Play(Crate, 0.7f, Jitter(0.1f), pan, 0.05f); break;
                case SimEventType.ShellsCollided: Play(Clash, 0.6f, Jitter(0.1f), pan, 0.05f); break;
                case SimEventType.TankHit: Play(Hit, 0.75f, Jitter(0.06f), pan, 0.04f); break;
                case SimEventType.TankDestroyed: Play(Explode, 1f, Jitter(0.08f), pan, 0.06f); break;
            }
        }

        private static float Jitter(float amount) => 1f + Random.Range(-amount, amount);

        /// <summary>
        /// Plays on a free voice (or the oldest one). A sound that played less than <paramref name="cooldown"/>
        /// seconds ago is skipped, so twenty bounces in one frame make one ping, not a roar.
        /// </summary>
        private void Play(AudioClip clip, float volume, float pitch, float pan, float cooldown)
        {
            if (clip == null || Muted) return;
            float now = Time.unscaledTime;
            if (_lastPlayed.TryGetValue(clip, out float last) && now - last < cooldown) return;
            _lastPlayed[clip] = now;

            AudioSource voice = null;
            for (int i = 0; i < VoiceCount && voice == null; i++)
            {
                AudioSource v = _voices[(_next + i) % VoiceCount];
                if (!v.isPlaying) voice = v;
            }
            if (voice == null) voice = _voices[_next];
            _next = (_next + 1) % VoiceCount;

            voice.clip = clip;
            voice.volume = volume;
            voice.pitch = pitch;
            voice.panStereo = pan;
            voice.Play();
        }
    }
}
