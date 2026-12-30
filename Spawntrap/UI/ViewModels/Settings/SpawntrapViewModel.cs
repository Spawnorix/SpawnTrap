using System.Windows;
using System.Windows.Input;
using CommunityToolkit.Mvvm.Input;
using ICSharpCode.SharpZipLib.Zip;
using Microsoft.Win32;

namespace Spawntrap.UI.ViewModels.Settings
{
    public class SpawntrapViewModel : NotifyPropertyChangedViewModel
    {
        public bool ShouldExportConfig { get; set; } = true;

        public bool ShouldExportLogs { get; set; } = true;

        public bool RiskyMods
        {
            get => App.Settings.Prop.RiskyMods;
            set
            {
                App.Settings.Prop.RiskyMods = value;
                App.Settings.Prop.WorldSmoothBody = false;
            }
        }

        public ICommand ExportDataCommand => new RelayCommand(ExportData);

        public ICommand ImportDataCommand => new RelayCommand(ImportData);

        private static string GameProfilesFile => Path.Combine(Paths.Base, "GameProfiles.json");

        private void ImportData()
        {
            const string LOG_IDENT = "SpawntrapViewModel::ImportData";

            var dialog = new OpenFileDialog
            {
                Filter = $"{Strings.FileTypes_ZipArchive}|*.zip",
                Title = "Import settings"
            };

            if (dialog.ShowDialog() != true)
                return;

            var targets = new[] { App.Settings.FileLocation, App.State.FileLocation, App.FastFlags.FileLocation, GameProfilesFile }
                .ToDictionary(x => Path.GetFileName(x), StringComparer.OrdinalIgnoreCase);

            var found = new Dictionary<string, byte[]>();

            try
            {
                using var zip = new ZipFile(dialog.FileName);

                foreach (ZipEntry entry in zip)
                {
                    if (!entry.IsFile || !entry.Name.StartsWith("Config/", StringComparison.OrdinalIgnoreCase))
                        continue;

                    if (!targets.TryGetValue(Path.GetFileName(entry.Name), out string? target))
                        continue;

                    using var stream = zip.GetInputStream(entry);
                    using var mem = new MemoryStream();
                    stream.CopyTo(mem);

                    using (JsonDocument.Parse(mem.ToArray())) { }

                    found[target] = mem.ToArray();
                }
            }
            catch (Exception ex)
            {
                App.Logger.WriteException(LOG_IDENT, ex);
                Frontend.ShowMessageBox($"Couldn't read that file.\n\n{ex.Message}", MessageBoxImage.Error);
                return;
            }

            if (!found.Any())
            {
                Frontend.ShowMessageBox("No settings in that zip. Export it with \"Configuration files\" ticked.", MessageBoxImage.Warning);
                return;
            }

            var answer = Frontend.ShowMessageBox(
                "This replaces your current settings. Spawntrap will restart.\n\nContinue?",
                MessageBoxImage.Warning, MessageBoxButton.YesNo);

            if (answer != MessageBoxResult.Yes)
                return;

            try
            {
                foreach (var (target, bytes) in found)
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);

                    if (File.Exists(target))
                        File.Copy(target, target + ".bak", true);

                    File.WriteAllBytes(target, bytes);
                    App.Logger.WriteLine(LOG_IDENT, $"Restored {target}");
                }
            }
            catch (Exception ex)
            {
                App.Logger.WriteException(LOG_IDENT, ex);
                Frontend.ShowMessageBox($"Couldn't write the settings.\n\n{ex.Message}", MessageBoxImage.Error);
                return;
            }

            Process.Start(new ProcessStartInfo
            {
                FileName = "cmd.exe",
                Arguments = $"/c timeout /t 2 /nobreak >nul & start \"\" \"{Paths.Process}\" -settings",
                CreateNoWindow = true,
                UseShellExecute = false
            });

            App.Terminate();
        }

        private void ExportData()
        {
            string timestamp = DateTime.UtcNow.ToString("yyyyMMdd'T'HHmmss'Z'");

            var dialog = new SaveFileDialog 
            { 
                FileName = $"spawntrap-export-{timestamp}.zip",
                Filter = $"{Strings.FileTypes_ZipArchive}|*.zip" 
            };

            if (dialog.ShowDialog() != true)
                return;

            using var memStream = new MemoryStream();
            using var zipStream = new ZipOutputStream(memStream);

            if (ShouldExportConfig)
            {
                var files = new List<string>()
                {
                    App.Settings.FileLocation,
                    App.State.FileLocation,
                    App.FastFlags.FileLocation,
                    GameProfilesFile
                };

                AddFilesToZipStream(zipStream, files, "Config/");
            }

            if (ShouldExportLogs && Directory.Exists(Paths.Logs))
            {
                var files = Directory.GetFiles(Paths.Logs)
                    .Where(x => !x.Equals(App.Logger.FileLocation, StringComparison.OrdinalIgnoreCase));

                AddFilesToZipStream(zipStream, files, "Logs/");
            }

            zipStream.CloseEntry();
            zipStream.Finish();
            memStream.Position = 0;

            using var outputStream = File.OpenWrite(dialog.FileName);
            memStream.CopyTo(outputStream);

            Process.Start("explorer.exe", $"/select,\"{dialog.FileName}\"");
        }

        private void AddFilesToZipStream(ZipOutputStream zipStream, IEnumerable<string> files, string directory)
        {
            const string LOG_IDENT = "SpawntrapViewModel::AddFilesToZipStream";

            foreach (string file in files)
            {
                if (!File.Exists(file))
                    continue;

                try
                {
                    using FileStream fileStream = File.OpenRead(file);

                    var entry = new ZipEntry(directory + Path.GetFileName(file));
                    entry.DateTime = DateTime.Now;

                    zipStream.PutNextEntry(entry);

                    fileStream.CopyTo(zipStream);
                }
                catch (IOException ex)
                {
                    App.Logger.WriteLine(LOG_IDENT, $"Failed to open '{file}'");
                    App.Logger.WriteException(LOG_IDENT, ex);
                }
            }
        }
    }
}
