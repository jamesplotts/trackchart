using System;
using System.IO;
using Newtonsoft.Json;

namespace TrackChart
{
    // TrackChart.json in the mod folder. Written with defaults on first run so players can edit it.
    internal sealed class Settings
    {
        public bool Visible = true;            // Ctrl+Shift+T steps through strip, full window, hidden
        public bool Strip = true;              // just the profile, see-through, above the engine panel
        public float StripHeight = 140f;       // strip height at 1080p
        public float StripOpacity = 0.45f;     // how solid the grade colour under the line is (0-1)
        public bool StripCollapse = true;      // collapse strip to a thin bar until hovered
        public float AheadMiles = 2f;          // how much track ahead to chart (0.5-6)
        public bool Metric = false;            // km and metres instead of miles and feet
        public float WindowX = -1f, WindowY = -1f;

        internal static Settings Current = new Settings();
        private static string _path;

        internal static void Load(string modDirectory)
        {
            try
            {
                _path = Path.Combine(modDirectory ?? "", "TrackChart.json");
                if (File.Exists(_path))
                    Current = JsonConvert.DeserializeObject<Settings>(File.ReadAllText(_path)) ?? new Settings();
                Save();
            }
            catch (Exception e)
            {
                ModEntry.Log?.Warning("TrackChart: couldn't read TrackChart.json, using defaults: " + e.Message);
                Current = new Settings();
            }
        }

        internal static void Save()
        {
            if (string.IsNullOrEmpty(_path))
                return;
            try
            {
                File.WriteAllText(_path, JsonConvert.SerializeObject(Current, Formatting.Indented));
            }
            catch (Exception e)
            {
                ModEntry.Log?.Warning("TrackChart: couldn't save TrackChart.json: " + e.Message);
            }
        }
    }
}


