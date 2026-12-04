using Spawntrap.UI.ViewModels.Settings;

namespace Spawntrap.UI.Elements.Settings.Pages
{
    public partial class GamesPage
    {
        public GamesPage()
        {
            var viewModel = new GamesViewModel();
            DataContext = viewModel;
            InitializeComponent();

            Unloaded += (_, _) => viewModel.SaveOpenEditor();
        }
    }
}
