using System;
using System.Collections.Generic;
using System.Threading;
using Cysharp.Threading.Tasks;
using GameKit.UIArchitecture;
using TankArena.Sim;
using TMPro;
using UnityEngine;
using UnityEngine.UI;
using static TankArena.Game.Ui.UiBuild;

namespace TankArena.Game.Ui
{
    /// <summary>
    /// The live tuning panel. It slides in from the right and leaves the arena visible (the camera
    /// moves the arena over), so every slider's effect can be watched as it changes. Three tabs:
    /// the game's rules, and each team's AI sliders with its squad.
    /// </summary>
    public sealed class TuningPanel : Views
    {
        public const float Width = 860f;
        private const float RowW = Width - 80f;

        public override UILayer Layer => UILayer.Window;

        private UiContext _ctx;
        private GameController Game => _ctx.Game;
        private UiKit Kit => _ctx.Kit;

        private RectTransform _panel;
        private ScrollRect _scroll;
        private readonly RectTransform[] _pages = new RectTransform[3];
        private readonly Tab[] _tabs = new Tab[3];
        private int _page;
        private readonly List<Row> _rows = new List<Row>();
        private Switch _randomEachMatch;
        private readonly TextMeshProUGUI[] _teamStyle = new TextMeshProUGUI[2];
        private readonly TextMeshProUGUI[] _squad = new TextMeshProUGUI[2];
        private TextMeshProUGUI _pendingNote;

        public override void Initialize(object data)
        {
            _ctx = (UiContext)data;
            RectTransform.Fill();

            Image bg = Img(transform, Kit.Popup, null, 1f, "Panel");
            _panel = bg.rectTransform;
            _panel.anchorMin = new Vector2(1f, 0f);
            _panel.anchorMax = new Vector2(1f, 1f);
            _panel.pivot = new Vector2(1f, 0.5f);
            _panel.sizeDelta = new Vector2(Width, -(MatchHud.TopUnits + 28f));
            _panel.anchoredPosition = new Vector2(-24f, -(MatchHud.TopUnits - 20f) * 0.5f);
            bg.raycastTarget = true;   // clicks on the panel never reach the arena

            MakeText(_panel, Kit.Display, "TUNING", 66, Color.white, TextAlignmentOptions.Left, "Title")
                .rectTransform.At(new Vector2(0f, 1f), new Vector2(40, -22), new Vector2(500, 80), new Vector2(0f, 1f));
            MakeText(_panel, Kit.DisplaySmall, "Changes apply as you drag. Watch the arena.", 30, UiKit.Grey, TextAlignmentOptions.Left, "Sub")
                .rectTransform.At(new Vector2(0f, 1f), new Vector2(42, -100), new Vector2(RowW, 44), new Vector2(0f, 1f));
            Button close = MakeIconButton(_panel, Kit.ButtonSquare, Kit.IconClose, () => _ctx.Ui.ToggleTuning(), new Vector2(92, 92), 0.55f, "Close");
            ((RectTransform)close.transform).At(new Vector2(1f, 1f), new Vector2(-28, -26), new Vector2(92, 92));

            string[] names = { "GAME", "BLUE AI", "RED AI" };
            float tabW = RowW / 3f;
            for (int i = 0; i < 3; i++)
            {
                int index = i;
                _tabs[i] = new Tab(this, names[i], new Vector2(40 + tabW * i, -160), tabW, () => ShowPage(index));
            }

            // Scrolling content area between the tabs and the footer.
            RectTransform viewport = Node("Viewport", _panel);
            viewport.anchorMin = Vector2.zero;
            viewport.anchorMax = Vector2.one;
            viewport.offsetMin = new Vector2(40, 190);
            viewport.offsetMax = new Vector2(-40, -262);
            viewport.gameObject.AddComponent<RectMask2D>();
            Image hit = viewport.gameObject.AddComponent<Image>();
            hit.color = Color.clear;   // catches the mouse wheel and drags anywhere in the list

            _scroll = viewport.gameObject.AddComponent<ScrollRect>();
            _scroll.horizontal = false;
            _scroll.movementType = ScrollRect.MovementType.Clamped;
            _scroll.scrollSensitivity = 50f;
            _scroll.viewport = viewport;

            for (int i = 0; i < 3; i++) _pages[i] = NewPage(viewport, names[i]);
            BuildGamePage(_pages[0]);
            BuildTeamPage(_pages[1], 0);
            BuildTeamPage(_pages[2], 1);
            BuildFooter();
            ShowPage(0);
        }

        protected override void OnPrepare(object data) => RefreshAll();

        private RectTransform NewPage(RectTransform viewport, string name)
        {
            RectTransform page = Node("Page_" + name, viewport);
            page.anchorMin = new Vector2(0f, 1f);
            page.anchorMax = new Vector2(1f, 1f);
            page.pivot = new Vector2(0.5f, 1f);
            page.sizeDelta = Vector2.zero;
            var layout = page.gameObject.AddComponent<VerticalLayoutGroup>();
            layout.spacing = 4;
            layout.padding = new RectOffset(0, 0, 4, 24);
            layout.childControlWidth = layout.childControlHeight = true;
            layout.childForceExpandWidth = true;
            layout.childForceExpandHeight = false;
            page.gameObject.AddComponent<ContentSizeFitter>().verticalFit = ContentSizeFitter.FitMode.PreferredSize;
            return page;
        }

        private void ShowPage(int index)
        {
            _page = index;
            for (int i = 0; i < 3; i++)
            {
                _pages[i].gameObject.SetActive(i == index);
                _tabs[i].Select(i == index);
            }
            _scroll.content = _pages[index];
            _scroll.verticalNormalizedPosition = 1f;
            RefreshAll();
        }

        // ================================================================== pages

        private void BuildGamePage(RectTransform page)
        {
            MatchRules live = Game.Rules, next = Game.NextRound;

            Section(page, "LIVE", "These change the round being played.");
            AddSlider(page, "Tank speed", 1.5f, 6f, false, () => live.TankSpeed, v => live.TankSpeed = v, v => $"{v:0.0}");
            AddSlider(page, "Shell speed", 4f, 16f, false, () => live.ShellSpeed, v => live.ShellSpeed = v, v => $"{v:0.0}");
            AddSlider(page, "Bounces", 0f, 3f, true, () => live.ShellBounces, v => live.ShellBounces = (int)v, v => $"{v:0}");
            AddSlider(page, "Reload time", 0.15f, 1.5f, false, () => live.ReloadTime, v => live.ReloadTime = v, v => $"{v:0.00}s");
            AddSlider(page, "Shells per tank", 1f, 6f, true, () => live.MaxShellsPerTank, v => live.MaxShellsPerTank = (int)v, v => $"{v:0}");
            AddSwitch(page, "Friendly fire", () => live.FriendlyFire, v => live.FriendlyFire = v);
            AddSlider(page, "Rounds to win", 1f, 5f, true, () => live.RoundsToWin, v => { live.RoundsToWin = (int)v; next.RoundsToWin = (int)v; }, v => $"{v:0}");

            Section(page, "NEXT ROUND", "These rebuild the arena, so they start with the next round.");
            AddSlider(page, "Tanks per team", 1f, Lineup.MaxPerTeam, true, () => next.TanksPerTeam, v => next.TanksPerTeam = (int)v, v => $"{v:0}", staged: () => live.TanksPerTeam);
            AddSlider(page, "Tank health", 1f, 6f, true, () => next.MaxHp, v => next.MaxHp = (int)v, v => $"{v:0}", staged: () => live.MaxHp);
            AddSlider(page, "Crates", 0f, 0.6f, false, () => next.CrateDensity, v => next.CrateDensity = v, v => $"{v * 100f:0}%", staged: () => live.CrateDensity);
            AddSlider(page, "Walls", 0f, 1f, false, () => next.WallDensity, v => next.WallDensity = v, v => $"{v * 100f:0}%", staged: () => live.WallDensity);
            AddSlider(page, "Round time", 30f, 180f, true, () => next.RoundTime, v => next.RoundTime = v, v => $"{v:0}s", staged: () => live.RoundTime);

            RectTransform row = RowNode(page, 110);
            _pendingNote = MakeText(row, Kit.DisplaySmall, "", 28, UiKit.Gold, TextAlignmentOptions.Left, "Pending");
            _pendingNote.rectTransform.At(new Vector2(0f, 0.5f), new Vector2(0, 0), new Vector2(RowW - 330, 60), new Vector2(0f, 0.5f));
            Button restart = MakeButton(row, Kit, Kit.ButtonBlue, "RESTART ROUND", () => { Game.ReplayRound(); RefreshAll(); }, new Vector2(320, 92), 34, null, "Restart");
            ((RectTransform)restart.transform).At(new Vector2(1f, 0.5f), Vector2.zero, new Vector2(320, 92));
        }

        private static readonly (string label, string help)[] SkillRows =
        {
            ("Aggression", "Pushes in (high) or hangs back (low)"),
            ("Accuracy", "How close to perfect its aim is"),
            ("Reaction time", "How long it must see a clear shot before firing"),
            ("Dodging", "Chance it spots an incoming shell and sidesteps"),
            ("Bank shots", "How hard it looks for shots off walls"),
        };

        private void BuildTeamPage(RectTransform page, int team)
        {
            AiSkill skill = Game.TeamSkill[team];
            Color fill = UiKit.TeamColor(team);

            RectTransform head = RowNode(page, 84);
            _teamStyle[team] = MakeText(head, Kit.Display, "", 42, UiKit.TeamColor(team), TextAlignmentOptions.Left, "Style");
            _teamStyle[team].rectTransform.Fill(0, 0, 0, 0);

            AddSkill(page, team, 0, 0f, 1f, () => skill.Aggression, v => skill.Aggression = v, v => $"{v * 100f:0}%", fill);
            AddSkill(page, team, 1, 0f, 1f, () => skill.Accuracy, v => skill.Accuracy = v, v => $"{v * 100f:0}%", fill);
            AddSkill(page, team, 2, AiSkill.MinReaction, AiSkill.MaxReaction, () => skill.ReactionTime, v => skill.ReactionTime = v, v => $"{v:0.00}s", fill);
            AddSkill(page, team, 3, 0f, 1f, () => skill.Dodge, v => skill.Dodge = v, v => $"{v * 100f:0}%", fill);
            AddSkill(page, team, 4, 0f, 1f, () => skill.BankShots, v => skill.BankShots = v, v => $"{v * 100f:0}%", fill);

            RectTransform buttons = RowNode(page, 118);
            Button random = MakeButton(buttons, Kit, Kit.ButtonPurple, "RANDOMISE", () =>
            {
                Game.RandomiseTeam(team);
                Game.RandomAiEachMatch = false;
                RefreshAll();
            }, new Vector2(370, 100), 38, Kit.IconDice, "Randomise");
            ((RectTransform)random.transform).At(new Vector2(0f, 0.5f), Vector2.zero, new Vector2(370, 100), new Vector2(0f, 0.5f));
            Button even = MakeButton(buttons, Kit, Kit.ButtonGray, "DEFAULT", () =>
            {
                Game.TeamSkill[team].CopyFrom(new AiSkill());
                Game.RandomAiEachMatch = false;
                RefreshAll();
            }, new Vector2(300, 100), 38, null, "Default");
            ((RectTransform)even.transform).At(new Vector2(0f, 0.5f), new Vector2(390, 0), new Vector2(300, 100), new Vector2(0f, 0.5f));

            Section(page, "SQUAD", "Each tank's personality sits on top of the team sliders.");
            RectTransform squadRow = RowNode(page, 60);
            var squadLayout = squadRow.GetComponent<LayoutElement>();
            _squad[team] = MakeText(squadRow, Kit.Body, "", 28, Color.white, TextAlignmentOptions.TopLeft, "Squad");
            _squad[team].textWrappingMode = TextWrappingModes.Normal;
            _squad[team].lineSpacing = 10;
            _squad[team].rectTransform.Fill();
            _squadLayouts[team] = squadLayout;
        }

        private readonly LayoutElement[] _squadLayouts = new LayoutElement[2];

        private void BuildFooter()
        {
            RectTransform footer = Node("Footer", _panel);
            footer.anchorMin = new Vector2(0f, 0f);
            footer.anchorMax = new Vector2(1f, 0f);
            footer.pivot = new Vector2(0.5f, 0f);
            footer.sizeDelta = new Vector2(-80, 170);
            footer.anchoredPosition = new Vector2(0, 26);

            Image line = Img(footer, Kit.TitleLine, new Color(1f, 1f, 1f, 0.25f), 0.3f, "Line");
            line.rectTransform.At(new Vector2(0.5f, 1f), Vector2.zero, new Vector2(RowW, 16), new Vector2(0.5f, 1f));

            _randomEachMatch = new Switch(this, footer, new Vector2(0, -50), v => Game.RandomAiEachMatch = v);
            MakeText(footer, Kit.DisplaySmall, "New random AI every match", 30, Color.white, TextAlignmentOptions.Left, "RandomLabel")
                .rectTransform.At(new Vector2(0f, 1f), new Vector2(150, -30), new Vector2(560, 44), new Vector2(0f, 1f));

            Button reset = MakeButton(footer, Kit, Kit.ButtonGray, "RESET ALL", () =>
            {
                CopyRules(new MatchRules(), Game.Rules, Game.NextRound);
                Game.TeamSkill[0].CopyFrom(new AiSkill());
                Game.TeamSkill[1].CopyFrom(new AiSkill());
                Game.RandomAiEachMatch = true;
                RefreshAll();
            }, new Vector2(340, 96), 36, null, "Reset");
            ((RectTransform)reset.transform).At(new Vector2(0f, 0f), Vector2.zero, new Vector2(340, 96), new Vector2(0f, 0f));
            Button match = MakeButton(footer, Kit, Kit.ButtonYellow, "NEW MATCH", () => { Game.NewMatch(); RefreshAll(); }, new Vector2(420, 96), 38, null, "NewMatch");
            ((RectTransform)match.transform).At(new Vector2(1f, 0f), Vector2.zero, new Vector2(420, 96), new Vector2(1f, 0f));
        }

        /// <summary>Puts every rule back to its default: live ones now, round ones staged for the next round.</summary>
        private static void CopyRules(MatchRules defaults, MatchRules live, MatchRules next)
        {
            live.TankSpeed = defaults.TankSpeed;
            live.ShellSpeed = defaults.ShellSpeed;
            live.ShellBounces = defaults.ShellBounces;
            live.ReloadTime = defaults.ReloadTime;
            live.MaxShellsPerTank = defaults.MaxShellsPerTank;
            live.FriendlyFire = defaults.FriendlyFire;
            live.RoundsToWin = next.RoundsToWin = defaults.RoundsToWin;
            next.ApplyRoundSettings(defaults);
        }

        // ================================================================== rows

        private RectTransform RowNode(RectTransform page, float height)
        {
            RectTransform row = Node("Row", page);
            var le = row.gameObject.AddComponent<LayoutElement>();
            le.preferredHeight = le.minHeight = height;
            return row;
        }

        private void Section(RectTransform page, string title, string note)
        {
            RectTransform row = RowNode(page, 96);
            MakeText(row, Kit.Display, title, 38, UiKit.Gold, TextAlignmentOptions.BottomLeft, "Title")
                .rectTransform.At(new Vector2(0f, 1f), new Vector2(0, -6), new Vector2(RowW, 50), new Vector2(0f, 1f));
            MakeText(row, Kit.DisplaySmall, note, 26, UiKit.Grey, TextAlignmentOptions.TopLeft, "Note")
                .rectTransform.At(new Vector2(0f, 1f), new Vector2(0, -58), new Vector2(RowW, 36), new Vector2(0f, 1f));
        }

        private void AddSlider(RectTransform page, string label, float min, float max, bool whole,
            Func<float> get, Action<float> set, Func<float, string> format, Func<float> staged = null)
        {
            RectTransform row = RowNode(page, 78);
            MakeText(row, Kit.DisplaySmall, label, 34, Color.white, TextAlignmentOptions.Left, "Label")
                .rectTransform.At(new Vector2(0f, 0.5f), Vector2.zero, new Vector2(300, 60), new Vector2(0f, 0.5f));
            TextMeshProUGUI value = MakeText(row, Kit.DisplaySmall, "", 34, UiKit.Gold, TextAlignmentOptions.Right, "Value");
            value.rectTransform.At(new Vector2(1f, 0.5f), Vector2.zero, new Vector2(150, 60), new Vector2(1f, 0.5f));

            var r = new Row { Get = get, Format = format, Value = value, Staged = staged };
            r.Slider = MakeSlider(row, Kit, UiKit.Gold, new Vector2(310, 64), min, max, whole, v =>
            {
                set(v);
                r.ShowValue();
                RefreshNotes();
            });
            ((RectTransform)r.Slider.transform).At(new Vector2(0f, 0.5f), new Vector2(305, 0), new Vector2(310, 64), new Vector2(0f, 0.5f));
            _rows.Add(r);
        }

        private void AddSwitch(RectTransform page, string label, Func<bool> get, Action<bool> set)
        {
            RectTransform row = RowNode(page, 78);
            MakeText(row, Kit.DisplaySmall, label, 34, Color.white, TextAlignmentOptions.Left, "Label")
                .rectTransform.At(new Vector2(0f, 0.5f), Vector2.zero, new Vector2(300, 60), new Vector2(0f, 0.5f));
            var sw = new Switch(this, row, new Vector2(305, 0), set, centreY: true);
            _rows.Add(new Row { Switch = sw, GetBool = get });
        }

        private void AddSkill(RectTransform page, int team, int index, float min, float max,
            Func<float> get, Action<float> set, Func<float, string> format, Color fill)
        {
            (string label, string help) = SkillRows[index];
            RectTransform row = RowNode(page, 156);
            MakeText(row, Kit.DisplaySmall, label, 36, Color.white, TextAlignmentOptions.Left, "Label")
                .rectTransform.At(new Vector2(0f, 1f), new Vector2(0, -4), new Vector2(420, 50), new Vector2(0f, 1f));
            TextMeshProUGUI value = MakeText(row, Kit.DisplaySmall, "", 36, UiKit.Gold, TextAlignmentOptions.Right, "Value");
            value.rectTransform.At(new Vector2(1f, 1f), new Vector2(0, -4), new Vector2(200, 50), new Vector2(1f, 1f));
            MakeText(row, Kit.DisplaySmall, help, 26, UiKit.Grey, TextAlignmentOptions.Left, "Help")
                .rectTransform.At(new Vector2(0f, 0f), new Vector2(0, 2), new Vector2(RowW, 36), new Vector2(0f, 0f));

            var r = new Row { Get = get, Format = format, Value = value };
            r.Slider = MakeSlider(row, Kit, fill, new Vector2(RowW, 60), min, max, false, v =>
            {
                set(v);
                r.ShowValue();
                // Touching a team's sliders means "keep my settings": stop re-rolling them each match.
                Game.RandomAiEachMatch = false;
                RefreshNotes();
            });
            ((RectTransform)r.Slider.transform).At(new Vector2(0.5f, 0.5f), new Vector2(0, -4), new Vector2(RowW, 60));
            _rows.Add(r);
        }

        // ================================================================== refresh

        private void Update()
        {
            if (_ctx == null) return;
            // The game can change things too (a new match re-rolls the AI), so keep the panel in step.
            RefreshNotes();
        }

        private void RefreshAll()
        {
            if (_ctx == null) return;
            foreach (Row r in _rows) r.Pull();
            RefreshNotes();
        }

        private string _lastNotes;

        private void RefreshNotes()
        {
            _randomEachMatch.Set(Game.RandomAiEachMatch);
            string key = $"{Game.TeamSkill[0].Describe()}|{Game.TeamSkill[1].Describe()}|{Game.NextRound.TanksPerTeam}|{Game.Lineup?.Seed}|{Game.Rules.RoundSettingsDiffer(Game.NextRound)}";
            if (key == _lastNotes) return;
            _lastNotes = key;
            foreach (Row r in _rows) r.Pull();

            for (int team = 0; team < 2; team++)
            {
                _teamStyle[team].text = $"{UiKit.TeamName(team)} AI  <color=#b4bed4><size=80%>{Game.TeamSkill[team].Describe()}</size></color>";
                var sb = new System.Text.StringBuilder();
                int count = Mathf.Max(Game.Rules.TanksPerTeam, Game.NextRound.TanksPerTeam);
                for (int slot = 0; slot < count && Game.Lineup != null; slot++)
                {
                    Personality p = Game.Lineup.Get(team, slot);
                    sb.Append("<b><color=").Append(UiKit.Hex(UiKit.TeamLight(team))).Append('>').Append(p.Callsign).Append("</color></b>  ")
                      .Append(p.Label).Append("\n<color=#b4bed4><size=88%>").Append(Describe(p.Kind)).Append("</size></color>\n");
                }
                _squad[team].text = sb.ToString();
                _squadLayouts[team].preferredHeight = _squad[team].GetPreferredValues(_squad[team].text, RowW, 0).y + 10;
            }

            _pendingNote.text = Game.Rules.RoundSettingsDiffer(Game.NextRound)
                ? "Waiting for the next round. Restart it now?"
                : "";
        }

        public static string Describe(PersonalityKind kind) => kind switch
        {
            PersonalityKind.Brawler => "Closes in fast and trades shots up close.",
            PersonalityKind.Sniper => "Keeps its distance, stays in cover, loves bank shots.",
            _ => "Sticks near a teammate and shoots enemy shells out of the air.",
        };

        // ================================================================== animation

        protected override async UniTask AnimateIn(CancellationToken ct)
        {
            CanvasGroup.alpha = 1f;
            await Slide(Width + 60f, 0f, 0.22f, ct);
        }

        protected override async UniTask AnimateOut(CancellationToken ct) => await Slide(0f, Width + 60f, 0.16f, ct);

        private async UniTask Slide(float from, float to, float seconds, CancellationToken ct)
        {
            float baseX = -24f;
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                float k = 1f - Mathf.Pow(1f - t / seconds, 3f);
                _panel.anchoredPosition = new Vector2(baseX + Mathf.Lerp(from, to, k), _panel.anchoredPosition.y);
                await UniTask.Yield(PlayerLoopTiming.Update, ct);
            }
            _panel.anchoredPosition = new Vector2(baseX + to, _panel.anchoredPosition.y);
        }

        // ================================================================== pieces

        private sealed class Row
        {
            public Slider Slider;
            public TextMeshProUGUI Value;
            public Func<float> Get;
            public Func<float, string> Format;
            public Func<float> Staged;
            public Switch Switch;
            public Func<bool> GetBool;

            public void Pull()
            {
                if (Slider != null)
                {
                    Slider.SetValueWithoutNotify(Get());
                    ShowValue();
                }
                if (Switch != null) Switch.Set(GetBool());
            }

            public void ShowValue()
            {
                float v = Get();
                string text = Format(v);
                // A staged value that differs from the round in play is marked until the next round.
                if (Staged != null && !Mathf.Approximately(Staged(), v)) text = "<size=70%><color=#ff9b3c>next </color></size>" + text;
                Value.text = text;
            }
        }

        private sealed class Tab
        {
            private readonly Image _bg, _focus;
            private readonly TextMeshProUGUI _label;

            public Tab(TuningPanel panel, string name, Vector2 pos, float width, Action onClick)
            {
                UiKit kit = panel.Kit;
                _bg = Img(panel._panel, kit.Tab, null, 1f, "Tab_" + name);
                _bg.rectTransform.At(new Vector2(0f, 1f), pos, new Vector2(width - 8, 84), new Vector2(0f, 1f));
                _bg.raycastTarget = true;
                var button = _bg.gameObject.AddComponent<Button>();
                button.targetGraphic = _bg;
                button.navigation = new Navigation { mode = Navigation.Mode.None };
                button.onClick.AddListener(() => onClick());
                _label = MakeText(_bg.transform, kit.Display, name, 38, Color.white, TextAlignmentOptions.Center, "Label");
                _label.rectTransform.Fill(0, 0, 0, 6);
                _focus = Img(_bg.transform, kit.TabFocus, Color.white, 1f, "Focus");
                _focus.rectTransform.At(new Vector2(0.5f, 0f), new Vector2(0, 6), new Vector2(width * 0.55f, 12), new Vector2(0.5f, 0f));
            }

            public void Select(bool on)
            {
                _bg.color = on ? new Color(0.35f, 0.55f, 0.95f) : new Color(0.16f, 0.24f, 0.45f);
                _label.color = on ? Color.white : new Color(0.55f, 0.68f, 0.92f);
                _focus.enabled = on;
            }
        }

        /// <summary>The Layer Lab on/off switch.</summary>
        private sealed class Switch
        {
            private readonly Image _frame, _handle;
            private readonly UiKit _kit;
            private readonly Action<bool> _onChange;
            private bool _on;

            public Switch(TuningPanel panel, RectTransform parent, Vector2 pos, Action<bool> onChange, bool centreY = false)
            {
                _kit = panel.Kit;
                _onChange = onChange;
                _frame = Img(parent, _kit.SwitchOffFrame, null, 56f / 65f, "Switch");
                Vector2 anchor = centreY ? new Vector2(0f, 0.5f) : new Vector2(0f, 1f);
                _frame.rectTransform.At(anchor, pos, new Vector2(124, 56), new Vector2(0f, 0.5f));
                _frame.raycastTarget = true;
                var button = _frame.gameObject.AddComponent<Button>();
                button.targetGraphic = _frame;
                button.navigation = new Navigation { mode = Navigation.Mode.None };
                button.onClick.AddListener(() =>
                {
                    Set(!_on);
                    _onChange(_on);
                });
                _handle = Img(_frame.transform, _kit.SwitchOffHandle, null, 1f, "Handle");
                Set(false, force: true);
            }

            public void Set(bool on, bool force = false)
            {
                if (on == _on && !force) return;
                _on = on;
                _frame.sprite = on ? _kit.SwitchOnFrame : _kit.SwitchOffFrame;
                _handle.sprite = on ? _kit.SwitchOnHandle : _kit.SwitchOffHandle;
                _handle.rectTransform.At(new Vector2(on ? 1f : 0f, 0.5f), new Vector2(on ? 6 : -6, -2), new Vector2(62, 74),
                    new Vector2(on ? 1f : 0f, 0.5f));
            }
        }
    }
}
