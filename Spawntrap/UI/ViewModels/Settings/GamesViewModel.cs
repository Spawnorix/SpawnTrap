using System.Collections.ObjectModel;
using System.Windows;
using System.Windows.Input;

using CommunityToolkit.Mvvm.Input;

using Spawntrap.Integrations;

namespace Spawntrap.UI.ViewModels.Settings
{
    public class GameIconItem : NotifyPropertyChangedViewModel
    {
        public long UniverseId { get; init; }
        public string Name { get; set; } = "";
        public string? IconUrl { get; set; }
        public Visibility NoIconVisibility => String.IsNullOrEmpty(IconUrl) ? Visibility.Visible : Visibility.Collapsed;

        public void SetIcon(string? url)
        {
            IconUrl = url;
            OnPropertyChanged(nameof(IconUrl));
            OnPropertyChanged(nameof(NoIconVisibility));
        }
    }

    public class GameCard : GameIconItem
    {
        public GameProfile Profile { get; init; } = null!;
        public string Summary => Profile.Paused ? "Paused: uses your normal settings" : GameProfiles.Describe(Profile.Look);

        public bool Active
        {
            get => !Profile.Paused;
            set
            {
                if (Profile.Paused != value)
                    return;

                Profile.Paused = !value;
                GameProfiles.Save();
                OnPropertyChanged(nameof(Active));
                OnPropertyChanged(nameof(Summary));
            }
        }

        public ICommand EditCommand { get; init; } = null!;
        public ICommand RemoveCommand { get; init; } = null!;
    }

    public class RecentGameRow : GameIconItem
    {
        public string Detail { get; init; } = "";
        public ICommand AddCommand { get; init; } = null!;
    }

    public record PresetChoice(PerformancePreset Value, string Label);

    public class GameEditorViewModel : NotifyPropertyChangedViewModel
    {
        private readonly GameCard _card;

        private Models.Persistable.Settings _working;

        public string Name => _card.Name;
        public string? IconUrl => _card.IconUrl;
        public Visibility NoIconVisibility => _card.NoIconVisibility;

        public WorldViewModel World { get; private set; }

        public List<PresetChoice> Presets { get; } = new()
        {
            new(PerformancePreset.None, "Off (stock)"),
            new(PerformancePreset.Potato, "Potato (max FPS)"),
            new(PerformancePreset.Balanced, "Balanced"),
            new(PerformancePreset.Max, "Max (best looks)"),
        };

        public PresetChoice SelectedPreset
        {
            get => Presets.FirstOrDefault(x => x.Value == _working.PerformancePreset) ?? Presets[0];
            set => _working.PerformancePreset = value?.Value ?? PerformancePreset.None;
        }

        public ICommand CopyNormalCommand => new RelayCommand(CopyNormal);
        public ICommand ExportCommand => new RelayCommand(() => GameProfiles.ExportLook(GameLook.From(_working), _card.Name));
        public ICommand ImportCommand => new RelayCommand(Import);

        private void Import()
        {
            if (GameProfiles.ImportLook() is GameLook look)
                Load(look);
        }

        private void Load(GameLook look)
        {
            _working = GameProfiles.Overlay(App.Settings.Prop, look);
            World = new WorldViewModel(_working);
            OnPropertyChanged(nameof(World));
            OnPropertyChanged(nameof(SelectedPreset));
        }

        public GameEditorViewModel(GameCard card)
        {
            _card = card;
            _working = GameProfiles.Overlay(App.Settings.Prop, card.Profile.Look);
            World = new WorldViewModel(_working);
        }

        private void CopyNormal() => Load(GameLook.From(App.Settings.Prop));

        public void RefreshIcon()
        {
            OnPropertyChanged(nameof(Name));
            OnPropertyChanged(nameof(IconUrl));
            OnPropertyChanged(nameof(NoIconVisibility));
        }

        public void Commit()
        {
            _card.Profile.Look = GameLook.From(_working);
            GameProfiles.Save();
        }
    }

    public class GamesViewModel : NotifyPropertyChangedViewModel
    {
        public ObservableCollection<GameCard> MyGames { get; } = new();
        public ObservableCollection<RecentGameRow> Recent { get; } = new();

        public Visibility MyGamesEmptyVisibility => MyGames.Any() ? Visibility.Collapsed : Visibility.Visible;
        public Visibility RecentEmptyVisibility => Recent.Any() ? Visibility.Collapsed : Visibility.Visible;

        public GameEditorViewModel? Editor { get; private set; }
        public Visibility ListVisibility => Editor is null ? Visibility.Visible : Visibility.Collapsed;
        public Visibility EditorVisibility => Editor is null ? Visibility.Collapsed : Visibility.Visible;

        public ICommand DoneCommand => new RelayCommand(CloseEditor);

        public ICommand ExportNormalCommand => new RelayCommand(() => GameProfiles.ExportLook(GameLook.From(App.Settings.Prop), "Normal settings"));
        public ICommand ImportNormalCommand => new RelayCommand(ImportNormal);

        private void ImportNormal()
        {
            if (GameProfiles.ImportLook() is not GameLook look)
                return;

            look.ApplyTo(App.Settings.Prop);
            PerformancePresets.Apply(look.PerformancePreset);

            Frontend.ShowMessageBox("Imported into your normal settings. Hit Save to keep it.", MessageBoxImage.Information);
        }

        private SessionStats _stats = new();

        public GamesViewModel()
        {
            GameProfiles.Reload();
            Refresh();
        }

        private string NameOf(long universeId) =>
            _stats.GameNames.TryGetValue(universeId, out var n) ? n : $"Game {universeId}";

        private void Refresh()
        {
            _stats = StatsRecorder.Load();

            MyGames.Clear();
            foreach (var profile in GameProfiles.Games.OrderBy(x => x.Name, StringComparer.OrdinalIgnoreCase))
            {
                GameCard card = null!;
                card = new GameCard
                {
                    UniverseId = profile.UniverseId,
                    Profile = profile,
                    Name = profile.Name,
                    EditCommand = new RelayCommand(() => OpenEditor(card)),
                    RemoveCommand = new RelayCommand(() => RemoveGame(card))
                };

                MyGames.Add(card);
            }

            Recent.Clear();
            var recent = _stats.Sessions
                .GroupBy(x => x.UniverseId)
                .Where(g => g.Key != 0 && GameProfiles.Find(g.Key) is null)
                .Select(g => new
                {
                    Id = g.Key,
                    Last = g.Max(x => x.Joined),
                    Time = TimeSpan.FromTicks(g.Sum(x => x.Duration.Ticks)),
                    Places = g.Select(x => x.PlaceId).Distinct().ToList()
                })
                .OrderByDescending(x => x.Last)
                .Take(15);

            foreach (var game in recent)
            {
                long id = game.Id;
                var places = game.Places;

                Recent.Add(new RecentGameRow
                {
                    UniverseId = id,
                    Name = NameOf(id),
                    Detail = $"{SpawnFormat.When(game.Last)}  •  {SpawnFormat.Duration(game.Time)} played",
                    AddCommand = new RelayCommand(() => AddGame(id, places))
                });
            }

            OnPropertyChanged(nameof(MyGamesEmptyVisibility));
            OnPropertyChanged(nameof(RecentEmptyVisibility));

            _ = LoadIconsAsync();
        }

        private void AddGame(long universeId, List<long> placeIds)
        {
            GameProfiles.Add(universeId, NameOf(universeId), placeIds);
            Refresh();

            if (MyGames.FirstOrDefault(x => x.UniverseId == universeId) is GameCard card)
                OpenEditor(card);
        }

        private void RemoveGame(GameCard card)
        {
            var result = Frontend.ShowMessageBox($"Remove {card.Name} from Games? It will use your normal settings again.", MessageBoxImage.Question, MessageBoxButton.YesNo);

            if (result != MessageBoxResult.Yes)
                return;

            GameProfiles.Remove(card.Profile);
            Refresh();
        }

        private void OpenEditor(GameCard card)
        {
            Editor = new GameEditorViewModel(card);
            OnEditorChanged();
        }

        private void CloseEditor()
        {
            if (Editor is null)
                return;

            Editor.Commit();
            Editor = null;
            OnEditorChanged();
            Refresh();
        }

        public void SaveOpenEditor() => Editor?.Commit();

        private void OnEditorChanged()
        {
            OnPropertyChanged(nameof(Editor));
            OnPropertyChanged(nameof(ListVisibility));
            OnPropertyChanged(nameof(EditorVisibility));
        }

        private static readonly Dictionary<long, (string? name, string? icon)> _details = new();

        private async Task LoadIconsAsync()
        {
            var items = MyGames.Cast<GameIconItem>().Concat(Recent).ToList();

            var missing = items.Select(x => x.UniverseId).Distinct().Where(x => !_details.ContainsKey(x)).ToList();

            if (missing.Any())
            {
                try
                {
                    var games = await Http.GetJson<ApiArrayResponse<GameDetailResponse>>($"https://games.roblox.com/v1/games?universeIds={String.Join(",", missing)}");
                    var icons = await Http.GetJson<ApiArrayResponse<ThumbnailResponse>>($"https://thumbnails.roblox.com/v1/games/icons?universeIds={String.Join(",", missing)}&returnPolicy=PlaceHolder&size=128x128&format=Png&isCircular=false");

                    foreach (long id in missing)
                    {
                        _details[id] = (
                            games.Data.FirstOrDefault(x => x.Id == id)?.Name,
                            icons.Data.FirstOrDefault(x => x.TargetId == id && x.State == "Completed")?.ImageUrl);
                    }
                }
                catch (Exception ex)
                {
                    App.Logger.WriteException("GamesViewModel::LoadIcons", ex);
                }
            }

            bool renamed = false;

            foreach (var item in items)
            {
                if (!_details.TryGetValue(item.UniverseId, out var info))
                    continue;

                item.SetIcon(info.icon);

                if (!String.IsNullOrEmpty(info.name) && item.Name.StartsWith("Game ") && item.Name != info.name)
                {
                    item.Name = info.name!;
                    item.OnPropertyChanged(nameof(GameIconItem.Name));

                    if (item is GameCard card)
                    {
                        card.Profile.Name = info.name!;
                        renamed = true;
                    }
                }
            }

            if (renamed)
                GameProfiles.Save();

            Editor?.RefreshIcon();
        }
    }
}
