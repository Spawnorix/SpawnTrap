using Spawntrap.UI.ViewModels.Settings;

namespace Spawntrap.UI.Elements.Settings.Pages
{
    public partial class WorldPage
    {
        public WorldPage()
        {
            DataContext = new WorldViewModel();
            InitializeComponent();
        }
    }
}
