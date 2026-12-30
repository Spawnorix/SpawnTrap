using System.Collections.ObjectModel;

namespace Spawntrap.Models.Persistable
{
    public class Settings
    {
        public BootstrapperStyle BootstrapperStyle { get; set; } = BootstrapperStyle.SpawntrapDialog;
        public BootstrapperIcon BootstrapperIcon { get; set; } = BootstrapperIcon.IconSpawntrap;
        public string BootstrapperTitle { get; set; } = App.ProjectName;
        public string BootstrapperIconCustomLocation { get; set; } = "";
        public Theme Theme { get; set; } = Theme.Default;
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool DeveloperMode { get; set; } = false;
        public bool CheckForUpdates { get; set; } = true;
        public bool ConfirmLaunches { get; set; } = false;
        public string Locale { get; set; } = "nil";
        public bool UseFastFlagManager { get; set; } = true;
        public bool WPFSoftwareRender { get; set; } = false;
        public bool BackgroundUpdatesEnabled { get; set; } = false;
        public bool DebugDisableVersionPackageCleanup { get; set; } = false;
        public string? SelectedCustomTheme { get; set; } = null;
        public WebEnvironment WebEnvironment { get; set; } = WebEnvironment.Production;

        public bool EnableActivityTracking { get; set; } = true;
        public bool UseDiscordRichPresence { get; set; } = true;
        public bool HideRPCButtons { get; set; } = true;
        public bool ShowAccountOnRichPresence { get; set; } = false;
        public bool ShowServerDetails { get; set; } = false;
        public ObservableCollection<CustomIntegration> CustomIntegrations { get; set; } = new();

        public bool MultiInstance { get; set; } = false;
        public bool Paused { get; set; } = false;
        public bool TileWindows { get; set; } = true;
        public bool CloseRobloxTray { get; set; } = true;
        public bool WorldWaterDetail { get; set; } = false;
        public bool WorldRealParticles { get; set; } = false;
        public bool RiskyMods { get; set; } = false;
        public bool WorldSmoothBody { get; set; } = false;
        public string? Crosshair { get; set; } = null;
        public string CrosshairColor { get; set; } = "White";
        public int CrosshairSize { get; set; } = 32;
        public int FpsCap { get; set; } = 0;
        public bool RecordSessionStats { get; set; } = true;
        public PerformancePreset PerformancePreset { get; set; } = PerformancePreset.None;
        public Integrations.RobloxPriority RobloxPriority { get; set; } = Integrations.RobloxPriority.Normal;
        public bool RobloxNoThrottle { get; set; } = false;
        public bool RobloxSkipCore0 { get; set; } = false;
        public string? WorldSky { get; set; } = null;
        public bool WorldDarkTextures { get; set; } = false;
        public bool WorldRealTextures { get; set; } = false;
        public string? WorldCustomTextures { get; set; } = null;
        public int WorldShadows { get; set; } = 0;
        public int WorldWater { get; set; } = 0;
        public int WorldGloss { get; set; } = 0;
        public int WorldReflections { get; set; } = 0;
        public int WorldSkyReflectionMode { get; set; } = 0;
        public string? WorldColor { get; set; } = null;
        public string? WorldTone { get; set; } = null;
        public int WorldSharpen { get; set; } = 0;
        public int WorldChroma { get; set; } = 0;
        public int WorldGrain { get; set; } = 0;
        public int WorldFog { get; set; } = 0;
        public int WorldBloom { get; set; } = 0;
        public int WorldBlur { get; set; } = 0;
        public int WorldColorCorrection { get; set; } = 0;
        public int WorldSunRays { get; set; } = 0;
        public int WorldGlow { get; set; } = 0;
        public bool WorldReplaceGameSkies { get; set; } = false;
        public string? WorldSkyEffect { get; set; } = null;
        public bool WorldSmoothSky { get; set; } = true;
        public int WorldRain3D { get; set; } = 0;
        public int WorldSnow3D { get; set; } = 0;
        public bool WorldDrunk { get; set; } = false;
        public bool WorldLightning { get; set; } = false;
        public string? WorldSkyGif { get; set; } = null;
        public int WorldTerrain { get; set; } = 0;
        public int WorldWet { get; set; } = 0;
        public int WorldRelief { get; set; } = 0;
        public int WorldMaterials { get; set; } = 0;
        public int WorldTrace { get; set; } = 0;
        public int WorldAir { get; set; } = 0;
        public int WorldAO { get; set; } = 0;
        public int WorldGrass { get; set; } = 0;
        public bool WorldSunMoon { get; set; } = false;

        public bool UseDisableAppPatch { get; set; } = false;
    }
}
