namespace SnookerHouse.Core;

/// <summary>A small text file of what went wrong, for the developer. It never holds customers, money or PINs.</summary>
public class ErrorLog(string path)
{
    const int MaxSize = 200_000;
    readonly Lock gate = new();

    public string Path => path;

    public void Add(string where, string what)
    {
        lock (gate)
        {
            try
            {
                // When full, keep the newer half.
                if (File.Exists(path) && new FileInfo(path).Length > MaxSize && File.ReadAllText(path) is var old) File.WriteAllText(path, old[(old.Length / 2)..]);
                File.AppendAllText(path, $"{Mark}{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {where}\n{what.Trim()}\n");
            }
            catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } // logging must never break the app
        }
    }

    public void Add(string where, Exception e) => Add(where, e.ToString());

    const string Mark = "### ";

    /// <summary>Newest first.</summary>
    public List<string> Read()
    {
        lock (gate) return File.Exists(path) ? File.ReadAllText(path).Split(Mark, StringSplitOptions.RemoveEmptyEntries).Reverse().Select(e => e.Trim()).ToList() : [];
    }

    public void Clear() { lock (gate) File.Delete(path); }
}
