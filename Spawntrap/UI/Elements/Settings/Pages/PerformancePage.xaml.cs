using Spawntrap.UI.ViewModels.Settings;

namespace Spawntrap.UI.Elements.Settings.Pages
{
    public partial class PerformancePage
    {
        public PerformancePage()
        {
            DataContext = new PerformanceViewModel();
            InitializeComponent();
        }
    }
}
