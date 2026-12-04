using System.Buffers.Binary;
using System.Globalization;
using System.Reflection;

namespace Spawntrap.Integrations.Skies
{
    public static class PostProcess
    {
        public record Option(int Value, string Label, float Amount);

        public record Tone(string Key, string Label, int Id);

        public static readonly Tone[] Tones =
        {
            new("filmic", "Filmic", 4),
            new("agx", "AgX", 1),
            new("agxpunchy", "AgX Punchy", 2),
            new("aces", "ACES", 3),
        };

        public static readonly Option[] SharpenLevels =
        {
            new(0, "Off", 0f),
            new(1, "Low", 0f),
            new(2, "Medium", 0.5f),
            new(3, "High", 1f),
        };

        public static readonly Option[] ChromaLevels =
        {
            new(0, "Off", 0f),
            new(1, "Subtle", 0.0025f),
            new(2, "Strong", 0.01f),
        };

        public static readonly Option[] GrainLevels =
        {
            new(0, "Off", 0f),
            new(1, "Fine", 0.025f),
            new(2, "Heavy", 0.06f),
        };

        public static readonly Option[] BloomLevels =
        {
            new(1, "Off", 0f),
            new(2, "Less", 0.5f),
            new(0, "Game", 1f),
            new(3, "More", 1.6f),
        };

        public static readonly Option[] BlurLevels =
        {
            new(1, "Off", 0f),
            new(2, "Less", 0.5f),
            new(0, "Game", 1f),
        };

        public static readonly Option[] ColorCorrectionLevels =
        {
            new(1, "Off", 0f),
            new(2, "Less", 0.5f),
            new(0, "Game", 1f),
        };

        public static readonly Option[] RaysLevels =
        {
            new(1, "Off", 0f),
            new(2, "Less", 0.5f),
            new(0, "Game", 1f),
            new(3, "More", 1.8f),
        };

        public record GlowOption(int Value, string Label, float Knee, float Saturation);

        public static readonly GlowOption[] GlowLevels =
        {
            new(0, "Game", 0f, 1f),
            new(1, "Realistic", 0.08f, 1.3f),
            new(2, "Tight", 0.14f, 1.45f),
        };

        public record Settings(Tone? Tone, Option? Sharpen, Option? Chroma, Option? Grain,
            Option? Bloom = null, Option? Blur = null, Option? Rays = null, GlowOption? Glow = null, Option? ColorCorrection = null)
        {
            public bool Any => Tone is not null || Sharpen is not null || Chroma is not null || Grain is not null
                || Bloom is not null || Blur is not null || Rays is not null || Glow is not null || ColorCorrection is not null;
        }

        private static Option? Pick(Option[] levels, int value) => levels.FirstOrDefault(x => x.Value == value && x.Value > 0);

        public static Settings Current => new(
            Tones.FirstOrDefault(x => x.Key == App.Settings.Prop.WorldTone),
            Pick(SharpenLevels, App.Settings.Prop.WorldSharpen),
            Pick(ChromaLevels, App.Settings.Prop.WorldChroma),
            Pick(GrainLevels, App.Settings.Prop.WorldGrain),
            Pick(BloomLevels, App.Settings.Prop.WorldBloom),
            Pick(BlurLevels, App.Settings.Prop.WorldBlur),
            Pick(RaysLevels, App.Settings.Prop.WorldSunRays),
            GlowLevels.FirstOrDefault(x => x.Value == App.Settings.Prop.WorldGlow && x.Value > 0),
            Pick(ColorCorrectionLevels, App.Settings.Prop.WorldColorCorrection));

        private static string? _template;

        private static string Template
        {
            get
            {
                if (_template is not null)
                    return _template;

                var asm = Assembly.GetExecutingAssembly();
                string resource = asm.GetManifestResourceNames().First(x => x.EndsWith(".Skies.post.hlsl"));
                using var stream = asm.GetManifestResourceStream(resource)!;
                using var reader = new StreamReader(stream);
                return _template = reader.ReadToEnd();
            }
        }

        public static string Describe(Settings s) =>
            $"tone {s.Tone?.Key ?? "roblox"}, sharpen {s.Sharpen?.Label ?? "off"}, chroma {s.Chroma?.Label ?? "off"}, grain {s.Grain?.Label ?? "off"}, "
            + $"bloom {s.Bloom?.Label ?? "game"}, blur {s.Blur?.Label ?? "game"}, sun rays {s.Rays?.Label ?? "game"}, glow {s.Glow?.Label ?? "game"}, color correction {s.ColorCorrection?.Label ?? "game"}";

        public static bool IsTarget(string name) => name.StartsWith("ImageProcess") && name != "ImageProcessAlphaFS";

        private static string F(float f) => f.ToString("0.0#####", CultureInfo.InvariantCulture);

        public static string Source(string name, ISet<int> textures, Settings s)
        {
            bool fxcomp = textures.Contains(2);
            bool bloom = !fxcomp && textures.Contains(3);
            bool linear = name.Contains("Linear");
            bool neon = name.Contains("LQNeon") && bloom && !linear;

            var defines = new StringBuilder();
            void Define(string key, string value) => defines.Append($"#define {key} {value}\n");

            Define("TONE", (s.Tone?.Id ?? 0).ToString());
            Define("HAS_SHARP", s.Sharpen is null ? "0" : "1");
            Define("SHARP", F(s.Sharpen?.Amount ?? 0f));
            Define("HAS_CHROMA", s.Chroma is null ? "0" : "1");
            Define("CHROMA", F(s.Chroma?.Amount ?? 0f));
            Define("HAS_GRAIN", s.Grain is null ? "0" : "1");
            Define("GRAIN", F(s.Grain?.Amount ?? 0f));
            Define("HAS_BLOOMK", s.Bloom is null ? "0" : "1");
            Define("BLOOMK", F(s.Bloom?.Amount ?? 1f));
            Define("HAS_RAYSK", s.Rays is null ? "0" : "1");
            Define("RAYSK", F(s.Rays?.Amount ?? 1f));
            Define("HAS_BLURK", s.Blur is null ? "0" : "1");
            Define("BLURK", F(s.Blur?.Amount ?? 1f));
            Define("HAS_CCK", s.ColorCorrection is null ? "0" : "1");
            Define("CCK", F(s.ColorCorrection?.Amount ?? 1f));
            Define("BLOOM", bloom ? "1" : "0");
            Define("FXCOMP", fxcomp ? "1" : "0");
            Define("BLUR", textures.Contains(1) ? "1" : "0");
            Define("LINEAR", linear ? "1" : "0");
            Define("NEON", neon ? "1" : "0");
            Define("HAS_GLOW", s.Glow is null ? "0" : "1");
            Define("GLOWKNEE", F(s.Glow?.Knee ?? 0f));
            Define("GLOWSAT", F(s.Glow?.Saturation ?? 1f));

            return defines + Template;
        }

        public static HashSet<int> Textures(byte[] dxbc)
        {
            const int OpDclResource = 88;
            var words = ColorGrade.ShaderWords(dxbc, out _, out _);
            var slots = new HashSet<int>();

            for (int i = 2; i < words.Length;)
            {
                int op = (int)(words[i] & 0x7ff);
                int len = ColorGrade.InstructionLength(words, i);
                if (op == OpDclResource)
                    slots.Add((int)words[i + 2]);
                i += len;
            }

            return slots;
        }

        public static byte[] Apply(byte[] pack, Settings settings, out int changed)
        {
            var (names, table, records) = ShaderPack.ReadLayout(pack);

            var output = new MemoryStream();
            output.Write(pack);
            var moved = new Dictionary<int, (int offset, int size)>();
            var compiled = new Dictionary<string, byte[]>();

            for (int i = 0; i < records; i++)
            {
                int pos = table + i * 64;
                int offset = BinaryPrimitives.ReadInt32LittleEndian(pack.AsSpan(pos + 16));
                int size = BinaryPrimitives.ReadInt32LittleEndian(pack.AsSpan(pos + 20));
                int nameIndex = BinaryPrimitives.ReadUInt16LittleEndian(pack.AsSpan(pos + 30));

                if (pack[pos + 28] != (byte)'p' || nameIndex >= names.Count || !IsTarget(names[nameIndex]) || moved.ContainsKey(offset))
                    continue;

                if (size <= 12 + 32 || Encoding.ASCII.GetString(pack, offset + 12, 4) != "DXBC")
                    continue;

                string name = names[nameIndex];
                var original = pack.AsSpan(offset + 12, size - 12).ToArray();
                string source = Source(name, Textures(original), settings);
                if (!compiled.TryGetValue(source, out byte[]? code))
                    compiled[source] = code = D3DCompiler.Compile(source, "ps_5_0");

                var blob = new byte[12 + code.Length];
                Array.Copy(pack, offset, blob, 0, 12);
                if (settings.Grain is not null)
                    blob[0] |= 1;
                code.CopyTo(blob, 12);

                moved[offset] = ((int)output.Length, blob.Length);
                output.Write(blob);
            }

            byte[] data = output.ToArray();

            for (int i = 0; i < records; i++)
            {
                int pos = table + i * 64;
                int offset = BinaryPrimitives.ReadInt32LittleEndian(data.AsSpan(pos + 16));
                if (!moved.TryGetValue(offset, out var m))
                    continue;

                BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(pos + 16), m.offset);
                BinaryPrimitives.WriteInt32LittleEndian(data.AsSpan(pos + 20), m.size);
            }

            changed = moved.Count;
            return data;
        }
    }
}
