using System.Windows;
using System.Windows.Input;

using Microsoft.Win32;

using Windows.Win32;
using Windows.Win32.UI.Shell;
using Windows.Win32.Foundation;

using CommunityToolkit.Mvvm.Input;

using Spawntrap.Models.SettingTasks;
using Spawntrap.AppData;

namespace Spawntrap.UI.ViewModels.Settings
{
    public class ModsViewModel : NotifyPropertyChangedViewModel
    {
        private void OpenModsFolder() => Process.Start("explorer.exe", Paths.Modifications);

        private readonly Dictionary<string, byte[]> FontHeaders = new()
        {
            { "ttf", new byte[4] { 0x00, 0x01, 0x00, 0x00 } },
            { "otf", new byte[4] { 0x4F, 0x54, 0x54, 0x4F } },
            { "ttc", new byte[4] { 0x74, 0x74, 0x63, 0x66 } } 
        };

        private void ManageCustomFont()
        {
            if (!String.IsNullOrEmpty(TextFontTask.NewState))
            {
                TextFontTask.NewState = "";
            }
            else
            {
                var dialog = new OpenFileDialog
                {
                    Filter = $"{Strings.Menu_FontFiles}|*.ttf;*.otf;*.ttc"
                };

                if (dialog.ShowDialog() != true)
                    return;

                string type = dialog.FileName.Substring(dialog.FileName.Length-3, 3).ToLowerInvariant();

                if (!FontHeaders.ContainsKey(type) 
                    || !FontHeaders.Any(x => File.ReadAllBytes(dialog.FileName).Take(4).SequenceEqual(x.Value)))
                {
                    Frontend.ShowMessageBox(Strings.Menu_Mods_Misc_CustomFont_Invalid, MessageBoxImage.Error);
                    return;
                }

                TextFontTask.NewState = dialog.FileName;
            }

            OnPropertyChanged(nameof(ChooseCustomFontVisibility));
            OnPropertyChanged(nameof(DeleteCustomFontVisibility));
        }

        public ICommand OpenModsFolderCommand => new RelayCommand(OpenModsFolder);

        public Visibility ChooseCustomFontVisibility => !String.IsNullOrEmpty(TextFontTask.NewState) ? Visibility.Collapsed : Visibility.Visible;

        public Visibility DeleteCustomFontVisibility => !String.IsNullOrEmpty(TextFontTask.NewState) ? Visibility.Visible : Visibility.Collapsed;

        public ICommand ManageCustomFontCommand => new RelayCommand(ManageCustomFont);

        public ICommand OpenCompatSettingsCommand => new RelayCommand(OpenCompatSettings);

        public ModPresetTask OldAvatarBackgroundTask { get; } = new("OldAvatarBackground", @"ExtraContent\places\Mobile.rbxl", "OldAvatarBackground.rbxl");

        public ModPresetTask OldCharacterSoundsTask { get; } = new("OldCharacterSounds", new()
        {
            { @"content\sounds\action_footsteps_plastic.mp3", "Sounds.OldWalk.mp3"  },
            { @"content\sounds\action_jump.mp3",              "Sounds.OldJump.mp3"  },
            { @"content\sounds\action_get_up.mp3",            "Sounds.OldGetUp.mp3" },
            { @"content\sounds\action_falling.mp3",           "Sounds.Empty.mp3"    },
            { @"content\sounds\action_jump_land.mp3",         "Sounds.Empty.mp3"    },
            { @"content\sounds\action_swim.mp3",              "Sounds.Empty.mp3"    },
            { @"content\sounds\impact_water.mp3",             "Sounds.Empty.mp3"    }
        });

        public EmojiModPresetTask EmojiFontTask { get; } = new();

        public EnumModPresetTask<Enums.CursorType> CursorTypeTask { get; } = new("CursorType", new()
        {
            {
                Enums.CursorType.From2006, new()
                {
                    { @"content\textures\Cursors\KeyboardMouse\ArrowCursor.png",    "Cursor.From2006.ArrowCursor.png"    },
                    { @"content\textures\Cursors\KeyboardMouse\ArrowFarCursor.png", "Cursor.From2006.ArrowFarCursor.png" }
                }
            },
            {
                Enums.CursorType.From2013, new()
                {
                    { @"content\textures\Cursors\KeyboardMouse\ArrowCursor.png",    "Cursor.From2013.ArrowCursor.png"    },
                    { @"content\textures\Cursors\KeyboardMouse\ArrowFarCursor.png", "Cursor.From2013.ArrowFarCursor.png" }
                }
            }
        });

        public FontModPresetTask TextFontTask { get; } = new();

        public class CrosshairOption
        {
            public string? Key { get; init; }
            public string Name { get; init; } = "";
            public System.Windows.Media.ImageSource? Preview { get; init; }
        }

        private List<CrosshairOption> _crosshairOptions = new();

        public List<CrosshairOption> CrosshairOptions
        {
            get
            {
                if (_crosshairOptions.Count == 0)
                    _crosshairOptions = BuildCrosshairOptions();
                return _crosshairOptions;
            }
        }

        private static List<CrosshairOption> BuildCrosshairOptions()
        {
            var list = new List<CrosshairOption> { new() { Key = null, Name = "Roblox default" } };
            foreach (var design in Integrations.Crosshairs.Designs)
                list.Add(new() { Key = design.Key, Name = design.Name, Preview = PreviewImage(design.Key) });
            foreach (var pack in Integrations.Crosshairs.PackDesigns)
                list.Add(new() { Key = pack.Key, Name = pack.Name, Preview = PreviewImage(pack.Key) });
            return list;
        }

        private static System.Windows.Media.ImageSource? PreviewImage(string key)
        {
            byte[]? png = Integrations.Crosshairs.RenderPng(key, App.Settings.Prop.CrosshairColor, 48);
            if (png is null)
                return null;

            var image = new System.Windows.Media.Imaging.BitmapImage();
            image.BeginInit();
            image.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
            image.StreamSource = new MemoryStream(png);
            image.EndInit();
            image.Freeze();
            return image;
        }

        public CrosshairOption SelectedCrosshair
        {
            get => CrosshairOptions.FirstOrDefault(x => x.Key == App.Settings.Prop.Crosshair) ?? CrosshairOptions[0];
            set
            {
                App.Settings.Prop.Crosshair = value?.Key;
                OnPropertyChanged(nameof(CrosshairStyleEnabled));
            }
        }

        public bool CrosshairStyleEnabled => App.Settings.Prop.Crosshair is not null;

        public List<string> CrosshairColors { get; } = Integrations.Crosshairs.Colors.Select(c => c.Name).ToList();

        public string SelectedCrosshairColor
        {
            get => App.Settings.Prop.CrosshairColor;
            set
            {
                App.Settings.Prop.CrosshairColor = value;
                _crosshairOptions = BuildCrosshairOptions();
                OnPropertyChanged(nameof(CrosshairOptions));
                OnPropertyChanged(nameof(SelectedCrosshair));
            }
        }

        public List<string> CrosshairSizes { get; } = Integrations.Crosshairs.Sizes.Select(s => s.Name).ToList();

        public string SelectedCrosshairSize
        {
            get => Integrations.Crosshairs.Sizes.FirstOrDefault(s => s.Size == App.Settings.Prop.CrosshairSize).Name ?? "Normal";
            set => App.Settings.Prop.CrosshairSize = Integrations.Crosshairs.Sizes.FirstOrDefault(s => s.Name == value).Size is int n and > 0 ? n : 32;
        }

        private void OpenCompatSettings()
        {
            string path = new RobloxPlayerData().ExecutablePath;

            if (File.Exists(path))
                PInvoke.SHObjectProperties(HWND.Null, SHOP_TYPE.SHOP_FILEPATH, path, "Compatibility");
            else
                Frontend.ShowMessageBox(Strings.Common_RobloxNotInstalled, MessageBoxImage.Error);
        }
    }
}
