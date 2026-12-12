using System;
using System.Reflection;
using UI.Tooltips;
using UnityEngine;
using UnityEngine.UI;

namespace TrackChart
{
    // A screen-sized texture shown on its own UI canvas one step below the game's tooltip canvas.
    // The chart is IMGUI, which normally paints over every UI canvas; painting it into this texture
    // instead puts it under tooltips and the popups other mods show there. If the tooltip canvas
    // can't be found, Begin returns false and the chart paints straight to the screen as before.
    internal sealed class UnderTooltips : IDisposable
    {
        private static readonly FieldInfo CanvasField = typeof(UITooltipController).GetField("canvas",
            BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public);

        private GameObject _go;
        private Canvas _canvas;
        private RawImage _image;
        private RenderTexture _rt, _was;
        private bool _failed;

        internal bool Begin()
        {
            if (!Ensure())
                return false;
            _was = RenderTexture.active;
            RenderTexture.active = _rt;
            GL.Clear(false, true, Color.clear);
            return true;
        }

        internal void End()
        {
            RenderTexture.active = _was;
            _was = null;
        }

        internal void Hide()
        {
            if (_canvas != null && _canvas.enabled)
                _canvas.enabled = false;
        }

        private bool Ensure()
        {
            if (_failed)
                return false;
            try
            {
                Canvas tips = TooltipCanvas();
                if (tips == null)
                    return false;   // not up yet; try again next frame
                if (_go == null)
                {
                    _go = new GameObject("Track Chart Layer");
                    UnityEngine.Object.DontDestroyOnLoad(_go);
                    _canvas = _go.AddComponent<Canvas>();
                    _canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                    var img = new GameObject("Chart");
                    img.transform.SetParent(_go.transform, false);
                    _image = img.AddComponent<RawImage>();
                    _image.raycastTarget = false;
                    var rect = _image.rectTransform;
                    rect.anchorMin = Vector2.zero;
                    rect.anchorMax = Vector2.one;
                    rect.offsetMin = rect.offsetMax = Vector2.zero;
                }
                _canvas.sortingOrder = tips.sortingOrder - 1;
                if (_rt == null || _rt.width != Screen.width || _rt.height != Screen.height)
                {
                    if (_rt != null)
                        _rt.Release();
                    _rt = new RenderTexture(Screen.width, Screen.height, 0, RenderTextureFormat.ARGB32) { name = "Track Chart" };
                    _rt.Create();
                    _image.texture = _rt;
                }
                if (!_canvas.enabled)
                    _canvas.enabled = true;
                return true;
            }
            catch (Exception e)
            {
                _failed = true;
                ModEntry.Log?.Warning("Track Chart: drawing over the tooltips instead of under them: " + e.Message);
                return false;
            }
        }

        private static Canvas TooltipCanvas()
        {
            UITooltipController c = UITooltipController.Shared;
            if (c == null || CanvasField == null)
                return null;
            Canvas canvas = CanvasField.GetValue(c) as Canvas;
            return canvas != null ? canvas.rootCanvas : null;
        }

        public void Dispose()
        {
            if (_go != null)
                UnityEngine.Object.Destroy(_go);
            if (_rt != null)
            {
                _rt.Release();
                UnityEngine.Object.Destroy(_rt);
            }
            _go = null;
            _rt = null;
        }
    }
}
