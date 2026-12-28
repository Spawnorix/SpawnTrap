using System.Reflection;

namespace Spawntrap.Utility
{
    internal static class Preload
    {
        public static void Start() => Task.Run(() =>
        {
            var seen = new HashSet<string>();
            var pending = new Queue<Assembly>();
            pending.Enqueue(Assembly.GetExecutingAssembly());

            while (pending.Count > 0)
            {
                foreach (var name in pending.Dequeue().GetReferencedAssemblies())
                {
                    if (!seen.Add(name.FullName))
                        continue;

                    try
                    {
                        var loaded = Assembly.Load(name);
                        if (String.IsNullOrEmpty(loaded.Location))
                            pending.Enqueue(loaded);
                    }
                    catch (Exception ex)
                    {
                        App.Logger.WriteLine("Preload", $"Couldn't load {name.Name}: {ex.Message}");
                    }
                }
            }
        });
    }
}
