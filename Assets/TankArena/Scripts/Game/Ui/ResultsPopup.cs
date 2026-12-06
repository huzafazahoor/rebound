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
    /// End of match: who won, and every tank's kills, hits, accuracy and bank-shot hits, with the
    /// match's MVP marked. When nobody played, it counts down and starts the next match by itself,
    /// so the portfolio page keeps running as an AI showcase.
    /// </summary>
    public sealed class ResultsPopup : Views
    {
        public override UILayer Layer => UILayer.Window;

        private const float AutoNextSeconds = 12f;
        private static readonly float[] ColumnX = { -800f, -330f, 0f, 160f, 345f, 545f, 715f };
        private static readonly string[] Headers = { "TANK", "ROLE", "KILLS", "HITS", "ACCURACY", "BANK HITS", "DEATHS" };

        private UiContext _ctx;
        private CanvasGroup _dim;
        private RectTransform _window, _rows;
        private Image _ribbon;
        private TextMeshProUGUI _title, _score, _sub, _newTeamsLabel;
        private float _countdown;
        private bool _auto;

        public override void Initialize(object data)
        {
            _ctx = (UiContext)data;
            UiKit kit = _ctx.Kit;
            RectTransform.Fill();

            Image dim = Img(transform, null, new Color(0.01f, 0.02f, 0.06f, 0.72f), 1f, "Dim");
            dim.rectTransform.Fill();
            dim.raycastTarget = true;
            _dim = dim.gameObject.AddComponent<CanvasGroup>();

            Image window = Img(transform, kit.Popup, null, 1f, "Window");
            _window = window.rectTransform;
            _window.At(new Vector2(0.5f, 0.5f), new Vector2(0, -40), new Vector2(1720, 1080));
            window.raycastTarget = true;

            _ribbon = Img(_window, kit.RibbonBlue, null, 1f / 1.25f, "Ribbon");
            _title = MakeText(_ribbon.transform, kit.Display, "", 96, Color.white, TextAlignmentOptions.Center, "Title");
            _title.rectTransform.Fill(0, 0, 0, 20);

            _score = MakeText(_window, kit.Display, "", 96, Color.white, TextAlignmentOptions.Center, "Score");
            _score.rectTransform.At(new Vector2(0.5f, 1f), new Vector2(0, -105), new Vector2(900, 110), new Vector2(0.5f, 1f));
            _sub = MakeText(_window, kit.DisplaySmall, "", 30, UiKit.Grey, TextAlignmentOptions.Center, "Sub");
            _sub.rectTransform.At(new Vector2(0.5f, 1f), new Vector2(0, -212), new Vector2(1500, 44), new Vector2(0.5f, 1f));

            for (int c = 0; c < Headers.Length; c++)
            {
                var align = c < 2 ? TextAlignmentOptions.Left : TextAlignmentOptions.Center;
                Vector2 pivot = c < 2 ? new Vector2(0f, 0.5f) : new Vector2(0.5f, 0.5f);
                MakeText(_window, kit.DisplaySmall, Headers[c], 28, UiKit.Grey, align, "Header")
                    .rectTransform.At(new Vector2(0.5f, 1f), new Vector2(ColumnX[c], -295), new Vector2(c < 2 ? 420 : 190, 40), pivot);
            }
            _rows = Node("Rows", _window).At(new Vector2(0.5f, 1f), new Vector2(0, -325), new Vector2(1640, 620), new Vector2(0.5f, 1f));

            MakeButton(_window, kit, kit.ButtonBlue, "REMATCH", () => Finish(() => _ctx.Game.Rematch()), new Vector2(430, 124), 52, null, "Rematch")
                .GetComponent<RectTransform>().At(new Vector2(0.5f, 0f), new Vector2(-480, 46), new Vector2(430, 124), new Vector2(0.5f, 0f));
            Button newTeams = MakeButton(_window, kit, kit.ButtonGreen, "NEW TEAMS", () => Finish(() => _ctx.Game.NewMatch()), new Vector2(430, 124), 52, null, "NewTeams");
            ((RectTransform)newTeams.transform).At(new Vector2(0.5f, 0f), new Vector2(0, 46), new Vector2(430, 124), new Vector2(0.5f, 0f));
            _newTeamsLabel = newTeams.transform.Find("Label").GetComponent<TextMeshProUGUI>();
            MakeButton(_window, kit, kit.ButtonGray, "TUNING", () => _ctx.Ui.ToggleTuning(), new Vector2(430, 124), 52, kit.IconTuning, "Tuning")
                .GetComponent<RectTransform>().At(new Vector2(0.5f, 0f), new Vector2(480, 46), new Vector2(430, 124), new Vector2(0.5f, 0f));
        }

        private void Finish(System.Action then) => _ctx.Ui.CloseResults(then);

        protected override void OnPrepare(object data)
        {
            GameController game = _ctx.Game;
            UiKit kit = _ctx.Kit;
            Match m = game.Match;
            int winner = m.Winner;

            _ribbon.sprite = winner == 0 ? kit.RibbonBlue : winner == 1 ? kit.RibbonOrange : kit.RibbonYellow;
            _title.text = winner >= 0 ? $"{UiKit.TeamName(winner)} WINS!" : "MATCH OVER";
            float w = Mathf.Max(820f, _title.GetPreferredValues(_title.text).x + 460f);
            _ribbon.rectTransform.At(new Vector2(0.5f, 1f), new Vector2(0, 70), new Vector2(w, 176), new Vector2(0.5f, 1f));

            _score.text = $"<color={UiKit.Hex(UiKit.Blue)}>{m.Wins[0]}</color>  <color=#7f8cab>-</color>  <color={UiKit.Hex(UiKit.Red)}>{m.Wins[1]}</color>";
            int rounds = m.Wins[0] + m.Wins[1] + m.Draws;
            _sub.text = $"{rounds} round{(rounds == 1 ? "" : "s")}   ·   Blue AI: {game.TeamSkill[0].Describe()}   ·   Red AI: {game.TeamSkill[1].Describe()}";

            BuildRows(game, kit);

            _auto = !game.PlayerPlayedThisMatch;
            _countdown = AutoNextSeconds;
            _newTeamsLabel.text = "NEW TEAMS";
        }

        private void BuildRows(GameController game, UiKit kit)
        {
            Clear(_rows);
            MatchStats stats = game.Stats;
            TankStats mvp = stats.Mvp(Lineup.MaxPerTeam);
            int row = 0;
            for (int team = 0; team < 2; team++)
            for (int slot = 0; slot < Lineup.MaxPerTeam; slot++)
            {
                TankStats s = stats.Get(team, slot);
                if (s.RoundsPlayed == 0) continue;
                Personality p = game.Lineup.Get(team, slot);
                bool isMvp = s == mvp;
                float y = -row * 74f;
                row++;

                Image band = Img(_rows, kit.Panel, isMvp ? new Color(1f, 0.79f, 0.24f, 0.16f) : new Color(1f, 1f, 1f, row % 2 == 0 ? 0.035f : 0.07f), 0.6f, "Band");
                band.rectTransform.At(new Vector2(0.5f, 1f), new Vector2(0, y), new Vector2(1640, 68), new Vector2(0.5f, 1f));

                RectTransform tank = TankIcon(_rows, kit.Art, team, 56, team == 0 ? -90f : 90f);
                tank.anchorMin = tank.anchorMax = new Vector2(0.5f, 1f);
                tank.anchoredPosition = new Vector2(ColumnX[0] + 28, y - 34);

                string name = $"<color={UiKit.Hex(UiKit.TeamLight(team))}>{p.Callsign}</color>";
                if (isMvp) name += "  <size=70%><color=#ffc93c>MVP</color></size>";
                Cell(kit, 0, y, name, 40, Color.white, 70f);
                if (isMvp)
                {
                    Image crown = Img(_rows, kit.IconCrown, null, 1f, "Crown");
                    crown.rectTransform.At(new Vector2(0.5f, 1f), new Vector2(ColumnX[0] - 18, y + 12), new Vector2(48, 48), new Vector2(0.5f, 1f));
                    crown.rectTransform.localEulerAngles = new Vector3(0, 0, 18);
                }
                Cell(kit, 1, y, p.Label, 32, UiKit.Grey);
                Cell(kit, 2, y, s.Kills.ToString(), 40, Color.white);
                Cell(kit, 3, y, s.Hits.ToString(), 40, Color.white);
                Cell(kit, 4, y, s.Shots > 0 ? $"{s.Accuracy * 100f:0}%" : "-", 40, Color.white);
                Cell(kit, 5, y, s.BankHits.ToString(), 40, s.BankHits > 0 ? UiKit.Gold : Color.white);
                Cell(kit, 6, y, s.Deaths.ToString(), 40, Color.white);
            }
        }

        private void Cell(UiKit kit, int column, float y, string text, float size, Color color, float indent = 0f)
        {
            bool left = column < 2;
            MakeText(_rows, kit.DisplaySmall, text, size, color, left ? TextAlignmentOptions.Left : TextAlignmentOptions.Center, "Cell")
                .rectTransform.At(new Vector2(0.5f, 1f), new Vector2(ColumnX[column] + indent, y - 34),
                    new Vector2(left ? 420 : 190, 60), new Vector2(left ? 0f : 0.5f, 0.5f));
        }

        private void Update()
        {
            if (_ctx == null || !_auto) return;
            if (_ctx.Ui.TuningOpen) return;   // someone is changing settings: wait for them
            _countdown -= Time.unscaledDeltaTime;
            _newTeamsLabel.text = $"NEW TEAMS  <color=#ffffffaa>{Mathf.CeilToInt(Mathf.Max(0f, _countdown))}</color>";
            if (_countdown <= 0f)
            {
                _auto = false;
                Finish(() => _ctx.Game.NewMatch());
            }
        }

        protected override async UniTask AnimateIn(CancellationToken ct)
        {
            const float seconds = 0.32f;
            CanvasGroup.alpha = 1f;
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                float k = t / seconds;
                _dim.alpha = Mathf.Clamp01(k * 2f);
                float s = Mathf.LerpUnclamped(0.6f, 1f, BackOut(k));
                _window.localScale = new Vector3(s, s, 1f);
                await UniTask.Yield(PlayerLoopTiming.Update, ct);
            }
            _dim.alpha = 1f;
            _window.localScale = Vector3.one;
        }

        protected override async UniTask AnimateOut(CancellationToken ct)
        {
            const float seconds = 0.2f;
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                CanvasGroup.alpha = 1f - t / seconds;
                await UniTask.Yield(PlayerLoopTiming.Update, ct);
            }
            CanvasGroup.alpha = 0f;
        }

        private static float BackOut(float t)
        {
            const float c1 = 1.70158f, c3 = c1 + 1f;
            return 1f + c3 * Mathf.Pow(t - 1f, 3f) + c1 * Mathf.Pow(t - 1f, 2f);
        }
    }
}
