namespace Spawntrap
{
    public static class WorldPacks
    {
        private const string LOG_IDENT = "WorldPacks";

        public static string Root => Path.Combine(Paths.Base, "Packs");
        public static string SkyboxesFolder => Path.Combine(Root, "skyboxes");
        public static string DarkTexturesFolder => Path.Combine(Root, "darktextures");
        public static string RealTexturesFolder => Path.Combine(Root, "realtextures");
        public static string RealSkiesFolder => Path.Combine(Root, "realskies");
        public static string SunMoonFolder => Path.Combine(Root, "sunmoon");

        public static string WaterDetailFolder => Path.Combine(Root, "fx", "water");
        public static string RealParticlesFolder => Path.Combine(Root, "fx", "particles");

        public static bool HasWaterDetail => HasFiles(WaterDetailFolder);
        public static bool HasRealParticles => HasFiles(RealParticlesFolder);

        private static string ModParticles => Path.Combine(Paths.Modifications, "content", "textures", "particles");
        private static string ModCrosshair => Path.Combine(Paths.Modifications, "content", "textures", "MouseLockedCursor.png");

        public static bool HasSunMoon =>File.Exists(Path.Combine(SunMoonFolder, "sun.jpg")) && File.Exists(Path.Combine(SunMoonFolder, "moon.jpg"));

        private static string ModContentSky => Path.Combine(Paths.Modifications, "content", "sky");

        private static string ModTextures => Path.Combine(Paths.Modifications, "PlatformContent", "pc", "textures");
        private static string ModSky => Path.Combine(ModTextures, "sky");

        private static readonly string[] SkyFaces = { "bk", "dn", "ft", "lf", "rt", "up" };

        public record SkyPack(string Name, string Folder, string? PreviewPath, bool Realistic)
        {
            public bool IsComplete => SkyFaces.All(f => File.Exists(Path.Combine(Folder, $"sky512_{f}.tex")));
        }

        public static IReadOnlyList<SkyPack> GetSkies() => ListSkies(SkyboxesFolder, false).Concat(ListSkies(RealSkiesFolder, true)).ToList();

        private static IEnumerable<SkyPack> ListSkies(string folder, bool realistic)
        {
            if (!Directory.Exists(folder))
                return Array.Empty<SkyPack>();

            return Directory.GetDirectories(folder)
                .Select(dir =>
                {
                    string preview = Path.Combine(dir, "preview.png");
                    return new SkyPack(Path.GetFileName(dir), dir, File.Exists(preview) ? preview : null, realistic);
                })
                .Where(x => x.IsComplete)
                .OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase);
        }

        public static bool HasDarkTextures => HasFiles(DarkTexturesFolder);
        public static bool HasRealTextures => HasFiles(RealTexturesFolder);

        private static bool HasFiles(string folder) => Directory.Exists(folder) && Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories).Any();

        public static (int skies, bool textures) ImportFrom(string sourceRoot)
        {
            int skies = 0;
            bool textures = false;

            string srcSkies = Path.Combine(sourceRoot, "skyboxes");
            if (Directory.Exists(srcSkies))
            {
                foreach (string dir in Directory.GetDirectories(srcSkies))
                {
                    if (!SkyFaces.All(f => File.Exists(Path.Combine(dir, $"sky512_{f}.tex"))))
                        continue;

                    CopyDirectory(dir, Path.Combine(SkyboxesFolder, Path.GetFileName(dir)));
                    skies++;
                }
            }

            string srcDark = Path.Combine(sourceRoot, "darktextures");
            if (Directory.Exists(srcDark))
            {
                CopyDirectory(srcDark, DarkTexturesFolder);
                textures = true;
            }

            App.Logger.WriteLine(LOG_IDENT, $"Imported {skies} skies, textures={textures} from {sourceRoot}");
            return (skies, textures);
        }

        private static readonly (string face, string[] names)[] FaceNames =
        {
            ("bk", new[] { "bk", "back" }),
            ("dn", new[] { "dn", "down", "bottom", "bot" }),
            ("ft", new[] { "ft", "front" }),
            ("lf", new[] { "lf", "left" }),
            ("rt", new[] { "rt", "right" }),
            ("up", new[] { "up", "top" })
        };

        private static readonly string[] ImageExtensions = { ".png", ".jpg", ".jpeg", ".bmp", ".tex" };

        private static Dictionary<string, string>? FindFaces(string dir)
        {
            var files = Directory.GetFiles(dir)
                .Where(f => ImageExtensions.Contains(Path.GetExtension(f).ToLowerInvariant()))
                .ToList();

            var faces = new Dictionary<string, string>();

            foreach (var (face, names) in FaceNames)
            {
                string? match = files.FirstOrDefault(f =>
                {
                    string stem = Path.GetFileNameWithoutExtension(f).ToLowerInvariant();
                    var tokens = System.Text.RegularExpressions.Regex.Split(stem, "[^a-z]+").Where(t => t.Length > 0);
                    return tokens.Any(t => names.Any(n => t == n || (n.Length > 2 && t.EndsWith(n)) || t == "skybox" + n));
                });

                if (match is null)
                    return null;

                faces[face] = match;
            }

            return faces.Values.Distinct().Count() == 6 ? faces : null;
        }

        private static void SaveFace(string source, string target)
        {
            using var image = System.Drawing.Image.FromFile(source);
            int size = Math.Min(1024, Math.Max(image.Width, image.Height));

            if (image.Width == size && image.Height == size)
            {
                image.Save(target, System.Drawing.Imaging.ImageFormat.Png);
                return;
            }

            using var resized = new System.Drawing.Bitmap(size, size);
            using (var g = System.Drawing.Graphics.FromImage(resized))
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                g.DrawImage(image, 0, 0, size, size);
            }
            resized.Save(target, System.Drawing.Imaging.ImageFormat.Png);
        }

        private static string FreeSkyFolder(string name)
        {
            string clean = String.Concat(name.Split(Path.GetInvalidFileNameChars())).Trim();
            if (clean.Length == 0)
                clean = "Custom sky";

            string path = Path.Combine(SkyboxesFolder, clean);
            for (int i = 2; Directory.Exists(path); i++)
                path = Path.Combine(SkyboxesFolder, $"{clean} {i}");

            return path;
        }

        private static bool ImportSky(string dir)
        {
            var faces = FindFaces(dir);
            if (faces is null)
                return false;

            string target = FreeSkyFolder(Path.GetFileName(dir));
            Directory.CreateDirectory(target);

            try
            {
                foreach (var (face, source) in faces)
                    SaveFace(source, Path.Combine(target, $"sky512_{face}.tex"));

                File.Copy(Path.Combine(target, "sky512_ft.tex"), Path.Combine(target, "preview.png"), true);
            }
            catch
            {
                Directory.Delete(target, true);
                throw;
            }

            return true;
        }

        public static (int skies, bool textures) ImportAny(string source)
        {
            if (Directory.Exists(Path.Combine(source, "skyboxes")) || Directory.Exists(Path.Combine(source, "darktextures")))
                return ImportFrom(source);

            if (ImportSky(source))
                return (1, false);

            int count = 0;
            foreach (string dir in Directory.GetDirectories(source))
            {
                if (ImportSky(dir))
                    count++;
            }

            App.Logger.WriteLine(LOG_IDENT, $"Imported {count} skies from {source}");
            return (count, false);
        }

        public static async Task DownloadPacks(Action<string> status)
        {
            string temp = Path.Combine(Path.GetTempPath(), $"Spawntrap-Packs-{Guid.NewGuid():N}.zip");

            try
            {
                using (var response = await App.HttpClient.GetAsync(StaticContent.PacksURL, HttpCompletionOption.ResponseHeadersRead))
                {
                    response.EnsureSuccessStatusCode();

                    long? total = response.Content.Headers.ContentLength;
                    await using var input = await response.Content.ReadAsStreamAsync();
                    await using var output = File.Create(temp);

                    var buffer = new byte[1 << 16];
                    long done = 0;
                    int lastPercent = -1;
                    int read;

                    while ((read = await input.ReadAsync(buffer)) > 0)
                    {
                        await output.WriteAsync(buffer.AsMemory(0, read));
                        done += read;

                        int percent = total is > 0 ? (int)(done * 100 / total.Value) : -1;
                        if (percent != lastPercent)
                        {
                            lastPercent = percent;
                            status(percent >= 0 ? $"Downloading packs... {percent}%" : $"Downloading packs... {done / (1024 * 1024)} MB");
                        }
                    }
                }

                status("Unpacking...");
                Directory.CreateDirectory(Root);
                System.IO.Compression.ZipFile.ExtractToDirectory(temp, Root, true);
                App.Logger.WriteLine(LOG_IDENT, $"Downloaded packs into {Root}");
            }
            finally
            {
                try { File.Delete(temp); } catch { }
            }
        }

        public static void DeleteSky(string folder)
        {
            string full = Path.GetFullPath(folder);
            if (!full.StartsWith(Path.GetFullPath(Root) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Not a sky pack folder");

            Directory.Delete(full, true);
            App.Logger.WriteLine(LOG_IDENT, $"Deleted sky {full}");
        }

        public static void Sync()
        {
            try
            {
                SyncTextures();
                SyncSky();
                SyncSunMoon();
                SyncParticles();
                SyncCrosshair();
            }
            catch (Exception ex)
            {
                App.Logger.WriteLine(LOG_IDENT, "Failed to sync world packs");
                App.Logger.WriteException(LOG_IDENT, ex);
            }
        }

        public static void SyncSkies(string? versionDirectory, Action<string>? status = null)
        {
            using var mutex = new Mutex(false, "Spawntrap-WorldSkies");
            bool owned = false;

            try
            {
                try { owned = mutex.WaitOne(TimeSpan.FromMinutes(3)); }
                catch (AbandonedMutexException) { owned = true; }

                Integrations.Skies.AnimatedSky.Sync(versionDirectory, status);
                SyncGameSkiesLocked(status);
            }
            finally
            {
                if (owned)
                    mutex.ReleaseMutex();
            }
        }

        public static void SyncGameSkies()
        {
            if (!App.Settings.Prop.WorldReplaceGameSkies)
                return;

            using var mutex = new Mutex(false, "Spawntrap-WorldSkies");
            bool owned = false;

            try
            {
                try { owned = mutex.WaitOne(TimeSpan.FromMinutes(1)); }
                catch (AbandonedMutexException) { owned = true; }

                if (owned)
                    SyncGameSkiesLocked(null);
            }
            finally
            {
                if (owned)
                    mutex.ReleaseMutex();
            }
        }

        private static void SyncGameSkiesLocked(Action<string>? status)
        {
            string? selected = App.Settings.Prop.WorldSky;
            SkyPack? pack = String.IsNullOrEmpty(selected) ? null : GetSkies().FirstOrDefault(x => x.Name == selected);
            Integrations.Skies.GameSkies.Sync(App.Settings.Prop.WorldReplaceGameSkies ? pack?.Folder : null, status);
        }

        private static void SyncSunMoon()
        {
            bool on = App.Settings.Prop.WorldSunMoon && HasSunMoon;

            foreach (string file in new[] { "sun.jpg", "moon.jpg" })
            {
                string target = Path.Combine(ModContentSky, file);

                if (on)
                {
                    Directory.CreateDirectory(ModContentSky);
                    CopyIfDifferent(Path.Combine(SunMoonFolder, file), target);
                }
                else if (File.Exists(target))
                {
                    File.Delete(target);
                }
            }
        }

        private static void SyncSky()
        {
            string? selected = App.Settings.Prop.WorldSky;
            SkyPack? pack = String.IsNullOrEmpty(selected) ? null : GetSkies().FirstOrDefault(x => x.Name == selected);

            foreach (string face in SkyFaces)
            {
                string target = Path.Combine(ModSky, $"sky512_{face}.tex");

                if (pack is null)
                {
                    if (File.Exists(target))
                        File.Delete(target);
                }
                else
                {
                    Directory.CreateDirectory(ModSky);
                    CopyIfDifferent(Path.Combine(pack.Folder, $"sky512_{face}.tex"), target);
                }
            }

            if (!String.IsNullOrEmpty(selected) && pack is null)
                App.Logger.WriteLine(LOG_IDENT, $"Selected sky '{selected}' was not found in Packs");
        }

        private static Dictionary<string, string> WantedTextures()
        {
            var wanted = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            bool real = App.Settings.Prop.WorldRealTextures && HasRealTextures;

            void Add(string folder)
            {
                foreach (string source in Directory.EnumerateFiles(folder, "*.dds", SearchOption.AllDirectories))
                    wanted[Path.GetRelativePath(folder, source)] = source;
            }

            if ((App.Settings.Prop.WorldDarkTextures || real) && HasDarkTextures)
                Add(DarkTexturesFolder);

            if (real)
                Add(RealTexturesFolder);

            if (App.Settings.Prop.WorldWaterDetail && HasWaterDetail)
                Add(WaterDetailFolder);

            return wanted;
        }

        private static void SyncParticles()
        {
            if (!Directory.Exists(RealParticlesFolder))
                return;

            bool on = App.Settings.Prop.WorldRealParticles;

            foreach (string source in Directory.EnumerateFiles(RealParticlesFolder, "*.dds"))
            {
                string target = Path.Combine(ModParticles, Path.GetFileName(source));

                if (on)
                {
                    Directory.CreateDirectory(ModParticles);
                    CopyIfDifferent(source, target);
                }
                else if (File.Exists(target))
                {
                    File.Delete(target);
                }
            }
        }

        private static void SyncCrosshair()
        {
            var s = App.Settings.Prop;
            byte[]? png = s.Crosshair is null ? null : Integrations.Crosshairs.RenderPng(s.Crosshair, s.CrosshairColor, s.CrosshairSize);

            if (png is null)
            {
                if (File.Exists(ModCrosshair))
                    File.Delete(ModCrosshair);
                return;
            }

            if (File.Exists(ModCrosshair) && File.ReadAllBytes(ModCrosshair).AsSpan().SequenceEqual(png))
                return;

            Directory.CreateDirectory(Path.GetDirectoryName(ModCrosshair)!);
            Filesystem.AssertReadOnly(ModCrosshair);
            File.WriteAllBytes(ModCrosshair, png);
        }

        private static void SyncTextures()
        {
            var wanted = WantedTextures();

            var known = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            foreach (string folder in new[] { DarkTexturesFolder, RealTexturesFolder, WaterDetailFolder }.Where(Directory.Exists))
                foreach (string source in Directory.EnumerateFiles(folder, "*.dds", SearchOption.AllDirectories))
                    known.Add(Path.GetRelativePath(folder, source));

            foreach (string relative in known)
            {
                if (relative.StartsWith("sky" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    continue;

                string target = Path.Combine(ModTextures, relative);

                if (wanted.TryGetValue(relative, out string? source))
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(target)!);
                    CopyIfDifferent(source, target);
                }
                else if (File.Exists(target))
                {
                    File.Delete(target);
                }
            }
        }

        private static void CopyIfDifferent(string source, string target)
        {
            if (File.Exists(target) && new FileInfo(target).Length == new FileInfo(source).Length && MD5Hash.FromFile(target) == MD5Hash.FromFile(source))
                return;

            Filesystem.AssertReadOnly(target);
            File.Copy(source, target, true);
        }

        private static void CopyDirectory(string source, string target)
        {
            Directory.CreateDirectory(target);

            foreach (string file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
            {
                string dest = Path.Combine(target, Path.GetRelativePath(source, file));
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                File.Copy(file, dest, true);
            }
        }
    }
}
