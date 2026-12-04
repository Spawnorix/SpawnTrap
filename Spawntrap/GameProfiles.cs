using System.Web;

namespace Spawntrap
{
    public static class GameProfiles
    {
        private const string LOG_IDENT = "GameProfiles";

        private static readonly LazyJsonManager<GameProfileStore> _manager = new("GameProfiles");

        public static List<GameProfile> Games => _manager.Prop.Games;

        public static GameProfile? Find(long universeId) => Games.FirstOrDefault(x => x.UniverseId == universeId);

        public static void Save() => _manager.Save();

        public static void Reload() => _manager.Load(false);

        public static GameProfile Add(long universeId, string name, IEnumerable<long> placeIds)
        {
            if (Find(universeId) is GameProfile existing)
                return existing;

            var profile = new GameProfile
            {
                UniverseId = universeId,
                Name = name,
                PlaceIds = placeIds.Where(x => x != 0).Distinct().ToList(),
                Look = GameLook.From(App.Settings.Prop)
            };

            Games.Add(profile);
            Save();
            return profile;
        }

        public static void Remove(GameProfile profile)
        {
            Games.Remove(profile);
            Save();
        }

        public static long ParsePlaceId(string launchArgs)
        {
            if (String.IsNullOrEmpty(launchArgs))
                return 0;

            string text = launchArgs;
            for (int i = 0; i < 2; i++)
                text = HttpUtility.UrlDecode(text);

            var match = Regex.Match(text, @"placeId=(\d+)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
            return match.Success && long.TryParse(match.Groups[1].Value, out long id) ? id : 0;
        }

        public static async Task<long> UniverseOfAsync(long placeId)
        {
            var lookup = Http.GetJson<PlaceUniverseResponse>($"https://apis.roblox.com/universes/v1/places/{placeId}/universe");

            if (await Task.WhenAny(lookup, Task.Delay(TimeSpan.FromSeconds(5))) != lookup)
            {
                App.Logger.WriteLine(LOG_IDENT, $"Universe lookup for place {placeId} timed out");
                return 0;
            }

            return (await lookup).UniverseId;
        }

        public static async Task<GameProfile?> ResolveAsync(string launchArgs)
        {
            try
            {
                if (!Games.Any())
                    return null;

                long placeId = ParsePlaceId(launchArgs);

                if (placeId == 0)
                    return null;

                if (Games.FirstOrDefault(x => x.PlaceIds.Contains(placeId)) is GameProfile known)
                    return known;

                long universeId = await UniverseOfAsync(placeId);

                if (universeId == 0 || Find(universeId) is not GameProfile profile)
                    return null;

                profile.PlaceIds.Add(placeId);
                Save();
                return profile;
            }
            catch (Exception ex)
            {
                App.Logger.WriteLine(LOG_IDENT, "Could not work out the game for this launch");
                App.Logger.WriteException(LOG_IDENT, ex);
                return null;
            }
        }

        public static Settings Overlay(Settings settings, GameLook look)
        {
            var copy = JsonSerializer.Deserialize<Settings>(JsonSerializer.Serialize(settings))!;
            look.ApplyTo(copy);
            return copy;
        }

        public static string Describe(GameLook look)
        {
            var parts = new List<string>
            {
                look.PerformancePreset == PerformancePreset.None ? "Stock graphics" : look.PerformancePreset.ToString()
            };

            parts.Add(String.IsNullOrEmpty(look.WorldSky) ? "Default sky" : look.WorldSky!);
            parts.Add(look.WorldRealTextures ? "Realistic dark" : look.WorldDarkTextures ? "Dark textures" : "Default textures");

            if (look.WorldGloss > 0)
                parts.Add("Gloss");

            if (!String.IsNullOrEmpty(look.WorldSkyEffect))
                parts.Add("Animated sky");

            return String.Join("  •  ", parts);
        }

        private class LookFile
        {
            public string Spawntrap { get; set; } = "look";
            public int Version { get; set; } = 1;
            public string? Name { get; set; }
            public GameLook Look { get; set; } = new();
        }

        public static bool ExportLook(GameLook look, string name)
        {
            string safe = String.Concat(name.Split(Path.GetInvalidFileNameChars())).Trim();

            using var dialog = new System.Windows.Forms.SaveFileDialog
            {
                Filter = "Spawntrap look|*.spawnlook|JSON|*.json",
                FileName = $"{(String.IsNullOrEmpty(safe) ? "Look" : safe)}.spawnlook",
                Title = "Export settings"
            };

            if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK)
                return false;

            var file = new LookFile { Name = name, Look = look };
            File.WriteAllText(dialog.FileName, JsonSerializer.Serialize(file, new JsonSerializerOptions { WriteIndented = true }));
            App.Logger.WriteLine(LOG_IDENT, $"Exported '{name}' to {dialog.FileName}");
            return true;
        }

        public static GameLook? ImportLook()
        {
            using var dialog = new System.Windows.Forms.OpenFileDialog
            {
                Filter = "Spawntrap look|*.spawnlook;*.json",
                Title = "Import settings"
            };

            if (dialog.ShowDialog() != System.Windows.Forms.DialogResult.OK)
                return null;

            try
            {
                var file = JsonSerializer.Deserialize<LookFile>(File.ReadAllText(dialog.FileName));

                if (file?.Spawntrap != "look" || file.Look is null)
                    throw new InvalidDataException("That isn't a Spawntrap settings file.");

                return file.Look;
            }
            catch (Exception ex)
            {
                App.Logger.WriteException(LOG_IDENT, ex);
                Frontend.ShowMessageBox($"Couldn't import that file.\n\n{ex.Message}", System.Windows.MessageBoxImage.Error);
                return null;
            }
        }

        private class PlaceUniverseResponse
        {
            [JsonPropertyName("universeId")]
            public long UniverseId { get; set; }
        }
    }
}
