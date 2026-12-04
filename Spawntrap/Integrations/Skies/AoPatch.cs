using System.Globalization;
using System.Reflection;

namespace Spawntrap.Integrations.Skies
{
    public static class AoPatch
    {
        public record Option(int Value, string Label, float Strength, float Floor);

        public static readonly Option[] Levels =
        {
            new(0, "Game", 1f, 0.5f),
            new(1, "Deeper", 1.4f, 0.3f),
            new(2, "Strong", 1.9f, 0.18f),
            new(3, "Strongest", 2.6f, 0.08f),
        };

        public static Option? Current => Levels.FirstOrDefault(x => x.Value == App.Settings.Prop.WorldAO && x.Value > 0);

        private static string? _template;

        private static string Template
        {
            get
            {
                if (_template is not null)
                    return _template;

                var asm = Assembly.GetExecutingAssembly();
                string resource = asm.GetManifestResourceNames().First(x => x.EndsWith(".Skies.ao.hlsl"));
                using var stream = asm.GetManifestResourceStream(resource)!;
                using var reader = new StreamReader(stream);
                return _template = reader.ReadToEnd();
            }
        }

        private static int? Mode(string name) => name switch
        {
            "HbaoCompositFS" => 0,
            "HbaoCompositClippedFS" => 1,
            "SSAOCompositFS" => 2,
            _ => null
        };

        private static string F(float f) => f.ToString("0.0###", CultureInfo.InvariantCulture);

        public static string Source(int mode, Option option) =>
            $"#define MODE {mode}\n#define STRENGTH {F(option.Strength)}\n#define FLOOR {F(option.Floor)}\n" + Template;

        public static byte[] Apply(byte[] pack, Option option, out int changed)
        {
            var compiled = new Dictionary<int, byte[]>();

            return ShaderPack.Replace(pack, (name, _) =>
            {
                if (Mode(name) is not int mode)
                    return null;

                if (!compiled.TryGetValue(mode, out byte[]? code))
                    compiled[mode] = code = D3DCompiler.Compile(Source(mode, option), "ps_5_0");

                return code;
            }, out changed);
        }
    }
}
