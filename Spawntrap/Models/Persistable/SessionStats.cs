namespace Spawntrap.Models.Persistable
{
    public class SessionStats
    {
        public List<SessionRecord> Sessions { get; set; } = new();

        public Dictionary<long, string> GameNames { get; set; } = new();
    }

    public class SessionRecord
    {
        public long UniverseId { get; set; }

        public long PlaceId { get; set; }

        public DateTime Joined { get; set; }

        public DateTime Left { get; set; }

        public ServerType ServerType { get; set; }

        public string? Location { get; set; }

        [JsonIgnore]
        public TimeSpan Duration => Left > Joined ? Left - Joined : TimeSpan.Zero;
    }
}
