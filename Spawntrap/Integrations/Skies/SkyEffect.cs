using System.Reflection;
using System.Security.Cryptography;

namespace Spawntrap.Integrations.Skies
{
    public class SkyEffect
    {
        public string Key { get; init; } = "";
        public string Label { get; init; } = "";
        public string Functions { get; init; } = "";
        public string Pixel { get; init; } = "";
        public SortedDictionary<string, float> Defaults { get; init; } = new();
        public bool Keep { get; set; }

        public bool Smooth { get; set; }

        public static SkyEffect Plain() => new() { Key = "plain", Label = "Plain", Pixel = "return rgb;", Keep = true };

        private static string Hlsl(string name)
        {
            var asm = Assembly.GetExecutingAssembly();
            string resource = asm.GetManifestResourceNames().First(x => x.EndsWith(".Skies." + name));
            using var stream = asm.GetManifestResourceStream(resource)!;
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }

        private static SortedDictionary<string, float> Map(params (string, float)[] pairs) => new(pairs.ToDictionary(x => x.Item1, x => x.Item2));

        private static SkyEffect Make(string key, string label, string[] functions, string pixel, params (string, float)[] defaults) => new()
        {
            Key = key,
            Label = label,
            Functions = String.Concat(functions.Select(Hlsl)),
            Pixel = Hlsl(pixel),
            Defaults = Map(defaults)
        };

        public static readonly IReadOnlyList<(string Key, string Label)> Offered = new[]
        {
            ("neotokyo", "Neo Tokyo"),
            ("aurora", "Aurora"),
            ("synthwave", "Synthwave"),
            ("bloodmoon", "Blood Moon"),
            ("rain", "Rain"),
            ("snow", "Snow"),
            ("storm", "Storm"),
            ("sakura", "Sakura"),
            ("shootingstars", "Shooting Stars"),
            ("lanterns", "Lantern Festival"),
            ("sunsetocean", "Sunset Ocean"),
            ("gif", "GIF"),
            ("clockprobe", "Clock test"),
        };

        public static SkyEffect Get(string key, string? gifPath = null) => key switch
        {
            "rain" => Make(key, "Rain", new[] { "rain_functions.hlsl", "fall_functions.hlsl" }, "rain_effect.hlsl",
                ("RAIN", 2.8f), ("SPEED", 0.5f), ("SLANT", 0.34f), ("SOFT", 1.0f), ("DARK", 1.0f), ("MIST", 1.0f)),
            "storm" => Make(key, "Storm", new[] { "rain_functions.hlsl", "fall_functions.hlsl" }, "storm_effect.hlsl",
                ("RAIN", 2.8f), ("LIGHTNING", 1.0f), ("SPEED", 1.0f), ("SLANT", 0.34f), ("SOFT", 0.0f)),
            "snow" => Make(key, "Snow", new[] { "snow_functions.hlsl", "fall_functions.hlsl" }, "snow_effect.hlsl",
                ("AMOUNT", 1.0f), ("SPEED", 1.0f), ("DENSITY", 0.45f), ("SLANT", 0.14f)),
            "aurora" => Make(key, "Aurora", new[] { "aurora_functions.hlsl" }, "aurora_effect.hlsl",
                ("SPEED", 0.9f), ("TOP", 62.0f), ("DIM", 0.08f), ("GLOW", 0.75f), ("STARS", 0.8f)),
            "sakura" => Make(key, "Sakura", new[] { "sakura_functions.hlsl" }, "sakura_effect.hlsl",
                ("PETALS", 0.70f), ("SPEED", 1.0f), ("GLIDE", 1.0f), ("SWAYS", 0.8f), ("TREES", 1.0f), ("LEVEL", 0.58f)),
            "neotokyo" => Make(key, "Neo Tokyo", new[] { "rain_functions.hlsl", "neotokyo_glyphs.hlsl", "neotokyo_functions.hlsl", "fall_functions.hlsl" }, "neotokyo_effect.hlsl",
                ("RAIN", 0.45f), ("SPEED", 0.4f), ("SLANT", 0.10f), ("SOFT", 1.0f), ("NEON", 1.0f), ("LEVEL", 1.0f)),
            "shootingstars" => Make(key, "Shooting Stars", new[] { "stars_functions.hlsl" }, "stars_effect.hlsl",
                ("STARS", 1.0f), ("MILKY", 1.0f), ("METEORS", 1.0f), ("LEVEL", 1.0f)),
            "lanterns" => Make(key, "Lantern Festival", new[] { "lanterns_functions.hlsl" }, "lanterns_effect.hlsl",
                ("LANTERNS", 1.0f), ("LEVEL", 1.0f)),
            "sunsetocean" => Make(key, "Sunset Ocean", new[] { "sunset_functions.hlsl" }, "sunset_effect.hlsl",
                ("SUN", 1.0f), ("CLOUDS", 1.0f), ("LEVEL", 0.9f)),
            "synthwave" => Make(key, "Synthwave", new[] { "synthwave_functions.hlsl" }, "synthwave_effect.hlsl",
                ("SIZE", 1.0f), ("GRID", 1.0f), ("LEVEL", 0.9f)),
            "bloodmoon" => Make(key, "Blood Moon", new[] { "bloodmoon_functions.hlsl" }, "bloodmoon_effect.hlsl",
                ("SIZE", 1.0f), ("CLOUDS", 1.0f), ("FOG", 1.0f), ("LEVEL", 1.0f)),
            "clockprobe" => Make(key, "Clock test", Array.Empty<string>(), "clockprobe_effect.hlsl"),
            "gif" => GifSky.Make(gifPath ?? throw new Exception("Pick a GIF first"), Hlsl("gif_functions.hlsl"), Hlsl("gif_effect.hlsl")),
            _ => throw new ArgumentException($"Unknown sky effect '{key}'")
        };

        private static string Defines(SortedDictionary<string, float> defaults, params (string, int)[] flags)
        {
            var sb = new StringBuilder();
            foreach (var pair in defaults)
                sb.Append($"#define {pair.Key} {pair.Value.ToString("R", CultureInfo.InvariantCulture)}\n");
            foreach (var (key, value) in flags)
                sb.Append($"#define {key} {value}\n");
            return sb.ToString();
        }

        private string Fill(string template) => template.Replace("@FUNCTIONS@", Functions).Replace("@EFFECT@", Pixel);

        public string PixelSource(string name) =>
            Defines(Defaults, ("RGBE", name.Contains("RGBE") ? 1 : 0), ("LINEAR", name.Contains("Linear") ? 1 : 0), ("ENV", name.Contains("Env") ? 1 : 0), ("HAS_EFFECT", 1), ("KEEP", Keep && !name.Contains("Env") ? 1 : 0), ("SMOOTH", Smooth ? 1 : 0))
            + Fill(Hlsl("pixel.hlsl"));

        public string ClassicPixelSource(string name)
        {
            bool linear = name.Contains("Linear");
            return Defines(Defaults, ("RGBE", name.Contains("RGBE") ? 1 : 0), ("LINEAR", linear ? 1 : 0), ("VCOLOR", !linear || name.Contains("VColor") ? 1 : 0), ("ENV", 0), ("HAS_EFFECT", 1), ("SMOOTH", Smooth ? 1 : 0))
                + Fill(Hlsl("classic_pixel.hlsl"));
        }

        public string ClassicVertexSource() => Defines(Defaults) + Hlsl("classic_vertex.hlsl").Replace("@MOVE@", "return position;");
    }

    internal static class SkyShaderCache
    {
        private static string Folder => Path.Combine(Paths.Base, "SkyShaders", "cache");

        public static byte[]? Compile(string name, bool vertex, bool classic, SkyEffect effect)
        {
            string source, target;

            if (vertex)
            {
                if (!classic)
                    return null;
                (source, target) = (effect.ClassicVertexSource(), "vs_5_0");
            }
            else
            {
                (source, target) = (classic ? effect.ClassicPixelSource(name) : effect.PixelSource(name), "ps_5_0");
            }

            string hash = Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(target + "\0" + source))).ToLowerInvariant();
            string path = Path.Combine(Folder, hash + ".dxbc");

            if (File.Exists(path))
            {
                byte[] cached = File.ReadAllBytes(path);
                if (cached.Length > 4 && cached[0] == 'D' && cached[1] == 'X' && cached[2] == 'B' && cached[3] == 'C')
                    return cached;
            }

            byte[] code = D3DCompiler.Compile(source, target);

            Directory.CreateDirectory(Folder);
            string partial = path + ".part";
            File.WriteAllBytes(partial, code);
            File.Move(partial, path, true);

            return code;
        }
    }
}
