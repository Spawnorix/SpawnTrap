using System.Security.Cryptography;

namespace Spawntrap.Integrations.Skies
{
    public static class AnimatedSky
    {
        private const string LOG_IDENT = "AnimatedSky";
        private const string PackName = "shaders_d3d11.pack";

        private const int BuildVersion = 13;

        private static readonly object _lock = new();

        private static string Folder => Path.Combine(Paths.Base, "SkyShaders");
        private static string ModPack => Path.Combine(Paths.Modifications, "shaders", PackName);
        private static string BuiltPack => Path.Combine(Folder, "built.pack");
        private static string BuiltKey => Path.Combine(Folder, "built.key");
        private static string Outputs => Path.Combine(Folder, "outputs.txt");

        private static readonly Lazy<string> SourceHash = new(() =>
        {
            var asm = System.Reflection.Assembly.GetExecutingAssembly();
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.MD5);
            foreach (string name in asm.GetManifestResourceNames().Where(x => x.Contains(".Skies.") && x.EndsWith(".hlsl")).OrderBy(x => x, StringComparer.Ordinal))
            {
                using var stream = asm.GetManifestResourceStream(name)!;
                using var buffer = new MemoryStream();
                stream.CopyTo(buffer);
                hash.AppendData(Encoding.UTF8.GetBytes(name));
                hash.AppendData(buffer.ToArray());
            }
            return Convert.ToHexString(hash.GetHashAndReset());
        });

        private static bool IsOurs(byte[] data)
        {
            if (ShaderPack.IsRebuilt(data))
                return true;

            if (!File.Exists(Outputs))
                return false;

            string hash = Convert.ToHexString(MD5.HashData(data));
            return File.ReadAllLines(Outputs).Contains(hash);
        }

        private static void RememberOutput(byte[] data)
        {
            Directory.CreateDirectory(Folder);
            var hashes = File.Exists(Outputs) ? File.ReadAllLines(Outputs).ToList() : new List<string>();
            string hash = Convert.ToHexString(MD5.HashData(data));
            if (hashes.Contains(hash))
                return;
            hashes.Add(hash);
            File.WriteAllLines(Outputs, hashes.TakeLast(500));
        }

        public static string? CurrentVersionDirectory =>
            String.IsNullOrEmpty(App.PlayerState.Prop.VersionGuid) ? null : Path.Combine(Paths.Versions, App.PlayerState.Prop.VersionGuid);

        private static byte[]? Original(string versionDirectory)
        {
            string saved = Path.Combine(Folder, $"original-{Path.GetFileName(versionDirectory)}.pack");
            string inVersion = Path.Combine(versionDirectory, "shaders", PackName);

            if (File.Exists(saved))
                return File.ReadAllBytes(saved);

            if (!File.Exists(inVersion))
                return null;

            byte[] data = File.ReadAllBytes(inVersion);
            if (IsOurs(data))
                return null;

            Directory.CreateDirectory(Folder);
            foreach (string old in Directory.GetFiles(Folder, "original-*.pack"))
                File.Delete(old);
            File.WriteAllBytes(saved, data);
            return data;
        }

        public static void Sync(string? versionDirectory, Action<string>? progress = null)
        {
            lock (_lock)
            {
                try
                {
                    SyncLocked(versionDirectory, progress);
                }
                catch (Exception ex)
                {
                    App.Logger.WriteLine(LOG_IDENT, "Failed to build the animated sky");
                    App.Logger.WriteException(LOG_IDENT, ex);

                    try
                    {
                        RemoveModPack();
                        if (versionDirectory is not null)
                            SaveReport(new ShaderGuard.Report { Version = Path.GetFileName(versionDirectory), Broken = { new("All effects", "couldn't be built") } });
                    }
                    catch { }
                }
            }
        }

        private static string ReportPath => Path.Combine(Folder, "guard.json");

        private static void SaveReport(ShaderGuard.Report report)
        {
            var old = LoadReport();
            if (old is not null && old.Version == report.Version
                && old.Broken.Select(b => b.Effect).SequenceEqual(report.Broken.Select(b => b.Effect)))
                report.Shown = old.Shown;

            Directory.CreateDirectory(Folder);
            File.WriteAllText(ReportPath, JsonSerializer.Serialize(report));
        }

        private static ShaderGuard.Report? LoadReport()
        {
            try
            {
                return File.Exists(ReportPath) ? JsonSerializer.Deserialize<ShaderGuard.Report>(File.ReadAllText(ReportPath)) : null;
            }
            catch
            {
                return null;
            }
        }

        internal static List<ShaderGuard.Broken> Broken(string? versionDirectory)
        {
            var report = LoadReport();
            return report is not null && versionDirectory is not null && report.Version == Path.GetFileName(versionDirectory)
                ? report.Broken : new();
        }

        internal static List<ShaderGuard.Broken> TakeNewlyBroken(string? versionDirectory)
        {
            var report = LoadReport();
            if (report is null || versionDirectory is null || report.Version != Path.GetFileName(versionDirectory) || report.Shown || report.Broken.Count == 0)
                return new();

            report.Shown = true;
            File.WriteAllText(ReportPath, JsonSerializer.Serialize(report));
            return report.Broken;
        }

        private static void RemoveModPack()
        {
            if (File.Exists(ModPack) && IsOurs(File.ReadAllBytes(ModPack)))
            {
                File.Delete(ModPack);
                App.Logger.WriteLine(LOG_IDENT, "Animated sky and gloss off");
            }
        }

        private static SkyEffect MakeSky(string? key, string? gif)
        {
            var effect = String.IsNullOrEmpty(key) ? SkyEffect.Plain() : SkyEffect.Get(key, gif);
            effect.Keep = true;
            effect.Smooth = App.Settings.Prop.WorldSmoothSky;
            if (!App.Settings.Prop.WorldLightning && effect.Defaults.ContainsKey("LIGHTNING"))
                effect.Defaults["LIGHTNING"] = 0f;
            return effect;
        }

        private static void SyncLocked(string? versionDirectory, Action<string>? progress)
        {
            string? effectKey = App.Settings.Prop.WorldSkyEffect;
            var snow = SnowPatch.Current;
            var rain = snow is null ? RainPatch.Current : null;
            var wet = WetPatch.Current;
            if (rain is not null && (wet is null || wet.Value < rain.Value))
                wet = WetPatch.Levels.FirstOrDefault(x => x.Value == rain.Value) ?? wet;
            var (gloss, reflections) = WetPatch.Combine(GlossPatch.Get(App.Settings.Prop.WorldGloss), GlossPatch.GetReflection(App.Settings.Prop.WorldReflections), wet);
            bool oiled = OilPatch.Enabled;
            bool mirror = MirrorPatch.Enabled;
            var relief = ReliefPatch.Current;
            var materials = MaterialPatch.Current;
            var trace = TracePatch.Current;
            var air = AirPatch.Current;
            var terrain = TerrainPatch.Current;
            var ao = AoPatch.Current;
            var grass = GrassPatch.Current;
            var color = ColorGrade.Get(App.Settings.Prop.WorldColor);
            var post = PostProcess.Current;
            var skyMode = (SkyReflections.Mode)App.Settings.Prop.WorldSkyReflectionMode;
            bool hideSky = skyMode != SkyReflections.Mode.Full;
            var fog = FogPatch.Current;
            var shadows = ShadowPatch.Current;
            var water = WaterPatch.Current;
            bool drunk = DrunkPatch.Enabled;
            bool keep = !String.IsNullOrEmpty(App.Settings.Prop.WorldSky) || !String.IsNullOrEmpty(effectKey);

            if (!keep && gloss is null && reflections is null && color is null && !post.Any && !hideSky && fog is null && shadows is null && water is null && terrain is null && ao is null && grass is null && rain is null && snow is null && relief is null && materials is null && trace is null && air is null && !drunk)
            {
                RemoveModPack();
                return;
            }

            if (versionDirectory is null || !Directory.Exists(versionDirectory))
                return;

            byte[]? original = Original(versionDirectory);
            if (original is null)
            {
                App.Logger.WriteLine(LOG_IDENT, "No original shader pack to build from yet");
                RemoveModPack();
                return;
            }

            string? gif = effectKey == "gif" ? App.Settings.Prop.WorldSkyGif : null;
            if (effectKey == "gif" && (gif is null || !File.Exists(gif)))
            {
                App.Logger.WriteLine(LOG_IDENT, "GIF sky picked but the GIF is missing");
                RemoveModPack();
                return;
            }

            string key = "v" + BuildVersion + "|src" + SourceHash.Value + "|" + Convert.ToHexString(MD5.HashData(original)) + "|" + effectKey + "|"
                + (gif is null ? "" : Convert.ToHexString(MD5.HashData(File.ReadAllBytes(gif))))
                + "|gloss" + (gloss?.Scale ?? 1f).ToString("R", CultureInfo.InvariantCulture)
                + "|refl" + (reflections?.Scale ?? 0.04f).ToString("R", CultureInfo.InvariantCulture)
                + "|oil" + (oiled ? Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(OilPatch.Key()))) : "")
                + "|mirror" + (mirror ? Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(MirrorPatch.Key()))) : "")
                + "|relief" + (relief is null ? "" : Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(ReliefPatch.Key(relief)))))
                + "|materials" + (materials is null ? "" : Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(MaterialPatch.Key(materials)))))
                + "|trace" + (trace is null ? "" : Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(TracePatch.Key(trace)))))
                + "|air" + (air is null ? "" : Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(AirPatch.Key(air)))))
                + "|color" + (color is null ? "" : Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(ColorGrade.Source(color)))))
                + "|skyrefl" + skyMode
                + "|fog" + (fog?.Amount ?? 1f).ToString("R", CultureInfo.InvariantCulture)
                + "|shadows" + (shadows is null ? "" : Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(ShadowPatch.Key(shadows)))))
                + "|water" + (water?.Label ?? "")
                + "|terrain" + (terrain is null ? "" : Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(TerrainPatch.Source(terrain)))))
                + "|grass" + (grass is null ? "" : Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(GrassPatch.Source(grass)))))
                + "|ao" + (ao is null ? "" : Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(AoPatch.Source(0, ao)))))
                + "|rain" + (rain is null ? "" : Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(RainPatch.Key(rain, effectKey == "storm" && App.Settings.Prop.WorldLightning)))))
                + "|snow" + (snow is null ? "" : Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(SnowPatch.Key(snow)))))
                + "|drunk" + (drunk ? Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(DrunkPatch.Source()))) : "")
                + "|keep" + keep
                + "|smooth" + App.Settings.Prop.WorldSmoothSky + "|lightning" + App.Settings.Prop.WorldLightning
                + "|post" + (post.Any ? Convert.ToHexString(MD5.HashData(Encoding.UTF8.GetBytes(PostProcess.Describe(post) + PostProcess.Source("ImageProcessFS", new HashSet<int>(), post)))) : "");

            byte[] built;
            if (File.Exists(BuiltPack) && File.Exists(BuiltKey) && File.ReadAllText(BuiltKey) == key)
            {
                built = File.ReadAllBytes(BuiltPack);
            }
            else
            {
                var sw = Stopwatch.StartNew();

                var broken = new List<ShaderGuard.Broken>();
                built = original;

                byte[] Step(string effect, string status, Func<byte[], (byte[], int)> apply, Func<int, string> log)
                {
                    progress?.Invoke(status);
                    int count = 0;
                    byte[] result = ShaderGuard.Step(effect, built, pack => { var r = apply(pack); count = r.Item2; return r; }, broken);
                    if (!ReferenceEquals(result, built))
                        App.Logger.WriteLine(LOG_IDENT, log(count));
                    return result;
                }

                if (keep)
                    built = Step("Animated sky", "Building sky...", p => (ShaderPack.Rebuild(p, MakeSky(effectKey, gif), progress), 1), _ => $"Sky '{effectKey ?? "plain"}' built");

                if (post.Any)
                    built = Step("Look", "Adding look...", p => (PostProcess.Apply(p, post, out int n), n), n => $"Look ({PostProcess.Describe(post)}): replaced {n} shaders");

                if (shadows is not null)
                    built = Step("Shadows", "Softening shadows...", p => (ShadowPatch.Apply(p, shadows, out int n), n), n => $"Shadows '{shadows.Label}': patched {n} shaders");

                if (water is not null)
                    built = Step("Water", "Improving water...", p => (WaterPatch.Apply(p, water, out int n), n), n => $"Water '{water.Label}': patched {n} shaders");

                if (relief is not null)
                    built = Step("Surface depth", "Adding depth...", p => (ReliefPatch.Apply(p, relief, out int n, out _), n), n => $"Surface depth '{relief.Label}': patched {n} shaders");

                if (materials is not null)
                    built = Step("PBR materials", "Shaping materials...", p => (MaterialPatch.Apply(p, materials, out int n), n), n => $"PBR materials '{materials.Label}': patched {n} shaders");

                if (gloss is not null || reflections is not null)
                    built = Step("Gloss", "Adding gloss...", p => (p, GlossPatch.Apply(p, gloss, reflections)), n => $"Gloss '{gloss?.Label ?? "Off"}', reflections '{reflections?.Label ?? "Off"}': patched {n} shaders");

                if (terrain is not null)
                    built = Step("Terrain", "Coloring terrain...", p => (TerrainPatch.Apply(p, terrain, out int n), n), n => $"Terrain '{terrain.Label}' grafted onto {n} shaders");

                if (grass is not null)
                    built = Step("Grass", "Coloring grass...", p => (GrassPatch.Apply(p, grass, out int n), n), n => $"Grass '{grass.Label}' grafted onto {n} shaders");

                if (trace is not null)
                    built = Step("Ray-traced light", "Tracing light...", p => (TracePatch.Apply(p, trace, out int n), n), n => $"Ray-traced light '{trace.Label}' grafted onto {n} shaders");

                if (oiled)
                    built = Step("Oil coat", "Adding oil...", p => (OilPatch.Apply(p, out int n), n), n => $"Oil coat grafted onto {n} shaders");

                if (mirror)
                    built = Step("Realistic gloss", "Tracing reflections...", p => (MirrorPatch.Apply(p, out int n), n), n => $"Realistic gloss grafted onto {n} shaders");

                if (ao is not null)
                    built = Step("Ambient occlusion", "Deepening shading...", p => (AoPatch.Apply(p, ao, out int n), n), n => $"Ambient occlusion '{ao.Label}': replaced {n} passes");

                if (hideSky)
                    built = Step("Sky in reflections", "Changing sky in reflections...", p => (SkyReflections.Apply(p, skyMode, out int n), n), n => $"Sky in reflections {skyMode}: patched {n} shaders");

                if (color is not null)
                    built = Step("Color", "Adding color...", p => (ColorGrade.Apply(p, color, out int n), n), n => $"Color '{color.Label}' grafted onto {n} shaders");

                if (fog is not null)
                    built = Step("Fog", "Thinning fog...", p => (FogPatch.Apply(p, fog.Amount, out int n), n), n => $"Fog '{fog.Label}': patched {n} shaders");

                if (air is not null)
                    built = Step("Sun shafts", "Lighting the air...", p => (AirPatch.Apply(p, air, out int n), n), n => $"Sun shafts '{air.Label}' grafted onto {n} shaders");

                if (rain is not null)
                    built = Step("3D rain", "Adding rain...", p => (RainPatch.Apply(p, rain, out int n, effectKey == "storm" && App.Settings.Prop.WorldLightning), n), n => $"3D rain '{rain.Label}' grafted onto {n} shaders");

                if (snow is not null)
                    built = Step("3D snow", "Adding snow...", p => (SnowPatch.Apply(p, snow, out int n), n), n => $"3D snow '{snow.Label}' grafted onto {n} shaders");

                if (drunk)
                    built = Step("Drunk", "Getting drunk...", p => (DrunkPatch.Apply(p, out int n), n), n => $"Drunk grafted onto {n} shaders");

                if (ReferenceEquals(built, original))
                    built = (byte[])original.Clone();

                Directory.CreateDirectory(Folder);
                File.WriteAllBytes(BuiltPack + ".part", built);
                File.Move(BuiltPack + ".part", BuiltPack, true);
                File.WriteAllText(BuiltKey, key);
                RememberOutput(built);
                SaveReport(new ShaderGuard.Report { Version = Path.GetFileName(versionDirectory), Key = key, Broken = broken });
                App.Logger.WriteLine(LOG_IDENT, $"Built shaders (sky '{effectKey}', gloss {gloss?.Label ?? "off"}) in {sw.ElapsedMilliseconds} ms"
                    + (broken.Count > 0 ? $"; left out: {String.Join(", ", broken.Select(b => b.Effect))}" : ""));
            }

            if (!File.Exists(ModPack) || !File.ReadAllBytes(ModPack).AsSpan().SequenceEqual(built))
            {
                Directory.CreateDirectory(Path.GetDirectoryName(ModPack)!);
                File.WriteAllBytes(ModPack + ".part", built);
                File.Move(ModPack + ".part", ModPack, true);
            }
        }
    }
}
