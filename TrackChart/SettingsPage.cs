using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Reflection.Emit;
using HarmonyLib;
using UI.Builder;
using UI.CompanyWindow;
using UnityEngine;

namespace TrackChart
{
    // The Track Chart page in Company > Settings (its own entry in the list, under "Mods"), built
    // with the game's own controls. Everything saves to TrackChart.json as it changes.
    //
    // SettingsPanelBuilder.Build makes its page list and hands it to AddListDetail in one go, and
    // its page type is private, so the transpiler swaps that call for AddListDetailHook, which adds
    // our entry and builds our page when it's picked. Other mods (Brakeman, Cruisin') do the same:
    // the transpiler wraps whichever AddListDetail call is there and passes everything on to it.
    [HarmonyPatch(typeof(SettingsPanelBuilder), nameof(SettingsPanelBuilder.Build))]
    public static class SettingsPage
    {
        internal const string ItemId = "trackchart";
        private static object _page;
        private static MethodInfo _next;     // the call we replaced: the game's AddListDetail or another mod's hook

        private static IEnumerable<CodeInstruction> Transpiler(IEnumerable<CodeInstruction> instructions)
        {
            bool done = false;
            foreach (CodeInstruction ins in instructions)
            {
                if (!done && (ins.opcode == OpCodes.Call || ins.opcode == OpCodes.Callvirt) && ins.operand is MethodInfo m
                    && m.IsGenericMethod && m.Name.StartsWith(nameof(UIPanelBuilder.AddListDetail), StringComparison.Ordinal)
                    && (m.DeclaringType == typeof(UIPanelBuilder) || m.IsStatic))
                {
                    Type pageType = m.GetGenericArguments()[0];
                    _next = m.GetGenericMethodDefinition();
                    ins.opcode = OpCodes.Call;
                    ins.operand = AccessTools.Method(typeof(SettingsPage), nameof(AddListDetailHook)).MakeGenericMethod(pageType);
                    done = true;
                }
                yield return ins;
            }
            if (!done)
                ModEntry.Log?.Warning("TrackChart: couldn't find the settings page list; no Track Chart page in Company > Settings.");
        }

        public static RectTransform AddListDetailHook<T>(ref UIPanelBuilder builder, IEnumerable<UIPanelBuilder.ListItem<T>> data,
            UIState<string> selectedItem, Action<UIPanelBuilder, T> builderClosure, float? listWidth, Action<UIPanelBuilder> listFooter)
            where T : class
        {
            List<UIPanelBuilder.ListItem<T>> items = data.ToList();
            T ours = null;
            try
            {
                if (_page == null || _page.GetType() != typeof(T))
                {
                    // Page(PageId id): any id the game doesn't use; the game never sees this page.
                    Type idType = typeof(T).GetConstructors(BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance)[0]
                        .GetParameters()[0].ParameterType;
                    _page = Activator.CreateInstance(typeof(T), BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance,
                        null, new[] { Enum.ToObject(idType, 902) }, null);
                }
                ours = (T)_page;
                items.Add(new UIPanelBuilder.ListItem<T>(ItemId, ours, "Mods", "Track Chart"));
            }
            catch (Exception e)
            {
                ModEntry.Log?.Warning("TrackChart: couldn't add the settings page: " + e.Message);
            }

            Action<UIPanelBuilder, T> closure = (b, page) =>
            {
                if (ours != null && ReferenceEquals(page, ours))
                {
                    b.VScrollView(inner =>
                    {
                        inner.ConfigureLayout(null, new RectOffset(0, 4, 0, 0));
                        SafeBuild(inner);
                    });
                }
                else
                    builderClosure(b, page);
            };

            // On to whatever was called here before us.
            if (_next == null || (_next.DeclaringType == typeof(UIPanelBuilder) && !_next.IsStatic))
                return builder.AddListDetail(items, selectedItem, closure, listWidth, listFooter);
            object[] args = { builder, items, selectedItem, closure, listWidth, listFooter };
            var result = (RectTransform)_next.MakeGenericMethod(typeof(T)).Invoke(null, args);
            builder = (UIPanelBuilder)args[0];
            return result;
        }

        private static Settings S => Settings.Current;

        private static void SafeBuild(UIPanelBuilder b)
        {
            try
            {
                Build(b);
            }
            catch (Exception e)
            {
                ModEntry.Log?.Error("TrackChart: settings page: " + e);
                b.AddLabel("Couldn't build the Track Chart settings; edit TrackChart.json in the mod folder instead.");
            }
        }

        private static void Build(UIPanelBuilder b)
        {
            b.AddSection("Track Chart", s =>
            {
                s.AddField("Enabled", s.AddToggle(() => S.Visible, v => Set(() => S.Visible = v)))
                    .Tooltip("Track Chart", "Show the track chart when an engine is selected. Ctrl+Shift+T also steps through strip, full window and hidden.");
                s.AddField("View", s.AddDropdown(new List<string> { "Strip", "Full window" }, S.Strip ? 0 : 1,
                    i => Set(() => S.Strip = i == 0)));
                s.AddField("Collapse strip until hovered", s.AddToggle(() => S.StripCollapse, v => Set(() => S.StripCollapse = v)))
                    .Tooltip("Collapse strip", "Keep the strip tucked into a thin grade bar above the engine panel and pop it up when you hover over it.");
            });

            b.AddSection("Display", s =>
            {
                s.AddField("Look ahead", s.AddSlider(() => S.AheadMiles,
                    () => S.Metric ? $"{S.AheadMiles * 1.60934f:0.0} km" : $"{S.AheadMiles:0.0} mi",
                    v => S.AheadMiles = Mathf.Round(v * 2f) * 0.5f, 0.5f, 6f, false, _ => Settings.Save()))
                    .Tooltip("Look ahead", "How far ahead of the train to chart.");
                s.AddField("Strip height", s.AddSlider(() => S.StripHeight,
                    () => $"{Mathf.RoundToInt(S.StripHeight)} px",
                    v => S.StripHeight = Mathf.Round(v / 10f) * 10f, 60f, 240f, false, _ => Settings.Save()))
                    .Tooltip("Strip height", "Expanded height of the strip at 1080p.");
                s.AddField("Strip opacity", s.AddSlider(() => S.StripOpacity,
                    () => $"{Mathf.RoundToInt(S.StripOpacity * 100f)}%",
                    v => S.StripOpacity = v, 0f, 1f, false, _ => Settings.Save()))
                    .Tooltip("Strip opacity", "How solid the grade colour under the strip's line is.");
                s.AddField("Units", s.AddDropdown(new List<string> { "Miles & feet", "Kilometres & metres" }, S.Metric ? 1 : 0,
                    i => Set(() => S.Metric = i == 1)));
            });

            b.AddLabel("<size=90%>See RailroaderMods.com for more great mods!</size>");
        }

        private static void Set(Action change)
        {
            change();
            Settings.Save();
        }
    }
}
