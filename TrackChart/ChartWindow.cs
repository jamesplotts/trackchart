using System.Collections.Generic;
using UnityEngine;

namespace TrackChart
{
    // The chart: a side view of the line ahead with your train drawn on it, coloured by grade,
    // with curves and speed limits in strips underneath, like a railroad's track profile.
    internal sealed class ChartWindow : MonoBehaviour
    {
        internal Surveyor Surveyor;

        private const float RefHeight = 1080f;
        private const float W = 660f, H = 334f;
        private const float CollapsedHeight = 13f;
        private const float CollapseDelay = 1f;
        private const int WindowId = 0x54524b43; // "TRKC"

        private Rect _win = new Rect(-1f, -1f, W, H);
        private bool _stripExpanded;
        private float _stripCollapseAt = -1f;
        private float _stripExpandT;
        private float _lastStripTime;
        private readonly List<Texture2D> _textures = new List<Texture2D>();
        private Texture2D _white, _bg, _plot;
        private GUIStyle _window, _label, _value, _small, _tiny, _sign, _button, _tip;

        private static readonly Color Flat = new Color(0.46f, 0.50f, 0.46f);
        private static readonly Color Easy = new Color(0.52f, 0.68f, 0.32f);
        private static readonly Color Moderate = new Color(0.90f, 0.72f, 0.20f);
        private static readonly Color Stiff = new Color(0.93f, 0.48f, 0.16f);
        private static readonly Color Steep = new Color(0.86f, 0.22f, 0.18f);
        private static readonly Color TrainColor = new Color(0.98f, 0.62f, 0.18f);

        private void OnGUI()
        {
            Event e = Event.current;
            if (e.type == EventType.KeyDown && e.keyCode == KeyCode.T && e.control && e.shift && !e.alt)
            {
                // Strip -> full window -> hidden -> strip.
                Settings c = Settings.Current;
                if (!c.Visible)
                {
                    c.Visible = true;
                    c.Strip = true;
                }
                else if (c.Strip)
                    c.Strip = false;
                else
                    c.Visible = false;
                Settings.Save();
                e.Use();
            }
            if (Surveyor == null || !Settings.Current.Visible || !Surveyor.Active)
            {
                _layer.Hide();
                ResetStripCollapse();
                return;
            }

            // Painted into the layer's texture, which sits under the game's tooltips (PipTip's too),
            // rather than straight onto the screen over everything.
            bool into = e.type == EventType.Repaint && _layer.Begin();
            try
            {
                DrawChart();
            }
            finally
            {
                if (into)
                    _layer.End();
            }
        }

        private readonly UnderTooltips _layer = new UnderTooltips();

        private void DrawChart()
        {
            EnsureStyles();
            if (Settings.Current.Strip)
            {
                if (Event.current.type == EventType.Repaint)
                    DrawStrip();
                return;
            }
            ResetStripCollapse();
            float scale = Screen.height / RefHeight;
            Matrix4x4 was = GUI.matrix;
            GUI.matrix = Matrix4x4.Scale(new Vector3(scale, scale, 1f));
            float sw = Screen.width / scale;

            if (_win.x < 0f || _win.y < 0f)
            {
                _win.x = Settings.Current.WindowX;
                _win.y = Settings.Current.WindowY;
            }
            if (_win.x < 0f || _win.x > sw - 80f || _win.y < 0f || _win.y > RefHeight - 60f)
            {
                _win.x = sw - W - 20f;
                _win.y = RefHeight - H - 250f;
            }
            Rect before = _win;
            _win = GUI.Window(WindowId, _win, Draw, "Track Chart  ·  " + Surveyor.LocoName, _window);
            if (before.x != _win.x || before.y != _win.y)
                _saveAt = Time.unscaledTime + 1.5f; // save the new spot once dragging stops
            GUI.matrix = was;
        }

        private float _saveAt = -1f;

        private void Update()
        {
            if (_saveAt > 0f && Time.unscaledTime > _saveAt)
            {
                _saveAt = -1f;
                Settings.Current.WindowX = _win.x;
                Settings.Current.WindowY = _win.y;
                Settings.Save();
            }
        }

        private void Draw(int id)
        {
            List<Sample> s = Surveyor.Samples;
            if (s.Count < 3)
                return;
            if (GUI.Button(new Rect(W - 40f, 6f, 30f, 26f), "x", _button))
            {
                Settings.Current.Visible = false;
                Settings.Save();
                return;
            }

            // ---- figures ----
            float train = Surveyor.TrainLength;
            float elevHead = ElevAt(s, 0f), elevRear = ElevAt(s, -train);
            float underTrain = train > 5f ? (elevHead - elevRear) / train * 100f : GradeAt(s, 0f);

            float steepest = 0f, steepestAt = 0f;
            int lastLimit = LimitAt(s, 0f);
            float nextLimitAt = -1f;
            int nextLimit = 0;
            float endAt = -1f;
            float sharpest = 0f, sharpestAt = 0f;
            foreach (Sample x in s)
            {
                if (x.D <= 0f)
                    continue;
                if (Mathf.Abs(x.Grade) > Mathf.Abs(steepest))
                {
                    steepest = x.Grade;
                    steepestAt = x.D;
                }
                if (x.Curve > sharpest)
                {
                    sharpest = x.Curve;
                    sharpestAt = x.D;
                }
                if (nextLimitAt < 0f && x.LimitMph != lastLimit && x.LimitMph > 0)
                {
                    nextLimitAt = x.D;
                    nextLimit = x.LimitMph;
                }
                if (x.EndOfTrack)
                    endAt = x.D;
            }
            string turning = Turning(s, GradeAt(s, 0f));

            float y = 38f;
            Stat(new Rect(14f, y, 150f, 44f), "Under the train", Pct(underTrain), GradeColor(underTrain));
            Stat(new Rect(170f, y, 175f, 44f), "Steepest ahead", Mathf.Abs(steepest) < 0.05f ? "level" : Pct(steepest) + "  " + Dist(steepestAt), GradeColor(steepest));
            Stat(new Rect(350f, y, 150f, 44f), "Speed limit", lastLimit > 0 ? lastLimit + " mph" : "-", Color.white);
            string next = endAt >= 0f ? "End of track " + Dist(endAt)
                : nextLimitAt >= 0f ? nextLimit + " mph " + Dist(nextLimitAt)
                : "no change";
            Stat(new Rect(505f, y, 145f, 44f), endAt >= 0f ? "Watch out" : "Next limit", next, endAt >= 0f ? Steep : Color.white);

            // ---- profile ----
            var plot = new Rect(14f, 92f, W - 28f, 150f);
            GUI.DrawTexture(plot, _plot);
            Profile(s, plot, 1f, out float dMin, out float span, out float eMin, out float eRange, out float colW);
            float dMax = s[s.Count - 1].D;
            // Head end marker and mile ticks.
            float zeroX = Mathf.Clamp(plot.x + (0f - dMin) / span * plot.width, plot.x, plot.xMax - 1f);
            Fill(new Rect(zeroX, plot.y, 1f, plot.height), new Color(1f, 1f, 1f, 0.35f));
            float tick = Settings.Current.Metric ? 1000f : 1609.34f * (span > 6000f ? 1f : 0.5f);
            for (float d = tick; d < dMax; d += tick)
            {
                float tx = plot.x + (d - dMin) / span * plot.width;
                Fill(new Rect(tx, plot.yMax - 6f, 1f, 6f), new Color(1f, 1f, 1f, 0.5f));
                GUI.Label(new Rect(tx - 30f, plot.yMax - 22f, 60f, 16f), DistShort(d), _tiny);
            }
            GUI.Label(new Rect(plot.x + 4f, plot.y + 2f, 160f, 18f), Elev(eMin + eRange), _tiny);
            GUI.Label(new Rect(plot.x + 4f, plot.yMax - 18f, 160f, 18f), Elev(eMin), _tiny);
            if (!string.IsNullOrEmpty(turning))
                GUI.Label(new Rect(plot.xMax - 250f, plot.y + 2f, 246f, 18f), turning, _small);

            // ---- curves strip ----
            var curves = new Rect(plot.x, plot.yMax + 6f, plot.width, 9f);
            Fill(curves, new Color(0.16f, 0.16f, 0.17f, 1f));
            for (int i = 0; i < s.Count; i++)
            {
                float cv = s[i].Curve;
                if (cv < 2f)
                    continue;
                float px = plot.x + (s[i].D - dMin) / span * plot.width;
                Color c = cv >= 12f ? Steep : cv >= 7f ? Stiff : Moderate;
                c.a = Mathf.Clamp01(0.45f + cv / 20f);
                float cx0 = Mathf.Max(curves.x, px - colW * 0.5f);
                float cx1 = Mathf.Min(curves.xMax, px + colW * 0.5f + 0.6f);
                if (cx1 > cx0)
                    Fill(new Rect(cx0, curves.y, cx1 - cx0, curves.height), c);
            }
            GUI.Label(new Rect(plot.x - 2f, curves.yMax, 300f, 16f), sharpest >= 2f ? $"curves   sharpest {sharpest:0}° {Dist(sharpestAt)}" : "curves", _tiny);

            // ---- speed limit signs where the limit changes ----
            int shown = -1;
            float lastSignX = -100f;
            for (int i = 0; i < s.Count; i++)
            {
                int lim = s[i].LimitMph;
                if (lim <= 0 || lim == shown)
                    continue;
                float px = plot.x + (s[i].D - dMin) / span * plot.width;
                if (px - lastSignX < 34f && shown >= 0)
                {
                    shown = lim;
                    continue;
                }
                GUI.Box(new Rect(px - 2f, curves.yMax + 18f, 32f, 20f), lim.ToString(), _sign);
                shown = lim;
                lastSignX = px;
            }
            GUI.Label(new Rect(W - 230f, H - 24f, 220f, 18f), "Ctrl+Shift+T hides", _tiny);

            GUI.DragWindow(new Rect(0f, 0f, W - 46f, 32f));
        }

        // The height line with the grade colour under it. fillAlpha 1 draws the window's dark fill;
        // less draws the grade colour itself, see-through. expand 0 flattens it into the collapsed bar.
        private void Profile(List<Sample> s, Rect plot, float fillAlpha, out float dMin, out float span, out float eMin, out float eRange, out float colW, float expand = 1f, float scale = 1f)
        {
            dMin = s[0].D;
            float dMax = s[s.Count - 1].D;
            span = Mathf.Max(1f, dMax - dMin);
            eMin = float.MaxValue;
            float eMax = float.MinValue;
            foreach (Sample x in s)
            {
                eMin = Mathf.Min(eMin, x.Elev);
                eMax = Mathf.Max(eMax, x.Elev);
            }
            float eMid = (eMin + eMax) * 0.5f;
            eRange = Mathf.Max(24f, (eMax - eMin) * 1.25f);
            eMin = eMid - eRange * 0.5f;
            colW = plot.width / (s.Count - 1);
            float line = Mathf.Lerp(Mathf.Max(2f, 2f * scale), Mathf.Max(2f, plot.height / 50f), expand);
            float collapsedTrainH = Mathf.Max(2f, 3f * scale);
            float flatY = plot.y + collapsedTrainH + Mathf.Max(1f, scale) + line * 0.5f;
            float zeroX = Mathf.Clamp(plot.x + (0f - dMin) / span * plot.width, plot.x, plot.xMax);
            float rearX = Mathf.Clamp(Mathf.Min(plot.x + (-Surveyor.TrainLength - dMin) / span * plot.width, zeroX - 2f), plot.x, zeroX);
            for (int i = 0; i < s.Count; i++)
            {
                Sample x = s[i];
                float px = plot.x + (x.D - dMin) / span * plot.width;
                float left = i == 0 ? plot.x : (plot.x + (s[i - 1].D - dMin) / span * plot.width + px) * 0.5f;
                float right = i == s.Count - 1 ? plot.xMax : (px + plot.x + (s[i + 1].D - dMin) / span * plot.width) * 0.5f;
                if (fillAlpha < 1f)
                {
                    if (i > 0)
                        left = Mathf.Round(left);
                    if (i < s.Count - 1)
                        right = Mathf.Round(right);
                }
                else if (i < s.Count - 1)
                    right += 0.5f;
                float x0 = Mathf.Clamp(left, plot.x, plot.xMax);
                float x1 = Mathf.Clamp(right, x0, plot.xMax);
                float cw = x1 - x0;
                float elevY = Mathf.Clamp(plot.yMax - (x.Elev - eMin) / eRange * plot.height, plot.y + 2f, plot.yMax - 2f);
                float py = Mathf.Lerp(flatY, elevY, expand);
                Color c = GradeColor(x.Grade);
                Color under = fillAlpha >= 1f ? new Color(c.r * 0.38f, c.g * 0.38f, c.b * 0.38f, 1f) : new Color(c.r, c.g, c.b, fillAlpha);
                if (cw > 0f)
                {
                    Fill(new Rect(x0, py, cw, plot.yMax - py), under);
                    Fill(new Rect(x0, py - line * 0.5f, cw, line), c);
                    float tx0 = Mathf.Max(x0, rearX);
                    float tx1 = Mathf.Min(x1, zeroX);
                    if (tx1 > tx0)
                    {
                        float trainH = Mathf.Lerp(collapsedTrainH, line * 1.6f, expand);
                        float trainY = Mathf.Lerp(plot.y, elevY - line * 2.5f, expand);
                        Fill(new Rect(tx0, trainY, tx1 - tx0, trainH), TrainColor);
                    }
                }
                if (x.EndOfTrack)
                {
                    float eotTop = Mathf.Lerp(flatY - line * 0.5f, elevY - plot.height * 0.15f, expand);
                    float eotBot = Mathf.Lerp(plot.yMax, elevY, expand);
                    float eotX = Mathf.Clamp(px - 2f, plot.x, plot.xMax - 4f);
                    Fill(new Rect(eotX, eotTop, 4f, Mathf.Max(2f, eotBot - eotTop)), Steep);
                }
            }
        }

        // Strip mode: only the profile, no window, docked just above the game's engine panel.
        // Sits collapsed as a thin straight bar until hovered; collapses again 1 s after the mouse leaves.
        private void DrawStrip()
        {
            List<Sample> s = Surveyor.Samples;
            if (s.Count < 3)
                return;
            float scale = Screen.height / RefHeight;
            Rect panel = EnginePanel.ScreenRect();
            float x = panel.width > 50f ? panel.x : 20f * scale;
            float w = panel.width > 50f ? panel.width : 440f * scale;
            float bottomY = panel.width > 50f ? panel.y - 4f * scale : Screen.height - 330f * scale;
            float collapsedH = CollapsedHeight * scale;
            float expandedH = Mathf.Max(collapsedH, Settings.Current.StripHeight * scale);
            var collapsedRect = new Rect(x, bottomY - collapsedH, w, collapsedH);
            var expandedRect = new Rect(x, bottomY - expandedH, w, expandedH);

            float now = Time.unscaledTime;
            Vector2 mouse = Event.current.mousePosition;
            if (!Settings.Current.StripCollapse)
            {
                _stripExpanded = true;
                _stripCollapseAt = -1f;
                _stripExpandT = 1f;
            }
            else
            {
                if (_stripExpanded)
                {
                    if (expandedRect.Contains(mouse))
                        _stripCollapseAt = -1f;
                    else if (_stripCollapseAt < 0f)
                        _stripCollapseAt = now + CollapseDelay;
                    else if (now >= _stripCollapseAt)
                    {
                        _stripExpanded = false;
                        _stripCollapseAt = -1f;
                    }
                }
                else if (collapsedRect.Contains(mouse))
                {
                    _stripExpanded = true;
                    _stripCollapseAt = -1f;
                }

                float dt = _lastStripTime > 0f ? Mathf.Clamp(now - _lastStripTime, 0f, 0.1f) : 0f;
                _lastStripTime = now;
                _stripExpandT = Mathf.MoveTowards(_stripExpandT, _stripExpanded ? 1f : 0f, dt * (_stripExpanded ? 8f : 6f));
            }

            float eased = 1f - Mathf.Pow(1f - _stripExpandT, 3f);
            float h = Mathf.Lerp(collapsedH, expandedH, eased);
            var plot = new Rect(x, bottomY - h, w, h);
            Profile(s, plot, Mathf.Clamp01(Settings.Current.StripOpacity), out float dMin, out float span, out float eMin, out float eRange, out _, eased, scale);
            float zeroX = Mathf.Clamp(plot.x + (0f - dMin) / span * plot.width, plot.x, plot.xMax - 1f);
            Fill(new Rect(zeroX, plot.y, 1f, plot.height), new Color(1f, 1f, 1f, 0.3f));
            if (_stripExpandT >= 0.99f)
                HoverGrade(s, plot, dMin, span, eMin, eRange, scale);
        }

        private void ResetStripCollapse()
        {
            _stripExpanded = false;
            _stripCollapseAt = -1f;
            _stripExpandT = 0f;
            _lastStripTime = 0f;
        }

        // Mouse over the grade colour (or its line): a small tip with the grade at that spot.
        private void HoverGrade(List<Sample> s, Rect plot, float dMin, float span, float eMin, float eRange, float scale)
        {
            Vector2 m = Event.current.mousePosition;
            if (!plot.Contains(m))
                return;
            float d = dMin + (m.x - plot.x) / plot.width * span;
            Sample x = s[0];
            foreach (Sample t in s)
                if (Mathf.Abs(t.D - d) < Mathf.Abs(x.D - d))
                    x = t;
            float py = Mathf.Clamp(plot.yMax - (x.Elev - eMin) / eRange * plot.height, plot.y + 2f, plot.yMax - 2f);
            float line = Mathf.Max(2f, plot.height / 50f);
            if (m.y < py - line * 1.5f)
                return; // above the line: clear sky, no tip

            _tip.fontSize = Mathf.Max(10, Mathf.RoundToInt(12f * scale));
            var text = new GUIContent(Pct(x.Grade));
            Vector2 size = _tip.CalcSize(text);
            var r = new Rect(m.x + 12f * scale, m.y - size.y - 4f * scale, size.x, size.y);
            if (r.xMax > Screen.width)
                r.x = m.x - size.x - 8f * scale;
            if (r.y < 0f)
                r.y = m.y + 16f * scale;
            Color old = _tip.normal.textColor;
            _tip.normal.textColor = GradeColor(x.Grade) == Flat ? new Color(0.85f, 0.85f, 0.85f) : GradeColor(x.Grade);
            GUI.Label(r, text, _tip);
            _tip.normal.textColor = old;
        }

        // Where the grade we're on now turns over: "Crest in 0.6 mi" / "Bottom of the grade in 1.2 mi".
        private static string Turning(List<Sample> s, float gradeNow)
        {
            if (Mathf.Abs(gradeNow) < 0.4f)
                return "";
            bool climbing = gradeNow > 0f;
            foreach (Sample x in s)
            {
                if (x.D <= 0f)
                    continue;
                if (climbing ? x.Grade <= 0.1f : x.Grade >= -0.1f)
                    return (climbing ? "Crest " : "Bottom of the grade ") + Dist(x.D);
            }
            return climbing ? "Climbing all the way" : "Downhill all the way";
        }

        private void Stat(Rect r, string label, string value, Color c)
        {
            GUI.Label(new Rect(r.x, r.y, r.width, 18f), label, _small);
            Color old = _value.normal.textColor;
            _value.normal.textColor = c;
            GUI.Label(new Rect(r.x, r.y + 16f, r.width, 28f), value, _value);
            _value.normal.textColor = old;
        }

        private void Fill(Rect r, Color c)
        {
            Color old = GUI.color;
            GUI.color = c;
            GUI.DrawTexture(r, _white);
            GUI.color = old;
        }

        private static Color GradeColor(float g)
        {
            float a = Mathf.Abs(g);
            return a < 0.5f ? Flat : a < 1.5f ? Easy : a < 2.5f ? Moderate : a < 3.5f ? Stiff : Steep;
        }

        private static float ElevAt(List<Sample> s, float d)
        {
            Sample best = s[0];
            foreach (Sample x in s)
                if (Mathf.Abs(x.D - d) < Mathf.Abs(best.D - d))
                    best = x;
            return best.Elev;
        }

        private static float GradeAt(List<Sample> s, float d)
        {
            Sample best = s[0];
            foreach (Sample x in s)
                if (Mathf.Abs(x.D - d) < Mathf.Abs(best.D - d))
                    best = x;
            return best.Grade;
        }

        private static int LimitAt(List<Sample> s, float d)
        {
            Sample best = s[0];
            foreach (Sample x in s)
                if (Mathf.Abs(x.D - d) < Mathf.Abs(best.D - d))
                    best = x;
            return best.LimitMph;
        }

        private static string Pct(float g) => (g >= 0f ? "+" : "-") + Mathf.Abs(g).ToString("0.0") + "%";

        private static string Dist(float m)
        {
            if (Settings.Current.Metric)
                return m < 1000f ? $"in {m:0} m" : $"in {m / 1000f:0.0} km";
            float ft = m / 0.3048f;
            return ft < 1300f ? $"in {Mathf.Round(ft / 10f) * 10f:0} ft" : $"in {m / 1609.34f:0.0} mi";
        }

        private static string DistShort(float m) =>
            Settings.Current.Metric ? $"{m / 1000f:0.#} km" : $"{m / 1609.34f:0.#} mi";

        private static string Elev(float m) =>
            Settings.Current.Metric ? $"{m:0} m" : $"{m / 0.3048f:0} ft";

        private void EnsureStyles()
        {
            if (_window != null)
                return;
            Color text = new Color(0.93f, 0.92f, 0.89f);
            Color orange = new Color(0.94f, 0.49f, 0.10f);
            _white = Solid(Color.white);
            _bg = Solid(new Color(0.10f, 0.10f, 0.11f, 0.96f));
            _plot = Solid(new Color(0.06f, 0.07f, 0.08f, 1f));

            _window = new GUIStyle(GUI.skin.window) { padding = new RectOffset(12, 12, 34, 10), fontSize = 18, fontStyle = FontStyle.Bold };
            _window.normal.background = _window.onNormal.background = _bg;
            _window.normal.textColor = _window.onNormal.textColor = orange;

            _button = new GUIStyle(GUI.skin.button) { fontSize = 16 };
            _button.normal.background = Solid(new Color(0.24f, 0.24f, 0.26f, 1f));
            _button.hover.background = Solid(orange);
            _button.normal.textColor = _button.hover.textColor = text;

            _label = new GUIStyle(GUI.skin.label) { fontSize = 16 };
            _label.normal.textColor = text;
            _value = new GUIStyle(_label) { fontSize = 20, fontStyle = FontStyle.Bold };
            _small = new GUIStyle(_label) { fontSize = 13 };
            _small.normal.textColor = new Color(0.70f, 0.70f, 0.70f);
            _tiny = new GUIStyle(_small) { fontSize = 12, alignment = TextAnchor.UpperLeft };

            _sign = new GUIStyle(GUI.skin.box) { fontSize = 13, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, padding = new RectOffset(0, 0, 0, 0) };
            _sign.normal.background = Solid(new Color(0.95f, 0.95f, 0.92f, 1f));
            _sign.normal.textColor = Color.black;

            _tip = new GUIStyle(GUI.skin.label) { fontSize = 12, fontStyle = FontStyle.Bold, alignment = TextAnchor.MiddleCenter, padding = new RectOffset(4, 4, 1, 1), wordWrap = false };
            _tip.normal.background = Solid(new Color(0.06f, 0.07f, 0.08f, 0.85f));
        }

        private Texture2D Solid(Color c)
        {
            var t = new Texture2D(1, 1) { hideFlags = HideFlags.HideAndDontSave };
            t.SetPixel(0, 0, c);
            t.Apply();
            _textures.Add(t);
            return t;
        }

        private void OnDestroy()
        {
            _layer.Dispose();
            foreach (Texture2D t in _textures)
                if (t != null)
                    Destroy(t);
        }
    }
}
