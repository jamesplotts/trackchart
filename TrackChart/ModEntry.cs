using Railroader.Modding;
using UnityEngine;

namespace TrackChart
{
    // Entry point for Railroader's built-in mod loader (0.6+).
    public sealed class ModEntry : IModEntryPoint
    {
        internal static IModLogger Log;
        private GameObject _host;

        public void OnModLoad(IModContext context)
        {
            Log = context.Log;
            Settings.Load(context.ModDirectory);
            _host = new GameObject("TrackChart");
            Object.DontDestroyOnLoad(_host);
            Surveyor surveyor = _host.AddComponent<Surveyor>();
            _host.AddComponent<ChartWindow>().Surveyor = surveyor;
        }

        public void OnModUnload()
        {
            if (_host != null)
                Object.Destroy(_host);
            _host = null;
            Log = null;
        }
    }
}
