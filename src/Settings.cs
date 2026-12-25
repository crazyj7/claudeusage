using System.IO;
using System.Text.Json;

namespace ClaudeUsage;

/// <summary>exe 옆 settings.json에 저장되는 위젯 설정.</summary>
public class Settings
{
    public double? Left { get; set; }
    public double? Top { get; set; }
    public bool ShowRemaining { get; set; }
    public int RefreshMinutes { get; set; } = 5;
    public double Opacity { get; set; } = 1.0;
    public string? ClaudePath { get; set; }

    private static readonly string FilePath = Path.Combine(AppContext.BaseDirectory, "settings.json");
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public static Settings Load()
    {
        Settings s;
        try { s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new(); }
        catch (Exception e) when (e is IOException or JsonException or UnauthorizedAccessException) { s = new(); }
        s.RefreshMinutes = Math.Clamp(s.RefreshMinutes, 1, 120);
        s.Opacity = Math.Clamp(s.Opacity, 0.3, 1);
        return s;
    }

    public void Save()
    {
        try { File.WriteAllText(FilePath, JsonSerializer.Serialize(this, Options)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { /* 저장 실패해도 위젯은 계속 동작 */ }
    }
}
