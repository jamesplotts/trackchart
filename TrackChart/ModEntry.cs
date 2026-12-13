using HarmonyLib;
using Railroader.Modding;
using UnityEngine;

namespace TrackChart
{
    // Entry point for Railroader's built-in mod loader (0.6+).
    public sealed class ModEntry : IModEntryPoint
    {
        internal static IModLogger Log;
        private const string HarmonyId = "jamesplotts.trackchart";
        private GameObject _host;
        private Harmony _harmony;

        public void OnModLoad(IModContext context)
        {
            Log = context.Log;
            Settings.Load(context.ModDirectory);
            _host = new GameObject("TrackChart");
            Object.DontDestroyOnLoad(_host);
            Surveyor surveyor = _host.AddComponent<Surveyor>();
            _host.AddComponent<ChartWindow>().Surveyor = surveyor;
            try
            {
                _harmony = new Harmony(HarmonyId);
                _harmony.PatchAll(typeof(ModEntry).Assembly);
            }
            catch (System.Exception e)
            {
                Log.Warning("TrackChart: no settings page (edit TrackChart.json instead): " + e.Message);
            }
        }

        public void OnModUnload()
        {
            _harmony?.UnpatchAll(HarmonyId);
            _harmony = null;
            if (_host != null)
                Object.Destroy(_host);
            _host = null;
            Log = null;
        }
    }
}
