using System.Collections.Generic;
using System.Text;
using GameKit.UIArchitecture;
using TankArena.Sim;
using TMPro;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.UI;
using static TankArena.Game.Ui.UiBuild;

namespace TankArena.Game.Ui
{
    /// <summary>What every view gets when GameKit's UiManager shows it.</summary>
    public sealed class UiContext
    {
        public GameController Game;
        public UiKit Kit;
        public GameUi Ui;
    }

    /// <summary>
    /// The in-match screen: team panels and the score clock along the top, the Play button (or the
    /// controls while driving) and the round buttons along the bottom, banners in the middle, name
    /// tags over the tanks and the Dev View's explanation panel. Shown once by <see cref="GameUi"/>
    /// as the root of GameKit's screen stack.
    /// </summary>
    public sealed class MatchHud : FullScreenView
    {
        public const float TopUnits = 186f;
        public const float BottomUnits = 222f;
        public const float DevPanelWidth = 800f;

        private UiContext _ctx;
        private GameController Game => _ctx.Game;
        private UiKit Kit => _ctx.Kit;
        private Canvas _canvas;

        // Top
        private TextMeshProUGUI _blueScore, _redScore, _clock, _info;
        private readonly TeamPanel[] _teams = new TeamPanel[2];

        // Bottom
        private GameObject _playGroup;
        private RectTransform _controlsStrip;
        private bool _stripForPad;
        private Image _modeBg;
        private TextMeshProUGUI _modeText;
        private RoundButton _speed, _pause, _dev, _tuning, _new;
        private Image _soundIcon;

        // Middle
        private Banner _banner, _streak;
        private CanvasGroup _toast;

        // Over the arena
        private RectTransform _tagLayer;
        private readonly List<NameTag> _tags = new List<NameTag>();

        // Dev View
        private RectTransform _devPanel;
        private TextMeshProUGUI _devBody;
        private readonly StringBuilder _sb = new StringBuilder(1024);

        // Kill streaks: recent kill times per tank this round.
        private readonly Dictionary<int, List<float>> _kills = new Dictionary<int, List<float>>();

        private string _lastClock, _lastInfo, _lastMode;

        public override void Initialize(object data)
        {
            _ctx = (UiContext)data;
            _canvas = GetComponentInParent<Canvas>();
            RectTransform.Fill();

            _tagLayer = Node("NameTags", transform).Fill();
            BuildTop();
            BuildBottom();
            BuildMiddle();
            BuildDevPanel();

            Game.SimEventRaised += OnSimEvent;
            Game.RoundStarted += () => _kills.Clear();
        }

        public override void CleanUp()
        {
            if (_ctx != null) Game.SimEventRaised -= OnSimEvent;
        }

        // ================================================================== building

        private void BuildTop()
        {
            // Score clock, top centre.
            Image clock = Img(transform, Kit.TimerBg, null, 1f, "ScoreClock");
            clock.rectTransform.At(new Vector2(0.5f, 1f), new Vector2(0, -10), new Vector2(600, 112));
            _blueScore = MakeText(clock.transform, Kit.Display, "0", 76, UiKit.Blue, TextAlignmentOptions.Center, "BlueScore");
            _blueScore.rectTransform.At(new Vector2(0f, 0.5f), new Vector2(92, 6), new Vector2(120, 100), new Vector2(0.5f, 0.5f));
            _redScore = MakeText(clock.transform, Kit.Display, "0", 76, UiKit.Red, TextAlignmentOptions.Center, "RedScore");
            _redScore.rectTransform.At(new Vector2(1f, 0.5f), new Vector2(-92, 6), new Vector2(120, 100), new Vector2(0.5f, 0.5f));
            _clock = MakeText(clock.transform, Kit.Display, "1:30", 66, Color.white, TextAlignmentOptions.Center, "Clock");
            _clock.rectTransform.At(new Vector2(0.5f, 0.5f), new Vector2(0, 6), new Vector2(260, 100));

            _info = MakeText(transform, Kit.DisplaySmall, "", 32, UiKit.Grey, TextAlignmentOptions.Center, "RoundInfo");
            _info.rectTransform.At(new Vector2(0.5f, 1f), new Vector2(0, -126), new Vector2(1000, 46));

            // Sound toggle, just right of the score clock (M on the keyboard).
            Button sound = MakeIconButton(transform, Kit.ButtonCircle, Kit.IconSound, GameSfx.ToggleMute, new Vector2(96, 106), 0.5f, "SoundButton");
            ((RectTransform)sound.transform).At(new Vector2(0.5f, 1f), new Vector2(370, -14), new Vector2(96, 106));
            _soundIcon = sound.transform.Find("Icon").GetComponent<Image>();
            _soundIcon.preserveAspect = true;

            _teams[0] = new TeamPanel(this, 0);
            _teams[1] = new TeamPanel(this, 1);
        }

        private void BuildBottom()
        {
            // Play button with a one-line explanation under it.
            _playGroup = Node("PlayGroup", transform).At(new Vector2(0.5f, 0f), Vector2.zero, new Vector2(1300, 220), new Vector2(0.5f, 0f)).gameObject;
            Button play = MakeButton(_playGroup.transform, Kit, Kit.ButtonYellow, "PLAY", () => Game.DriveFirstBlue(), new Vector2(500, 128), 70, Kit.IconBattle, "PlayButton");
            ((RectTransform)play.transform).At(new Vector2(0.5f, 0f), new Vector2(0, 70), new Vector2(500, 128), new Vector2(0.5f, 0f));
            TextMeshProUGUI hint = MakeText(_playGroup.transform, Kit.DisplaySmall,
                "drive a blue tank   <color=#7f8cab>·</color>   or click any tank   <color=#7f8cab>·</color>   <color=#ffc93c>Tab</color> shows what the AI is thinking",
                30, Color.white, TextAlignmentOptions.Center, "Hint");
            hint.rectTransform.At(new Vector2(0.5f, 0f), new Vector2(0, 18), new Vector2(1300, 44), new Vector2(0.5f, 0f));

            // Mode chip, bottom left.
            _modeBg = Img(transform, Kit.Pill, UiKit.NavyGlass, 66f / 67f, "ModeChip");
            _modeBg.rectTransform.At(new Vector2(0f, 0f), new Vector2(28, 70), new Vector2(520, 66), new Vector2(0f, 0f));
            _modeText = MakeText(_modeBg.transform, Kit.DisplaySmall, "", 32, Color.white, TextAlignmentOptions.Center, "Mode");
            _modeText.rectTransform.Fill(18, 0, 18, 0);

            // Round buttons, bottom right (right to left).
            _new = new RoundButton(this, 0, "New match", Kit.IconNew, () => Game.NewMatch());
            _tuning = new RoundButton(this, 1, "Tuning <color=#7f8cab>T</color>", Kit.IconTuning, () => _ctx.Ui.ToggleTuning());
            _dev = new RoundButton(this, 2, "Dev View <color=#7f8cab>Tab</color>", Kit.IconEye, () => Game.DevView = !Game.DevView);
            _pause = new RoundButton(this, 3, "Pause <color=#7f8cab>P</color>", Kit.IconPause, () => Game.Paused = !Game.Paused);
            _speed = new RoundButton(this, 4, "Speed <color=#7f8cab>F</color>", null, Game.CycleSpeed);
            _speed.Inner = MakeText(_speed.Button.transform, Kit.Display, "1x", 50, Color.white, TextAlignmentOptions.Center, "Speed");
            _speed.Inner.rectTransform.Fill(0, 0, 0, 8);
        }

        private void BuildControlsStrip(bool pad)
        {
            if (_controlsStrip != null) Destroy(_controlsStrip.gameObject);
            _stripForPad = pad;

            Image bg = Img(transform, Kit.Pill, UiKit.NavyGlass, 96f / 67f, "ControlsStrip");
            _controlsStrip = bg.rectTransform;
            // Sits a little left of centre so it clears the round buttons on the right.
            _controlsStrip.At(new Vector2(0.5f, 0f), new Vector2(-70, 52), new Vector2(100, 96), new Vector2(0.5f, 0f));
            var row = bg.gameObject.AddComponent<HorizontalLayoutGroup>();
            row.padding = new RectOffset(30, 14, 10, 10);
            row.spacing = 12;
            row.childAlignment = TextAnchor.MiddleCenter;
            row.childControlWidth = row.childControlHeight = true;
            row.childForceExpandWidth = row.childForceExpandHeight = false;
            bg.gameObject.AddComponent<ContentSizeFitter>().horizontalFit = ContentSizeFitter.FitMode.PreferredSize;

            var items = pad
                ? new[] { ("Left stick", "move"), ("Right stick", "aim"), ("RT", "fire") }
                : new[] { ("W A S D", "move"), ("Mouse", "aim"), ("Click / Space", "fire") };
            foreach (var (key, what) in items)
            {
                Image cap = Img(_controlsStrip, Kit.Pill, new Color(0.93f, 0.95f, 1f), 56f / 67f, "Key");
                TextMeshProUGUI k = MakeText(cap.transform, Kit.DisplaySmall, key, 30, UiKit.Navy, TextAlignmentOptions.Center);
                k.rectTransform.Fill(0, 0, 0, 4);
                var le = cap.gameObject.AddComponent<LayoutElement>();
                le.preferredWidth = k.GetPreferredValues(key).x + 36;
                le.preferredHeight = 56;
                TextMeshProUGUI label = MakeText(_controlsStrip, Kit.DisplaySmall, what, 32, Color.white);
                var lle = label.gameObject.AddComponent<LayoutElement>();
                lle.preferredWidth = label.GetPreferredValues(what).x + 26;
                lle.preferredHeight = 56;
            }
            Button leave = MakeButton(_controlsStrip, Kit, Kit.ButtonRed, pad ? "LEAVE  Start" : "LEAVE  Esc", () => Game.Release(), new Vector2(260, 76), 34, null, "Leave");
            var lb = leave.gameObject.AddComponent<LayoutElement>();
            lb.preferredWidth = 260;
            lb.preferredHeight = 76;
        }

        private void BuildMiddle()
        {
            _banner = new Banner(this, "Banner", new Vector2(0, 140));
            _streak = new Banner(this, "Streak", new Vector2(0, 380));

            Image toast = Img(transform, Kit.Panel, UiKit.NavyGlass, 1f, "DriveToast");
            toast.rectTransform.At(new Vector2(0.5f, 0.5f), new Vector2(0, 330), new Vector2(980, 156));
            _toast = toast.gameObject.AddComponent<CanvasGroup>();
            _toast.alpha = 0f;
            MakeText(toast.transform, Kit.Display, "YOU'RE DRIVING!", 60, UiKit.Gold).rectTransform.At(new Vector2(0.5f, 1f), new Vector2(0, -14), new Vector2(900, 74), new Vector2(0.5f, 1f));
            var line = MakeText(toast.transform, Kit.DisplaySmall, "", 32, Color.white, TextAlignmentOptions.Center, "Line");
            line.rectTransform.At(new Vector2(0.5f, 0f), new Vector2(0, 20), new Vector2(940, 50), new Vector2(0.5f, 0f));
        }

        private void BuildDevPanel()
        {
            Image panel = Img(transform, Kit.Panel, new Color(0.02f, 0.05f, 0.13f, 0.92f), 1f, "DevPanel");
            _devPanel = panel.rectTransform;
            _devPanel.At(new Vector2(0f, 1f), new Vector2(24, -(TopUnits + 4)), new Vector2(DevPanelWidth, 600), new Vector2(0f, 1f));
            panel.raycastTarget = true;
            TextMeshProUGUI title = MakeText(_devPanel, Kit.Display, "DEV VIEW  <size=60%><color=#b4bed4>hover a tank to inspect it</color></size>", 46, UiKit.Gold, TextAlignmentOptions.Left, "Title");
            title.rectTransform.At(new Vector2(0f, 1f), new Vector2(30, -16), new Vector2(DevPanelWidth - 60, 60), new Vector2(0f, 1f));
            _devBody = MakeText(_devPanel, Kit.Body, "", 28, new Color(0.9f, 0.93f, 1f), TextAlignmentOptions.TopLeft, "Body");
            _devBody.textWrappingMode = TextWrappingModes.Normal;
            _devBody.lineSpacing = 6;
            _devBody.rectTransform.At(new Vector2(0f, 1f), new Vector2(30, -86), new Vector2(DevPanelWidth - 60, 500), new Vector2(0f, 1f));
            _devPanel.gameObject.SetActive(false);
        }

        // ================================================================== per frame

        private void Update()
        {
            if (_ctx == null || Game.World == null) return;
            Match m = Game.Match;
            World w = Game.World;
            float scale = _canvas != null ? _canvas.scaleFactor : 1f;

            // Tell the camera which parts of the screen the UI covers.
            Game.HudTopPixels = TopUnits * scale;
            Game.HudBottomPixels = BottomUnits * scale;
            Game.HudLeftPixels = Game.DevView ? (DevPanelWidth + 40f) * scale : 0f;
            Game.HudRightPixels = _ctx.Ui.TuningOpen ? (TuningPanel.Width + 40f) * scale : 0f;

            UpdateTop(m, w);
            UpdateBottom();
            UpdateBanners(m, w);
            UpdateTags(w);
            UpdateDevPanel(w);
        }

        private void UpdateTop(Match m, World w)
        {
            _blueScore.text = m.Wins[0].ToString();
            _redScore.text = m.Wins[1].ToString();
            int secs = Mathf.CeilToInt(w.TimeLeft);
            string clock = $"{secs / 60}:{secs % 60:00}";
            if (clock != _lastClock)
            {
                _clock.text = clock;
                _clock.color = secs <= 10 && Game.Phase == Phase.Playing ? UiKit.Red : Color.white;
                _lastClock = clock;
            }

            string state = Game.Paused ? "   <color=#ffc93c>PAUSED</color>" : Game.Speed != 1f ? $"   <color=#ffc93c>{Game.Speed:0.#}x SPEED</color>" : "";
            string info = $"ROUND {m.RoundNumber}   <color=#7f8cab>·</color>   FIRST TO {Game.Rules.RoundsToWin}{state}";
            if (info != _lastInfo) { _info.text = info; _lastInfo = info; }

            for (int team = 0; team < 2; team++) _teams[team].Refresh(Game, w, team);
        }

        private void UpdateBottom()
        {
            bool driving = Game.PlayerDriving;
            _playGroup.SetActive(!driving && Game.Phase != Phase.MatchOver);
            bool pad = Gamepad.current != null;
            if (driving && (_controlsStrip == null || _stripForPad != pad)) BuildControlsStrip(pad);
            if (_controlsStrip != null) _controlsStrip.gameObject.SetActive(driving);

            string mode;
            if (driving)
            {
                Tank t = Game.DrivenTank;
                string name = t != null ? Game.Lineup.Get(t.Team, t.Slot).Callsign : "";
                string team = t != null ? $"<color={UiKit.Hex(UiKit.TeamColor(t.Team))}>{UiKit.TeamName(t.Team)} {t.Slot + 1}</color>" : "";
                mode = $"<color=#ffc93c>YOU</color>  are driving {team}  <color=#b4bed4>{name}</color>";
            }
            else mode = "<color=#6ae04b>LIVE</color>   Watching AI vs AI";
            if (mode != _lastMode)
            {
                _modeText.text = mode;
                _modeBg.rectTransform.sizeDelta = new Vector2(_modeText.GetPreferredValues(mode).x + 56, 66);
                _lastMode = mode;
            }

            _speed.Inner.text = $"{Game.Speed:0.#}x";
            _pause.SetIcon(Game.Paused ? Kit.IconPlay : Kit.IconPause);
            _pause.SetCaption(Game.Paused ? "Resume <color=#7f8cab>P</color>" : "Pause <color=#7f8cab>P</color>");
            _pause.SetActive(Game.Paused);
            _dev.SetActive(Game.DevView);
            _tuning.SetActive(_ctx.Ui.TuningOpen);
            Sprite soundIcon = GameSfx.Muted ? Kit.IconSoundOff : Kit.IconSound;
            if (_soundIcon.sprite != soundIcon) _soundIcon.sprite = soundIcon;

            // Toast for the first few seconds of driving.
            float age = Time.unscaledTime - Game.DriveStartedAt;
            float a = driving ? Mathf.Clamp01(4f - age) : 0f;
            _toast.alpha = a;
            if (a > 0f)
            {
                var line = _toast.transform.Find("Line").GetComponent<TextMeshProUGUI>();
                line.text = Gamepad.current != null
                    ? "Left stick to move  ·  right stick to aim  ·  RT to fire"
                    : "WASD to move  ·  mouse to aim  ·  click or Space to fire";
            }
        }

        private void UpdateBanners(Match m, World w)
        {
            switch (Game.Phase)
            {
                case Phase.Intro when !Game.HoldIntro:
                    _banner.Show(Kit.ActionBlue, $"ROUND {m.RoundNumber}", m.RoundNumber == 1 ? "fight!" : $"{m.Wins[0]} - {m.Wins[1]}");
                    break;
                case Phase.RoundOver:
                    if (w.State == RoundState.Draw) _banner.ShowRibbon(Kit.RibbonYellow, "DRAW!", "time ran out with equal health");
                    else _banner.ShowRibbon(w.WinningTeam == 0 ? Kit.RibbonBlue : Kit.RibbonOrange,
                        $"{UiKit.TeamName(w.WinningTeam)} WINS THE ROUND", null);
                    break;
                case Phase.MatchOver:
                    _banner.ShowRibbon(m.Winner == 0 ? Kit.RibbonBlue : Kit.RibbonOrange, $"{UiKit.TeamName(m.Winner)} WINS THE MATCH!", null);
                    break;
                default:
                    _banner.Hide();
                    break;
            }
            _banner.Tick();
            _streak.Tick();
        }

        private void OnSimEvent(SimEvent e)
        {
            if (e.Type != SimEventType.TankDestroyed || Game.World == null) return;
            Tank victim = Game.World.Tanks[e.A], shooter = Game.World.Tanks[e.B];
            if (shooter.Team == victim.Team) return;
            if (!_kills.TryGetValue(shooter.Id, out var times)) _kills[shooter.Id] = times = new List<float>();
            float now = Game.World.Time;
            times.Add(now);
            times.RemoveAll(t => now - t > 4f);
            if (times.Count < 2) return;

            string name = Game.Lineup.Get(shooter.Team, shooter.Slot).Callsign;
            string sub = $"<color={UiKit.Hex(UiKit.TeamLight(shooter.Team))}>{name}</color>";
            switch (times.Count)
            {
                case 2: _streak.Show(Kit.ActionOrange, "DOUBLE KILL!", sub, 1.8f); break;
                case 3: _streak.Show(Kit.ActionPurple, "TRIPLE KILL!", sub, 1.8f); break;
                default: _streak.Show(Kit.ActionRed, "UNSTOPPABLE!", sub, 1.8f); break;
            }
        }

        /// <summary>Callsign and personality over every tank; "YOU" over the player's. Dev View adds what it's doing.</summary>
        private void UpdateTags(World w)
        {
            while (_tags.Count < w.Tanks.Count) _tags.Add(new NameTag(this));
            bool intro = Game.Phase == Phase.Intro;
            Camera cam = Game.Camera;
            for (int i = 0; i < _tags.Count; i++)
            {
                NameTag tag = _tags[i];
                if (i >= w.Tanks.Count || i >= Game.TankViews.Count || !w.Tanks[i].Alive) { tag.SetVisible(false); continue; }
                Tank t = w.Tanks[i];

                string text;
                bool you = Game.IsDriven(t);
                if (you) text = "YOU";
                else
                {
                    TacticalAi ai = t.Id < Game.Ais.Length ? Game.Ais[t.Id] : null;
                    if (ai == null) { tag.SetVisible(false); continue; }
                    text = $"<color={UiKit.Hex(UiKit.TeamLight(t.Team))}>{ai.Personality.Callsign}</color> <size=82%><color=#b4bed4>{ai.Personality.Label}</color></size>";
                    if (Game.DevView && !intro) text += $"\n<size=78%><color=#ffc93c>{ai.Intent}{ShotLabel(ai.Shot)}</color></size>";
                }

                Vector3 sp = cam.WorldToScreenPoint(Game.TankViews[t.Id].Position + new Vector3(0, 0.6f, 0));
                RectTransformUtility.ScreenPointToLocalPointInRectangle(_tagLayer, sp, null, out Vector2 local);
                tag.Set(text, you, local);
            }
        }

        public static string ShotLabel(ShotKind k) => k switch
        {
            ShotKind.Direct => " · aiming",
            ShotKind.Bank => " · bank shot",
            ShotKind.Intercept => " · intercept",
            ShotKind.Crate => " · breaking crate",
            _ => "",
        };

        /// <summary>Why the inspected tank is doing what it's doing.</summary>
        private void UpdateDevPanel(World w)
        {
            bool show = Game.DevView;
            if (_devPanel.gameObject.activeSelf != show) _devPanel.gameObject.SetActive(show);
            if (!show) return;
            int id = Game.InspectedTank;
            if (id < 0 || id >= Game.Ais.Length || id >= w.Tanks.Count) return;

            TacticalAi ai = Game.Ais[id];
            Tank t = w.Tanks[id];
            string teamCol = UiKit.Hex(UiKit.TeamLight(t.Team));
            string target = ai.TargetId >= 0 && ai.TargetId < w.Tanks.Count
                ? $"{Game.Lineup.Get(w.Tanks[ai.TargetId].Team, w.Tanks[ai.TargetId].Slot).Callsign}" : "none";

            _sb.Clear();
            _sb.Append("<size=125%><b><color=").Append(teamCol).Append('>').Append(ai.Personality.Callsign).Append("</color></b></size>  ")
               .Append(ai.Personality.Label).Append(" · ").Append(UiKit.TeamName(t.Team)).Append(' ').Append(t.Slot + 1);
            if (Game.IsDriven(t)) _sb.Append(" <color=#ffc93c>(you)</color>");
            _sb.Append('\n');
            _sb.Append(Game.IsDriven(t) ? "Its AI would: " : "Doing: ").Append("<color=#ffc93c><b>").Append(ai.Intent).Append("</b></color>")
               .Append(ShotLabel(ai.Shot)).Append("     Target: ").Append(target).Append('\n');
            _sb.Append("<color=#b4bed4>Team AI: ").Append(Game.TeamSkill[t.Team].Describe())
               .Append("   ·   urgency ").Append(ai.Urgency.ToString("0.00"))
               .Append("   ·   likes range ").Append(ai.Personality.PreferredRange.ToString("0.0")).Append("</color>\n\n");
            _sb.Append("<b>Best places to stand</b> <color=#b4bed4>(score from its parts)</color>\n");
            for (int i = 0; i < ai.TopCount; i++)
            {
                CellScore c = ai.Top[i];
                _sb.Append(c.Cell == ai.GoalCell ? "<color=#ffc93c>></color> " : "   ")
                   .Append("<b>").Append(c.Total.ToString("0.0")).Append("</b>  <color=#b4bed4>")
                   .Append(c.Shoot > 0 ? "can shoot" : "no shot")
                   .Append(", range fit ").Append(c.Range.ToString("0.0"))
                   .Append(", seen by ").Append(c.Exposure.ToString("0.0"))
                   .Append(", ").Append(c.Travel.ToString("0.0")).Append(" away</color>\n");
            }
            _sb.Append("\n<color=#8d97b0>Squares: how good each reachable tile is (green best). Team-coloured line: its path. ")
               .Append("Yellow: the shot it's lining up, bounces included. Red: a shell it's dodging.</color>\n\n");
            _sb.Append("<color=#8d97b0>AI cost: ").Append(Game.AiMsPerTick.ToString("0.000")).Append(" ms per tick for ")
               .Append(w.Tanks.Count).Append(" tanks</color>");

            _devBody.text = _sb.ToString();
            float h = _devBody.GetPreferredValues(_devBody.text, DevPanelWidth - 60, 0).y;
            _devBody.rectTransform.sizeDelta = new Vector2(DevPanelWidth - 60, h);
            _devPanel.sizeDelta = new Vector2(DevPanelWidth, h + 112);
        }

        // ================================================================== pieces

        /// <summary>A team's name, AI style and remaining health, top left (blue) or top right (red).</summary>
        private sealed class TeamPanel
        {
            private readonly TextMeshProUGUI _style, _hpText;
            private readonly Image _fill;
            private readonly int _team;
            private string _lastStyle;
            private int _lastHp = -1, _lastMax = -1;

            public TeamPanel(MatchHud hud, int team)
            {
                _team = team;
                UiKit kit = hud.Kit;
                bool left = team == 0;
                float side = left ? 0f : 1f;
                Image bg = Img(hud.transform, kit.Panel, UiKit.NavyGlass, 1f, left ? "BluePanel" : "RedPanel");
                bg.rectTransform.At(new Vector2(side, 1f), new Vector2(left ? 24 : -24, -14), new Vector2(760, 150));

                var align = left ? TextAlignmentOptions.Left : TextAlignmentOptions.Right;
                TextMeshProUGUI name = MakeText(bg.transform, kit.Display, UiKit.TeamName(team) + " TEAM", 50, UiKit.TeamColor(team), align, "Name");
                name.rectTransform.At(new Vector2(side, 1f), new Vector2(left ? 28 : -28, -10), new Vector2(330, 64));
                _style = MakeText(bg.transform, kit.DisplaySmall, "", 30, UiKit.Grey, align, "Style");
                _style.rectTransform.At(new Vector2(side, 1f), new Vector2(left ? 300 : -300, -24), new Vector2(430, 44));

                // Health bar: the trapezoid points inwards on both sides (the red one is mirrored).
                RectTransform bar = Node("Health", bg.transform).At(new Vector2(side, 0f), new Vector2(left ? 318 : -318, 24), new Vector2(580, 42), new Vector2(0.5f, 0f));
                if (!left) bar.localScale = new Vector3(-1f, 1f, 1f);
                Image back = Img(bar, kit.BarBg, new Color(0f, 0f, 0f, 0.5f), 1f, "Back");
                back.rectTransform.Fill();
                _fill = Img(bar, kit.BarFill, UiKit.TeamColor(team), 1f, "Fill");
                _fill.rectTransform.Fill(3, 3, 3, 3);
                _fill.type = Image.Type.Filled;
                _fill.fillMethod = Image.FillMethod.Horizontal;
                _fill.fillOrigin = (int)Image.OriginHorizontal.Left;
                _fill.preserveAspect = false;
                _hpText = MakeText(bg.transform, kit.DisplaySmall, "", 30, Color.white, left ? TextAlignmentOptions.Right : TextAlignmentOptions.Left, "Hp");
                _hpText.rectTransform.At(new Vector2(side, 0f), new Vector2(left ? -28 : 28, 22), new Vector2(110, 46), new Vector2(left ? 1f : 0f, 0f));
                _hpText.rectTransform.anchorMin = _hpText.rectTransform.anchorMax = new Vector2(left ? 1f : 0f, 0f);
            }

            public void Refresh(GameController game, World w, int team)
            {
                string style = "AI: " + game.TeamSkill[team].Describe();
                if (style != _lastStyle) { _style.text = style; _lastStyle = style; }

                int hp = 0, max = 0;
                foreach (Tank t in w.Tanks)
                {
                    if (t.Team != team) continue;
                    hp += t.Hp > 0 ? t.Hp : 0;
                    max += game.Rules.MaxHp;
                }
                if (hp == _lastHp && max == _lastMax) return;
                _lastHp = hp;
                _lastMax = max;
                _fill.fillAmount = max > 0 ? (float)hp / max : 0f;
                _hpText.text = $"{hp}/{max}";
            }
        }

        /// <summary>A round icon button with a caption under it.</summary>
        private sealed class RoundButton
        {
            public readonly Button Button;
            public TextMeshProUGUI Inner;
            private readonly Image _icon, _ring;
            private readonly TextMeshProUGUI _caption;
            private bool _active;

            public RoundButton(MatchHud hud, int indexFromRight, string caption, Sprite icon, System.Action onClick)
            {
                UiKit kit = hud.Kit;
                float x = -30 - indexFromRight * 150;
                RectTransform root = Node("Round_" + indexFromRight, hud.transform).At(new Vector2(1f, 0f), new Vector2(x, 20), new Vector2(150, 190), new Vector2(1f, 0f));

                _ring = Img(root, kit.ButtonCircle, UiKit.Gold, 1f, "Ring");
                _ring.rectTransform.At(new Vector2(0.5f, 1f), new Vector2(0, 6), new Vector2(138, 150), new Vector2(0.5f, 1f));
                _ring.enabled = false;
                Button = MakeIconButton(root, kit.ButtonCircle, icon, onClick, new Vector2(120, 132), 0.52f, "Button");
                ((RectTransform)Button.transform).At(new Vector2(0.5f, 1f), Vector2.zero, new Vector2(120, 132), new Vector2(0.5f, 1f));
                Transform ic = Button.transform.Find("Icon");
                _icon = ic != null ? ic.GetComponent<Image>() : null;
                _caption = MakeText(root, kit.DisplaySmall, caption, 26, Color.white, TextAlignmentOptions.Center, "Caption");
                _caption.rectTransform.At(new Vector2(0.5f, 0f), new Vector2(0, 0), new Vector2(200, 40), new Vector2(0.5f, 0f));
            }

            public void SetIcon(Sprite s) { if (_icon != null && _icon.sprite != s) _icon.sprite = s; }

            public void SetCaption(string text) { if (_caption.text != text) _caption.text = text; }

            /// <summary>Shows a gold ring and gold icon while the thing it toggles is on.</summary>
            public void SetActive(bool on)
            {
                if (on == _active) return;
                _active = on;
                _ring.enabled = on;
                if (_icon != null) _icon.color = on ? UiKit.Gold : Color.white;
                if (Inner != null) Inner.color = on ? UiKit.Gold : Color.white;
                _caption.color = on ? UiKit.Gold : Color.white;
            }
        }

        /// <summary>A centre-screen banner (Layer Lab action frame or ribbon) that pops in and fades out.</summary>
        private sealed class Banner
        {
            private readonly MatchHud _hud;
            private readonly RectTransform _root;
            private readonly CanvasGroup _group;
            private readonly Image _frame;
            private readonly TextMeshProUGUI _title, _sub;
            private string _key;
            private float _shownAt, _until = -1f;
            private bool _visible;

            public Banner(MatchHud hud, string name, Vector2 pos)
            {
                _hud = hud;
                _root = Node(name, hud.transform).At(new Vector2(0.5f, 0.5f), pos, new Vector2(1100, 220));
                _group = _root.gameObject.AddComponent<CanvasGroup>();
                _group.alpha = 0f;
                _group.blocksRaycasts = false;
                _frame = Img(_root, null, null, 1f, "Frame");
                _title = MakeText(_root, hud.Kit.Display, "", 92, Color.white, TextAlignmentOptions.Center, "Title");
                _sub = MakeText(_root, hud.Kit.DisplaySmall, "", 36, Color.white, TextAlignmentOptions.Center, "Sub");
            }

            /// <summary>An action-text frame (like "DOUBLE KILL!"), optionally for a fixed time.</summary>
            public void Show(Sprite frame, string title, string sub, float seconds = -1f)
            {
                Set("action:" + title + sub, frame, title, sub, seconds);
                _frame.rectTransform.At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(817, 221) * 1.05f);
                _frame.type = Image.Type.Simple;
                _title.rectTransform.At(new Vector2(0.5f, 0.5f), new Vector2(0, 18), new Vector2(1000, 110));
                _sub.rectTransform.At(new Vector2(0.5f, 0.5f), new Vector2(0, -58), new Vector2(1000, 50));
            }

            /// <summary>A ribbon banner (round and match results).</summary>
            public void ShowRibbon(Sprite ribbon, string title, string sub)
            {
                Set("ribbon:" + title, ribbon, title, sub, -1f);
                _frame.type = Image.Type.Sliced;
                _frame.pixelsPerUnitMultiplier = 1f / 1.2f;
                float w = Mathf.Max(700f, _title.GetPreferredValues(title).x + 420f);
                _frame.rectTransform.At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(w, 170));
                _title.rectTransform.At(new Vector2(0.5f, 0.5f), new Vector2(0, 14), new Vector2(w - 300, 120));
                _sub.rectTransform.At(new Vector2(0.5f, 0.5f), new Vector2(0, -118), new Vector2(1000, 50));
            }

            private void Set(string key, Sprite frame, string title, string sub, float seconds)
            {
                _until = seconds > 0f ? Time.unscaledTime + seconds : -1f;
                _visible = true;
                if (key == _key) return;
                _key = key;
                _shownAt = Time.unscaledTime;
                _frame.sprite = frame;
                _frame.preserveAspect = false;
                _title.text = title;
                _sub.text = sub ?? "";
            }

            public void Hide()
            {
                if (_until < 0f) _visible = false;
            }

            public void Tick()
            {
                if (_until > 0f && Time.unscaledTime > _until) { _visible = false; _until = -1f; }
                float target = _visible ? 1f : 0f;
                _group.alpha = Mathf.MoveTowards(_group.alpha, target, Time.unscaledDeltaTime * (_visible ? 8f : 4f));
                if (!_visible && _group.alpha <= 0f) _key = null;

                // Pop: start big and settle.
                float t = Mathf.Clamp01((Time.unscaledTime - _shownAt) / 0.28f);
                float s = Mathf.LerpUnclamped(1.35f, 1f, EaseOutBack(t));
                _root.localScale = new Vector3(s, s, 1f);
            }

            private static float EaseOutBack(float t)
            {
                const float c1 = 1.70158f, c3 = c1 + 1f;
                return 1f + c3 * Mathf.Pow(t - 1f, 3f) + c1 * Mathf.Pow(t - 1f, 2f);
            }
        }

        /// <summary>A pill with a tank's callsign that follows it around the arena.</summary>
        private sealed class NameTag
        {
            private readonly RectTransform _root;
            private readonly Image _bg;
            private readonly TextMeshProUGUI _text;
            private string _last;
            private bool _you;

            public NameTag(MatchHud hud)
            {
                _bg = Img(hud._tagLayer, hud.Kit.Pill, UiKit.NavyGlass, 50f / 67f, "Tag");
                _root = _bg.rectTransform;
                _root.anchorMin = _root.anchorMax = new Vector2(0.5f, 0.5f);
                _root.pivot = new Vector2(0.5f, 0f);
                _text = MakeText(_root, hud.Kit.DisplaySmall, "", 28, Color.white, TextAlignmentOptions.Center, "Text");
                _text.rectTransform.Fill(0, 0, 0, 2);
            }

            public void SetVisible(bool on)
            {
                if (_root.gameObject.activeSelf != on) _root.gameObject.SetActive(on);
            }

            public void Set(string text, bool you, Vector2 pos)
            {
                SetVisible(true);
                if (text != _last || you != _you)
                {
                    _last = text;
                    _you = you;
                    _text.text = text;
                    _text.fontSize = you ? 34 : 28;
                    _text.color = you ? UiKit.Navy : Color.white;
                    _bg.color = you ? UiKit.Gold : UiKit.NavyGlass;
                    Vector2 size = _text.GetPreferredValues(text);
                    _root.sizeDelta = new Vector2(size.x + 36, Mathf.Max(50, size.y + 12));
                }
                _root.anchoredPosition = pos;
            }
        }
    }
}
