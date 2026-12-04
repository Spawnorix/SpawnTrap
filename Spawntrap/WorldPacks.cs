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
