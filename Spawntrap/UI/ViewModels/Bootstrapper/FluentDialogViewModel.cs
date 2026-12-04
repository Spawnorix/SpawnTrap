using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows.Media;
using Wpf.Ui.Appearance;

namespace Spawntrap.UI.ViewModels.Bootstrapper
{
    public class FluentDialogViewModel : BootstrapperDialogViewModel
    {
        public BackgroundType WindowBackdropType { get; set; } = BackgroundType.Mica;

        public bool Glass { get; set; }

        public SolidColorBrush GlassBorderBrush { get; set; } = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0));

        public SolidColorBrush BackgroundColourBrush { get; set; } = new SolidColorBrush(Color.FromArgb(0, 0, 0, 0));

        [Obsolete("Do not use this! This is for the designer only.", true)]
        public FluentDialogViewModel() : base()
        { }

        public FluentDialogViewModel(IBootstrapperDialog dialog, bool aero) : base(dialog)
        {
            Glass = aero;
            WindowBackdropType = aero ? BackgroundType.None : BackgroundType.Mica;

            if (aero)
            {
                bool light = App.Settings.Prop.Theme.GetFinal() == Enums.Theme.Light;

                BackgroundColourBrush = light ?
                    new SolidColorBrush(Color.FromArgb(130, 245, 245, 245)) :
                    new SolidColorBrush(Color.FromArgb(140, 0, 0, 0));

                GlassBorderBrush = light ?
                    new SolidColorBrush(Color.FromArgb(60, 0, 0, 0)) :
                    new SolidColorBrush(Color.FromArgb(60, 255, 255, 255));
            }
        }
    }
}
