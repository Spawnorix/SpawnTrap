using System.Reflection;

namespace Spawntrap.Models.Persistable
{
    public class GameProfileStore
    {
        public List<GameProfile> Games { get; set; } = new();
    }

    public class GameProfile
    {
        public long UniverseId { get; set; }

        public string Name { get; set; } = "";

        public List<long> PlaceIds { get; set; } = new();

        public DateTime Added { get; set; } = DateTime.Now;

        public bool Paused { get; set; } = false;

        public GameLook Look { get; set; } = new();
    }

    public class GameLook
    {
        public PerformancePreset PerformancePreset { get; set; } = PerformancePreset.None;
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
        public bool WorldWaterDetail { get; set; } = false;
        public bool WorldRealParticles { get; set; } = false;
        public bool WorldSmoothBody { get; set; } = false;
        private static readonly (PropertyInfo look, PropertyInfo settings)[] Pairs = typeof(GameLook)
            .GetProperties(BindingFlags.Public | BindingFlags.Instance)
            .Select(p => (p, typeof(Settings).GetProperty(p.Name)!))
            .ToArray();

        public static GameLook From(Settings settings)
        {
            var look = new GameLook();
            foreach (var (l, s) in Pairs)
                l.SetValue(look, s.GetValue(settings));
            return look;
        }

        public void ApplyTo(Settings settings)
        {
            foreach (var (l, s) in Pairs)
                s.SetValue(settings, l.GetValue(this));
        }
    }
}
