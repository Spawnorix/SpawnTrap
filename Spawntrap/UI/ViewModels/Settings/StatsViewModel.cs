using System.Windows;
using System.Windows.Input;

using CommunityToolkit.Mvvm.Input;

using Spawntrap.Integrations;

namespace Spawntrap.UI.ViewModels.Settings
{
    public static class SpawnFormat
    {
        public static string Duration(TimeSpan t)
        {
            if (t.TotalHours >= 1)
                return $"{(int)t.TotalHours}h {t.Minutes}m";

            if (t.TotalMinutes >= 1)
                return $"{(int)t.TotalMinutes}m";

            return $"{t.Seconds}s";
        }

        public static string When(DateTime d)
        {
            var days = (DateTime.Now.Date - d.Date).Days;

            return days switch
            {
                0 => $"Today {d:t}",
                1 => $"Yesterday {d:t}",
                < 7 => $"{d:dddd} {d:t}",
                _ => d.ToString("d MMM yyyy")
            };
        }
    }

    public class GameStatRow
    {
        public string Name { get; init; } = "";
        public string Playtime { get; init; } = "";
        public string Detail { get; init; } = "";
        public double Percent { get; init; }
        public long PlaceId { get; init; }
    }

    public class SessionRow
    {
        public string Name { get; init; } = "";
        public string When { get; init; } = "";
        public string Duration { get; init; } = "";
        public string Detail { get; init; } = "";
    }

    public class StatsSummary
    {
        public SessionStats Raw { get; }

        public string TotalPlaytime { get; }
        public string WeekPlaytime { get; }
        public int SessionCount { get; }
        public int GameCount { get; }

        public List<GameStatRow> TopGames { get; }
        public List<SessionRow> Recent { get; }

        public bool IsEmpty => SessionCount == 0;

        public StatsSummary(int topCount = 8, int recentCount = 30)
        {
            Raw = StatsRecorder.Load();
            var sessions = Raw.Sessions;

            string NameOf(long universeId) => Raw.GameNames.TryGetValue(universeId, out var n) ? n : $"Game {universeId}";

            TotalPlaytime = SpawnFormat.Duration(TimeSpan.FromTicks(sessions.Sum(x => x.Duration.Ticks)));
            WeekPlaytime = SpawnFormat.Duration(TimeSpan.FromTicks(sessions.Where(x => x.Joined >= DateTime.Now.AddDays(-7)).Sum(x => x.Duration.Ticks)));
            SessionCount = sessions.Count;
            GameCount = sessions.Select(x => x.UniverseId).Distinct().Count();

            var grouped = sessions
                .GroupBy(x => x.UniverseId)
                .Select(g => new { Id = g.Key, Time = TimeSpan.FromTicks(g.Sum(x => x.Duration.Ticks)), Count = g.Count(), Place = g.Last().PlaceId })
                .OrderByDescending(x => x.Time)
                .Take(topCount)
                .ToList();

            double max = grouped.Any() ? Math.Max(1, grouped.Max(x => x.Time.TotalSeconds)) : 1;

            TopGames = grouped.Select(x => new GameStatRow
            {
                Name = NameOf(x.Id),
                Playtime = SpawnFormat.Duration(x.Time),
                Detail = x.Count == 1 ? "1 session" : $"{x.Count} sessions",
                Percent = x.Time.TotalSeconds / max * 100,
                PlaceId = x.Place
            }).ToList();

            Recent = sessions
                .OrderByDescending(x => x.Joined)
                .Take(recentCount)
                .Select(x => new SessionRow
                {
                    Name = NameOf(x.UniverseId),
                    When = SpawnFormat.When(x.Joined),
                    Duration = SpawnFormat.Duration(x.Duration),
                    Detail = String.Join("  •  ", new[] { x.ServerType != ServerType.Public ? x.ServerType.ToString() : null, x.Location }.Where(s => !String.IsNullOrEmpty(s)))
                })
                .ToList();
        }
    }

    public class StatsViewModel : NotifyPropertyChangedViewModel
    {
        public StatsSummary Summary { get; private set; } = new();

        public Visibility EmptyVisibility => Summary.IsEmpty ? Visibility.Visible : Visibility.Collapsed;
        public Visibility DataVisibility => Summary.IsEmpty ? Visibility.Collapsed : Visibility.Visible;

        public bool RecordEnabled
        {
            get => App.Settings.Prop.RecordSessionStats;
            set => App.Settings.Prop.RecordSessionStats = value;
        }

        public bool ActivityTrackingOff => !App.Settings.Prop.EnableActivityTracking;
        public Visibility TrackingWarningVisibility => ActivityTrackingOff ? Visibility.Visible : Visibility.Collapsed;

        public ICommand RefreshCommand => new RelayCommand(Refresh);
        public ICommand ClearCommand => new RelayCommand(ClearStats);

        private void Refresh()
        {
            Summary = new();
            OnPropertyChanged(nameof(Summary));
            OnPropertyChanged(nameof(EmptyVisibility));
            OnPropertyChanged(nameof(DataVisibility));
        }

        private void ClearStats()
        {
            var result = Frontend.ShowMessageBox("Delete all recorded sessions? This can't be undone.", MessageBoxImage.Warning, MessageBoxButton.YesNo);

            if (result != MessageBoxResult.Yes)
                return;

            StatsRecorder.Clear();
            Refresh();
        }
    }
}
