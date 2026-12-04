using Spawntrap.UI.ViewModels.Settings;

namespace Spawntrap.UI.Elements.Settings.Pages
{
    public partial class StatsPage
    {
        public StatsPage()
        {
            DataContext = new StatsViewModel();
            InitializeComponent();
        }
    }
}
