namespace Spawntrap.Integrations
{
    public static class FpsCap
    {
        private const string LOG_IDENT = "FpsCap";

        private static readonly Regex Entry = new(@"(<int name=""FramerateCap"">)-?\d+(</int>)", RegexOptions.CultureInvariant);

        public static void Apply() => Apply(Path.Combine(Paths.LocalAppData, "Roblox"), App.Settings.Prop.FpsCap);

        internal static void Apply(string folder, int fps)
        {
            if (fps <= 0 || !Directory.Exists(folder))
                return;

            foreach (string file in Directory.GetFiles(folder, "GlobalBasicSettings_*.xml"))
            {
                if (!Regex.IsMatch(Path.GetFileName(file), @"^GlobalBasicSettings_\d+\.xml$"))
                    continue;

                string temp = file + ".spawntrap.tmp";

                try
                {
                    string text = File.ReadAllText(file, Encoding.Latin1);

                    if (!Entry.IsMatch(text))
                    {
                        App.Logger.WriteLine(LOG_IDENT, $"{Path.GetFileName(file)} has no FPS cap entry, left alone");
                        continue;
                    }

                    string changed = Entry.Replace(text, m => m.Groups[1].Value + fps + m.Groups[2].Value);

                    if (changed == text)
                        continue;

                    File.WriteAllText(temp, changed, Encoding.Latin1);
                    File.Move(temp, file, true);
                    App.Logger.WriteLine(LOG_IDENT, $"Set the FPS cap to {fps} in {Path.GetFileName(file)}");
                }
                catch (Exception ex)
                {
                    App.Logger.WriteLine(LOG_IDENT, $"Couldn't set the FPS cap in {Path.GetFileName(file)}");
                    App.Logger.WriteException(LOG_IDENT, ex);

                    try { File.Delete(temp); } catch { }
                }
            }
        }
    }
}
