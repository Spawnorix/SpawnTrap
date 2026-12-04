using System.ComponentModel;
using System.Windows;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Media.Animation;
using System.Windows.Shell;

using Spawntrap.UI.Elements.Bootstrapper.Base;
using Spawntrap.UI.ViewModels.Bootstrapper;

namespace Spawntrap.UI.Elements.Bootstrapper
{
    public partial class SpawntrapDialog : IBootstrapperDialog
    {
        private readonly SpawntrapDialogViewModel _viewModel;

        public Spawntrap.Bootstrapper? Bootstrapper { get; set; }

        private bool _isClosing;

        #region UI Elements
        public string Message
        {
            get => _viewModel.Message;
            set
            {
                string message = value;
                if (message.EndsWith("..."))
                    message = message[..^3];

                _viewModel.Message = message;
                _viewModel.Headline = HeadlineFor(message);
                _viewModel.OnPropertyChanged(nameof(_viewModel.Message));
                _viewModel.OnPropertyChanged(nameof(_viewModel.Headline));
            }
        }

        public ProgressBarStyle ProgressStyle
        {
            get => _viewModel.ProgressIndeterminate ? ProgressBarStyle.Marquee : ProgressBarStyle.Continuous;
            set
            {
                _viewModel.ProgressIndeterminate = (value == ProgressBarStyle.Marquee);
                _viewModel.OnPropertyChanged(nameof(_viewModel.ProgressIndeterminate));
            }
        }

        public int ProgressMaximum
        {
            get => _viewModel.ProgressMaximum;
            set
            {
                _viewModel.ProgressMaximum = value;
                _viewModel.OnPropertyChanged(nameof(_viewModel.ProgressMaximum));
            }
        }

        public int ProgressValue
        {
            get => _viewModel.ProgressValue;
            set
            {
                _viewModel.ProgressValue = value;
                _viewModel.OnPropertyChanged(nameof(_viewModel.ProgressValue));
            }
        }

        public TaskbarItemProgressState TaskbarProgressState
        {
            get => _viewModel.TaskbarProgressState;
            set
            {
                _viewModel.TaskbarProgressState = value;
                _viewModel.OnPropertyChanged(nameof(_viewModel.TaskbarProgressState));
            }
        }

        public double TaskbarProgressValue
        {
            get => _viewModel.TaskbarProgressValue;
            set
            {
                _viewModel.TaskbarProgressValue = value;
                _viewModel.OnPropertyChanged(nameof(_viewModel.TaskbarProgressValue));
            }
        }

        public bool CancelEnabled
        {
            get => _viewModel.CancelEnabled;
            set
            {
                _viewModel.CancelEnabled = value;
                _viewModel.OnPropertyChanged(nameof(_viewModel.CancelEnabled));
                _viewModel.OnPropertyChanged(nameof(_viewModel.CancelButtonVisibility));
            }
        }
        #endregion

        public SpawntrapDialog()
        {
            string version = Utilities.GetRobloxVersionStr(false);
            _viewModel = new SpawntrapDialogViewModel(this, version);
            DataContext = _viewModel;

            InitializeComponent();

            Loaded += (_, _) => ((Storyboard)Resources["Pulse"]).Begin(this, true);
        }

        private static string HeadlineFor(string message)
        {
            string m = message.ToLowerInvariant();

            if (m.Contains("connect")) return "Connecting";
            if (m.Contains("download") || m.Contains("upgrad") || m.Contains("install") || m.Contains("extract")) return "Updating Roblox";
            if (m.Contains("modif") || m.Contains("mod")) return "Applying your loadout";
            if (m.Contains("start")) return "Spawning in";
            if (m.Contains("wait")) return "Hold on";

            return "Getting ready";
        }

        private void Window_MouseLeftButtonDown(object sender, MouseButtonEventArgs e)
        {
            if (e.ButtonState == MouseButtonState.Pressed)
                DragMove();
        }

        private void Window_Closing(object sender, CancelEventArgs e)
        {
            if (!_isClosing)
                Bootstrapper?.Cancel();
        }

        #region IBootstrapperDialog Methods
        public void ShowBootstrapper() => this.ShowDialog();

        public void CloseBootstrapper()
        {
            _isClosing = true;
            Dispatcher.BeginInvoke(this.Close);
        }

        public void ShowSuccess(string message, Action? callback) => BaseFunctions.ShowSuccess(message, callback);
        #endregion
    }
}
