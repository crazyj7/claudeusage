using System.Text.Json;
using ClaudeUsage;

var failed = 0;
void Check(string name, object? actual, object? expected)
{
    var ok = Equals(actual, expected);
    if (!ok) failed++;
    Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {name}{(ok ? "" : $" (actual {actual}, expected {expected})")}");
}
DateTimeOffset Kst(int y, int mo, int d, int h, int mi = 0) => new(y, mo, d, h, mi, 0, TimeSpan.FromHours(9));

var now = Kst(2026, 12, 24, 22);
var r = Usage.ParseText("""
    You are currently using your subscription to power your Claude Code usage

    Current session: 1% used · resets Dec 25, 3am (Asia/Seoul)
    Current week (all models): 41.5% used · resets Dec 25, 3:59pm (Asia/Seoul)
    Current week (Sonnet only): 0% used

    Last 24h · 712 requests · 4 sessions
      84%  Start fresh when you switch tasks
    """, now);
Check("한도 3개만 추출", r.Count, 3);
Check("세션", r[0], new Limit("5시간", 1, Kst(2026, 12, 25, 3)));
Check("주간(소수, 분)", r[1], new Limit("주간", 41.5, Kst(2026, 12, 25, 15, 59)));
Check("모델별, 초기화 없음", r[2], new Limit("Sonnet", 0, null));

DateTimeOffset? Reset(string s, DateTimeOffset at) => Usage.ParseText($"Current session: 5% used · resets {s}", at)[0].ResetsAt;
Check("연말 넘김", Reset("Jan 2, 4pm (Asia/Seoul)", Kst(2026, 12, 30, 1)), Kst(2027, 1, 2, 16));
Check("연초에 지난 시각", Reset("Dec 31, 11pm (Asia/Seoul)", Kst(2027, 1, 1, 0)), Kst(2026, 12, 31, 23));
Check("시각만, 오늘", Reset("11pm (Asia/Seoul)", now), Kst(2026, 12, 24, 23));
Check("시각만, 내일", Reset("3am (Asia/Seoul)", now), Kst(2026, 12, 25, 3));
Check("다른 시간대", Reset("Dec 24, 6pm (UTC)", now), Kst(2026, 12, 25, 3));
Check("CRLF", Usage.ParseText("Current session: 5% used\r\nCurrent week (all models): 6% used\r\n", now).Count, 2);

string Error(string json) { try { Usage.ParseJson(json, now); return ""; } catch (Exception e) { return e.Message; } }
Check("한도 없는 응답은 오류", Error(JsonSerializer.Serialize(new { result = "Not logged in" })), "사용량 정보가 없습니다: Not logged in");
Check("JSON 아닌 출력은 오류", Error("boom"), "claude 출력을 읽지 못했습니다: boom");

if (args.Contains("--live"))
    foreach (var l in await Usage.FetchAsync(null)) Console.WriteLine($"LIVE {l}");
return failed;
