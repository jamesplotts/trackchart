using System;
using UI.EngineControls;
using UnityEngine;

namespace TrackChart
{
    // Where the game's Selected Locomotive panel is on screen, in IMGUI coordinates (top-left origin),
    // so strip mode can sit just above it at the same width.
    internal static class EnginePanel
    {
        private static RectTransform _rect;
        private static Canvas _canvas;
        private static float _nextLook;
        private static bool _logged;

        public static Rect ScreenRect()
        {
            try
            {
                if (_rect == null && Time.unscaledTime >= _nextLook)
                {
                    _nextLook = Time.unscaledTime + 2f;
                    LocomotiveControlsUIAdapter adapter = UnityEngine.Object.FindFirstObjectByType<LocomotiveControlsUIAdapter>();
                    if (adapter != null)
                    {
                        _rect = adapter.transform as RectTransform;
                        _canvas = adapter.GetComponentInParent<Canvas>();
                    }
                }
                if (_rect == null || !_rect.gameObject.activeInHierarchy)
                    return Rect.zero;
                var corners = new Vector3[4];
                _rect.GetWorldCorners(corners); // bottom-left, top-left, top-right, bottom-right
                Camera cam = _canvas == null || _canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : _canvas.worldCamera;
                Vector2 bl = RectTransformUtility.WorldToScreenPoint(cam, corners[0]);
                Vector2 tr = RectTransformUtility.WorldToScreenPoint(cam, corners[2]);
                var r = new Rect(bl.x, Screen.height - tr.y, tr.x - bl.x, tr.y - bl.y);
                if (!_logged)
                {
                    _logged = true;
                    ModEntry.Log?.Info($"TrackChart: engine panel at {r} on a {Screen.width}x{Screen.height} screen.");
                }
                return r;
            }
            catch (Exception)
            {
                return Rect.zero;
            }
        }
    }
}
