using System.Windows.Media;

namespace Spawntrap.UI.ViewModels.Bootstrapper
{
    public class SpawntrapDialogViewModel : BootstrapperDialogViewModel
    {
        public Brush BackgroundBrush { get; }
        public Brush BorderBrush { get; }
        public Brush ForegroundBrush { get; }
        public Brush MutedBrush { get; }
        public Brush TrackBrush { get; }
        public Brush AccentBrush { get; }

        public string VersionText { get; }

        public string Headline { get; set; } = "Getting ready";

        public string Loadout { get; }

        public SpawntrapDialogViewModel(IBootstrapperDialog dialog, string version) : base(dialog)
        {
            bool light = App.Settings.Prop.Theme.GetFinal() == Theme.Light;

            BackgroundBrush = Freeze(light ? Color.FromRgb(0xF6, 0xF7, 0xF9) : Color.FromRgb(0x0A, 0x0A, 0x0A));
            BorderBrush     = Freeze(light ? Color.FromRgb(0xDD, 0xE1, 0xE7) : Color.FromRgb(0x2A, 0x2A, 0x2A));
            ForegroundBrush = Freeze(light ? Color.FromRgb(0x0A, 0x0A, 0x0A) : Color.FromRgb(0xF0, 0xF3, 0xF8));
            MutedBrush      = Freeze(light ? Color.FromRgb(0x5A, 0x61, 0x6E) : Color.FromRgb(0x9A, 0x9A, 0x9A));
            TrackBrush      = Freeze(light ? Color.FromRgb(0xE2, 0xE6, 0xEC) : Color.FromRgb(0x1C, 0x1C, 0x1C));
            AccentBrush     = Freeze(light ? Color.FromRgb(0xC8, 0x10, 0x2E) : Color.FromRgb(0xFF, 0x2E, 0x3B));

            VersionText = $"v{App.Version}" + (String.IsNullOrEmpty(version) ? "" : $"  •  Roblox {version}");

            var parts = new List<string>();

            if (App.Settings.Prop.Paused)
            {
                Loadout = "Paused: plain Roblox" + (App.Settings.Prop.MultiInstance ? "  •  Multi-instance" : "");
                return;
            }

            if (App.Settings.Prop.PerformancePreset != PerformancePreset.None)
                parts.Add($"Preset: {App.Settings.Prop.PerformancePreset}");

            if (!String.IsNullOrEmpty(App.Settings.Prop.WorldSky))
                parts.Add($"Sky: {App.Settings.Prop.WorldSky}");

            if (App.Settings.Prop.WorldRealTextures)
                parts.Add("Realistic dark textures");
            else if (App.Settings.Prop.WorldDarkTextures)
                parts.Add("Dark textures");

            if (App.Settings.Prop.MultiInstance)
                parts.Add("Multi-instance");

            Loadout = parts.Any() ? String.Join("  •  ", parts) : "Stock loadout";
        }

        private static SolidColorBrush Freeze(Color color)
        {
            var brush = new SolidColorBrush(color);
            brush.Freeze();
            return brush;
        }
    }
}
