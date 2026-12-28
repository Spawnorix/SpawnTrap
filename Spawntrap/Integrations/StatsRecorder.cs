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

            try
            {
                Save(record, name);
            }
            catch (Exception ex)
            {
                App.Logger.WriteLine(LOG_IDENT, "Couldn't record this session");
                App.Logger.WriteException(LOG_IDENT, ex);
            }

            if (name is null)
                _ = ResolveNameAsync(activity.UniverseId);
        }

        private static void Save(SessionRecord record, string? gameName)
        {
            lock (_fileLock)
            {
                using var ipl = new InterProcessLock("Stats", TimeSpan.FromSeconds(5));

                var stats = LoadForUpdate();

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
                    var stats = LoadForUpdate();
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

        private static string BackupLocation => FileLocation + ".bak";

        public static SessionStats Load()
        {
            try
            {
                return Read(FileLocation) ?? Read(BackupLocation) ?? new();
            }
            catch (Exception ex)
            {
                App.Logger.WriteException(LOG_IDENT, ex);
                return new();
            }
        }

        private static SessionStats LoadForUpdate()
        {
            if (Read(FileLocation) is SessionStats stats)
                return stats;

            if (File.Exists(FileLocation))
                File.Move(FileLocation, FileLocation + ".damaged", true);

            if (Read(BackupLocation) is SessionStats backup)
            {
                App.Logger.WriteLine(LOG_IDENT, "Restored stats from the backup");
                return backup;
            }

            return new();
        }

        private static SessionStats? Read(string path)
        {
            if (!File.Exists(path))
                return null;

            try
            {
                return JsonSerializer.Deserialize<SessionStats>(File.ReadAllText(path));
            }
            catch (JsonException ex)
            {
                App.Logger.WriteLine(LOG_IDENT, $"{Path.GetFileName(path)} is damaged: {ex.Message}");
                return null;
            }
        }

        private static void Write(SessionStats stats)
        {
            try
            {
                string temp = FileLocation + ".tmp";

                using (var stream = new FileStream(temp, FileMode.Create, FileAccess.Write, FileShare.None))
                {
                    JsonSerializer.Serialize(stream, stats, new JsonSerializerOptions { WriteIndented = true });
                    stream.Flush(true);
                }

                if (File.Exists(FileLocation))
                    File.Replace(temp, FileLocation, BackupLocation);
                else
                    File.Move(temp, FileLocation);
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

                try { File.Delete(BackupLocation); }
                catch (Exception ex) { App.Logger.WriteException(LOG_IDENT, ex); }
            }
        }
    }
}
