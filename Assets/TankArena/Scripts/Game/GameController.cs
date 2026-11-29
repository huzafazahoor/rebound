using System;
using System.Collections.Generic;
using System.Diagnostics;
using TankArena.Sim;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TankArena.Game
{
    public enum Phase { Intro, Playing, RoundOver, MatchOver }

    /// <summary>
    /// Runs the game: builds each round, asks every tank's brain (AI or player) for input, steps
    /// the simulation at a fixed 60 Hz (times the speed setting) and hands the result to the views.
    /// AI vs AI is the default; the Play button, clicking a tank, or its number key hands it to the player.
    /// </summary>
    [DefaultExecutionOrder(-10)]
    public sealed class GameController : MonoBehaviour
    {
        public GameArt Art;
        public Camera Camera;

        public const float IntroTime = 1.4f;
        public const float RoundOverTime = 2.2f;
        public const float MatchOverTime = 3.5f;
        private const int MaxStepsPerFrame = 12;

        public readonly MatchRules Rules = new MatchRules();
        public readonly AiSkill[] TeamSkill = { new AiSkill(), new AiSkill() };

        public Match Match { get; private set; }
        public World World => Match?.World;
        public Phase Phase { get; private set; }
        public float PhaseTime { get; private set; }
        public float Speed { get; set; } = 1f;
        public bool Paused { get; set; }
        public bool DevView { get; set; }

        /// <summary>The tank the player drives, as (team, slot) so it carries over between rounds. Team -1 = none.</summary>
        public (int team, int slot) Driven { get; private set; } = (-1, -1);
        public bool PlayerDriving => Driven.team >= 0;
        /// <summary>Real time when the player last took a tank (the HUD shows a controls reminder after it).</summary>
        public float DriveStartedAt { get; private set; } = -100f;

        /// <summary>The tank the Dev View explains: the one under the mouse, or the last one picked.</summary>
        public int InspectedTank { get; private set; }

        /// <summary>Average AI time per simulation tick, all tanks together (ms).</summary>
        public float AiMsPerTick { get; private set; }

        /// <summary>The AI that drives (or would drive) each tank this round; kept even while the player drives.</summary>
        public TacticalAi[] Ais { get; private set; } = Array.Empty<TacticalAi>();

        public event Action RoundStarted;

        /// <summary>Set by the HUD: true while the pointer is over one of its buttons.</summary>
        public Func<bool> PointerOverHud = () => false;

        private readonly List<TankView> _tankViews = new List<TankView>();
        private readonly Stopwatch _aiWatch = new Stopwatch();
        private ITankBrain[] _brains = Array.Empty<ITankBrain>();
        private TankInput[] _inputs = Array.Empty<TankInput>();
        private TeamBoard[] _boards = { new TeamBoard(), new TeamBoard() };
        private PlayerBrain _player;
        private ArenaView _arena;
        private ShellsView _shells;
        private EffectsView _effects;
        private Transform _tankRoot;
        private float _accumulator;
        private float _alpha;
        private Vector3 _cameraBase;

        public float Alpha => _alpha;
        public IReadOnlyList<TankView> TankViews => _tankViews;

        private void Awake()
        {
            Application.targetFrameRate = 60;
            if (Camera == null) Camera = Camera.main;
            _player = new PlayerBrain(Camera) { PointerOverHud = () => PointerOverHud() };

            _arena = new GameObject("ArenaView").AddComponent<ArenaView>();
            _arena.transform.SetParent(transform, false);
            _shells = new GameObject("ShellsView").AddComponent<ShellsView>();
            _shells.transform.SetParent(transform, false);
            _shells.Init(Art);
            _effects = new GameObject("EffectsView").AddComponent<EffectsView>();
            _effects.transform.SetParent(transform, false);
            _effects.Init(Art);
            _tankRoot = new GameObject("Tanks").transform;
            _tankRoot.SetParent(transform, false);

            Match = new Match(Rules, InitialSeed());
            StartRound();
        }

        /// <summary>?seed=123 in the page URL replays a match; otherwise every visit is new.</summary>
        private static ulong InitialSeed()
        {
            string url = Application.absoluteURL;
            int i = string.IsNullOrEmpty(url) ? -1 : url.IndexOf("seed=", StringComparison.OrdinalIgnoreCase);
            if (i >= 0)
            {
                string digits = "";
                for (int j = i + 5; j < url.Length && char.IsDigit(url[j]); j++) digits += url[j];
                if (ulong.TryParse(digits, out ulong s)) return s;
            }
            // Unity seeds its Random from the clock at startup. (DateTime ticks only change per
            // millisecond in browsers, which left very few distinct seeds.)
            return (ulong)UnityEngine.Random.Range(1, 1_000_000);
        }

        // ------------------------------------------------------------------ round flow

        public void StartRound() => BuildRound(Match.StartNextRound());

        /// <summary>Restarts the current round on the same map.</summary>
        public void ReplayRound() => BuildRound(Match.ReplayRound());

        public void NewMatch(ulong? seed = null)
        {
            Match.Restart(seed ?? (ulong)UnityEngine.Random.Range(1, 1_000_000));
            StartRound();
        }

        private void BuildRound(World world)
        {
            _arena.Build(Art, world.Map, Match.RoundSeed);
            _shells.Clear();
            foreach (TankView v in _tankViews) Destroy(v.gameObject);
            _tankViews.Clear();

            _brains = new ITankBrain[world.Tanks.Count];
            _inputs = new TankInput[world.Tanks.Count];
            _boards = new[] { new TeamBoard(), new TeamBoard() };
            Ais = new TacticalAi[world.Tanks.Count];
            foreach (Tank t in world.Tanks)
            {
                var view = new GameObject("Tank").AddComponent<TankView>();
                view.transform.SetParent(_tankRoot, false);
                view.Init(Art, t);
                _tankViews.Add(view);
                Ais[t.Id] = TacticalAi.ForTank(t, Match.RoundSeed, TeamSkill[t.Team], _boards[t.Team]);
                _brains[t.Id] = Ais[t.Id];
            }

            if (PlayerDriving)
            {
                Tank t = FindTank(Driven.team, Driven.slot);
                if (t != null) _brains[t.Id] = _player;
                else Driven = (-1, -1);
            }
            if (InspectedTank >= world.Tanks.Count) InspectedTank = 0;

            _accumulator = 0f;
            SetPhase(Phase.Intro);
            FitCamera();
            RoundStarted?.Invoke();
        }

        private Tank FindTank(int team, int slot)
        {
            foreach (Tank t in World.Tanks)
                if (t.Team == team && t.Slot == slot) return t;
            return null;
        }

        private void SetPhase(Phase p)
        {
            Phase = p;
            PhaseTime = 0f;
        }

        // ------------------------------------------------------------------ player takeover

        public void Drive(Tank tank)
        {
            Release();
            if (tank == null || !tank.Alive) return;
            Driven = (tank.Team, tank.Slot);
            _brains[tank.Id] = _player;
            _player.SuppressFire = true;   // the click that picked the tank is not a shot
            DriveStartedAt = Time.unscaledTime;
            InspectedTank = tank.Id;
        }

        /// <summary>The Play button: take the first blue tank that's still alive.</summary>
        public void DriveFirstBlue() => Drive(FirstAlive(0) ?? FirstAlive(1));

        public void Release()
        {
            if (!PlayerDriving) return;
            Tank t = FindTank(Driven.team, Driven.slot);
            if (t != null) _brains[t.Id] = Ais[t.Id];
            Driven = (-1, -1);
        }

        public bool IsDriven(Tank t) => t.Team == Driven.team && t.Slot == Driven.slot;

        public Tank DrivenTank => PlayerDriving ? FindTank(Driven.team, Driven.slot) : null;

        private void HandleInput()
        {
            Keyboard kb = Keyboard.current;
            Mouse mouse = Mouse.current;
            Gamepad pad = Gamepad.current;

            if (_player.SuppressFire && (mouse == null || !mouse.leftButton.isPressed)) _player.SuppressFire = false;

            if (kb != null)
            {
                if (kb.escapeKey.wasPressedThisFrame || kb.backspaceKey.wasPressedThisFrame) Release();
                if (kb.enterKey.wasPressedThisFrame && !PlayerDriving) DriveFirstBlue();
                for (int i = 0; i < 8; i++)
                {
                    var key = kb[Key.Digit1 + i];
                    if (key.wasPressedThisFrame && i < World.Tanks.Count) Drive(World.Tanks[i]);
                }
                if (kb.tabKey.wasPressedThisFrame) DevView = !DevView;
                if (kb.fKey.wasPressedThisFrame) CycleSpeed();
                if (kb.pKey.wasPressedThisFrame) Paused = !Paused;
            }

            if (pad != null)
            {
                if (pad.startButton.wasPressedThisFrame)
                {
                    if (PlayerDriving) Release();
                    else DriveFirstBlue();
                }
                if (pad.selectButton.wasPressedThisFrame) DevView = !DevView;
            }

            Vector3 mouseWorld = Vector3.zero;
            if (mouse != null)
            {
                Vector2 mp = mouse.position.ReadValue();
                mouseWorld = Camera.ScreenToWorldPoint(new Vector3(mp.x, mp.y, -Camera.transform.position.z));
            }

            // Dev View explains whichever tank is under the mouse.
            Tank hovered = mouse != null ? TankAt(mouseWorld, 0.9f) : null;
            if (hovered != null && !PlayerDriving) InspectedTank = hovered.Id;

            // Clicking a tank takes it over (only while not already driving, so clicks can shoot).
            if (!PlayerDriving && mouse != null && mouse.leftButton.wasPressedThisFrame && !PointerOverHud())
            {
                Tank clicked = TankAt(mouseWorld, 0.6f);
                if (clicked != null) Drive(clicked);
            }
        }

        public void CycleSpeed() => Speed = Speed >= 4f ? 0.5f : Speed * 2f;

        private Tank TankAt(Vector3 world, float radius)
        {
            Tank best = null;
            float bestSq = radius * radius;
            foreach (Tank t in World.Tanks)
            {
                if (!t.Alive) continue;
                float d = Vector2.SqrMagnitude(_tankViews[t.Id].Position - world);
                if (d < bestSq) { bestSq = d; best = t; }
            }
            return best;
        }

        private Tank FirstAlive(int team)
        {
            foreach (Tank t in World.Tanks) if (t.Team == team && t.Alive) return t;
            return null;
        }

        // ------------------------------------------------------------------ frame loop

        private void Update()
        {
            if (World == null) return;
            HandleInput();

            float dt = Paused ? 0f : Time.deltaTime;
            PhaseTime += dt;

            switch (Phase)
            {
                case Phase.Intro:
                    if (PhaseTime >= IntroTime) SetPhase(Phase.Playing);
                    break;

                case Phase.Playing:
                    StepSimulation(dt * Speed);
                    if (World.IsOver)
                    {
                        Match.RecordRound();
                        SetPhase(Match.IsOver ? Phase.MatchOver : Phase.RoundOver);
                    }
                    break;

                case Phase.RoundOver:
                    if (PhaseTime * Speed >= RoundOverTime) StartRound();
                    break;

                case Phase.MatchOver:
                    if (PhaseTime * Mathf.Max(1f, Speed) >= MatchOverTime) NewMatch();
                    break;
            }

            Render();
        }

        private void StepSimulation(float dt)
        {
            _accumulator += dt;
            int steps = 0;
            while (_accumulator >= World.Dt && steps < MaxStepsPerFrame)
            {
                _aiWatch.Restart();
                foreach (Tank t in World.Tanks)
                {
                    if (!t.Alive) { _inputs[t.Id] = default; continue; }
                    _inputs[t.Id] = _brains[t.Id].Think(World, t);
                    // The tank's own AI keeps thinking while the player drives, so the Dev View can
                    // still show what it would do.
                    if (_brains[t.Id] != Ais[t.Id]) Ais[t.Id].Think(World, t);
                }
                float ms = (float)_aiWatch.Elapsed.TotalMilliseconds;
                AiMsPerTick = Mathf.Lerp(AiMsPerTick, ms, 0.05f);

                World.Step(_inputs);
                foreach (SimEvent e in World.Events)
                {
                    _effects.Handle(World, e);
                    if (e.Type == SimEventType.CrateBroken) _arena.BreakCrate(e.CellX, e.CellY);
                }

                _accumulator -= World.Dt;
                steps++;
                if (World.IsOver) { _accumulator = 0f; break; }
            }
            if (steps == MaxStepsPerFrame) _accumulator = 0f;   // too slow to keep up: drop time rather than spiral
            _alpha = Mathf.Clamp01(_accumulator / World.Dt);
        }

        private void Render()
        {
            foreach (Tank t in World.Tanks)
                _tankViews[t.Id].Render(t, _alpha, IsDriven(t), Rules.MaxHp);
            _shells.Render(World, _alpha);

            FitCamera();
            Vector2 shake = UnityEngine.Random.insideUnitCircle * (_effects.Shake * 0.18f);
            Camera.transform.position = _cameraBase + (Vector3)shake;
        }

        /// <summary>Screen pixels the HUD uses at the top and bottom (set by the HUD every frame).</summary>
        public float HudTopPixels { get; set; } = 70f;
        public float HudBottomPixels { get; set; } = 80f;

        /// <summary>Frames the whole arena in the band of screen between the HUD's top and bottom strips.</summary>
        private void FitCamera()
        {
            if (Camera == null || World == null) return;
            float w = World.Map.Width, h = World.Map.Height;
            const float margin = 0.3f;
            float screenH = Mathf.Max(1f, Screen.height);
            float aspect = Mathf.Max(0.3f, Camera.aspect);
            float band = Mathf.Max(screenH * 0.4f, screenH - HudTopPixels - HudBottomPixels);

            // World height the camera must show so the arena fills the band (or the full width, if that's tighter).
            float viewH = Mathf.Max((h + 0.2f) * screenH / band, (w + margin * 2f) / aspect);
            Camera.orthographic = true;
            Camera.orthographicSize = viewH * 0.5f;

            // The band's centre sits (top - bottom) / 2 pixels below the screen centre; shift the camera to match.
            float unitsPerPixel = viewH / screenH;
            _cameraBase = new Vector3(w * 0.5f, h * 0.5f + (HudTopPixels - HudBottomPixels) * 0.5f * unitsPerPixel, -10f);
        }
    }
}
