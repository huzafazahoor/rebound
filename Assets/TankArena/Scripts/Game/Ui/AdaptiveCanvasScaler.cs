using UnityEngine;
using UnityEngine.UI;

namespace TankArena.Game.Ui
{
    /// <summary>
    /// Keeps the canvas at least 2560 x 1440 units: wide windows scale by height, narrow ones by
    /// width, so the HUD never runs out of room on either axis.
    /// </summary>
    [RequireComponent(typeof(CanvasScaler))]
    public sealed class AdaptiveCanvasScaler : MonoBehaviour
    {
        private CanvasScaler _scaler;

        private void Awake()
        {
            _scaler = GetComponent<CanvasScaler>();
            _scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
            _scaler.referenceResolution = new Vector2(2560, 1440);
            _scaler.screenMatchMode = CanvasScaler.ScreenMatchMode.MatchWidthOrHeight;
            Apply();
        }

        private void Update() => Apply();

        private void Apply()
        {
            float aspect = Screen.height > 0 ? (float)Screen.width / Screen.height : 16f / 9f;
            _scaler.matchWidthOrHeight = aspect >= 16f / 9f ? 1f : 0f;
        }
    }
}
