namespace Spawntrap.Integrations.Skies
{
    public static class WetPatch
    {
        public record Option(int Value, string Label, float RoughScale, float F0);

        public static readonly Option[] Levels =
        {
            new(0, "Dry", 1f, 0.04f),
            new(1, "Damp", 0.45f, 0.06f),
            new(2, "Wet", 0.2f, 0.1f),
            new(3, "Soaked", 0.08f, 0.16f),
        };

        public static Option? Current => Levels.FirstOrDefault(x => x.Value == App.Settings.Prop.WorldWet && x.Value > 0);

        public static (GlossPatch.Level? gloss, GlossPatch.Level? reflections) Combine(GlossPatch.Level? gloss, GlossPatch.Level? reflections, Option? wet)
        {
            if (wet is null)
                return (gloss, reflections);

            var g = gloss is null || wet.RoughScale < gloss.Scale ? new GlossPatch.Level(100 + wet.Value, $"Wet {wet.Label}", wet.RoughScale) : gloss;
            var r = reflections is null || wet.F0 > reflections.Scale ? new GlossPatch.Level(100 + wet.Value, $"Wet {wet.Label}", wet.F0) : reflections;
            return (g, r);
        }
    }
}
