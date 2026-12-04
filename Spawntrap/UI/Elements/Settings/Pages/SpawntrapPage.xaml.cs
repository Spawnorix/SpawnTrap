using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using Spawntrap.UI.ViewModels.Settings;

namespace Spawntrap.UI.Elements.Settings.Pages
{
    public partial class SpawntrapPage
    {
        public SpawntrapPage()
        {
            DataContext = new SpawntrapViewModel();
            InitializeComponent();
        }
    }
}
