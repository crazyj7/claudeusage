using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;

namespace ClaudeUsage;

public static class Program
{
    [STAThread]
    public static void Main()
    {
        using var mutex = new Mutex(true, @"Local\ClaudeUsageWidget", out var first);
        if (!first) return;
        new Application().Run(new Widget());
    }
}

public class Widget : Window
{
    private const double BarWidth = 84;
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string RunName = "ClaudeUsageWidget";

    private static readonly Brush TextBrush = Hex("#ECEAE4");
    private static readonly Brush MutedBrush = Hex("#A09D95");
    private static readonly Brush TrackBrush = Hex("#3B3A37");
    private static readonly Brush OkBrush = Hex("#7DB898");
    private static readonly Brush WarnBrush = Hex("#E3AC4F");
    private static readonly Brush HighBrush = Hex("#E8695A");

    private readonly Settings _settings = Settings.Load();
    private readonly StackPanel _rows = new();
    private readonly DispatcherTimer _tick = new() { Interval = TimeSpan.FromSeconds(15) };

    private List<Limit> _limits = [];
    private DateTimeOffset? _updatedAt;
    private DateTimeOffset _nextFetch = DateTimeOffset.MinValue;
    private string? _error;
    private bool _busy;

    public Widget()
    {
        Title = "Claude 사용량";
        WindowStyle = WindowStyle.None;
        AllowsTransparency = true;
        Background = Brushes.Transparent;
        ResizeMode = ResizeMode.NoResize;
        SizeToContent = SizeToContent.WidthAndHeight;
        ShowInTaskbar = false;
        ShowActivated = false;
        Topmost = true;
        Opacity = _settings.Opacity;
        FontFamily = new FontFamily("Segoe UI, Malgun Gothic");
        FontSize = 12;
        UseLayoutRounding = true;

        Content = new Border
        {
            Background = Hex("#262624"),
            BorderBrush = Hex("#45443F"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(10, 5, 10, 6),
            Child = _rows,
        };
        ContextMenu = new ContextMenu();
        ContextMenuOpening += (_, _) => BuildMenu();
        BuildMenu();

        MouseLeftButtonDown += OnLeftDown;
        SourceInitialized += (_, _) => HideFromAltTab();
        Loaded += (_, _) => { PlaceWindow(); _ = RefreshAsync(); };
        _tick.Tick += (_, _) => OnTick();
        _tick.Start();
        Render();
    }

    // ---- 데이터 ----

    private async Task RefreshAsync()
    {
        if (_busy) return;
        _busy = true;
        Render();
        try
        {
            _limits = await Task.Run(() => Usage.FetchAsync(_settings.ClaudePath));
            _updatedAt = DateTimeOffset.Now;
            _error = null;
        }
        catch (Exception e)
        {
            _error = e.Message; // 이전 값은 흐리게 유지한다.
        }
        _busy = false;
        _nextFetch = DateTimeOffset.Now.AddMinutes(_settings.RefreshMinutes);
        Render();
    }

    private void OnTick()
    {
        var now = DateTimeOffset.Now;
        // 마지막 조회 이후 초기화 시각이 지난 항목이 있으면 바로 다시 읽는다.
        var resetPassed = _error is null && _limits.Any(l => l.ResetsAt is { } r && r <= now && _updatedAt < r);
        if (now >= _nextFetch || resetPassed) _ = RefreshAsync();
        else Render();
        if (!ContextMenu.IsOpen) BringToTop();
    }

    // ---- 화면 ----

    private void Render()
    {
        _rows.Children.Clear();
        if (_limits.Count == 0)
            _rows.Children.Add(new TextBlock
            {
                Text = _error is null ? "사용량 불러오는 중…" : "사용량을 읽지 못함",
                Foreground = _error is null ? MutedBrush : HighBrush,
                Margin = new Thickness(0, 2, 0, 2),
            });
        foreach (var limit in _limits) _rows.Children.Add(Row(limit));
        _rows.Opacity = _error is not null && _limits.Count > 0 ? 0.5 : 1;
        ToolTip = Tip();
    }

    private Grid Row(Limit limit)
    {
        // 초기화 시각이 지났다면 새 값을 받을 때까지 이전 비율을 보여주지 않는다.
        var expired = limit.ResetsAt <= DateTimeOffset.Now;
        var used = Math.Clamp(limit.Used, 0, 100);
        var shown = _settings.ShowRemaining ? 100 - used : used;
        var color = used >= 90 ? HighBrush : used >= 70 ? WarnBrush : OkBrush;

        var g = new Grid { Height = 18 };
        foreach (var w in new[] { GridLength.Auto, new GridLength(BarWidth + 16), new GridLength(34), new GridLength(54) })
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = w });
        g.ColumnDefinitions[0].MinWidth = 30;

        Add(g, 0, new TextBlock { Text = limit.Label, Foreground = MutedBrush, FontSize = 11 });

        var bar = new Grid { Width = BarWidth, Height = 5 };
        bar.Children.Add(new Border { Background = TrackBrush, CornerRadius = new CornerRadius(2.5) });
        if (!expired && shown > 0)
            bar.Children.Add(new Border
            {
                Background = color,
                CornerRadius = new CornerRadius(2.5),
                Width = Math.Max(5, BarWidth * shown / 100),
                HorizontalAlignment = HorizontalAlignment.Left,
            });
        Add(g, 1, bar);

        Add(g, 2, new TextBlock
        {
            Text = expired ? "–" : $"{shown:0}%",
            Foreground = used >= 70 && !expired ? color : TextBrush,
            FontWeight = FontWeights.SemiBold,
            HorizontalAlignment = HorizontalAlignment.Right,
        });
        Add(g, 3, new TextBlock
        {
            Text = Countdown(limit.ResetsAt),
            Foreground = MutedBrush,
            FontSize = 11,
            HorizontalAlignment = HorizontalAlignment.Right,
        });
        return g;
    }

    private static void Add(Grid g, int col, FrameworkElement e)
    {
        e.VerticalAlignment = VerticalAlignment.Center;
        Grid.SetColumn(e, col);
        g.Children.Add(e);
    }

    private static string Countdown(DateTimeOffset? at)
    {
        if (at is null) return "";
        var left = at.Value - DateTimeOffset.Now;
        if (left <= TimeSpan.Zero) return "갱신 중";
        var min = (int)Math.Ceiling(left.TotalMinutes);
        if (min >= 1440) return $"{min / 1440}d {min % 1440 / 60}h";
        return min >= 60 ? $"{min / 60}h {min % 60}m" : $"{min}m";
    }

    private string Tip()
    {
        var lines = _limits.Select(l =>
            $"{l.Label}: 사용 {l.Used:0.#}% · 남음 {100 - l.Used:0.#}%" +
            (l.ResetsAt is { } r ? $" · {r.ToLocalTime():M/d HH:mm} 초기화" : "")).ToList();
        if (_updatedAt is { } u) lines.Add($"마지막 갱신 {u:HH:mm}");
        if (_error is not null) lines.Add("오류: " + _error);
        lines.Add("더블클릭: 새로고침 · 우클릭: 메뉴");
        return string.Join("\n", lines);
    }

    // ---- 메뉴 ----

    private void BuildMenu()
    {
        var items = ContextMenu.Items;
        items.Clear();
        items.Add(Item("새로고침", () => _ = RefreshAsync()));
        items.Add(new Separator());
        items.Add(Item("남은 양으로 표시", () => Change(() => _settings.ShowRemaining ^= true), _settings.ShowRemaining));

        var interval = new MenuItem { Header = "갱신 주기" };
        foreach (var m in new[] { 2, 5, 10, 30 })
            interval.Items.Add(Item($"{m}분", () => Change(() =>
            {
                _settings.RefreshMinutes = m;
                _nextFetch = DateTimeOffset.Now.AddMinutes(m);
            }), _settings.RefreshMinutes == m));
        items.Add(interval);

        var opacity = new MenuItem { Header = "투명도" };
        foreach (var o in new[] { 1.0, 0.95, 0.8, 0.6 })
            opacity.Items.Add(Item($"{o * 100:0}%", () => Change(() => Opacity = _settings.Opacity = o),
                Math.Abs(_settings.Opacity - o) < 0.001));
        items.Add(opacity);

        items.Add(Item("위치 초기화", () => Change(() => { _settings.Left = _settings.Top = null; PlaceWindow(); })));
        items.Add(Item("Windows 시작 시 실행", ToggleAutoStart, AutoStartEnabled()));
        items.Add(new Separator());
        items.Add(Item("종료", Close));
    }

    private static MenuItem Item(string header, Action action, bool isChecked = false)
    {
        var item = new MenuItem { Header = header, IsChecked = isChecked };
        item.Click += (_, _) => action();
        return item;
    }

    private void Change(Action change)
    {
        change();
        _settings.Save();
        Render();
    }

    private static bool AutoStartEnabled()
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        return key?.GetValue(RunName) is string v && v == $"\"{Environment.ProcessPath}\"";
    }

    private static void ToggleAutoStart()
    {
        var enabled = AutoStartEnabled();
        using var key = Registry.CurrentUser.CreateSubKey(RunKey);
        if (enabled) key.DeleteValue(RunName, false);
        else key.SetValue(RunName, $"\"{Environment.ProcessPath}\"");
    }

    // ---- 창 ----

    private void OnLeftDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2) { _ = RefreshAsync(); return; }
        var (left, top) = (Left, Top);
        try { DragMove(); }
        catch (InvalidOperationException) { return; } // 처리 전에 버튼을 이미 뗀 경우
        if (left == Left && top == Top) return;
        (_settings.Left, _settings.Top) = (Left, Top);
        _settings.Save();
    }

    private void PlaceWindow()
    {
        UpdateLayout();
        var area = SystemParameters.WorkArea;
        // 내용이 채워졌을 때의 크기를 기준으로 오른쪽 아래에 둔다.
        var width = Math.Max(ActualWidth, 242);
        var height = Math.Max(ActualHeight, 50);
        var left = _settings.Left ?? area.Right - width - 12;
        var top = _settings.Top ?? area.Bottom - height - 12;
        // 모니터 구성이 바뀌어도 화면 밖으로 사라지지 않게 한다.
        double vx = SystemParameters.VirtualScreenLeft, vy = SystemParameters.VirtualScreenTop;
        Left = Math.Clamp(left, vx, Math.Max(vx, vx + SystemParameters.VirtualScreenWidth - width));
        Top = Math.Clamp(top, vy, Math.Max(vy, vy + SystemParameters.VirtualScreenHeight - height));
    }

    private void HideFromAltTab()
    {
        const int exStyle = -20, toolWindow = 0x80;
        var h = new WindowInteropHelper(this).Handle;
        SetWindowLong(h, exStyle, GetWindowLong(h, exStyle) | toolWindow);
    }

    private void BringToTop()
    {
        const uint noSize = 1, noMove = 2, noActivate = 0x10;
        SetWindowPos(new WindowInteropHelper(this).Handle, new IntPtr(-1), 0, 0, 0, 0, noSize | noMove | noActivate);
    }

    private static SolidColorBrush Hex(string hex)
    {
        var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        b.Freeze();
        return b;
    }

    [DllImport("user32.dll")] private static extern int GetWindowLong(IntPtr h, int index);
    [DllImport("user32.dll")] private static extern int SetWindowLong(IntPtr h, int index, int value);
    [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr h, IntPtr after, int x, int y, int cx, int cy, uint flags);
}
