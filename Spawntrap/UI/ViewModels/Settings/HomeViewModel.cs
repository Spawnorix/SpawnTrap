using System.Windows;
using System.Windows.Input;

using CommunityToolkit.Mvvm.Input;

namespace Spawntrap.UI.ViewModels.Settings
{
    public class HomeViewModel : NotifyPropertyChangedViewModel
    {
        public event EventHandler<Type>? NavigateRequest;

        public StatsSummary Summary { get; } = new(topCount: 3, recentCount: 4);

        public string Greeting
        {
            get
            {
                int h = DateTime.Now.Hour;
                return h < 5 ? "Late night grind" : h < 12 ? "Good morning" : h < 18 ? "Good afternoon" : "Good evening";
            }
        }

        public string PresetText => App.Settings.Prop.PerformancePreset == PerformancePreset.None ? "Off" : App.Settings.Prop.PerformancePreset.ToString();
        public string SkyText => String.IsNullOrEmpty(App.Settings.Prop.WorldSky) ? "Default" : App.Settings.Prop.WorldSky!;
        public string TexturesText => WorldPacks.CustomTexturesPath(App.Settings.Prop.WorldCustomTextures) is not null ? App.Settings.Prop.WorldCustomTextures! : App.Settings.Prop.WorldRealTextures ? "Realistic dark" : App.Settings.Prop.WorldDarkTextures ? "Dark" : "Default";
        public string MultiText => App.Settings.Prop.MultiInstance ? "On" : "Off";

        public Visibility RecentVisibility => Summary.IsEmpty ? Visibility.Collapsed : Visibility.Visible;
        public Visibility NoRecentVisibility => Summary.IsEmpty ? Visibility.Visible : Visibility.Collapsed;

        public ICommand LaunchRobloxCommand => new RelayCommand(LaunchRoblox);

        public ICommand GoPerformanceCommand => new RelayCommand(() => NavigateRequest?.Invoke(this, typeof(Elements.Settings.Pages.PerformancePage)));
        public ICommand GoWorldCommand => new RelayCommand(() => NavigateRequest?.Invoke(this, typeof(Elements.Settings.Pages.WorldPage)));
        public ICommand GoStatsCommand => new RelayCommand(() => NavigateRequest?.Invoke(this, typeof(Elements.Settings.Pages.StatsPage)));

        private void LaunchRoblox()
        {
            if (App.FastFlags.Changed || App.PendingSettingTasks.Any())
            {
                Frontend.ShowMessageBox("Save your changes first so they apply to this launch.", MessageBoxImage.Information);
                return;
            }

            App.Settings.Save();
            Process.Start(Paths.Process, "-player");
        }
    }
}
