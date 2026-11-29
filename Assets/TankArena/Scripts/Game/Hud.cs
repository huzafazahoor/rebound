using System.Collections.Generic;
using TankArena.Sim;
using UnityEngine;
using UnityEngine.InputSystem;

namespace TankArena.Game
{
    /// <summary>
    /// Score, buttons, name tags, the Play button and the controls strip, drawn with IMGUI. The
    /// layout is final; the Layer Lab skin replaces the flat boxes in stage 4.
    /// </summary>
    public sealed class Hud : MonoBehaviour
    {
        public GameController Game;

        private static readonly Color Accent = new Color32(0xf5, 0xb8, 0x41, 0xff);
        private static readonly Color Panel = new Color(0.05f, 0.08f, 0.14f, 0.82f);
        private static readonly Color PanelLight = new Color(0.16f, 0.2f, 0.3f, 0.95f);

        private readonly List<Rect> _buttons = new List<Rect>();
        private Texture2D _panelTex, _panelLightTex, _accentTex, _accentHotTex, _keyTex;
        private GUIStyle _score, _small, _banner, _label, _tag, _tagYou, _button, _play, _playSub, _key, _panelStyle, _mono;
        private float _scale;
        private bool _narrow;
        private float _row2;

        private void Awake()
        {
            if (Game != null) Game.PointerOverHud = PointerOverButton;
        }

        private static Texture2D Solid(Color c)
        {
            var t = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
            t.SetPixel(0, 0, c);
            t.Apply();
            return t;
        }

        private void EnsureStyles()
        {
            float s = _scale;
            if (_panelTex == null)
            {
                _panelTex = Solid(Panel);
                _panelLightTex = Solid(PanelLight);
                _accentTex = Solid(Accent);
                _accentHotTex = Solid(Color.Lerp(Accent, Color.white, 0.25f));
                _keyTex = Solid(new Color(0.9f, 0.92f, 0.96f, 1f));
            }

            GUIStyle Label(int size, FontStyle fs = FontStyle.Normal, TextAnchor a = TextAnchor.MiddleCenter) =>
                new GUIStyle(GUI.skin.label) { fontSize = Mathf.RoundToInt(size * s), fontStyle = fs, alignment = a, richText = true, wordWrap = false };

            _score = Label(28, FontStyle.Bold);
            _small = Label(14);
            _banner = Label(48, FontStyle.Bold);
            _label = Label(14, FontStyle.Normal, TextAnchor.MiddleLeft);
            _mono = Label(13, FontStyle.Normal, TextAnchor.UpperLeft);
            _mono.wordWrap = true;
            _tag = Label(12, FontStyle.Bold);
            _tagYou = Label(15, FontStyle.Bold);

            _button = new GUIStyle(GUI.skin.button)
            {
                fontSize = Mathf.RoundToInt(14 * s), fontStyle = FontStyle.Bold, richText = true,
                normal = { background = _panelLightTex, textColor = Color.white },
                hover = { background = _panelTex, textColor = Accent },
                active = { background = _panelTex, textColor = Accent },
                border = new RectOffset(0, 0, 0, 0),
            };
            _play = new GUIStyle(_button)
            {
                fontSize = Mathf.RoundToInt(24 * s),
                normal = { background = _accentTex, textColor = new Color(0.07f, 0.07f, 0.09f) },
                hover = { background = _accentHotTex, textColor = new Color(0.07f, 0.07f, 0.09f) },
                active = { background = _accentHotTex, textColor = new Color(0.07f, 0.07f, 0.09f) },
            };
            _playSub = Label(14);
            _key = new GUIStyle(GUI.skin.box)
            {
                fontSize = Mathf.RoundToInt(13 * s), fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter,
                normal = { background = _keyTex, textColor = new Color(0.08f, 0.09f, 0.12f) },
                padding = new RectOffset(6, 6, 2, 2),
            };
            _panelStyle = new GUIStyle(GUI.skin.box) { normal = { background = _panelTex } };
        }

        private bool PointerOverButton()
        {
            Mouse mouse = Mouse.current;
            if (mouse == null) return false;
            Vector2 p = mouse.position.ReadValue();
            var gui = new Vector2(p.x, Screen.height - p.y);
            foreach (Rect r in _buttons) if (r.Contains(gui)) return true;
            return false;
        }

        private bool Button(Rect r, string text, GUIStyle style)
        {
            _buttons.Add(r);
            return GUI.Button(r, text, style);
        }

        private void OnGUI()
        {
            if (Game == null || Game.World == null) return;
            _scale = Mathf.Clamp(Screen.height / 720f, 0.6f, 2f);
            EnsureStyles();
            if (Event.current.type == EventType.Layout) _buttons.Clear();

            float s = _scale;
            Match m = Game.Match;
            World w = Game.World;

            // Wide screens fit the mode chip, score and buttons on one row; narrow ones get a second
            // row. The camera reads these heights to keep the arena clear of the HUD.
            _narrow = Screen.width < 1060 * s;
            _row2 = _narrow ? 66 * s : 10 * s;
            Game.HudTopPixels = (_narrow ? 104 : 66) * s;
            Game.HudBottomPixels = 80 * s;

            NameTags(w);
            ScoreBar(m, w, s);
            TopButtons(s);
            ModeChip(s);
            if (Game.PlayerDriving) ControlsStrip(s);
            else PlayButton(s);
            DriveToast(s);
            Banner(m, w, s);
            if (Game.DevView) DevPanel(w, s);
        }

        // ------------------------------------------------------------------ pieces

        private void ScoreBar(Match m, World w, float s)
        {
            int secs = Mathf.CeilToInt(w.TimeLeft);
            GUI.Label(new Rect(0, 6 * s, Screen.width, 34 * s),
                $"<color=#5aa9ff>BLUE {m.Wins[0]}</color>   -   <color=#ff6b5a>{m.Wins[1]} RED</color>", _score);
            string extra = Game.Paused ? "   ·   <color=#f5b841>PAUSED</color>" : Game.Speed != 1f ? $"   ·   <color=#f5b841>{Game.Speed:0.#}x speed</color>" : "";
            GUI.Label(new Rect(0, 38 * s, Screen.width, 20 * s),
                $"Round {m.RoundNumber}  ·  first to {Game.Rules.RoundsToWin}   ·   {secs / 60}:{secs % 60:00}{extra}", _small);
        }

        private void TopButtons(float s)
        {
            float bw = (_narrow ? 94 : 104) * s, bh = 30 * s, gap = 6 * s, y = _row2;
            float x = Screen.width - 10 * s - 4 * bw - 3 * gap;
            if (Button(new Rect(x, y, bw, bh), $"Speed {Game.Speed:0.#}x", _button)) Game.CycleSpeed();
            x += bw + gap;
            if (Button(new Rect(x, y, bw, bh), Game.Paused ? "Resume" : "Pause", _button)) Game.Paused = !Game.Paused;
            x += bw + gap;
            if (Button(new Rect(x, y, bw, bh), Game.DevView ? "<color=#f5b841>Dev View: on</color>" : "Dev View", _button)) Game.DevView = !Game.DevView;
            x += bw + gap;
            if (Button(new Rect(x, y, bw, bh), "New match", _button)) Game.NewMatch();
        }

        private void ModeChip(float s)
        {
            var r = new Rect(10 * s, _row2, (_narrow ? 220 : 250) * s, 30 * s);
            GUI.Box(r, GUIContent.none, _panelStyle);
            string text;
            if (Game.PlayerDriving)
            {
                Tank t = Game.DrivenTank;
                string team = t != null && t.Team == 0 ? "<color=#5aa9ff>BLUE</color>" : "<color=#ff6b5a>RED</color>";
                text = $"   <color=#f5b841>YOU</color> are driving {team} {(t?.Slot ?? 0) + 1}";
            }
            else text = "   <color=#7be08a>LIVE</color>   Watching AI vs AI";
            GUI.Label(r, text, _label);
        }

        private void PlayButton(float s)
        {
            float bw = 220 * s, bh = 44 * s;
            var r = new Rect((Screen.width - bw) * 0.5f, Screen.height - bh - 28 * s, bw, bh);
            if (Button(r, "PLAY", _play)) Game.DriveFirstBlue();
            GUI.Label(new Rect(0, Screen.height - 25 * s, Screen.width, 20 * s),
                "takes a blue tank   ·   or click any tank   ·   <b>Tab</b> shows what the AI is thinking", _playSub);
        }

        private void ControlsStrip(float s)
        {
            bool pad = Gamepad.current != null;
            var items = pad
                ? new[] { ("Left stick", "move"), ("Right stick", "aim"), ("RT", "fire"), ("Start", "let the AI drive") }
                : new[] { ("W A S D", "move"), ("Mouse", "aim"), ("Click / Space", "fire"), ("Esc", "let the AI drive") };

            // Measure, then centre.
            float pad8 = 8 * s, total = 0f;
            var sizes = new (float key, float label)[items.Length];
            for (int i = 0; i < items.Length; i++)
            {
                sizes[i] = (_key.CalcSize(new GUIContent(items[i].Item1)).x + 6 * s, _label.CalcSize(new GUIContent(items[i].Item2)).x);
                total += sizes[i].key + pad8 + sizes[i].label + 22 * s;
            }
            float h = 44 * s;
            var panel = new Rect((Screen.width - total - 20 * s) * 0.5f, Screen.height - h - 18 * s, total + 20 * s, h);
            GUI.Box(panel, GUIContent.none, _panelStyle);
            float x = panel.x + 12 * s, y = panel.y + (h - 26 * s) * 0.5f;
            for (int i = 0; i < items.Length; i++)
            {
                GUI.Box(new Rect(x, y, sizes[i].key, 26 * s), items[i].Item1, _key);
                x += sizes[i].key + pad8;
                GUI.Label(new Rect(x, y, sizes[i].label + 4, 26 * s), items[i].Item2, _label);
                x += sizes[i].label + 22 * s;
            }
        }

        private void DriveToast(float s)
        {
            float age = Time.unscaledTime - Game.DriveStartedAt;
            if (!Game.PlayerDriving || age > 4f) return;
            float a = Mathf.Clamp01(4f - age);
            var r = new Rect((Screen.width - 520 * s) * 0.5f, Screen.height * 0.22f, 520 * s, 64 * s);
            GUI.color = new Color(1, 1, 1, a);
            GUI.Box(r, GUIContent.none, _panelStyle);
            GUI.Label(new Rect(r.x, r.y + 4 * s, r.width, 30 * s), "<b>You're driving!</b>", _score);
            GUI.Label(new Rect(r.x, r.y + 34 * s, r.width, 24 * s),
                Gamepad.current != null ? "Left stick to move · right stick to aim · RT to fire" : "WASD to move · mouse to aim · click or Space to fire", _small);
            GUI.color = Color.white;
        }

        private void Banner(Match m, World w, float s)
        {
            string banner = null;
            switch (Game.Phase)
            {
                case Phase.Intro: banner = $"ROUND {m.RoundNumber}"; break;
                case Phase.RoundOver: banner = w.State == RoundState.Draw ? "DRAW" : Team(w.WinningTeam) + " WINS THE ROUND"; break;
                case Phase.MatchOver: banner = Team(m.Winner) + " WINS THE MATCH"; break;
            }
            if (banner == null) return;
            var r = new Rect(0, Screen.height * 0.4f, Screen.width, 64 * s);
            GUI.color = new Color(0, 0, 0, 0.55f);
            GUI.Label(new Rect(r.x + 2 * s, r.y + 2 * s, r.width, r.height), System.Text.RegularExpressions.Regex.Replace(banner, "<.*?>", ""), _banner);
            GUI.color = Color.white;
            GUI.Label(r, banner, _banner);
        }

        private static string Team(int team) =>
            team == 0 ? "<color=#5aa9ff>BLUE</color>" : team == 1 ? "<color=#ff6b5a>RED</color>" : "NOBODY";

        /// <summary>Callsign and personality over every tank; "YOU" over the player's.</summary>
        private void NameTags(World w)
        {
            Camera cam = Game.Camera;
            float s = _scale;
            bool intro = Game.Phase == Phase.Intro;
            foreach (Tank t in w.Tanks)
            {
                if (!t.Alive || t.Id >= Game.TankViews.Count) continue;
                Vector3 sp = cam.WorldToScreenPoint(Game.TankViews[t.Id].Position + new Vector3(0, 0.62f, 0));
                float cx = sp.x, bottom = Screen.height - sp.y;

                string text;
                GUIStyle style;
                if (Game.IsDriven(t))
                {
                    text = "<color=#f5b841>YOU</color>";
                    style = _tagYou;
                }
                else
                {
                    TacticalAi ai = t.Id < Game.Ais.Length ? Game.Ais[t.Id] : null;
                    if (ai == null) continue;
                    string col = t.Team == 0 ? "#9ccaff" : "#ffb0a6";
                    text = $"<color={col}>{ai.Personality.Callsign}</color> <color=#c8ccd4>{ai.Personality.Label}</color>";
                    if (Game.DevView && !intro) text += $"\n<color=#f5b841>{ai.Intent}{ShotLabel(ai.Shot)}</color>";
                    style = _tag;
                }

                // A dark pill behind the text keeps it readable on the sand.
                Vector2 size = style.CalcSize(new GUIContent(text));
                var pill = new Rect(cx - size.x * 0.5f - 6 * s, bottom - size.y - 2 * s, size.x + 12 * s, size.y + 2 * s);
                GUI.Box(pill, GUIContent.none, _panelStyle);
                GUI.Label(pill, text, style);
            }
        }

        private static string ShotLabel(ShotKind k) => k switch
        {
            ShotKind.Direct => " · aiming",
            ShotKind.Bank => " · bank shot",
            ShotKind.Intercept => " · intercept",
            ShotKind.Crate => " · breaking crate",
            _ => "",
        };

        /// <summary>The Dev View's side panel: why the inspected tank is doing what it's doing.</summary>
        private void DevPanel(World w, float s)
        {
            int id = Game.InspectedTank;
            if (id < 0 || id >= Game.Ais.Length) return;
            TacticalAi ai = Game.Ais[id];
            Tank t = w.Tanks[id];
            float width = 360 * s;
            var r = new Rect(10 * s, _row2 + 38 * s, width, 300 * s);
            GUI.Box(r, GUIContent.none, _panelStyle);

            string team = t.Team == 0 ? "<color=#5aa9ff>Blue</color>" : "<color=#ff6b5a>Red</color>";
            string target = ai.TargetId >= 0 ? $"{(w.Tanks[ai.TargetId].Team == 0 ? "Blue" : "Red")} {w.Tanks[ai.TargetId].Slot + 1}" : "none";
            var sb = new System.Text.StringBuilder();
            sb.AppendLine($"<b>DEV VIEW</b>  <color=#9aa0ab>(hover a tank to inspect it)</color>");
            sb.AppendLine($"<b>{ai.Personality.Callsign}</b> · {ai.Personality.Label} · {team} {t.Slot + 1}{(Game.IsDriven(t) ? " <color=#f5b841>(you)</color>" : "")}");
            sb.AppendLine($"{(Game.IsDriven(t) ? "Its AI would" : "Doing")}: <color=#f5b841>{ai.Intent}</color>{ShotLabel(ai.Shot)}   Target: {target}");
            sb.AppendLine($"Urgency {ai.Urgency:0.00}   ·   likes range {ai.Personality.PreferredRange:0.0}");
            sb.AppendLine();
            sb.AppendLine("<b>Best places to stand</b> (score = parts)");
            int width0 = w.Map.Width;
            for (int i = 0; i < ai.TopCount; i++)
            {
                CellScore c = ai.Top[i];
                string mark = c.Cell == ai.GoalCell ? "<color=#f5b841>></color>" : "  ";
                sb.AppendLine($"{mark} <b>{c.Total:0.0}</b>  " +
                              $"<color=#c8ccd4>{(c.Shoot > 0 ? "can shoot" : "no shot")}, range fit {c.Range:0.0}, seen by {c.Exposure:0.0}, {c.Travel:0.0} away</color>");
            }
            sb.AppendLine();
            sb.AppendLine("<color=#9aa0ab>Squares: how good each reachable tile is (green best).  Team-coloured line: its path.  Yellow: the shot it's lining up, bounces included.  Red: a shell it's dodging.</color>");
            sb.AppendLine();
            sb.AppendLine($"<color=#9aa0ab>AI cost: {Game.AiMsPerTick:0.000} ms per tick for {w.Tanks.Count} tanks</color>");

            GUI.Label(new Rect(r.x + 10 * s, r.y + 8 * s, r.width - 20 * s, r.height - 16 * s), sb.ToString(), _mono);
        }
    }
}
