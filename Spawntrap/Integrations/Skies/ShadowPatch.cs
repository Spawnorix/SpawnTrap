using System.Globalization;
using System.Reflection;

namespace Spawntrap.Integrations.Skies
{
    public static class ShadowPatch
    {
        public record Option(int Value, string Label, float Spread);

        public static readonly Option[] Levels =
        {
            new(0, "Game", 1f),
            new(1, "Soft", 1.6f),
            new(2, "Softer", 2.2f),
            new(3, "Softest", 3f),
        };

        public static Option? Current => Levels.FirstOrDefault(x => x.Value == App.Settings.Prop.WorldShadows && x.Value > 0);

        private static string? _template;

        private static string Template
        {
            get
            {
                if (_template is not null)
                    return _template;

                var asm = Assembly.GetExecutingAssembly();
                string resource = asm.GetManifestResourceNames().First(x => x.EndsWith(".Skies.shadowblur.hlsl"));
                using var stream = asm.GetManifestResourceStream(resource)!;
                using var reader = new StreamReader(stream);
                return _template = reader.ReadToEnd();
            }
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

        public static byte[] Apply(byte[] pack, Option option, out int changed)
        {
            var compiled = new Dictionary<string, byte[]>();

            return ShaderPack.Replace(pack, (name, _) =>
            {
                if (Pass(name) is not { } pass)
                    return null;

                string source = Source(pass.horizontal, pass.taps, option.Spread);
                if (!compiled.TryGetValue(source, out byte[]? code))
                    compiled[source] = code = D3DCompiler.Compile(source, "ps_5_0");

                return code;
            }, out changed);
        }
    }
}
