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

        /// <summary>The rules the simulation reads every tick; live settings are edited here directly.</summary>
        public readonly MatchRules Rules = new MatchRules();
        /// <summary>Settings that rebuild the arena (team size, HP, crates...), staged until the next round.</summary>
        public readonly MatchRules NextRound = new MatchRules();
        /// <summary>Each team's AI sliders. The AIs hold these objects, so edits apply instantly.</summary>
        public readonly AiSkill[] TeamSkill = { new AiSkill(), new AiSkill() };
        /// <summary>When on, every new match rolls fresh AI sliders for both teams.</summary>
        public bool RandomAiEachMatch { get; set; } = true;

        /// <summary>Callsigns and personalities for every slot, fixed for the whole match.</summary>
        public Lineup Lineup { get; private set; }
        public MatchStats Stats { get; } = new MatchStats();
        /// <summary>True once the player has driven a tank this match (results then wait for them).</summary>
        public bool PlayerPlayedThisMatch { get; private set; }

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
        /// <summary>A new match has its line-up and AI; round 1 is built and waiting in its intro.</summary>
        public event Action MatchStarted;
        /// <summary>A team has won the match. With <see cref="HoldMatchOver"/> set, the game waits for the UI.</summary>
        public event Action MatchFinished;
        /// <summary>Every simulation event, as it happens (kill streak banners listen to this).</summary>
        public event Action<SimEvent> SimEventRaised;

        /// <summary>Set by the UI: true while the pointer is over a button or panel.</summary>
        public Func<bool> PointerOverHud = () => false;
        /// <summary>Set by the UI: true while a panel is open that Esc should close first.</summary>
        public Func<bool> UiOwnsEscape = () => false;
        /// <summary>Set by the UI: true while a full-screen screen (VS, results) takes all input.</summary>
        public Func<bool> UiModal = () => false;

        /// <summary>Keeps the round intro from running (the VS screen is showing).</summary>
        public bool HoldIntro { get; set; }
        /// <summary>When set, a finished match waits for <see cref="NewMatch"/> or <see cref="Rematch"/>.</summary>
        public bool HoldMatchOver { get; set; }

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

            ulong seed = InitialSeed();
            Match = new Match(Rules, seed);
            SetUpTeams(seed, newTeams: true);
            StartRound();
        }

        /// <summary>
        /// Picks the line-up (and, if random AI is on, both teams' sliders) for a match. Everything
        /// comes from the match seed, so ?seed= replays the same teams on the same maps.
        /// </summary>
        private void SetUpTeams(ulong seed, bool newTeams)
        {
            if (newTeams || Lineup == null) Lineup = new Lineup(Rng.Derive(seed, 77));
            if (newTeams && RandomAiEachMatch)
            {
                var rng = new Rng(Rng.Derive(seed, 78));
                TeamSkill[0].CopyFrom(AiSkill.Roll(rng));
                TeamSkill[1].CopyFrom(AiSkill.Roll(rng));
            }
            Stats.Reset();
            PlayerPlayedThisMatch = PlayerDriving;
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

        public void StartRound()
        {
            Rules.ApplyRoundSettings(NextRound);
            BuildRound(Match.StartNextRound());
        }

        /// <summary>Restarts the current round on the same map seed, with any staged settings.</summary>
        public void ReplayRound()
        {
            Rules.ApplyRoundSettings(NextRound);
            BuildRound(Match.ReplayRound());
        }

        /// <summary>A new match with new teams (new AI sliders too, if random AI is on).</summary>
        public void NewMatch(ulong? seed = null) => BeginMatch(seed ?? NewSeed(), newTeams: true);

        /// <summary>A new match on new maps with the same squads and AI sliders.</summary>
        public void Rematch() => BeginMatch(NewSeed(), newTeams: false);

        private static ulong NewSeed() => (ulong)UnityEngine.Random.Range(1, 1_000_000);

        private void BeginMatch(ulong seed, bool newTeams)
        {
            Match.Restart(seed);
            SetUpTeams(seed, newTeams);
            StartRound();
            MatchStarted?.Invoke();
        }

        /// <summary>Rolls new AI sliders for one team (the tuning panel's Randomise button).</summary>
        public void RandomiseTeam(int team)
        {
            var rng = new Rng((ulong)UnityEngine.Random.Range(1, int.MaxValue));
            TeamSkill[team].CopyFrom(AiSkill.Roll(rng));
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
                // The personality belongs to the slot for the whole match; the AI's own dice change per round.
                Ais[t.Id] = new TacticalAi(TeamSkill[t.Team], Lineup.Get(t.Team, t.Slot),
                    Rng.Derive(Match.RoundSeed, 1000UL + (ulong)t.Id), _boards[t.Team]);
                _brains[t.Id] = Ais[t.Id];
            }
            Stats.BeginRound(world);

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
            PlayerPlayedThisMatch = true;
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
            if (UiModal()) return;

            if (kb != null)
            {
                if ((kb.escapeKey.wasPressedThisFrame && !UiOwnsEscape()) || kb.backspaceKey.wasPressedThisFrame) Release();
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
            if (!(Phase == Phase.Intro && HoldIntro)) PhaseTime += dt;

            switch (Phase)
            {
                case Phase.Intro:
                    if (!HoldIntro && PhaseTime >= IntroTime) SetPhase(Phase.Playing);
                    break;

                case Phase.Playing:
                    StepSimulation(dt * Speed);
                    if (World.IsOver)
                    {
                        Match.RecordRound();
                        SetPhase(Match.IsOver ? Phase.MatchOver : Phase.RoundOver);
                        if (Match.IsOver) MatchFinished?.Invoke();
                    }
                    break;

                case Phase.RoundOver:
                    if (PhaseTime * Speed >= RoundOverTime) StartRound();
                    break;

                case Phase.MatchOver:
                    if (!HoldMatchOver && PhaseTime * Mathf.Max(1f, Speed) >= MatchOverTime) NewMatch();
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
                    Stats.Observe(e);
                    if (e.Type == SimEventType.CrateBroken) _arena.BreakCrate(e.CellX, e.CellY);
                    SimEventRaised?.Invoke(e);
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

        /// <summary>Screen pixels the UI covers on each side (set by the HUD every frame; panels add to the sides).</summary>
        public float HudTopPixels { get; set; } = 70f;
        public float HudBottomPixels { get; set; } = 80f;
        public float HudLeftPixels { get; set; }
        public float HudRightPixels { get; set; }

        private Vector4 _insets = new Vector4(-1f, 0, 0, 0);   // left, right, top, bottom, eased

        /// <summary>
        /// Frames the whole arena in the part of the screen the UI leaves free. When a side panel opens
        /// the arena glides over rather than jumping.
        /// </summary>
        private void FitCamera()
        {
            if (Camera == null || World == null) return;
            var target = new Vector4(HudLeftPixels, HudRightPixels, HudTopPixels, HudBottomPixels);
            _insets = _insets.x < 0f ? target : Vector4.Lerp(_insets, target, 1f - Mathf.Exp(-Time.unscaledDeltaTime * 10f));

            float w = World.Map.Width, h = World.Map.Height;
            const float margin = 0.3f;
            float screenW = Mathf.Max(1f, Screen.width), screenH = Mathf.Max(1f, Screen.height);
            float bandW = Mathf.Max(screenW * 0.4f, screenW - _insets.x - _insets.y);
            float bandH = Mathf.Max(screenH * 0.4f, screenH - _insets.z - _insets.w);

            // World units per pixel so the arena fits the free band in both directions.
            float unitsPerPixel = Mathf.Max((h + 0.2f) / bandH, (w + margin * 2f) / bandW);
            Camera.orthographic = true;
            Camera.orthographicSize = unitsPerPixel * screenH * 0.5f;

            // Put the arena's centre on the band's centre.
            _cameraBase = new Vector3(
                w * 0.5f - (_insets.x - _insets.y) * 0.5f * unitsPerPixel,
                h * 0.5f + (_insets.z - _insets.w) * 0.5f * unitsPerPixel, -10f);
        }
    }
}
