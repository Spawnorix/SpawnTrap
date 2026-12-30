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

        private static string ModBody => Path.Combine(Paths.Modifications, "content", "avatar", "meshes");
        private static readonly string[] BodyParts = { "torso", "leftarm", "rightarm", "leftleg", "rightleg" };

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

        public static string CustomTexturesFolder => Path.Combine(Root, "customtextures");

        private static readonly string[] Materials =
        {
            "aluminum", "brick", "cobblestone", "concrete", "diamondplate", "fabric", "glass", "granite", "grass", "ice",
            "marble", "metal", "pebble", "plastic", "rust", "sand", "slate", "water", "wood", "woodplanks"
        };

        private static readonly string[] TextureImageExtensions = { ".png", ".jpg", ".jpeg", ".bmp" };

        public static IReadOnlyList<string> GetCustomTextures() =>
            Directory.Exists(CustomTexturesFolder)
                ? Directory.GetDirectories(CustomTexturesFolder)
                    .Where(d => Directory.EnumerateFiles(d, "*.dds", SearchOption.AllDirectories).Any())
                    .Select(Path.GetFileName)
                    .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
                    .ToList()!
                : new List<string>();

        public static string? CustomTexturesPath(string? name)
        {
            if (String.IsNullOrEmpty(name))
                return null;
            string path = Path.Combine(CustomTexturesFolder, name);
            return Directory.Exists(path) ? path : null;
        }

        private static string FreeFolder(string parent, string name, string fallback)
        {
            string clean = String.Concat(name.Split(Path.GetInvalidFileNameChars())).Trim();
            if (clean.Length == 0)
                clean = fallback;

            string path = Path.Combine(parent, clean);
            for (int i = 2; Directory.Exists(path); i++)
                path = Path.Combine(parent, $"{clean} {i}");

            return path;
        }

        public static string? ImportTextures(IReadOnlyList<string> files)
        {
            if (files.Count == 1 && Path.GetExtension(files[0]).Equals(".zip", StringComparison.OrdinalIgnoreCase))
            {
                string temp = Path.Combine(Path.GetTempPath(), $"Spawntrap-Textures-{Guid.NewGuid():N}");
                try
                {
                    System.IO.Compression.ZipFile.ExtractToDirectory(files[0], temp);
                    return ImportTextureFolder(temp, Path.GetFileNameWithoutExtension(files[0]));
                }
                finally
                {
                    try { Directory.Delete(temp, true); } catch { }
                }
            }

            string target = FreeFolder(CustomTexturesFolder, files.Count == 1 ? Path.GetFileNameWithoutExtension(files[0]) : "Custom textures", "Custom textures");
            int written = 0;

            try
            {
                foreach (string file in files)
                    if (ImportTextureFile(file, Path.GetFileNameWithoutExtension(file), target))
                        written++;
            }
            catch
            {
                if (Directory.Exists(target))
                    Directory.Delete(target, true);
                throw;
            }

            return Finish(target, written);
        }

        public static string? ImportTextureFolder(string source, string? name = null)
        {
            var dds = Directory.EnumerateFiles(source, "*.dds", SearchOption.AllDirectories).ToList();
            var images = Directory.EnumerateFiles(source, "*.*", SearchOption.AllDirectories)
                .Where(f => TextureImageExtensions.Contains(Path.GetExtension(f).ToLowerInvariant()))
                .ToList();

            string target = FreeFolder(CustomTexturesFolder, name ?? Path.GetFileName(source), "Custom textures");
            int written = 0;

            try
            {
                if (dds.Count > 0)
                {
                    string root = DdsRoot(source, dds);
                    foreach (string file in dds)
                    {
                        string relative = Path.GetRelativePath(root, file);
                        if (relative.StartsWith("sky" + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                            continue;
                        string dest = Path.Combine(target, relative);
                        Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                        File.Copy(file, dest, true);
                        written++;
                    }
                }

                foreach (string file in images)
                {
                    string stem = Path.GetFileNameWithoutExtension(file);
                    string parent = Path.GetFileName(Path.GetDirectoryName(file)!);
                    if (ImportTextureFile(file, Materials.Contains(parent.ToLowerInvariant()) ? $"{parent}/{stem}" : stem, target))
                        written++;
                }
            }
            catch
            {
                if (Directory.Exists(target))
                    Directory.Delete(target, true);
                throw;
            }

            return Finish(target, written);
        }

        private static string? Finish(string target, int written)
        {
            if (written == 0)
            {
                if (Directory.Exists(target))
                    Directory.Delete(target, true);
                return null;
            }

            App.Logger.WriteLine(LOG_IDENT, $"Imported {written} texture files into {target}");
            return Path.GetFileName(target);
        }

        private static string DdsRoot(string source, List<string> dds)
        {
            foreach (string file in dds)
            {
                string? dir = Path.GetDirectoryName(file);
                while (dir is not null && dir.Length >= source.Length)
                {
                    if (Path.GetFileName(dir).Equals("textures", StringComparison.OrdinalIgnoreCase))
                        return dir;
                    dir = Path.GetDirectoryName(dir);
                }
            }

            string common = Path.GetDirectoryName(dds[0])!;
            foreach (string file in dds.Skip(1))
                while (!file.StartsWith(common + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                    common = Path.GetDirectoryName(common)!;

            if (dds.All(f => Path.GetDirectoryName(f)!.Equals(common, StringComparison.OrdinalIgnoreCase))
                && Materials.Contains(Path.GetFileName(common).ToLowerInvariant()))
                common = Path.GetDirectoryName(common)!;

            return common;
        }

        private static bool ImportTextureFile(string file, string key, string target)
        {
            string ext = Path.GetExtension(file).ToLowerInvariant();
            string[] parts = key.ToLowerInvariant().Split('/');
            string material, kind;

            if (parts.Length == 2)
            {
                material = parts[0];
                kind = parts[1];
            }
            else
            {
                string stem = parts[0];
                material = Materials.FirstOrDefault(m => stem == m)
                    ?? Materials.OrderByDescending(m => m.Length).FirstOrDefault(m => stem.StartsWith(m + "_") || stem.StartsWith(m + "-") || stem.StartsWith(m + " "))
                    ?? "";
                if (material.Length == 0)
                    return false;
                kind = stem.Length > material.Length ? stem[(material.Length + 1)..] : "diffuse";
            }

            if (!Materials.Contains(material))
                return false;

            string name = kind.Contains("normaldetail") ? "normaldetail"
                : kind.Contains("normal") ? "normal"
                : kind is "diffuse" or "color" or "colour" or "albedo" or "basecolor" or "base" ? "diffuse"
                : "";
            if (name.Length == 0)
                return false;

            string dest = Path.Combine(target, material, name + ".dds");
            Directory.CreateDirectory(Path.GetDirectoryName(dest)!);

            if (ext == ".dds")
                File.Copy(file, dest, true);
            else if (TextureImageExtensions.Contains(ext))
                WriteDds(file, dest, name != "diffuse");
            else
                return false;

            return true;
        }

        private static int PowerOfTwo(int value)
        {
            int p = 1;
            while (p * 2 <= Math.Min(value, 1024))
                p *= 2;
            return Math.Max(p, 4);
        }

        private static void WriteDds(string source, string target, bool normal)
        {
            using var image = System.Drawing.Image.FromFile(source);
            int width = PowerOfTwo(image.Width), height = PowerOfTwo(image.Height);

            var levels = new List<byte[]>();
            for (int w = width, h = height; ; w = Math.Max(1, w / 2), h = Math.Max(1, h / 2))
            {
                using var level = new System.Drawing.Bitmap(w, h, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                using (var g = System.Drawing.Graphics.FromImage(level))
                {
                    g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.HighQuality;
                    using var wrap = new System.Drawing.Imaging.ImageAttributes();
                    wrap.SetWrapMode(System.Drawing.Drawing2D.WrapMode.TileFlipXY);
                    g.DrawImage(image, new System.Drawing.Rectangle(0, 0, w, h), 0, 0, image.Width, image.Height, System.Drawing.GraphicsUnit.Pixel, wrap);
                }

                var data = level.LockBits(new System.Drawing.Rectangle(0, 0, w, h), System.Drawing.Imaging.ImageLockMode.ReadOnly, System.Drawing.Imaging.PixelFormat.Format32bppArgb);
                var bytes = new byte[w * h * 4];
                for (int y = 0; y < h; y++)
                    System.Runtime.InteropServices.Marshal.Copy(data.Scan0 + y * data.Stride, bytes, y * w * 4, w * 4);
                level.UnlockBits(data);
                if (normal)
                    for (int i = 0; i < bytes.Length; i += 4)
                    {
                        byte x = bytes[i + 2];
                        bytes[i] = 0;
                        bytes[i + 2] = 255;
                        bytes[i + 3] = x;
                    }
                levels.Add(bytes);

                if (w == 1 && h == 1)
                    break;
            }

            using var output = new BinaryWriter(File.Create(target));
            output.Write(0x20534444u);
            output.Write(124);
            output.Write(0x1 | 0x2 | 0x4 | 0x8 | 0x1000 | 0x20000);
            output.Write(height);
            output.Write(width);
            output.Write(width * 4);
            output.Write(0);
            output.Write(levels.Count);
            for (int i = 0; i < 11; i++)
                output.Write(0);
            output.Write(32);
            output.Write(0x1 | 0x40);
            output.Write(0);
            output.Write(32);
            output.Write(0x00FF0000u);
            output.Write(0x0000FF00u);
            output.Write(0x000000FFu);
            output.Write(0xFF000000u);
            output.Write(0x1000 | 0x8 | 0x400000);
            for (int i = 0; i < 4; i++)
                output.Write(0);
            foreach (var bytes in levels)
                output.Write(bytes);
        }

        public static void DeleteTextures(string name)
        {
            string full = Path.GetFullPath(Path.Combine(CustomTexturesFolder, name));
            if (!full.StartsWith(Path.GetFullPath(CustomTexturesFolder) + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Not a texture pack folder");

            foreach (string file in Directory.EnumerateFiles(full, "*.dds", SearchOption.AllDirectories))
            {
                string placed = Path.Combine(ModTextures, Path.GetRelativePath(full, file));
                if (File.Exists(placed))
                    File.Delete(placed);
            }

            Directory.Delete(full, true);
            App.Logger.WriteLine(LOG_IDENT, $"Deleted textures {full}");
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
                SyncBody();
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
                try
                {
                    owned = mutex.WaitOne(0);
                    if (!owned)
                    {
                        status?.Invoke("Finishing your new look...");
                        owned = mutex.WaitOne(TimeSpan.FromMinutes(3));
                    }
                }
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

            string? custom = CustomTexturesPath(App.Settings.Prop.WorldCustomTextures);
            if (custom is not null)
                Add(custom);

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

        private static void SyncBody()
        {
            bool on = App.Settings.Prop.RiskyMods && App.Settings.Prop.WorldSmoothBody;

            foreach (string part in BodyParts)
            {
                string target = Path.Combine(ModBody, part + ".mesh");
                using var stream = Resource.GetStream($"Resources.Body.{part}.mesh");
                using var memory = new MemoryStream();
                stream.CopyTo(memory);
                byte[] mesh = memory.ToArray();
                bool ours = File.Exists(target) && File.ReadAllBytes(target).AsSpan().SequenceEqual(mesh);

                if (on && !File.Exists(target))
                {
                    Directory.CreateDirectory(ModBody);
                    File.WriteAllBytes(target, mesh);
                }
                else if (!on && ours)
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

            var folders = new[] { DarkTexturesFolder, RealTexturesFolder, WaterDetailFolder }
                .Concat(Directory.Exists(CustomTexturesFolder) ? Directory.GetDirectories(CustomTexturesFolder) : Array.Empty<string>());

            foreach (string folder in folders.Where(Directory.Exists))
                foreach (string source in Directory.EnumerateFiles(folder, "*.dds", SearchOption.AllDirectories))
                    known.Add(Path.GetRelativePath(folder, source));

            AddDepthMaps(wanted, known);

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

        private static void AddDepthMaps(Dictionary<string, string> wanted, HashSet<string> known)
        {
            foreach (string relative in known.Where(x => Path.GetFileName(x).Equals("normal.dds", StringComparison.OrdinalIgnoreCase)).ToList())
                known.Add(Path.Combine(Path.GetDirectoryName(relative)!, "normaldetail.dds"));

            if (App.Settings.Prop.WorldRelief == 0 && App.Settings.Prop.WorldMaterials == 0)
                return;

            Parallel.ForEach(wanted.Where(x => Path.GetFileName(x.Key).Equals("normal.dds", StringComparison.OrdinalIgnoreCase)).ToList(), entry =>
            {
                try
                {
                    string map = Integrations.Skies.DepthMaps.Cached(entry.Value, Path.Combine(Root, "depth"));
                    if (map.Length > 0)
                        lock (wanted)
                            wanted[Path.Combine(Path.GetDirectoryName(entry.Key)!, "normaldetail.dds")] = map;
                }
                catch (Exception ex)
                {
                    App.Logger.WriteLine(LOG_IDENT, $"No depth map for {entry.Key}");
                    App.Logger.WriteException(LOG_IDENT, ex);
                }
            });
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
