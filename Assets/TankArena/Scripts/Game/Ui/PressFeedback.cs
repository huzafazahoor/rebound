using UnityEngine;
using UnityEngine.EventSystems;

namespace TankArena.Game.Ui
{
    /// <summary>A tactile squash when a button is pressed.</summary>
    public sealed class PressFeedback : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        private float _target = 1f;
        private float _scale = 1f;

        public void OnPointerDown(PointerEventData e)
        {
            _target = 0.93f;
            GameSfx.UiClick();
        }
        public void OnPointerUp(PointerEventData e) => _target = 1f;
        public void OnPointerExit(PointerEventData e) => _target = 1f;

        private void OnDisable()
        {
            _target = _scale = 1f;
            transform.localScale = Vector3.one;
        }

        private void Update()
        {
            if (Mathf.Approximately(_scale, _target)) return;
            _scale = Mathf.MoveTowards(_scale, _target, Time.unscaledDeltaTime * 2.5f);
            transform.localScale = new Vector3(_scale, _scale, 1f);
        }
    }
}
