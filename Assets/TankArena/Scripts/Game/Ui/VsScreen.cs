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
    /// The versus screen before every match: both squads with their callsigns, personalities and
    /// team AI style. Shown for a few seconds (or until clicked) while the first round waits.
    /// </summary>
    public sealed class VsScreen : Views
    {
        public override UILayer Layer => UILayer.Window;

        /// <summary>Set when the viewer clicks or presses a key to move on.</summary>
        public bool SkipRequested { get; private set; }

        private UiContext _ctx;
        private RectTransform _blue, _red, _vs, _footer;
        private TextMeshProUGUI _footerText, _footerSmall;

        public void Skip() => SkipRequested = true;

        public override void Initialize(object data)
        {
            _ctx = (UiContext)data;
            UiKit kit = _ctx.Kit;
            RectTransform.Fill();

            // Blue on the left, red on the right, split by a dark diagonal band.
            Image blueBg = Img(transform, null, new Color(0.05f, 0.33f, 0.76f), 1f, "BlueBg");
            blueBg.rectTransform.Fill();
            Image redBg = Img(transform, null, new Color(0.76f, 0.16f, 0.15f), 1f, "RedBg");
            redBg.rectTransform.At(new Vector2(0.5f, 0.5f), new Vector2(70, 0), new Vector2(5000, 5000), new Vector2(0f, 0.5f));
            redBg.rectTransform.localEulerAngles = new Vector3(0, 0, -12);
            for (int i = 0; i < 4; i++)
            {
                Stripe(transform, new Vector2(-1500 + i * 140, 520 - i * 300), 900 - i * 120);
                Stripe(transform, new Vector2(1500 - i * 140, -520 + i * 300), 900 - i * 120);
            }
            Image band = Img(transform, null, new Color(0.03f, 0.06f, 0.14f), 1f, "Band");
            band.rectTransform.At(new Vector2(0.5f, 0.5f), Vector2.zero, new Vector2(190, 5000));
            band.rectTransform.localEulerAngles = new Vector3(0, 0, -12);

            _blue = Node("Blue", transform).At(new Vector2(0f, 0.5f), Vector2.zero, new Vector2(1100, 1200), new Vector2(0f, 0.5f));
            _red = Node("Red", transform).At(new Vector2(1f, 0.5f), Vector2.zero, new Vector2(1100, 1200), new Vector2(1f, 0.5f));

            Image vs = Img(transform, kit.VsText, null, 1f, "Vs");
            _vs = vs.rectTransform;
            _vs.At(new Vector2(0.5f, 0.5f), new Vector2(0, 40), new Vector2(307, 233) * 1.6f);

            _footer = Node("Footer", transform).At(new Vector2(0.5f, 0f), new Vector2(0, 60), new Vector2(1600, 160), new Vector2(0.5f, 0f));
            _footerText = MakeText(_footer, kit.Display, "", 54, UiKit.Gold, TextAlignmentOptions.Center, "Rounds");
            _footerText.rectTransform.At(new Vector2(0.5f, 1f), Vector2.zero, new Vector2(1600, 70), new Vector2(0.5f, 1f));
            _footerSmall = MakeText(_footer, kit.DisplaySmall, "", 30, new Color(1f, 1f, 1f, 0.75f), TextAlignmentOptions.Center, "Small");
            _footerSmall.rectTransform.At(new Vector2(0.5f, 0f), new Vector2(0, 10), new Vector2(1600, 44), new Vector2(0.5f, 0f));

            // The whole screen is one big "skip" button.
            Image hit = Img(transform, null, Color.clear, 1f, "Skip");
            hit.rectTransform.Fill();
            hit.raycastTarget = true;
            var button = hit.gameObject.AddComponent<Button>();
            button.transition = Selectable.Transition.None;
            button.navigation = new Navigation { mode = Navigation.Mode.None };
            button.onClick.AddListener(Skip);
        }

        private static void Stripe(Transform parent, Vector2 pos, float length)
        {
            Image s = Img(parent, null, new Color(1f, 1f, 1f, 0.07f), 1f, "Stripe");
            s.rectTransform.At(new Vector2(0.5f, 0.5f), pos, new Vector2(length, 22));
        }

        protected override void OnPrepare(object data)
        {
            SkipRequested = false;
            GameController game = _ctx.Game;
            BuildSide(_blue, 0, game);
            BuildSide(_red, 1, game);
            _footerText.text = $"FIRST TO {game.Rules.RoundsToWin} ROUND{(game.Rules.RoundsToWin == 1 ? "" : "S")}";
            _footerSmall.text = $"match seed {game.Match.Seed}   <color=#ffffff80>·</color>   click anywhere to skip";
        }

        private void BuildSide(RectTransform side, int team, GameController game)
        {
            Clear(side);
            UiKit kit = _ctx.Kit;
            bool left = team == 0;
            float edge = left ? 0f : 1f;
            float x = left ? 150f : -150f;
            var align = left ? TextAlignmentOptions.Left : TextAlignmentOptions.Right;

            MakeText(side, kit.Display, UiKit.TeamName(team) + " TEAM", 108, Color.white, align, "Team")
                .rectTransform.At(new Vector2(edge, 1f), new Vector2(x, -40), new Vector2(950, 150), new Vector2(edge, 1f));
            MakeText(side, kit.DisplaySmall, "AI: " + game.TeamSkill[team].Describe(), 46, UiKit.TeamLight(team), align, "Style")
                .rectTransform.At(new Vector2(edge, 1f), new Vector2(x + (left ? 6 : -6), -190), new Vector2(950, 60), new Vector2(edge, 1f));

            int count = game.NextRound.TanksPerTeam;
            float rowH = count > 3 ? 165f : 190f;
            for (int slot = 0; slot < count; slot++)
            {
                Personality p = game.Lineup.Get(team, slot);
                float y = -300 - slot * rowH;
                RectTransform tank = TankIcon(side, kit.Art, team, 130, left ? -90f : 90f);
                tank.anchorMin = tank.anchorMax = new Vector2(edge, 1f);
                tank.anchoredPosition = new Vector2(x + (left ? 65 : -65), y - 65);
                MakeText(side, kit.Display, p.Callsign, 76, Color.white, align, "Callsign")
                    .rectTransform.At(new Vector2(edge, 1f), new Vector2(x + (left ? 170 : -170), y + 6), new Vector2(700, 90), new Vector2(edge, 1f));
                MakeText(side, kit.DisplaySmall, $"{p.Label}  <color=#ffffffaa><size=80%>{Tagline(p.Kind)}</size></color>", 38,
                        UiKit.TeamLight(team), align, "Role")
                    .rectTransform.At(new Vector2(edge, 1f), new Vector2(x + (left ? 172 : -172), y - 80), new Vector2(700, 50), new Vector2(edge, 1f));
            }
        }

        private static string Tagline(PersonalityKind kind) => kind switch
        {
            PersonalityKind.Brawler => "close-range bruiser",
            PersonalityKind.Sniper => "long range, bank shots",
            _ => "covers the team",
        };

        protected override async UniTask AnimateIn(CancellationToken ct)
        {
            const float seconds = 0.45f;
            for (float t = 0f; t < seconds; t += Time.unscaledDeltaTime)
            {
                float k = t / seconds;
                float ease = 1f - Mathf.Pow(1f - k, 3f);
                CanvasGroup.alpha = Mathf.Clamp01(k * 4f);
                _blue.anchoredPosition = new Vector2(Mathf.Lerp(-1300f, 0f, ease), 0f);
                _red.anchoredPosition = new Vector2(Mathf.Lerp(1300f, 0f, ease), 0f);
                float s = Mathf.LerpUnclamped(2.6f, 1f, BackOut(Mathf.Clamp01((k - 0.25f) / 0.75f)));
                _vs.localScale = new Vector3(s, s, 1f);
                await UniTask.Yield(PlayerLoopTiming.Update, ct);
            }
            CanvasGroup.alpha = 1f;
            _blue.anchoredPosition = _red.anchoredPosition = Vector2.zero;
            _vs.localScale = Vector3.one;
        }

        protected override async UniTask AnimateOut(CancellationToken ct)
        {
            const float seconds = 0.3f;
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
