using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace ClaudeUsage;

public record Limit(string Label, double Used, DateTimeOffset? ResetsAt);

/// <summary>공식 Claude Code CLI의 /usage 결과를 읽는다. 모델 호출이 없어 토큰을 쓰지 않는다.</summary>
public static partial class Usage
{
    [GeneratedRegex(@"^Current (?<name>[^:\r\n]+): (?<used>\d+(?:\.\d+)?)% used(?:[^\r\n]*?resets (?<when>[^(\r\n]+?)(?: \((?<tz>[^)\r\n]+)\))?)?\s*$",
        RegexOptions.Multiline)]
    private static partial Regex LimitLine();

    public static async Task<List<Limit>> FetchAsync(string? claudePath)
    {
        var exe = FindClaude(claudePath) ?? throw new Exception("claude.exe를 찾지 못했습니다. Claude Code CLI를 설치해 주세요.");
        var psi = new ProcessStartInfo(exe)
        {
            UseShellExecute = false,
            CreateNoWindow = true,
            RedirectStandardInput = true,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            WorkingDirectory = Path.GetTempPath(),
        };
        // 사용자 설정(훅, 플러그인)과 MCP를 건너뛰고 세션 기록도 남기지 않는다.
        foreach (var a in new[] { "-p", "/usage", "--output-format", "json", "--no-session-persistence",
                                  "--setting-sources", "", "--strict-mcp-config" })
            psi.ArgumentList.Add(a);

        using var p = Process.Start(psi) ?? throw new Exception("claude 실행에 실패했습니다.");
        p.StandardInput.Close();
        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        try
        {
            var stdout = p.StandardOutput.ReadToEndAsync(cts.Token);
            var stderr = p.StandardError.ReadToEndAsync(cts.Token);
            await p.WaitForExitAsync(cts.Token);
            var json = await stdout;
            if (string.IsNullOrWhiteSpace(json)) throw new Exception(FirstLine(await stderr));
            return ParseJson(json, DateTimeOffset.Now);
        }
        catch (OperationCanceledException)
        {
            try { p.Kill(true); } catch { /* 이미 종료됨 */ }
            throw new Exception("응답 시간이 초과되었습니다.");
        }
    }

    public static List<Limit> ParseJson(string json, DateTimeOffset now)
    {
        string text;
        try
        {
            using var doc = JsonDocument.Parse(json);
            text = doc.RootElement.GetProperty("result").GetString() ?? "";
        }
        catch (Exception e) when (e is JsonException or KeyNotFoundException or InvalidOperationException)
        {
            throw new Exception("claude 출력을 읽지 못했습니다: " + FirstLine(json));
        }
        var limits = ParseText(text, now);
        return limits.Count > 0 ? limits : throw new Exception("사용량 정보가 없습니다: " + FirstLine(text));
    }

    public static List<Limit> ParseText(string text, DateTimeOffset now) =>
        LimitLine().Matches(text).Select(m => new Limit(
            ShortName(m.Groups["name"].Value),
            double.Parse(m.Groups["used"].Value, CultureInfo.InvariantCulture),
            ParseReset(m.Groups["when"].Value, m.Groups["tz"].Value, now))).ToList();

    private static string ShortName(string name)
    {
        if (name == "session") return "5시간";
        if (name == "week (all models)") return "주간";
        var m = Regex.Match(name, @"\((.+?)(?: only)?\)");
        return m.Success ? m.Groups[1].Value : name;
    }

    private static DateTimeOffset? ParseReset(string when, string tzId, DateTimeOffset now)
    {
        if (when == "") return null;
        var tz = TimeZoneInfo.Local;
        if (tzId != "" && TimeZoneInfo.TryFindSystemTimeZoneById(tzId, out var found)) tz = found;
        var local = TimeZoneInfo.ConvertTime(now, tz).DateTime;
        var inv = CultureInfo.InvariantCulture;
        const DateTimeStyles ws = DateTimeStyles.AllowWhiteSpaces;

        // 날짜에 연도가 없으므로 현재와 가장 가까운 연도를 고른다(연말 대응).
        DateTime? best = null;
        foreach (var year in new[] { local.Year - 1, local.Year, local.Year + 1 })
            if (DateTime.TryParseExact($"{year} {when}",
                    ["yyyy MMM d, htt", "yyyy MMM d, h:mmtt", "yyyy MMM d"], inv, ws, out var d)
                && (best is null || (d - local).Duration() < (best.Value - local).Duration()))
                best = d;

        if (best is null && DateTime.TryParseExact(when, ["htt", "h:mmtt"], inv, ws, out var t))
        {
            best = local.Date + t.TimeOfDay;
            if (best <= local) best = best.Value.AddDays(1);
        }
        return best is { } b ? new DateTimeOffset(b, tz.GetUtcOffset(b)) : null;
    }

    private static string? FindClaude(string? configured)
    {
        var home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile);
        var roaming = Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData);
        var candidates = new List<string?>
        {
            configured,
            Path.Combine(home, @".local\bin\claude.exe"),
            Path.Combine(roaming, @"npm\node_modules\@anthropic-ai\claude-code\bin\claude.exe"),
        };
        foreach (var dir in (Environment.GetEnvironmentVariable("PATH") ?? "").Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            candidates.Add(Path.Combine(dir.Trim('"'), "claude.exe"));
            candidates.Add(Path.Combine(dir.Trim('"'), @"node_modules\@anthropic-ai\claude-code\bin\claude.exe"));
        }
        return candidates.FirstOrDefault(c => !string.IsNullOrEmpty(c) && File.Exists(c));
    }

    private static string FirstLine(string s)
    {
        var line = s.Trim().Split('\n')[0].Trim();
        if (line == "") return "알 수 없는 오류";
        return line.Length > 160 ? line[..160] + "…" : line;
    }
}
