namespace Spawntrap.UI.Elements.Settings
{
    public partial class WorldOptions
    {
        public WorldOptions()
        {
            InitializeComponent();
            Loaded += (_, _) => (DataContext as ViewModels.Settings.WorldViewModel)?.RefreshLock();
        }
    }
}
