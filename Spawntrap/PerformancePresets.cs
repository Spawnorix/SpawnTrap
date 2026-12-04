namespace Spawntrap
{
    public static class PerformancePresets
    {
        private static readonly string[] OwnedFlags =
        {
            "FIntDebugForceMSAASamples",
            "DFFlagTextureQualityOverrideEnabled",
            "DFIntTextureQualityOverride",
            "DFIntDebugFRMQualityLevelOverride",
            "FIntFRMMinGrassDistance",
            "FIntFRMMaxGrassDistance",
            "DFIntCSGLevelOfDetailSwitchingDistance",
            "DFIntCSGLevelOfDetailSwitchingDistanceL12",
            "DFIntCSGLevelOfDetailSwitchingDistanceL23",
            "DFIntCSGLevelOfDetailSwitchingDistanceL34",
        };

        private static readonly Dictionary<PerformancePreset, Dictionary<string, string>> Flags = new()
        {
            [PerformancePreset.Potato] = new()
            {
                ["FIntDebugForceMSAASamples"] = "1",
                ["DFFlagTextureQualityOverrideEnabled"] = "True",
                ["DFIntTextureQualityOverride"] = "0",
                ["DFIntDebugFRMQualityLevelOverride"] = "1",
                ["FIntFRMMinGrassDistance"] = "0",
                ["FIntFRMMaxGrassDistance"] = "0",
                ["DFIntCSGLevelOfDetailSwitchingDistance"] = "0",
                ["DFIntCSGLevelOfDetailSwitchingDistanceL12"] = "0",
                ["DFIntCSGLevelOfDetailSwitchingDistanceL23"] = "0",
                ["DFIntCSGLevelOfDetailSwitchingDistanceL34"] = "0",
            },
            [PerformancePreset.Balanced] = new()
            {
                ["DFFlagTextureQualityOverrideEnabled"] = "True",
                ["DFIntTextureQualityOverride"] = "2",
                ["DFIntDebugFRMQualityLevelOverride"] = "10",
            },
            [PerformancePreset.Max] = new()
            {
                ["FIntDebugForceMSAASamples"] = "4",
                ["DFFlagTextureQualityOverrideEnabled"] = "True",
                ["DFIntTextureQualityOverride"] = "3",
                ["DFIntDebugFRMQualityLevelOverride"] = "21",
            },
        };

        public static string Describe(PerformancePreset preset) => preset switch
        {
            PerformancePreset.Potato => "Lowest graphics, no grass, simple parts. Best FPS on weak PCs.",
            PerformancePreset.Balanced => "Mid graphics with sharp textures. Good for most PCs.",
            PerformancePreset.Max => "Max graphics, best textures, 4x anti-aliasing.",
            _ => "Spawntrap doesn't touch graphics flags."
        };

        public static void Apply(PerformancePreset preset)
        {
            foreach (string flag in OwnedFlags)
                App.FastFlags.SetValue(flag, null);

            if (Flags.TryGetValue(preset, out var values))
            {
                foreach (var pair in values)
                    App.FastFlags.SetValue(pair.Key, pair.Value);
            }

            App.Settings.Prop.PerformancePreset = preset;
        }

        public static Dictionary<string, object> ApplyTo(IDictionary<string, object> flags, PerformancePreset preset)
        {
            var result = new Dictionary<string, object>(flags);

            foreach (string flag in OwnedFlags)
                result.Remove(flag);

            if (Flags.TryGetValue(preset, out var values))
            {
                foreach (var pair in values)
                    result[pair.Key] = pair.Value;
            }

            return result;
        }
    }
}
