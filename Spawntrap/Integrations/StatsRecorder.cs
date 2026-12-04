namespace Spawntrap.Integrations
{
    public class StatsRecorder
    {
        private const string LOG_IDENT = "StatsRecorder";

        private static readonly object _fileLock = new();

        private readonly ActivityWatcher _activityWatcher;

        private bool _recordedCurrent = false;

        public StatsRecorder(ActivityWatcher activityWatcher)
        {
            _activityWatcher = activityWatcher;

            _activityWatcher.OnGameJoin += (_, _) => _recordedCurrent = false;
            _activityWatcher.OnGameLeave += (_, _) =>
            {
                if (_activityWatcher.History.FirstOrDefault() is ActivityData activity)
                    Record(activity, activity.TimeLeft ?? DateTime.Now);
            };
        }

        public void FlushOnExit()
        {
            if (_activityWatcher.InGame && !_recordedCurrent && _activityWatcher.Data.PlaceId != 0)
                Record(_activityWatcher.Data, DateTime.Now);
        }

        private void Record(ActivityData activity, DateTime left)
        {
            if (activity.UniverseId == 0 || activity.TimeJoined == default)
                return;

            _recordedCurrent = true;

            var record = new SessionRecord
            {
                UniverseId = activity.UniverseId,
                PlaceId = activity.PlaceId,
                Joined = activity.TimeJoined,
                Left = left,
                ServerType = activity.ServerType
            };

            if (activity.MachineAddressValid && GlobalCache.ServerLocation.TryGetValue(activity.MachineAddress, out string? location))
                record.Location = location;

            string? name = activity.UniverseDetails?.Data?.Name;

            Save(record, name);

            if (name is null)
                _ = ResolveNameAsync(activity.UniverseId);
        }

        private static void Save(SessionRecord record, string? gameName)
        {
            lock (_fileLock)
            {
                using var ipl = new InterProcessLock("Stats", TimeSpan.FromSeconds(5));

                var stats = Load();

                stats.Sessions.Add(record);

                if (!String.IsNullOrEmpty(gameName))
                    stats.GameNames[record.UniverseId] = gameName;

                Write(stats);
            }

            App.Logger.WriteLine(LOG_IDENT, $"Recorded {record.UniverseId} ({record.Duration:hh\\:mm\\:ss})");
        }

        private static async Task ResolveNameAsync(long universeId)
        {
            try
            {
                await UniverseDetails.FetchSingle(universeId);
                string? name = UniverseDetails.LoadFromCache(universeId)?.Data?.Name;

                if (String.IsNullOrEmpty(name))
                    return;

                lock (_fileLock)
                {
                    using var ipl = new InterProcessLock("Stats", TimeSpan.FromSeconds(5));
                    var stats = Load();
                    stats.GameNames[universeId] = name;
                    Write(stats);
                }
            }
            catch (Exception ex)
            {
                App.Logger.WriteException(LOG_IDENT, ex);
            }
        }

        public static string FileLocation => Path.Combine(Paths.Base, "Stats.json");

        public static SessionStats Load()
        {
            try
            {
                if (File.Exists(FileLocation))
                    return JsonSerializer.Deserialize<SessionStats>(File.ReadAllText(FileLocation)) ?? new();
            }
            catch (Exception ex)
            {
                App.Logger.WriteLine(LOG_IDENT, "Stats.json was unreadable, starting fresh");
                App.Logger.WriteException(LOG_IDENT, ex);
            }

            return new();
        }

        private static void Write(SessionStats stats)
        {
            try
            {
                File.WriteAllText(FileLocation, JsonSerializer.Serialize(stats, new JsonSerializerOptions { WriteIndented = true }));
            }
            catch (Exception ex)
            {
                App.Logger.WriteException(LOG_IDENT, ex);
            }
        }

        public static void Clear()
        {
            lock (_fileLock)
            {
                using var ipl = new InterProcessLock("Stats", TimeSpan.FromSeconds(5));
                Write(new SessionStats());
            }
        }
    }
}
