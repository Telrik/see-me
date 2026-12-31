using System.Text.Json;

namespace SeeMe;

internal sealed class Preferences
{
    public bool AutoMedia { get; set; } = true;
    public bool StartCamera { get; set; }
    public bool EventPhotos { get; set; }
    public bool CornerClick { get; set; }
    public bool MinimizeShortcut { get; set; }
    public bool MuteOnLidClose { get; set; } = true;

    public static Preferences Load(string path)
    {
        try { return JsonSerializer.Deserialize<Preferences>(File.ReadAllText(path)) ?? new(); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException) { return new(); }
    }

    public void Save(string path)
    {
        string temp = path + ".tmp";
        try
        {
            File.WriteAllText(temp, JsonSerializer.Serialize(this));
            File.Move(temp, path, true);
        }
        finally { File.Delete(temp); }
    }
}
