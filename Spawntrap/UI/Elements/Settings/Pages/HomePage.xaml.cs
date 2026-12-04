using System.Windows;

using Spawntrap.UI.ViewModels.Settings;

namespace Spawntrap.UI.Elements.Settings.Pages
{
    public partial class HomePage
    {
        public HomePage()
        {
            var viewModel = new HomeViewModel();

            viewModel.NavigateRequest += (_, pageType) =>
            {
                if (Window.GetWindow(this) is MainWindow window)
                    window.Navigate(pageType);
            };

            DataContext = viewModel;
            InitializeComponent();
        }
    }
}
