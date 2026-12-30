using System.Windows;
using System.Windows.Input;
using System.Windows.Media.Imaging;

using CommunityToolkit.Mvvm.Input;

namespace Spawntrap.UI.ViewModels.Settings
{
    public class SkyOption : NotifyPropertyChangedViewModel
    {
        public string Name { get; init; } = "";
        public string? PreviewPath { get; init; }
        public BitmapSource? Preview { get; set; }
        public bool IsDefault { get; init; }
        public bool IsSelected { get; set; }
        public ICommand SelectCommand { get; init; } = null!;
        public ICommand? DeleteCommand { get; init; }
        public Visibility DeleteVisibility => DeleteCommand is null ? Visibility.Collapsed : Visibility.Visible;
        public Visibility NoPreviewVisibility => Preview is null ? Visibility.Visible : Visibility.Collapsed;
    }

    public class LookPreset : NotifyPropertyChangedViewModel
    {
        public LookPreset(string name, string description, Wpf.Ui.Common.SymbolRegular icon, Action<Models.Persistable.Settings> apply)
        {
            Name = name;
            Description = description;
            Icon = icon;
            Apply = apply;
        }

        public string Name { get; }
        public string Description { get; }
        public Wpf.Ui.Common.SymbolRegular Icon { get; }
        public Action<Models.Persistable.Settings> Apply { get; }
        public ICommand ApplyCommand { get; set; } = null!;
        public bool IsSelected { get; set; }
    }

    public class WorldViewModel : NotifyPropertyChangedViewModel
    {
        private readonly Models.Persistable.Settings? _target;

        private Models.Persistable.Settings S => _target ?? App.Settings.Prop;

        public bool IsGamePreset => _target is not null;
        public List<SkyOption> Skies { get; private set; } = new();
        public List<SkyOption> RealisticSkies { get; private set; } = new();
        public Visibility RealisticSkiesVisibility => RealisticSkies.Any() ? Visibility.Visible : Visibility.Collapsed;

        private IEnumerable<SkyOption> AllSkies => Skies.Concat(RealisticSkies);

        public bool Busy { get; private set; }
        public string BusyText { get; private set; } = "";
        public Visibility BusyVisibility => Busy ? Visibility.Visible : Visibility.Collapsed;

        public Visibility NoPacksVisibility => Skies.Count <= 1 && !RealisticSkies.Any() && !WorldPacks.HasDarkTextures && !WorldPacks.HasRealTextures ? Visibility.Visible : Visibility.Collapsed;

        public string PackSummary
        {
            get
            {
                int skies = Skies.Count - 1 + RealisticSkies.Count;
                string tex = WorldPacks.HasRealTextures ? "realistic textures ready" : WorldPacks.HasDarkTextures ? "dark textures ready" : "no texture pack";
                return $"{skies} {(skies == 1 ? "sky" : "skies")}  •  {tex}";
            }
        }

        public bool TexturesAvailable => TextureOptions.Count > 1;

        private const string CustomPrefix = "custom:";

        public List<EffectOption> TextureOptions { get; private set; } = BuildTextureOptions();

        private static List<EffectOption> BuildTextureOptions() => new List<EffectOption> { new(null, "Default") }
            .Concat(WorldPacks.HasDarkTextures ? new[] { new EffectOption("dark", "Dark") } : Array.Empty<EffectOption>())
            .Concat(WorldPacks.HasRealTextures ? new[] { new EffectOption("real", "Realistic dark") } : Array.Empty<EffectOption>())
            .Concat(WorldPacks.GetCustomTextures().Select(name => new EffectOption(CustomPrefix + name, name)))
            .ToList();

        public EffectOption SelectedTextures
        {
            get
            {
                string? key = WorldPacks.CustomTexturesPath(S.WorldCustomTextures) is not null ? CustomPrefix + S.WorldCustomTextures
                    : S.WorldRealTextures ? "real" : S.WorldDarkTextures ? "dark" : null;
                return TextureOptions.FirstOrDefault(x => x.Key == key) ?? TextureOptions[0];
            }
            set
            {
                bool custom = value?.Key?.StartsWith(CustomPrefix) == true;
                S.WorldCustomTextures = custom ? value!.Key![CustomPrefix.Length..] : null;
                S.WorldRealTextures = value?.Key == "real";
                S.WorldDarkTextures = value?.Key is "dark" or "real";
                OnPropertyChanged(nameof(RemoveTexturesVisibility));
            }
        }

        public Visibility RemoveTexturesVisibility => SelectedTextures.Key?.StartsWith(CustomPrefix) == true ? Visibility.Visible : Visibility.Collapsed;

        public ICommand ImportTexturesCommand => new RelayCommand(ImportTextures);
        public ICommand RemoveTexturesCommand => new RelayCommand(RemoveTextures);

        private void RefreshTextures()
        {
            TextureOptions = BuildTextureOptions();
            OnPropertyChanged(nameof(TextureOptions));
            OnPropertyChanged(nameof(TexturesAvailable));
            OnPropertyChanged(nameof(SelectedTextures));
            OnPropertyChanged(nameof(RemoveTexturesVisibility));
            OnPropertyChanged(nameof(NoPacksVisibility));
        }

        private async void ImportTextures()
        {
            var dialog = new Microsoft.Win32.OpenFileDialog
            {
                Title = "Pick a texture pack (.zip) or images named after materials, like brick.png",
                Filter = "Textures|*.zip;*.png;*.jpg;*.jpeg;*.bmp;*.dds",
                Multiselect = true
            };

            if (dialog.ShowDialog() != true)
                return;

            var files = dialog.FileNames.ToList();
            SetBusy(true, "Adding textures...");

            string? name = null;
            try
            {
                name = await Task.Run(() => WorldPacks.ImportTextures(files));
            }
            catch (Exception ex)
            {
                App.Logger.WriteException("WorldViewModel::ImportTextures", ex);
                Frontend.ShowMessageBox($"Import failed:\n\n{ex.Message}", MessageBoxImage.Error);
            }

            SetBusy(false);

            if (name is null)
            {
                Frontend.ShowMessageBox("No textures found. Name images after a material (brick.png, grass_normal.png) or pick a texture pack zip.", MessageBoxImage.Information);
                return;
            }

            S.WorldCustomTextures = name;
            S.WorldRealTextures = false;
            S.WorldDarkTextures = false;
            RefreshTextures();
        }

        private void RemoveTextures()
        {
            string? name = S.WorldCustomTextures;
            if (String.IsNullOrEmpty(name))
                return;

            if (Frontend.ShowMessageBox($"Remove the texture pack \"{name}\"?", MessageBoxImage.Question, MessageBoxButton.YesNo) != MessageBoxResult.Yes)
                return;

            try
            {
                WorldPacks.DeleteTextures(name);
            }
            catch (Exception ex)
            {
                App.Logger.WriteException("WorldViewModel::RemoveTextures", ex);
                Frontend.ShowMessageBox($"Couldn't remove it:\n\n{ex.Message}", MessageBoxImage.Error);
                return;
            }

            if (App.Settings.Prop.WorldCustomTextures == name)
                App.Settings.Prop.WorldCustomTextures = null;
            S.WorldCustomTextures = null;
            RefreshTextures();
        }

        public List<Integrations.Skies.GlossPatch.Level> GlossLevels { get; } = Integrations.Skies.GlossPatch.Levels.ToList();

        public Integrations.Skies.GlossPatch.Level SelectedGloss
        {
            get => GlossLevels.FirstOrDefault(x => x.Value == S.WorldGloss) ?? GlossLevels[0];
            set
            {
                S.WorldGloss = value?.Value ?? 0;
                PrepareSky();
            }
        }

        public List<Integrations.Skies.GlossPatch.Level> ReflectionLevels { get; } = Integrations.Skies.GlossPatch.ReflectionLevels.ToList();

        public Integrations.Skies.GlossPatch.Level SelectedReflections
        {
            get => ReflectionLevels.FirstOrDefault(x => x.Value == S.WorldReflections) ?? ReflectionLevels[0];
            set
            {
                S.WorldReflections = value?.Value ?? 0;
                PrepareSky();
            }
        }

        public List<Integrations.Skies.SkyReflections.Option> SkyReflectionOptions { get; } = Integrations.Skies.SkyReflections.Options.ToList();

        public Integrations.Skies.SkyReflections.Option SelectedSkyReflection
        {
            get => SkyReflectionOptions.FirstOrDefault(x => (int)x.Value == S.WorldSkyReflectionMode) ?? SkyReflectionOptions[0];
            set
            {
                S.WorldSkyReflectionMode = (int)(value?.Value ?? Integrations.Skies.SkyReflections.Mode.Full);
                PrepareSky();
            }
        }

        public List<EffectOption> ColorOptions { get; } = new[] { new EffectOption(null, "Off") }
            .Concat(Integrations.Skies.ColorGrade.Presets.Select(x => new EffectOption(x.Key, x.Label)))
            .ToList();

        public EffectOption SelectedColor
        {
            get => ColorOptions.FirstOrDefault(x => x.Key == S.WorldColor) ?? ColorOptions[0];
            set
            {
                S.WorldColor = value?.Key;
                PrepareSky();
            }
        }

        public List<EffectOption> ToneOptions { get; } = new[] { new EffectOption(null, "Roblox") }
            .Concat(Integrations.Skies.PostProcess.Tones.Select(x => new EffectOption(x.Key, x.Label)))
            .ToList();

        public EffectOption SelectedTone
        {
            get => ToneOptions.FirstOrDefault(x => x.Key == S.WorldTone) ?? ToneOptions[0];
            set
            {
                S.WorldTone = value?.Key;
                PrepareSky();
            }
        }

        public List<Integrations.Skies.PostProcess.Option> SharpenLevels { get; } = Integrations.Skies.PostProcess.SharpenLevels.ToList();

        public Integrations.Skies.PostProcess.Option SelectedSharpen
        {
            get => SharpenLevels.FirstOrDefault(x => x.Value == S.WorldSharpen) ?? SharpenLevels[0];
            set
            {
                S.WorldSharpen = value?.Value ?? 0;
                PrepareSky();
            }
        }

        public List<Integrations.Skies.PostProcess.Option> ChromaLevels { get; } = Integrations.Skies.PostProcess.ChromaLevels.ToList();

        public Integrations.Skies.PostProcess.Option SelectedChroma
        {
            get => ChromaLevels.FirstOrDefault(x => x.Value == S.WorldChroma) ?? ChromaLevels[0];
            set
            {
                S.WorldChroma = value?.Value ?? 0;
                PrepareSky();
            }
        }

        public List<Integrations.Skies.PostProcess.Option> GrainLevels { get; } = Integrations.Skies.PostProcess.GrainLevels.ToList();

        public Integrations.Skies.PostProcess.Option SelectedGrain
        {
            get => GrainLevels.FirstOrDefault(x => x.Value == S.WorldGrain) ?? GrainLevels[0];
            set
            {
                S.WorldGrain = value?.Value ?? 0;
                PrepareSky();
            }
        }

        public List<Integrations.Skies.FogPatch.Option> FogLevels { get; } = Integrations.Skies.FogPatch.Levels.ToList();

        public Integrations.Skies.FogPatch.Option SelectedFog
        {
            get => FogLevels.FirstOrDefault(x => x.Value == S.WorldFog) ?? FogLevels[0];
            set
            {
                S.WorldFog = value?.Value ?? 0;
                PrepareSky();
            }
        }

        public List<Integrations.Skies.PostProcess.Option> BloomLevels { get; } = Integrations.Skies.PostProcess.BloomLevels.ToList();

        public Integrations.Skies.PostProcess.Option SelectedBloom
        {
            get => BloomLevels.FirstOrDefault(x => x.Value == S.WorldBloom) ?? BloomLevels.First(x => x.Value == 0);
            set
            {
                S.WorldBloom = value?.Value ?? 0;
                PrepareSky();
            }
        }

        public List<Integrations.Skies.PostProcess.Option> BlurLevels { get; } = Integrations.Skies.PostProcess.BlurLevels.ToList();

        public Integrations.Skies.PostProcess.Option SelectedBlur
        {
            get => BlurLevels.FirstOrDefault(x => x.Value == S.WorldBlur) ?? BlurLevels.First(x => x.Value == 0);
            set
            {
                S.WorldBlur = value?.Value ?? 0;
                PrepareSky();
            }
        }

        public List<Integrations.Skies.PostProcess.Option> ColorCorrectionLevels { get; } = Integrations.Skies.PostProcess.ColorCorrectionLevels.ToList();

        public Integrations.Skies.PostProcess.Option SelectedColorCorrection
        {
            get => ColorCorrectionLevels.FirstOrDefault(x => x.Value == App.Settings.Prop.WorldColorCorrection) ?? ColorCorrectionLevels.First(x => x.Value == 0);
            set
            {
                App.Settings.Prop.WorldColorCorrection = value?.Value ?? 0;
                PrepareSky();
            }
        }

        public List<Integrations.Skies.PostProcess.Option> RaysLevels { get; } = Integrations.Skies.PostProcess.RaysLevels.ToList();

        public Integrations.Skies.PostProcess.Option SelectedRays
        {
            get => RaysLevels.FirstOrDefault(x => x.Value == S.WorldSunRays) ?? RaysLevels.First(x => x.Value == 0);
            set
            {
                S.WorldSunRays = value?.Value ?? 0;
                PrepareSky();
            }
        }

        public List<Integrations.Skies.PostProcess.GlowOption> GlowLevels { get; } = Integrations.Skies.PostProcess.GlowLevels.ToList();

        public Integrations.Skies.PostProcess.GlowOption SelectedGlow
        {
            get => GlowLevels.FirstOrDefault(x => x.Value == S.WorldGlow) ?? GlowLevels[0];
            set
            {
                S.WorldGlow = value?.Value ?? 0;
                PrepareSky();
            }
        }

        public List<Integrations.Skies.ShadowPatch.Option> ShadowLevels { get; } = Integrations.Skies.ShadowPatch.Levels.ToList();

        public Integrations.Skies.ShadowPatch.Option SelectedShadows
        {
            get => ShadowLevels.FirstOrDefault(x => x.Value == S.WorldShadows) ?? ShadowLevels[0];
            set
            {
                S.WorldShadows = value?.Value ?? 0;
                PrepareSky();
            }
        }

        public List<Integrations.Skies.WaterPatch.Option> WaterLevels { get; } = Integrations.Skies.WaterPatch.Levels.ToList();

        public Integrations.Skies.WaterPatch.Option SelectedWater
        {
            get => WaterLevels.FirstOrDefault(x => x.Value == S.WorldWater) ?? WaterLevels[0];
            set
            {
                S.WorldWater = value?.Value ?? 0;
                PrepareSky();
            }
        }

        public List<Integrations.Skies.TerrainPatch.Option> TerrainLevels { get; } = Integrations.Skies.TerrainPatch.Levels.ToList();

        public Integrations.Skies.TerrainPatch.Option SelectedTerrain
        {
            get => TerrainLevels.FirstOrDefault(x => x.Value == S.WorldTerrain) ?? TerrainLevels[0];
            set
            {
                S.WorldTerrain = value?.Value ?? 0;
                PrepareSky();
            }
        }

        public List<Integrations.Skies.GrassPatch.Option> GrassLevels { get; } = Integrations.Skies.GrassPatch.Levels.ToList();

        public Integrations.Skies.GrassPatch.Option SelectedGrass
        {
            get => GrassLevels.FirstOrDefault(x => x.Value == S.WorldGrass) ?? GrassLevels[0];
            set
            {
                S.WorldGrass = value?.Value ?? 0;
                PrepareSky();
            }
        }

        public List<Integrations.Skies.ReliefPatch.Option> ReliefLevels { get; } = Integrations.Skies.ReliefPatch.Levels.ToList();

        public Integrations.Skies.ReliefPatch.Option SelectedRelief
        {
            get => ReliefLevels.FirstOrDefault(x => x.Value == S.WorldRelief) ?? ReliefLevels[0];
            set
            {
                S.WorldRelief = value?.Value ?? 0;
                PrepareSky();
            }
        }

        public List<Integrations.Skies.MaterialPatch.Option> MaterialLevels { get; } = Integrations.Skies.MaterialPatch.Levels.ToList();

        public Integrations.Skies.MaterialPatch.Option SelectedMaterials
        {
            get => MaterialLevels.FirstOrDefault(x => x.Value == S.WorldMaterials) ?? MaterialLevels[0];
            set
            {
                S.WorldMaterials = value?.Value ?? 0;
                PrepareSky();
            }
        }

        public List<Integrations.Skies.TracePatch.Option> TraceLevels { get; } = Integrations.Skies.TracePatch.Levels.ToList();

        public Integrations.Skies.TracePatch.Option SelectedTrace
        {
            get => TraceLevels.FirstOrDefault(x => x.Value == S.WorldTrace) ?? TraceLevels[0];
            set
            {
                S.WorldTrace = value?.Value ?? 0;
                PrepareSky();
            }
        }

        public List<Integrations.Skies.AirPatch.Option> AirLevels { get; } = Integrations.Skies.AirPatch.Levels.ToList();

        public Integrations.Skies.AirPatch.Option SelectedAir
        {
            get => AirLevels.FirstOrDefault(x => x.Value == S.WorldAir) ?? AirLevels[0];
            set
            {
                S.WorldAir = value?.Value ?? 0;
                PrepareSky();
            }
        }

        public List<Integrations.Skies.WetPatch.Option> WetLevels { get; } = Integrations.Skies.WetPatch.Levels.ToList();

        public Integrations.Skies.WetPatch.Option SelectedWet
        {
            get => WetLevels.FirstOrDefault(x => x.Value == S.WorldWet) ?? WetLevels[0];
            set
            {
                S.WorldWet = value?.Value ?? 0;
                PrepareSky();
            }
        }

        public List<Integrations.Skies.RainPatch.Option> RainLevels { get; } = Integrations.Skies.RainPatch.Levels.ToList();

        public Integrations.Skies.RainPatch.Option SelectedRain
        {
            get => RainLevels.FirstOrDefault(x => x.Value == S.WorldRain3D) ?? RainLevels[0];
            set
            {
                S.WorldRain3D = value?.Value ?? 0;
                if (S.WorldRain3D > 0 && S.WorldSnow3D > 0)
                {
                    S.WorldSnow3D = 0;
                    OnPropertyChanged(nameof(SelectedSnow));
                }
                PrepareSky();
            }
        }

        public List<Integrations.Skies.SnowPatch.Option> SnowLevels { get; } = Integrations.Skies.SnowPatch.Levels.ToList();

        public Integrations.Skies.SnowPatch.Option SelectedSnow
        {
            get => SnowLevels.FirstOrDefault(x => x.Value == S.WorldSnow3D) ?? SnowLevels[0];
            set
            {
                S.WorldSnow3D = value?.Value ?? 0;
                if (S.WorldSnow3D > 0 && S.WorldRain3D > 0)
                {
                    S.WorldRain3D = 0;
                    OnPropertyChanged(nameof(SelectedRain));
                }
                PrepareSky();
            }
        }

        public List<Integrations.Skies.AoPatch.Option> AoLevels { get; } = Integrations.Skies.AoPatch.Levels.ToList();

        public Integrations.Skies.AoPatch.Option SelectedAO
        {
            get => AoLevels.FirstOrDefault(x => x.Value == S.WorldAO) ?? AoLevels[0];
            set
            {
                S.WorldAO = value?.Value ?? 0;
                PrepareSky();
            }
        }

        public bool SunMoonAvailable => WorldPacks.HasSunMoon;

        public bool RealSunMoon
        {
            get => S.WorldSunMoon;
            set => S.WorldSunMoon = value;
        }

        public bool WaterDetailAvailable => WorldPacks.HasWaterDetail;

        public bool WaterDetail
        {
            get => S.WorldWaterDetail;
            set => S.WorldWaterDetail = value;
        }

        public bool RealParticlesAvailable => WorldPacks.HasRealParticles;

        public bool RealParticles
        {
            get => S.WorldRealParticles;
            set => S.WorldRealParticles = value;
        }

        public bool SmoothBody
        {
            get => RiskyMods && S.WorldSmoothBody;
            set => S.WorldSmoothBody = value;
        }

        public bool RiskyMods => App.Settings.Prop.RiskyMods;

        public string SmoothBodyWarning => RiskyMods
            ? "Against Roblox rules. Could get you banned."
            : "Locked. Could get you banned. Unlock with Risky mods in the Spawntrap tab.";

        public void RefreshLock()
        {
            OnPropertyChanged(nameof(RiskyMods));
            OnPropertyChanged(nameof(SmoothBody));
            OnPropertyChanged(nameof(SmoothBodyWarning));
        }

        public bool SmoothSky
        {
            get => S.WorldSmoothSky;
            set
            {
                S.WorldSmoothSky = value;
                PrepareSky();
            }
        }

        public bool Drunk
        {
            get => S.WorldDrunk;
            set
            {
                S.WorldDrunk = value;
                PrepareSky();
            }
        }

        public bool Lightning
        {
            get => S.WorldLightning;
            set
            {
                S.WorldLightning = value;
                PrepareSky();
            }
        }

        public bool ReplaceGameSkies
        {
            get => S.WorldReplaceGameSkies;
            set => S.WorldReplaceGameSkies = value;
        }

        public record EffectOption(string? Key, string Label);

        public List<EffectOption> Effects { get; } = new[] { new EffectOption(null, "Off") }
            .Concat(Integrations.Skies.SkyEffect.Offered.Select(x => new EffectOption(x.Key, x.Label)))
            .ToList();

        public EffectOption SelectedEffect
        {
            get => Effects.FirstOrDefault(x => x.Key == S.WorldSkyEffect) ?? Effects[0];
            set
            {
                S.WorldSkyEffect = value?.Key;
                OnPropertyChanged(nameof(GifVisibility));

                if (value?.Key == "gif" && S.WorldSkyGif is null)
                    PickGif();
                else
                    PrepareSky();
            }
        }

        public Visibility GifVisibility => S.WorldSkyEffect == "gif" ? Visibility.Visible : Visibility.Collapsed;

        public string GifName => S.WorldSkyGif is { } gif ? Path.GetFileName(gif) : "No GIF picked";

        public ICommand PickGifCommand => new RelayCommand(PickGif);

        public List<LookPreset> LookPresets { get; private set; } = new();

        private void BuildLookPresets()
        {
            LookPresets = new List<LookPreset>
            {
                new("Normal", "Roblox as it is. Every effect off.", Wpf.Ui.Common.SymbolRegular.ArrowReset24, ApplyNormalPreset),
                new("Realistic", "Best all-round look. Natural color, shine, soft shadows.", Wpf.Ui.Common.SymbolRegular.Sparkle24, ApplyRealisticPreset),
                new("Cinematic", "Movie look. Rich contrast, glow, sun rays, film grain.", Wpf.Ui.Common.SymbolRegular.Video24, ApplyCinematicPreset),
                new("Vivid", "Bright, punchy colors and crisp edges.", Wpf.Ui.Common.SymbolRegular.Color24, ApplyVividPreset),
                new("Clean", "Clear view for playing. No glow, haze or grain.", Wpf.Ui.Common.SymbolRegular.Eye24, ApplyCleanPreset),
                new("Stormy", "Realistic, with rain, a storm sky and lightning.", Wpf.Ui.Common.SymbolRegular.WeatherThunderstorm24, ApplyStormyPreset),
                new("Winter", "Realistic, with falling snow and a cold tint.", Wpf.Ui.Common.SymbolRegular.WeatherSnowflake24, ApplyWinterPreset),
            };

            foreach (var preset in LookPresets)
            {
                var p = preset;
                p.ApplyCommand = new RelayCommand(() =>
                {
                    p.Apply(S);
                    foreach (var other in LookPresets)
                    {
                        other.IsSelected = other == p;
                        other.OnPropertyChanged(nameof(LookPreset.IsSelected));
                    }
                    RefreshAll();
                });
            }
        }

        private void RefreshAll()
        {
            foreach (string name in new[] { nameof(WaterDetail), nameof(RealParticles), nameof(SmoothBody), nameof(SelectedGrass), nameof(SelectedAO), nameof(SelectedTerrain), nameof(RealSunMoon), nameof(SelectedShadows), nameof(SelectedWater), nameof(SelectedTone), nameof(SelectedSharpen), nameof(SelectedChroma), nameof(SelectedGrain),
                nameof(SelectedColor), nameof(SelectedGloss), nameof(SelectedReflections), nameof(SelectedSkyReflection), nameof(SelectedFog), nameof(SelectedBloom), nameof(SelectedBlur), nameof(SelectedColorCorrection), nameof(SelectedRays), nameof(SelectedGlow), nameof(SelectedEffect), nameof(GifVisibility), nameof(ReplaceGameSkies), nameof(SmoothSky), nameof(SelectedRain), nameof(SelectedSnow), nameof(SelectedWet), nameof(SelectedRelief), nameof(SelectedMaterials), nameof(SelectedTrace), nameof(SelectedAir), nameof(Lightning), nameof(Drunk) })
                OnPropertyChanged(name);

            PrepareSky();
        }

        private static void ApplyNormalPreset(Models.Persistable.Settings s)
        {
            s.WorldTone = null;
            s.WorldSharpen = 0;
            s.WorldChroma = 0;
            s.WorldGrain = 0;
            s.WorldColor = null;
            s.WorldGloss = 0;
            s.WorldReflections = 0;
            s.WorldSkyReflectionMode = (int)Integrations.Skies.SkyReflections.Mode.Full;
            s.WorldFog = 0;
            s.WorldBloom = 0;
            s.WorldBlur = 0;
            s.WorldSunRays = 0;
            s.WorldGlow = 0;
            s.WorldSkyEffect = null;
            s.WorldSmoothSky = false;
            s.WorldRain3D = 0;
            s.WorldSnow3D = 0;
            s.WorldDrunk = false;
            s.WorldWet = 0;
            s.WorldRelief = 0;
            s.WorldMaterials = 0;
            s.WorldTrace = 0;
            s.WorldAir = 0;
            s.WorldLightning = false;
            s.WorldShadows = 0;
            s.WorldWater = 0;
            s.WorldAO = 0;
            s.WorldTerrain = 0;
            s.WorldGrass = 0;
            s.WorldSunMoon = false;
            s.WorldWaterDetail = false;
            s.WorldRealParticles = false;
            s.WorldSmoothBody = false;
        }

        private static void ApplyCinematicPreset(Models.Persistable.Settings s)
        {
            ApplyRealisticPreset(s);
            s.WorldColor = "cinematic";
            s.WorldSharpen = 0;
            s.WorldGrain = 2;
            s.WorldBloom = 3;
            s.WorldSunRays = 3;
            s.WorldShadows = 5;
            s.WorldAO = 2;
            s.WorldFog = 0;
        }

        private static void ApplyVividPreset(Models.Persistable.Settings s)
        {
            ApplyRealisticPreset(s);
            s.WorldTone = "agxpunchy";
            s.WorldColor = "vivid";
            s.WorldSharpen = 2;
            s.WorldChroma = 0;
            s.WorldGrain = 0;
            s.WorldGloss = 2;
            s.WorldReflections = 2;
        }

        private static void ApplyCleanPreset(Models.Persistable.Settings s)
        {
            ApplyNormalPreset(s);
            s.WorldSharpen = 2;
            s.WorldBloom = 1;
            s.WorldBlur = 1;
            s.WorldSunRays = 1;
            s.WorldFog = 2;
        }

        private static void ApplyStormyPreset(Models.Persistable.Settings s)
        {
            ApplyRealisticPreset(s);
            s.WorldSkyEffect = "storm";
            s.WorldRain3D = 2;
            s.WorldWet = 2;
            s.WorldLightning = true;
            s.WorldColor = "cool";
        }

        private static void ApplyWinterPreset(Models.Persistable.Settings s)
        {
            ApplyRealisticPreset(s);
            s.WorldSkyEffect = "snow";
            s.WorldSnow3D = 2;
            s.WorldColor = "cool";
        }

        private static void ApplyRealisticPreset(Models.Persistable.Settings s)
        {
            s.WorldTone = "filmic";
            s.WorldSharpen = 1;
            s.WorldChroma = 1;
            s.WorldGrain = 1;
            s.WorldColor = "natural";
            s.WorldGloss = Integrations.Skies.MirrorPatch.GlossValue;
            s.WorldReflections = 3;
            s.WorldSkyReflectionMode = (int)Integrations.Skies.SkyReflections.Mode.NoMoon;
            s.WorldFog = 1;
            s.WorldBloom = 0;
            s.WorldBlur = 0;
            s.WorldSunRays = 0;
            s.WorldGlow = 1;
            s.WorldSkyEffect = null;
            s.WorldSmoothSky = true;
            s.WorldRain3D = 0;
            s.WorldSnow3D = 0;
            s.WorldDrunk = false;
            s.WorldLightning = false;
            s.WorldReplaceGameSkies = false;
            s.WorldShadows = 4;
            s.WorldWater = 1;
            s.WorldAO = 1;
            s.WorldTerrain = 1;
            s.WorldGrass = 1;
            s.WorldSunMoon = WorldPacks.HasSunMoon;
            s.WorldWaterDetail = WorldPacks.HasWaterDetail;
            s.WorldRealParticles = WorldPacks.HasRealParticles;
            s.WorldWet = 0;
            s.WorldRelief = 1;
            s.WorldMaterials = 2;
            s.WorldTrace = 1;
            s.WorldAir = 1;
        }

        public ICommand ImportCommand => new RelayCommand(Import);
        public ICommand OpenFolderCommand => new RelayCommand(OpenFolder);

        private void PickGif()
        {
            using var dialog = new System.Windows.Forms.OpenFileDialog
            {
                Filter = "GIF|*.gif",
                Title = "Pick a GIF for the sky"
            };

            if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK)
                return;

            S.WorldSkyGif = dialog.FileName;
            OnPropertyChanged(nameof(GifName));
            PrepareSky();
        }

        private async void PrepareSky()
        {
            if (_target is not null)
                return;

            if ((String.IsNullOrEmpty(S.WorldSky) && String.IsNullOrEmpty(S.WorldSkyEffect) && S.WorldGloss == 0 && S.WorldReflections == 0 && S.WorldColor is null && !Integrations.Skies.PostProcess.Current.Any && S.WorldSkyReflectionMode == 0 && S.WorldFog == 0 && S.WorldShadows == 0 && S.WorldWater == 0 && S.WorldTerrain == 0 && S.WorldWet == 0 && S.WorldRelief == 0 && S.WorldMaterials == 0 && S.WorldTrace == 0 && S.WorldAir == 0 && S.WorldRain3D == 0 && S.WorldSnow3D == 0 && !S.WorldDrunk && S.WorldAO == 0 && S.WorldGrass == 0) || Busy)
                return;

            string? versionDirectory = Integrations.Skies.AnimatedSky.CurrentVersionDirectory;
            SetBusy(true, String.IsNullOrEmpty(S.WorldSkyEffect) && String.IsNullOrEmpty(S.WorldSky) ? "Adding gloss..." : "Building sky... (first time can take a minute)");

            await Task.Run(() => Integrations.Skies.AnimatedSky.Sync(versionDirectory, text =>
                Application.Current.Dispatcher.BeginInvoke(() => SetBusy(true, text + "..."))));

            SetBusy(false);
        }

        private static readonly List<Integrations.Skies.ShaderGuard.Broken> _broken =
            Integrations.Skies.AnimatedSky.Broken(Integrations.Skies.AnimatedSky.CurrentVersionDirectory);

        public Visibility GuardVisibility => _broken.Count > 0 ? Visibility.Visible : Visibility.Collapsed;

        public string GuardNote => $"Roblox update broke: {String.Join(", ", _broken.Select(b => b.Effect))}. Off until fixed.";

        public WorldViewModel(Models.Persistable.Settings? target = null)
        {
            _target = target;
            LoadSkies();
            BuildLookPresets();
        }

        private void LoadSkies()
        {
            var list = new List<SkyOption>
            {
                new()
                {
                    Name = "Default",
                    IsDefault = true,
                    IsSelected = String.IsNullOrEmpty(S.WorldSky),
                    SelectCommand = new RelayCommand(() => Select(null))
                }
            };

            var realistic = new List<SkyOption>();

            foreach (var sky in WorldPacks.GetSkies())
            {
                (sky.Realistic ? realistic : list).Add(new SkyOption
                {
                    Name = sky.Name,
                    PreviewPath = sky.PreviewPath,
                    IsSelected = S.WorldSky == sky.Name,
                    SelectCommand = new RelayCommand(() => Select(sky.Name)),
                    DeleteCommand = new RelayCommand(() => Delete(sky))
                });
            }

            Skies = list;
            RealisticSkies = realistic;
            OnPropertyChanged(nameof(Skies));
            OnPropertyChanged(nameof(RealisticSkies));
            OnPropertyChanged(nameof(RealisticSkiesVisibility));
            OnPropertyChanged(nameof(PackSummary));
            OnPropertyChanged(nameof(NoPacksVisibility));
            OnPropertyChanged(nameof(TexturesAvailable));

            foreach (var option in AllSkies.Where(x => x.PreviewPath is not null))
            {
                var target = option;
                Task.Run(() =>
                {
                    try
                    {
                        var bmp = new BitmapImage();
                        bmp.BeginInit();
                        bmp.UriSource = new Uri(target.PreviewPath!);
                        bmp.DecodePixelWidth = 360;
                        bmp.CacheOption = BitmapCacheOption.OnLoad;
                        bmp.EndInit();
                        bmp.Freeze();

                        Application.Current.Dispatcher.Invoke(() =>
                        {
                            target.Preview = bmp;
                            target.OnPropertyChanged(nameof(SkyOption.Preview));
                            target.OnPropertyChanged(nameof(SkyOption.NoPreviewVisibility));
                        });
                    }
                    catch (Exception ex)
                    {
                        App.Logger.WriteException("WorldViewModel::LoadPreview", ex);
                    }
                });
            }
        }

        private void Select(string? name)
        {
            S.WorldSky = name;

            foreach (var option in AllSkies)
            {
                option.IsSelected = name is null ? option.IsDefault : option.Name == name;
                option.OnPropertyChanged(nameof(SkyOption.IsSelected));
            }

            PrepareSky();
        }

        public ICommand GetPacksCommand => new RelayCommand(GetPacks);

        public static bool PacksInstalled => WorldPacks.HasDarkTextures || WorldPacks.HasRealTextures || WorldPacks.HasSunMoon || WorldPacks.HasWaterDetail || WorldPacks.HasRealParticles;

        public Visibility GetPacksVisibility => PacksInstalled ? Visibility.Collapsed : Visibility.Visible;

        public Visibility UpdatePacksVisibility => PacksInstalled ? Visibility.Visible : Visibility.Collapsed;

        private async void GetPacks()
        {
            string question = PacksInstalled
                ? "You already have the packs. Download them again to get the newest version? It's about 660 MB."
                : "Download Spawntrap's skies and textures? It's about 660 MB.";
            var answer = Frontend.ShowMessageBox(question, MessageBoxImage.Question, MessageBoxButton.YesNo);
            if (answer != MessageBoxResult.Yes)
                return;

            SetBusy(true, "Downloading packs...");

            bool ok = false;

            try
            {
                await WorldPacks.DownloadPacks(text => Application.Current.Dispatcher.Invoke(() => SetBusy(true, text)));
                ok = true;
            }
            catch (Exception ex)
            {
                App.Logger.WriteException("WorldViewModel::GetPacks", ex);
                Frontend.ShowMessageBox($"Couldn't download the packs.\n\n{ex.Message}", MessageBoxImage.Error);
            }

            SetBusy(false);
            LoadSkies();
            OnPropertyChanged(nameof(GetPacksVisibility));
            OnPropertyChanged(nameof(UpdatePacksVisibility));

            if (ok)
                Frontend.ShowMessageBox("Packs ready. Reopen settings to see the new textures.", MessageBoxImage.Information);
        }

        private void Delete(WorldPacks.SkyPack sky)
        {
            var answer = Frontend.ShowMessageBox($"Delete the sky \"{sky.Name}\"?", MessageBoxImage.Warning, MessageBoxButton.YesNo);
            if (answer != MessageBoxResult.Yes)
                return;

            try
            {
                WorldPacks.DeleteSky(sky.Folder);
            }
            catch (Exception ex)
            {
                App.Logger.WriteException("WorldViewModel::Delete", ex);
                Frontend.ShowMessageBox($"Couldn't delete it.\n\n{ex.Message}", MessageBoxImage.Error);
                return;
            }

            if (S.WorldSky == sky.Name)
                S.WorldSky = null;

            LoadSkies();
        }

        private async void Import()
        {
            using var dialog = new System.Windows.Forms.FolderBrowserDialog
            {
                Description = "Pick a folder with 6 sky images (back, front, left, right, up, down), or a folder of sky folders",
                UseDescriptionForTitle = true
            };

            if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK)
                return;

            string source = dialog.SelectedPath;

            SetBusy(true, "Adding skies...");

            (int skies, bool textures) result = (0, false);

            try
            {
                result = await Task.Run(() => WorldPacks.ImportAny(source));
            }
            catch (Exception ex)
            {
                App.Logger.WriteException("WorldViewModel::Import", ex);
                Frontend.ShowMessageBox($"Import failed:\n\n{ex.Message}", MessageBoxImage.Error);
            }

            SetBusy(false);

            if (result.skies == 0 && !result.textures)
                Frontend.ShowMessageBox("No sky found there. A sky needs 6 images named back, front, left, right, up and down.", MessageBoxImage.Information);

            LoadSkies();
        }

        private void OpenFolder()
        {
            Directory.CreateDirectory(WorldPacks.SkyboxesFolder);
            Process.Start("explorer.exe", WorldPacks.Root);
        }

        private void SetBusy(bool busy, string text = "")
        {
            Busy = busy;
            BusyText = text;
            OnPropertyChanged(nameof(Busy));
            OnPropertyChanged(nameof(BusyText));
            OnPropertyChanged(nameof(BusyVisibility));
        }
    }
}
