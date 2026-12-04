using System.Windows;
using System.Windows.Input;

using CommunityToolkit.Mvvm.Input;

namespace Spawntrap.UI.ViewModels.Settings
{
    public class PresetOption : NotifyPropertyChangedViewModel
    {
        public PerformancePreset Preset { get; init; }
        public string Title { get; init; } = "";
        public string Tag { get; init; } = "";
        public string Description { get; init; } = "";
        public bool IsSelected { get; set; }
        public ICommand SelectCommand { get; init; } = null!;
    }

    public class PerformanceViewModel : NotifyPropertyChangedViewModel
    {
        public List<PresetOption> Presets { get; }

        public PerformanceViewModel()
        {
            Presets = new()
            {
                Make(PerformancePreset.Potato, "Potato", "MAX FPS"),
                Make(PerformancePreset.Balanced, "Balanced", "RECOMMENDED"),
                Make(PerformancePreset.Max, "Max", "BEST LOOKS"),
                Make(PerformancePreset.None, "Off", "STOCK"),
            };
        }

        private PresetOption Make(PerformancePreset preset, string title, string tag) => new()
        {
            Preset = preset,
            Title = title,
            Tag = tag,
            Description = PerformancePresets.Describe(preset),
            IsSelected = App.Settings.Prop.PerformancePreset == preset,
            SelectCommand = new RelayCommand(() => Select(preset))
        };

        private void Select(PerformancePreset preset)
        {
            PerformancePresets.Apply(preset);

            foreach (var option in Presets)
            {
                option.IsSelected = option.Preset == preset;
                option.OnPropertyChanged(nameof(PresetOption.IsSelected));
            }
        }

        private const string FpsFlag = "DFIntTaskSchedulerTargetFps";

        public static readonly int[] FpsCaps = { 0, 30, 60, 75, 120, 144, 165, 180, 240, 360, 9999 };

        public List<string> FpsCapNames { get; } = FpsCaps
            .Select(x => x switch { 0 => "Roblox default", 9999 => "Unlimited", _ => $"{x} FPS" })
            .ToList();

        public int FpsCapIndex
        {
            get
            {
                if (!int.TryParse(App.FastFlags.GetValue(FpsFlag), out int fps))
                    return 0;

                int index = Array.IndexOf(FpsCaps, fps);
                return index < 0 ? 0 : index;
            }
            set
            {
                int fps = FpsCaps[Math.Clamp(value, 0, FpsCaps.Length - 1)];
                App.FastFlags.SetValue(FpsFlag, fps == 0 ? null : fps);
            }
        }

        public bool MultiInstanceEnabled
        {
            get => App.Settings.Prop.MultiInstance;
            set
            {
                App.Settings.Prop.MultiInstance = value;
                OnPropertyChanged(nameof(MultiInstanceEnabled));
            }
        }

        public bool Paused
        {
            get => App.Settings.Prop.Paused;
            set => App.Settings.Prop.Paused = value;
        }

        public bool TileWindows
        {
            get => App.Settings.Prop.TileWindows;
            set => App.Settings.Prop.TileWindows = value;
        }

        public bool CloseRobloxTray
        {
            get => App.Settings.Prop.CloseRobloxTray;
            set => App.Settings.Prop.CloseRobloxTray = value;
        }

        public string TileNote => $"Grid on open/close. {Integrations.WindowTiler.HotkeyText} re-tiles.";

        public int PriorityIndex
        {
            get => (int)App.Settings.Prop.RobloxPriority;
            set => App.Settings.Prop.RobloxPriority = (Integrations.RobloxPriority)value;
        }

        public bool NoThrottle
        {
            get => App.Settings.Prop.RobloxNoThrottle;
            set => App.Settings.Prop.RobloxNoThrottle = value;
        }

        public bool SkipCore0
        {
            get => App.Settings.Prop.RobloxSkipCore0;
            set => App.Settings.Prop.RobloxSkipCore0 = value;
        }

        public bool NvidiaAvailable { get; } = Integrations.NvidiaTuning.Available;

        public string NvidiaNote => NvidiaAvailable
            ? "Driver work on more CPU cores."
            : "Needs an NVIDIA GeForce card. None found.";

        private readonly Dictionary<string, bool> _nv = Integrations.NvidiaTuning.All.ToDictionary(
            t => t.Key,
            t => Integrations.NvidiaTuning.Available && Integrations.NvidiaTuning.Get(t));
        private bool _changingNv;

        private void SetNv(Integrations.NvidiaTuning.Tweak tweak, bool value, string property)
        {
            if (_changingNv || value == _nv[tweak.Key])
                return;

            _changingNv = true;
            bool ok = Integrations.NvidiaTuning.Set(tweak, value);
            _nv[tweak.Key] = Integrations.NvidiaTuning.Get(tweak);
            _changingNv = false;

            if (!ok)
                Frontend.ShowMessageBox("Couldn't change the NVIDIA setting. Allow the Windows prompt and try again.", MessageBoxImage.Warning);

            OnPropertyChanged(property);
        }

        public bool ThreadedOptimization
        {
            get => _nv[Integrations.NvidiaTuning.Threaded.Key];
            set => SetNv(Integrations.NvidiaTuning.Threaded, value, nameof(ThreadedOptimization));
        }

        public bool LowLatency
        {
            get => _nv[Integrations.NvidiaTuning.LowLatency.Key];
            set => SetNv(Integrations.NvidiaTuning.LowLatency, value, nameof(LowLatency));
        }

        public bool MaxPower
        {
            get => _nv[Integrations.NvidiaTuning.MaxPower.Key];
            set => SetNv(Integrations.NvidiaTuning.MaxPower, value, nameof(MaxPower));
        }
    }
}
