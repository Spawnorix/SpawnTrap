using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;

namespace Spawntrap.UI.ViewModels.Installer
{
    internal class LaunchMenuViewModel : NotifyPropertyChangedViewModel
    {
        public event EventHandler<NextAction>? CloseWindowRequest;

        public bool Paused
        {
            get => App.Settings.Prop.Paused;
            set
            {
                App.Settings.Prop.Paused = value;
                App.Settings.Save();
                OnPropertyChanged(nameof(Paused));
            }
        }

        public string Version =>string.Format(Strings.Menu_About_Version, App.Version);

        public ICommand LaunchSettingsCommand => new RelayCommand(() => CloseWindowRequest?.Invoke(this, NextAction.LaunchSettings));

        public ICommand LaunchRobloxCommand => new RelayCommand(() => CloseWindowRequest?.Invoke(this, NextAction.LaunchRoblox));

        public ICommand LaunchRobloxStudioCommand => new RelayCommand(() => CloseWindowRequest?.Invoke(this, NextAction.LaunchRobloxStudio));

        public ICommand LaunchHelpCommand => new RelayCommand(() => Utilities.ShellExecute(StaticContent.HelpURL));
    }
}
