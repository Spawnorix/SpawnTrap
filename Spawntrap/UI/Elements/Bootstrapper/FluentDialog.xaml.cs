using Spawntrap.UI.Elements.Bootstrapper.Base;
using Spawntrap.UI.ViewModels.Bootstrapper;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Drawing;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Forms;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using System.Windows.Shell;
using System.Windows.Threading;

namespace Spawntrap.UI.Elements.Bootstrapper
{
    public partial class FluentDialog : IBootstrapperDialog
    {
        private readonly FluentDialogViewModel _viewModel;

        public Spawntrap.Bootstrapper? Bootstrapper { get; set; }

        private bool _isClosing;

        #region UI Elements
        public string Message
        {
            get => _viewModel.Message;
            set
            {
                _viewModel.Message = value;
                _viewModel.OnPropertyChanged(nameof(_viewModel.Message));
                _viewModel.OnPropertyChanged(nameof(_viewModel.Hint));
                _viewModel.OnPropertyChanged(nameof(_viewModel.HintVisibility));
            }
        }

        public ProgressBarStyle ProgressStyle
        {
            get => _viewModel.ProgressIndeterminate ? ProgressBarStyle.Marquee : ProgressBarStyle.Continuous;
            set
            {
                _viewModel.ProgressIndeterminate = (value == ProgressBarStyle.Marquee);
                _viewModel.OnPropertyChanged(nameof(_viewModel.ProgressIndeterminate));
            }
        }

        public int ProgressMaximum
        {
            get => _viewModel.ProgressMaximum;
            set
            {
                _viewModel.ProgressMaximum = value;
                _viewModel.OnPropertyChanged(nameof(_viewModel.ProgressMaximum));
            }
        }

        public int ProgressValue
        {
            get => _viewModel.ProgressValue;
            set
            {
                _viewModel.ProgressValue = value;
                _viewModel.OnPropertyChanged(nameof(_viewModel.ProgressValue));
            }
        }

        public TaskbarItemProgressState TaskbarProgressState
        {
            get => _viewModel.TaskbarProgressState;
            set
            {
                _viewModel.TaskbarProgressState = value;
                _viewModel.OnPropertyChanged(nameof(_viewModel.TaskbarProgressState));
            }
        }

        public double TaskbarProgressValue
        {
            get => _viewModel.TaskbarProgressValue;
            set
            {
                _viewModel.TaskbarProgressValue = value;
                _viewModel.OnPropertyChanged(nameof(_viewModel.TaskbarProgressValue));
            }
        }

        public bool CancelEnabled
        {
            get => _viewModel.CancelEnabled;
            set
            {
                _viewModel.CancelEnabled = value;

                _viewModel.OnPropertyChanged(nameof(_viewModel.CancelButtonVisibility));
                _viewModel.OnPropertyChanged(nameof(_viewModel.CancelEnabled));
            }
        }
        #endregion

        public FluentDialog(bool aero)
        {
            InitializeComponent();

            _viewModel = new FluentDialogViewModel(this, aero);
            DataContext = _viewModel;
            Title = App.Settings.Prop.BootstrapperTitle;
            Icon = App.Settings.Prop.BootstrapperIcon.GetIcon().GetImageSource();

            if (_viewModel.Glass)
            {
                AllowsTransparency = true;

                Opacity = 0;
                GlassLayer.Visibility = Visibility.Visible;
                ContentRendered += (_, _) => ShowGlass();
                LocationChanged += (_, _) => PositionBackdrop();
                SizeChanged += (_, _) => GlassLayer.Clip = new RectangleGeometry(new Rect(0, 0, ActualWidth, ActualHeight), 12, 12);
            }

            MouseLeftButtonDown += (_, e) =>
            {
                if (e.ButtonState == MouseButtonState.Pressed)
                    DragMove();
            };

            Loaded += (_, _) => StartCatRunner();
            Closed += (_, _) => _catTimer.Stop();
        }

        #region Glass
        private System.Drawing.Rectangle _backdropBounds;

        protected override void OnSourceInitialized(EventArgs e)
        {
            base.OnSourceInitialized(e);

            if (!_viewModel.Glass)
                return;

            Background = System.Windows.Media.Brushes.Transparent;

            if (PresentationSource.FromVisual(this) is System.Windows.Interop.HwndSource source && source.CompositionTarget is not null)
                source.CompositionTarget.BackgroundColor = Colors.Transparent;
        }

        private void ShowGlass()
        {
            try
            {
                var hwnd = new System.Windows.Interop.WindowInteropHelper(this).Handle;

                _backdropBounds = System.Windows.Forms.Screen.FromHandle(hwnd).Bounds;
                GlassImage.Source = Spawntrap.UI.Utility.BackdropSnapshot.Capture(_backdropBounds);
                PositionBackdrop();
            }
            catch (Exception ex)
            {
                App.Logger.WriteException("FluentDialog::ShowGlass", ex);
            }

            BeginAnimation(OpacityProperty, new System.Windows.Media.Animation.DoubleAnimation(0, 1, TimeSpan.FromMilliseconds(150)));
        }

        private void PositionBackdrop()
        {
            if (GlassImage.Source is null || PresentationSource.FromVisual(this) is null)
                return;

            var topLeft = PointFromScreen(new System.Windows.Point(_backdropBounds.Left, _backdropBounds.Top));
            var bottomRight = PointFromScreen(new System.Windows.Point(_backdropBounds.Right, _backdropBounds.Bottom));

            Canvas.SetLeft(GlassImage, topLeft.X);
            Canvas.SetTop(GlassImage, topLeft.Y);
            GlassImage.Width = bottomRight.X - topLeft.X;
            GlassImage.Height = bottomRight.Y - topLeft.Y;
        }
        #endregion

        #region Neon cat runner
        private readonly DispatcherTimer _catTimer = new() { Interval = TimeSpan.FromMilliseconds(16) };
        private BitmapImage[] _catFrames = Array.Empty<BitmapImage>();
        private double _catProgress;
        private double _marqueePos;
        private int _tick;

        private void StartCatRunner()
        {
            _catFrames = Enumerable.Range(0, 12)
                .Select(i => new BitmapImage(new Uri($"pack://application:,,,/Resources/NyanCat/NyanCat{i}.png")))
                .ToArray();

            CatImage.Source = _catFrames[0];
            _catTimer.Tick += (_, _) => UpdateCatRunner();
            _catTimer.Start();
        }

        private void UpdateCatRunner()
        {
            double width = CatTrack.ActualWidth;
            if (width <= 0)
                return;

            double target;

            if (_viewModel.ProgressIndeterminate || _viewModel.ProgressMaximum <= 0)
            {
                _marqueePos += 0.006;
                if (_marqueePos > 1.15)
                    _marqueePos = -0.15;
                target = _marqueePos;
                _catProgress = target;
            }
            else
            {
                target = Math.Clamp((double)_viewModel.ProgressValue / _viewModel.ProgressMaximum, 0, 1);
                _catProgress += (target - _catProgress) * 0.15;
            }

            double catWidth = CatImage.Width;
            double headX = _catProgress * width;

            Canvas.SetLeft(CatImage, headX - catWidth * 0.7);
            Canvas.SetLeft(RainbowTrail, Math.Max(0, headX - (_viewModel.ProgressIndeterminate ? 90 : width)));
            RainbowTrail.Width = Math.Max(0, headX - catWidth * 0.45 - Canvas.GetLeft(RainbowTrail));

            _tick++;
            CatImage.Source = _catFrames[(_tick / 4) % _catFrames.Length];
        }
        #endregion

        private void UiWindow_Closing(object sender, CancelEventArgs e)
        {
            if (!_isClosing)
                Bootstrapper?.Cancel();
        }

        #region IBootstrapperDialog Methods
        public void ShowBootstrapper() => this.ShowDialog();

        public void CloseBootstrapper()
        {
            _isClosing = true;
            Dispatcher.BeginInvoke(this.Close);
        }

        public void ShowSuccess(string message, Action? callback) => BaseFunctions.ShowSuccess(message, callback);
        #endregion
    }
}