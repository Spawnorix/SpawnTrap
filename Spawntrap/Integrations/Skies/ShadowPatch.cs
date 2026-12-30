using System.Globalization;
using System.Reflection;

namespace Spawntrap.Integrations.Skies
{
    public static class ShadowPatch
    {
        public record Option(int Value, string Label, float Spread, float Sun = 0f, float Reach = 0f, int Search = 0, int Taps = 0, float Lamp = 0f, int LampSearch = 0, int LampTaps = 0);

        public static readonly Option[] Levels =
        {
            new(0, "Game", 1f),
            new(1, "Soft", 1.6f),
            new(2, "Softer", 2.2f),
            new(3, "Softest", 3f),
            new(4, "Realistic", 1f, 0.03f, 0.9f, 12, 16, 0.6f, 12, 16),
            new(5, "Realistic soft", 1f, 0.045f, 1.3f, 16, 32, 0.9f, 20, 32),
        };

        public static Option? Current => Levels.FirstOrDefault(x => x.Value == App.Settings.Prop.WorldShadows && x.Value > 0);

        private static string? _template, _sunTemplate, _lampTemplate;

        private static string Template => _template ??= Load("shadowblur");

        private static string Load(string name)
        {
            var asm = Assembly.GetExecutingAssembly();
            string resource = asm.GetManifestResourceNames().First(x => x.EndsWith($".Skies.{name}.hlsl"));
            using var stream = asm.GetManifestResourceStream(resource)!;
            using var reader = new StreamReader(stream);
            return reader.ReadToEnd();
        }

        private static (bool horizontal, int taps)? Pass(string name)
        {
            foreach (var (prefix, horizontal) in new[] { ("ShadowEvsmHBlurDFS_", true), ("ShadowEvsmVBlurLFS_", false) })
            {
                if (name.StartsWith(prefix) && int.TryParse(name[prefix.Length..], out int taps) && taps > 1 && taps % 2 == 1)
                    return (horizontal, taps);
            }

            return null;
        }

        public static string Source(bool horizontal, int taps, float spread) =>
            $"#define HBLUR {(horizontal ? 1 : 0)}\n#define TAPS {taps}\n#define SPREAD {spread.ToString("0.0###", CultureInfo.InvariantCulture)}\n" + Template;

        public static string SunSource(Option option) =>
            $"#define SUN {RainPatch.F(option.Sun)}\n#define REACH {RainPatch.F(option.Reach)}\n#define SEARCH {option.Search}\n#define TAPS {option.Taps}\n" + (_sunTemplate ??= Load("softshadow"));

        public static string LampSource(Option option) =>
            $"#define LAMP {RainPatch.F(option.Lamp)}\n#define REACH {RainPatch.F(option.Lamp * 1.5f)}\n#define SEARCH {option.LampSearch}\n#define TAPS {option.LampTaps}\n" + (_lampTemplate ??= Load("softlamp"));

        public static string Key(Option option) => option.Sun > 0f ? SunSource(option) + LampSource(option) : Source(true, 5, option.Spread);

        public static byte[] Apply(byte[] pack, Option option, out int changed)
        {
            int spliced = 0;
            if (option.Sun > 0f)
                pack = ColorGrade.SpliceShadows(pack, SunSource(option), LampSource(option), out spliced);

            var compiled = new Dictionary<string, byte[]>();

            byte[] result = ShaderPack.Replace(pack, (name, _) =>
            {
                if (Pass(name) is not { } pass)
                    return null;

                string source = Source(pass.horizontal, pass.taps, option.Sun > 0f ? Math.Clamp(5f / pass.taps, 0.35f, 1f) : option.Spread);
                if (!compiled.TryGetValue(source, out byte[]? code))
                    compiled[source] = code = D3DCompiler.Compile(source, "ps_5_0");

                return code;
            }, out int blurs);

            changed = option.Sun > 0f && (spliced == 0 || blurs == 0) ? 0 : spliced + blurs;
            return result;
        }
    }
}
