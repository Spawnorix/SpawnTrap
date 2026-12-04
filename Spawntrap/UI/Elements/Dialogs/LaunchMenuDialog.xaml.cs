using System.Windows.Media.Imaging;

using Spawntrap.UI.ViewModels.Installer;

namespace Spawntrap.UI.Elements.Dialogs
{
    public partial class LaunchMenuDialog
    {
        public NextAction CloseAction = NextAction.Terminate;

        private readonly LaunchMenuViewModel ViewModel = new();

        public LaunchMenuDialog()
        {
            ViewModel.CloseWindowRequest += (_, closeAction) =>
            {
                CloseAction = closeAction;
                Close();
            };

            DataContext = ViewModel;

            InitializeComponent();

            string logoFilename = "WordmarkDark.png";

            if (App.Settings.Prop.Theme.GetFinal() == Theme.Light)
                logoFilename = "WordmarkLight.png";

            Logo.Source = new BitmapImage(new Uri($"pack://application:,,,/Resources/{logoFilename}"));
        }
    }
}
