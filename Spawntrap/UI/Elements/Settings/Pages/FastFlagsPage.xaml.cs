using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

using Spawntrap.UI.ViewModels.Settings;

namespace Spawntrap.UI.Elements.Settings.Pages
{
    public partial class FastFlagsPage
    {
        private bool _initialLoad = false;

        private FastFlagsViewModel _viewModel = null!;

        public FastFlagsPage()
        {
            SetupViewModel();
            InitializeComponent();
        }

        private void SetupViewModel()
        {
            _viewModel = new FastFlagsViewModel();
            DataContext = _viewModel;
        }

        private void Page_Loaded(object sender, RoutedEventArgs e)
        {
            if (!_initialLoad)
            {
                _initialLoad = true;
                return;
            }

            SetupViewModel();
        }

        private void AddOnEnter(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter)
                return;

            (sender as TextBox)?.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
            _viewModel.AddCommand.Execute(null);
            e.Handled = true;
        }

        private void CommitOnEnter(object sender, KeyEventArgs e)
        {
            if (e.Key != Key.Enter)
                return;

            (sender as TextBox)?.GetBindingExpression(TextBox.TextProperty)?.UpdateSource();
            e.Handled = true;
        }
    }
}
