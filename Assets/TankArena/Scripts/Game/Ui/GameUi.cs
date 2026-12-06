using System;
using Cysharp.Threading.Tasks;
using GameKit.UIArchitecture;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.InputSystem;

namespace TankArena.Game.Ui
{
    /// <summary>
    /// Connects the game to its screens, which GameKit's <see cref="UiManager"/> shows and hides:
    /// the HUD as the root screen, the VS screen when a match starts, the results when it ends, and
    /// the tuning panel on demand. It also tells the game when the UI owns the mouse or the Esc key.
    /// </summary>
    public sealed class GameUi : MonoBehaviour
    {
        public GameController Game;
        public UiKit Kit;

        private UiContext _ctx;
        private bool _vsOpen, _resultsOpen;
        private VsScreen _vs;

        public bool TuningOpen => UiManager.HasInstance && UiManager.IsShown<TuningPanel>();

        private void Awake()
        {
            _ctx = new UiContext { Game = Game, Kit = Kit, Ui = this };

            // The first match was built in GameController.Awake; hold its intro for the VS screen.
            Game.HoldIntro = true;
            Game.HoldMatchOver = true;
            Game.PointerOverHud = PointerOverUi;
            Game.UiOwnsEscape = () => TuningOpen || _vsOpen || _resultsOpen;
            Game.UiModal = () => _vsOpen || _resultsOpen;
            Game.MatchStarted += () => ShowVs().Forget();
            Game.MatchFinished += () => ShowResults().Forget();
        }

        private void Start()
        {
            // Arrow keys, WASD and Space drive the tank, so they must never move a UI selection or
            // press the last button clicked.
            if (EventSystem.current != null) EventSystem.current.sendNavigationEvents = false;
            UiManager.Show<MatchHud>(_ctx).Forget();
            ShowVs().Forget();
        }

        private static bool PointerOverUi() =>
            EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();

        private void Update()
        {
            Keyboard kb = Keyboard.current;
            Gamepad pad = Gamepad.current;
            if (_vsOpen && _vs != null)
            {
                bool skip = kb != null && (kb.enterKey.wasPressedThisFrame || kb.spaceKey.wasPressedThisFrame || kb.escapeKey.wasPressedThisFrame);
                skip |= pad != null && (pad.startButton.wasPressedThisFrame || pad.buttonSouth.wasPressedThisFrame);
                if (skip) _vs.Skip();
                return;
            }
            if (kb == null) return;
            if (kb.tKey.wasPressedThisFrame) ToggleTuning();
            if (kb.escapeKey.wasPressedThisFrame && TuningOpen) ToggleTuning();
        }

        public void ToggleTuning()
        {
            if (TuningOpen) UiManager.Hide<TuningPanel>().Forget();
            else UiManager.Show<TuningPanel>(_ctx).Forget();
        }

        private async UniTaskVoid ShowVs()
        {
            if (_vsOpen) return;
            _vsOpen = true;
            Game.HoldIntro = true;
            if (_resultsOpen)
            {
                _resultsOpen = false;
                await UiManager.Hide<ResultsPopup>();
            }

            _vs = await UiManager.Show<VsScreen>(_ctx);
            float until = Time.unscaledTime + 3.4f;
            while (_vs != null && !_vs.SkipRequested && Time.unscaledTime < until)
                await UniTask.Yield(PlayerLoopTiming.Update, this.GetCancellationTokenOnDestroy());

            await UiManager.Hide<VsScreen>();
            _vsOpen = false;
            Game.HoldIntro = false;
        }

        private async UniTaskVoid ShowResults()
        {
            // Let the last explosion and the "wins the match" ribbon play first.
            await UniTask.Delay(TimeSpan.FromSeconds(1.6f), ignoreTimeScale: true, cancellationToken: this.GetCancellationTokenOnDestroy());
            if (Game.Phase != Phase.MatchOver || _resultsOpen) return;
            _resultsOpen = true;
            // The results come first; the tuning panel can be reopened on top of them.
            if (TuningOpen) await UiManager.Hide<TuningPanel>();
            await UiManager.Show<ResultsPopup>(_ctx);
        }

        /// <summary>Closes the results, then runs the chosen follow-up (rematch or new teams).</summary>
        public void CloseResults(Action then) => CloseResultsAsync(then).Forget();

        private async UniTaskVoid CloseResultsAsync(Action then)
        {
            if (!_resultsOpen) return;
            _resultsOpen = false;
            if (TuningOpen) await UiManager.Hide<TuningPanel>();
            await UiManager.Hide<ResultsPopup>();
            then?.Invoke();
        }
    }
}
