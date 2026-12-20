using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using PixelBar.Sdk;
using PixelBar.Sdk.Devices;
using PixelBar.Sdk.Protocol;

namespace PixelLyrics.Probe;

internal sealed record DeviceDiagnostics(
    bool Connected,
    string Status,
    string ReasonCode,
    string Detail,
    string? DevicePath,
    int EndpointCount,
    int CandidateCount,
    int SuccessfulWrites,
    int ConsecutiveFailures,
    string? LastError);

internal sealed class ScreenOutput
{
    private readonly Action<string, byte[]> send;
    private string? path;
    internal bool ReconnectEnabled { get; private set; }
    internal bool Ready => path is not null && !HasFailed;
    internal string ConnectionStatus { get; private set; } = "等待连接 USB 歌词屏";
    internal string ReasonCode { get; private set; } = "waiting";
    internal string DiagnosticDetail { get; private set; } = "请通过 USB 数据线连接漫步者花再 Halo 像素屏音响，并确认音响处于 USB 声卡模式（非蓝牙模式）。";
    internal string? LastError { get; private set; }
    internal int LastEndpointCount { get; private set; }
    internal int LastCandidateCount { get; private set; }
    internal string? DevicePath => path;
    internal string? CurrentFrameText { get; private set; }
    internal string CurrentTextEffect { get; private set; } = "static";
    internal string ActiveMode { get; private set; } = "idle";
    internal int? ActiveClockStyle { get; private set; }

    private TimeSpan nextScan;
    private TimeSpan retryAfter;
    private TimeSpan candidateSince;
    private string? candidate;
    private string? failedPath;
    private int failures;
    private int deviceRevision = -1;
    private TextDisplayEffect? activeDeviceEffect;
    private PixelTextAlignment? activeDeviceAlignment;

    internal static ScreenOutput Waiting(Action<string, byte[]>? transport = null) => new(null, transport) { ReconnectEnabled = true };

    internal DeviceDiagnostics GetDiagnostics() => new(
        Ready,
        ConnectionStatus,
        ReasonCode,
        DiagnosticDetail,
        path,
        LastEndpointCount,
        LastCandidateCount,
        SuccessfulWrites,
        failures,
        LastError);

    internal void InvalidateConnection()
    {
        path = null;
        lastText = null;
        activeDeviceEffect = null;
        activeDeviceAlignment = null;
        ownsLyrics = false;
        HasDisplayableLyrics = false;
        ClockRequested = false;
        candidate = null;
        nextScan = TimeSpan.Zero;
        deviceRevision = -1;
    }

    internal void ForceReconnect()
    {
        failures = 0;
        failedPath = null;
        LastError = null;
        HasFailed = false;
        retryAfter = TimeSpan.Zero;
        InvalidateConnection();
        ConnectionStatus = "正在重新扫描 USB 歌词屏";
        ReasonCode = "scanning";
        DiagnosticDetail = "正在主动重新扫描并验证 HID 屏幕端点…";
    }

    internal bool RefreshConnection(TimeSpan now, int revision)
    {
        if (!ReconnectEnabled) return Ready;
        if (!HasFailed && revision == deviceRevision && now < nextScan) return Ready;
        if (HasFailed && revision == deviceRevision && now < retryAfter) return false;
        deviceRevision = revision;
        IReadOnlyList<HidEndpoint> all;
        string[] paths;
        try
        {
            all = PixelBarClient.ListDevices();
            LastEndpointCount = all.Count;
            paths = all.Where(IsStrict).Select(d => d.DevicePath).ToArray();
            LastCandidateCount = paths.Length;
        }
        catch (Exception ex)
        {
            LastError = ex.GetType().Name;
            LastEndpointCount = 0;
            LastCandidateCount = 0;
            paths = [];
        }
        bool ready = ObserveDevices(paths, now);
        nextScan = now + TimeSpan.FromSeconds(candidate is not null && !ready ? 1 : HasFailed ? 1 : 5);
        return ready;
    }

    internal bool ObserveDevices(string[] paths, TimeSpan now)
    {
        LastCandidateCount = paths.Length;
        string? unique = paths.Length == 1 ? paths[0] : null;
        if (failedPath is not null && !paths.Contains(failedPath))
        {
            failedPath = null;
            failures = 0;
            retryAfter = TimeSpan.Zero;
            LastError = null;
        }
        if (unique == path && Ready) return true;
        path = null;
        lastText = null;
        activeDeviceEffect = null;
        activeDeviceAlignment = null;
        ownsLyrics = false;
        HasDisplayableLyrics = false;
        ClockRequested = false;
        if (unique is null)
        {
            candidate = null;
            if (paths.Length > 1)
            {
                ConnectionStatus = "检测到多个歌词屏，请仅连接一个";
                ReasonCode = "multiple_devices";
                DiagnosticDetail = $"检测到 {paths.Length} 个兼容的像素屏端点，为防止误写，请仅保留一个目标音响。";
            }
            else if (LastEndpointCount > 0)
            {
                ConnectionStatus = "发现非标准像素屏端点，无法绑定";
                ReasonCode = "endpoint_mismatch";
                DiagnosticDetail = "系统枚举到 HID 设备，但未满足 Halo PixelBar 严格接口签名（MI_04 / Col02 / 64字节）。请确认是否被官方 TempoHub 占用或固件模式异常。";
            }
            else
            {
                ConnectionStatus = "未检测到 USB 歌词屏";
                ReasonCode = "disconnected";
                DiagnosticDetail = "未找到 USB HID 屏幕端点。常见原因：① 音响当前处于蓝牙模式（蓝牙下无 USB HID 接口）；② 使用了仅充电线；③ 尚未插牢 USB。";
            }
            return false;
        }
        if (unique == failedPath && now < retryAfter)
        {
            double remain = Math.Max(0.1, (retryAfter - now).TotalSeconds);
            ConnectionStatus = $"USB 写入异常，{Math.Ceiling(remain)} 秒后自动重连";
            ReasonCode = "backoff";
            DiagnosticDetail = $"连续写入失败 {failures} 次（{LastError ?? "IO 异常"}）。如持续失败，请关闭漫步者 TempoHub 避免 HID 冲突，或重新拔插 USB。";
            return false;
        }
        if (candidate != unique) { candidate = unique; candidateSince = now; }
        if (now - candidateSince < TimeSpan.FromSeconds(1))
        {
            ConnectionStatus = "正在确认歌词屏连接";
            ReasonCode = "confirming";
            DiagnosticDetail = "已发现像素屏端点，正在等待 1 秒连接稳定…";
            return false;
        }
        path = unique;
        HasFailed = false;
        candidate = null;
        ConnectionStatus = "歌词屏已连接";
        ReasonCode = "connected";
        DiagnosticDetail = "USB HID 屏幕端点就绪，可实时推送歌词、时钟与灯效。";
        return true;
    }

    private void Failed(Exception ex, TimeSpan? now = null)
    {
        failedPath = path;
        failures++;
        HasFailed = true;
        candidate = null;
        activeDeviceEffect = null;
        activeDeviceAlignment = null;
        LastError = $"{ex.GetType().Name}: {ex.Message}";
        int backoffSeconds = failures switch { <= 1 => 1, 2 => 2, _ => 5 };
        if (now is { } t) retryAfter = t + TimeSpan.FromSeconds(backoffSeconds);
        nextScan = TimeSpan.Zero;
        ConnectionStatus = $"USB 写入失败，{backoffSeconds} 秒后自动重连";
        ReasonCode = "write_failed";
        DiagnosticDetail = $"写入异常（{ex.GetType().Name}），连续失败 {failures} 次。请确认音响未切回蓝牙、线缆稳固且未被 TempoHub 占用。";
        Program.ReportDesktopLog($"USB 写入失败：{ex.GetType().Name}；连续失败 {failures} 次；{backoffSeconds} 秒后自动重连。");
    }

    private void RecordSuccess()
    {
        SuccessfulWrites++;
        failures = 0;
        failedPath = null;
        LastError = null;
        HasFailed = false;
        retryAfter = TimeSpan.Zero;
        ReasonCode = "connected";
        ConnectionStatus = "歌词屏已连接";
        DiagnosticDetail = "USB HID 屏幕端点通信正常。";
    }

    private void WriteText(string text, TextDisplayEffect effect, PixelTextAlignment alignment = PixelTextAlignment.Left)
    {
        if (path is null) throw new InvalidOperationException();
        // 仅在显示模式或对齐方式变化时下发布局包，减少一半 HID 写入并避免连续双包丢帧。
        if (activeDeviceEffect != effect || (effect == TextDisplayEffect.Static && activeDeviceAlignment != alignment))
        {
            send(path, effect == TextDisplayEffect.Static
                ? TextLayoutReportEncoder.EncodeStatic(alignment)
                : TextLayoutReportEncoder.EncodeScroll(TextScrollDirection.RightToLeft));
            activeDeviceEffect = effect;
            activeDeviceAlignment = effect == TextDisplayEffect.Static ? alignment : null;
        }
        send(path, TextReportEncoder.Encode(text));
    }

    public bool HasFailed { get; private set; }
    public int SuccessfulWrites { get; private set; }
    private string? lastText;
    private TextDisplayEffect lastEffect;
    private string? lastLineKey;
    private TimeSpan lastElapsed;
    private bool wasPaused;
    private bool ownsLyrics;
    internal bool HasDisplayableLyrics { get; private set; }
    internal bool ClockRequested { get; private set; }
    internal int DisplayWidthUnits { get; set; } = 32;
    internal int PageHoldMs { get; set; } = 2800;
    internal LyricPaginationMode PaginationMode { get; set; } = LyricPaginationMode.Adaptive;

    public bool ShowClock(int style, TimeSpan? now = null)
    {
        PatternReportEncoder.Encode(style);
        if (!Ready) return false;
        try
        {
            send(path!, PatternReportEncoder.Encode(style));
            RecordSuccess();
            activeDeviceEffect = null;
            activeDeviceAlignment = null;
            ownsLyrics = false;
            ClockRequested = true;
            HasDisplayableLyrics = false;
            lastText = null;
            lastLineKey = null;
            CurrentFrameText = null;
            ActiveMode = "clock";
            ActiveClockStyle = style;
            return true;
        }
        catch (Exception ex)
        {
            Failed(ex, now);
            return false;
        }
    }

    public bool SetScreenColor(RgbColor color, bool syncAtmosphereLight = false, TimeSpan? now = null)
    {
        var packets = (syncAtmosphereLight
            ? ScreenColorReportEncoder.EncodeSetColorWithAtmosphereSync(color)
            : ScreenColorReportEncoder.EncodeSetColor(color)).ToArray();
        if (!Ready) return false;
        try
        {
            foreach (var packet in packets) send(path!, packet);
            RecordSuccess();
            // 屏色指令同属 0xEF，强制下一帧歌词重新下发文字布局与正文，确保实体音箱稳定显示歌词。
            activeDeviceEffect = null;
            activeDeviceAlignment = null;
            lastText = null;
            return true;
        }
        catch (Exception ex)
        {
            Failed(ex, now);
            return false;
        }
    }

    public bool SetLight(LightMode mode, RgbColor color, byte speed = RgbReportEncoder.DefaultSpeed, TimeSpan? now = null)
    {
        var tempo = TempoHubLightReportEncoder.Encode(color, speed);
        var rgb = RgbReportEncoder.Encode(mode, color, speed);
        if (!Ready) return false;
        try
        {
            send(path!, tempo);
            send(path!, rgb);
            RecordSuccess();
            return true;
        }
        catch (Exception ex)
        {
            Failed(ex, now);
            return false;
        }
    }

    public bool ShowSpectrum(int style, TimeSpan? now = null)
    {
        var packet = SceneReportEncoder.EncodeSpectrum(style);
        if (!Ready) return false;
        try
        {
            send(path!, packet);
            RecordSuccess();
            activeDeviceEffect = null;
            activeDeviceAlignment = null;
            ownsLyrics = false;
            ClockRequested = false;
            HasDisplayableLyrics = false;
            lastText = null;
            lastLineKey = null;
            CurrentFrameText = null;
            ActiveMode = "spectrum";
            return true;
        }
        catch (Exception ex)
        {
            Failed(ex, now);
            return false;
        }
    }

    private ScreenOutput(string? path, Action<string, byte[]>? transport = null)
    {
        this.path = path;
        send = transport ?? BoundedHidTransport.Send;
        if (path is not null)
        {
            ConnectionStatus = "歌词屏已连接";
            ReasonCode = "connected";
            DiagnosticDetail = "USB HID 屏幕端点已绑定。";
        }
    }

    public static DeviceDiagnostics ProbeDiagnostics()
    {
        try
        {
            var devices = PixelBarClient.ListDevices();
            var strict = devices.Where(IsStrict).ToArray();
            if (strict.Length == 1)
                return new(true, "歌词屏已连接", "connected", "USB HID 屏幕端点就绪，随时可启动同步或控制时钟/灯效。", strict[0].DevicePath, devices.Count, 1, 0, 0, null);
            if (strict.Length > 1)
                return new(false, "检测到多个歌词屏，请仅连接一个", "multiple_devices", $"检测到 {strict.Length} 个像素屏端点，请仅保留一个。", null, devices.Count, strict.Length, 0, 0, null);
            if (devices.Count > 0)
                return new(false, "发现非标准像素屏端点，无法绑定", "endpoint_mismatch", "枚举到 HID 设备但签名不匹配（需 MI_04 / Col02 / 64字节），请检查是否被 TempoHub 占用。", null, devices.Count, 0, 0, 0, null);
            return new(false, "未检测到 USB 歌词屏", "disconnected", "未找到 USB HID 屏幕端点。请确认：① 使用 USB 数据线连接；② 音响处于 USB 模式（非蓝牙模式）；③ 电源已开启。", null, 0, 0, 0, 0, null);
        }
        catch (Exception ex)
        {
            return new(false, "设备枚举失败", "enum_error", $"枚举 HID 设备失败（{ex.GetType().Name}），请稍后点击重连。", null, 0, 0, 0, 0, ex.Message);
        }
    }

    public static ScreenOutput? Enumerate(bool enableOutput)
    {
        try
        {
            var devices = PixelBarClient.ListDevices();
            Console.WriteLine($"SDK 屏幕端点：{devices.Count}（枚举会打开 HID 查询句柄，不发送文字）");
            foreach (var device in devices)
                Console.WriteLine($"  {device.DisplayName}\n  {device.DevicePath}\n  UsagePage={device.UsagePage:X4} Usage={device.Usage:X4} Input={device.InputReportLength} Output={device.OutputReportLength}");
            if (!enableOutput) return null;
            var strict = devices.Where(IsStrict).ToArray();
            if (strict.Length != 1)
            {
                Console.Error.WriteLine($"严格匹配设备为 {strict.Length} 个，拒绝 USB 输出。");
                return null;
            }
            Console.WriteLine($"已显式启用 USB，固定绑定：{strict[0].DevicePath}");
            return new ScreenOutput(strict[0].DevicePath);
        }
        catch (Exception ex)
        {
            Console.Error.WriteLine($"设备枚举失败，不启用 USB：{ex.GetType().Name}");
            return null;
        }
    }

    private static bool IsStrict(HidEndpoint endpoint)
    {
        string pattern = $@"(?:^|[#&\\])vid_{PixelBarUsbIds.VendorId:x4}(?=[&#\\]|$)";
        string product = $@"(?:^|[#&\\])pid_{PixelBarUsbIds.ProductId:x4}(?=[&#\\]|$)";
        const RegexOptions options = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
        return Regex.IsMatch(endpoint.DevicePath, pattern, options)
            && Regex.IsMatch(endpoint.DevicePath, product, options)
            && Regex.IsMatch(endpoint.DevicePath, @"(?:^|[#&\\])col02(?=[&#\\]|$)", options)
            && (endpoint.UsagePage == PixelBarUsbIds.UsagePage || endpoint.UsagePage == 0xFF14)
            && endpoint.Usage == 1
            && endpoint.DevicePath.Contains("mi_04", StringComparison.OrdinalIgnoreCase)
            && endpoint.InputReportLength == 64 && endpoint.OutputReportLength == 64;
    }

    public bool Test()
    {
        Console.WriteLine("将发送固定测试文字，请肉眼确认屏幕内容；发送成功不等于显示正确或 P0 验证通过。");
        if (!Send("PixelLyrics 测试", TextDisplayEffect.Static, force: true))
        {
            Console.Error.WriteLine("固定文字测试发送失败；退出码 5，不代表测试通过。");
            return false;
        }
        ownsLyrics = true;
        ActiveMode = "lyrics";
        CurrentFrameText = "PixelLyrics 测试";
        Console.WriteLine("SDK 调用已返回，显示效果尚需人工确认。");
        return true;
    }

    public async Task TestNativeScrollAsync(CancellationToken token)
    {
        const string text = "原生滚动测试一二三四五六七八九十";
        try
        {
            token.ThrowIfCancellationRequested();
            WriteText(text, TextDisplayEffect.Scroll);
            RecordSuccess();
            ownsLyrics = true;
            lastText = null;
            CurrentFrameText = text;
            ActiveMode = "lyrics";
            Console.WriteLine("原生向左滚动测试已发送一次，保持12秒；没有循环重发文字。请观察完整文字及两侧显示。");
            await Task.Delay(TimeSpan.FromSeconds(12), token);
        }
        finally
        {
            ClearLyrics(force: true);
        }
    }

    internal static string FormatTrackDisplay(string title, string? artist)
    {
        string t = (title ?? string.Empty).Trim();
        string a = (artist ?? string.Empty).Trim();
        if (t.Length == 0) return a;
        return a.Length == 0 ? t : $"{t} - {a}";
    }

    public void ShowTitle(string? title, string? artist, bool allowScroll = true, string? trackKey = null, TimeSpan? now = null)
    {
        string raw = FormatTrackDisplay(title ?? string.Empty, artist);
        if (string.IsNullOrWhiteSpace(raw))
        {
            ClearLyrics(now: now);
            return;
        }
        string fitted = FitText(raw).Trim();
        if (string.IsNullOrWhiteSpace(fitted))
        {
            ClearLyrics(now: now);
            return;
        }
        var pages = LyricViewport.Pages(fitted, DisplayWidthUnits);
        bool overflow = pages.Count > 1;
        TextDisplayEffect effect = overflow && allowScroll ? TextDisplayEffect.Scroll : TextDisplayEffect.Static;
        string displayText = overflow && !allowScroll ? pages[0] : fitted;
        bool changed = lastLineKey != trackKey;
        if (Send(displayText, effect, force: changed, now: now, alignment: PixelTextAlignment.Center))
        {
            ownsLyrics = true;
            ClockRequested = false;
            ActiveMode = "title";
            CurrentFrameText = displayText;
            CurrentTextEffect = effect == TextDisplayEffect.Scroll ? "scroll" : "static";
        }
        else if (!HasFailed && Ready)
        {
            ActiveMode = "title";
            CurrentFrameText = displayText;
            CurrentTextEffect = effect == TextDisplayEffect.Scroll ? "scroll" : "static";
        }
        HasDisplayableLyrics = !HasFailed && !string.IsNullOrWhiteSpace(displayText);
        lastLineKey = trackKey;
        lastElapsed = TimeSpan.Zero;
        wasPaused = false;
    }

    public void ShowLyric(string? text, TimeSpan? lineElapsed = null, bool paused = false, string? lineKey = null,
        TimeSpan? lineDuration = null, TimeSpan? now = null)
    {
        var elapsed = lineElapsed ?? TimeSpan.Zero;
        var frame = LyricDisplayPlan.Create(text ?? string.Empty, elapsed, paused, DisplayWidthUnits, PageHoldMs, lineDuration, PaginationMode);
        if (string.IsNullOrWhiteSpace(frame.Text))
        {
            ClearLyrics(now: now);
            return;
        }
        bool restart = lastLineKey != lineKey || wasPaused != paused
            || elapsed < lastElapsed - TimeSpan.FromMilliseconds(500)
            || elapsed > lastElapsed + TimeSpan.FromSeconds(2);
        if (Send(frame.Text, frame.Effect, restart, now))
        {
            ownsLyrics = true;
            ClockRequested = false;
            ActiveMode = "lyrics";
            CurrentFrameText = frame.Text;
            CurrentTextEffect = frame.Effect == TextDisplayEffect.Scroll ? "scroll" : "static";
        }
        else if (!HasFailed && Ready)
        {
            CurrentFrameText = frame.Text;
            CurrentTextEffect = frame.Effect == TextDisplayEffect.Scroll ? "scroll" : "static";
        }
        HasDisplayableLyrics = !HasFailed && !string.IsNullOrWhiteSpace(frame.Text);
        lastLineKey = lineKey;
        lastElapsed = elapsed;
        wasPaused = paused;
    }

    public bool ClearLyrics(bool force = false, TimeSpan? now = null)
    {
        HasDisplayableLyrics = false;
        CurrentFrameText = null;
        CurrentTextEffect = "static";
        if (!force && !ownsLyrics) return true;
        bool sent = Send(" ", TextDisplayEffect.Static, force: force, now: now);
        if (sent)
        {
            ownsLyrics = false;
            ActiveMode = "idle";
        }
        lastLineKey = null;
        lastElapsed = TimeSpan.Zero;
        wasPaused = false;
        return sent;
    }

    private bool Send(string text, TextDisplayEffect effect = TextDisplayEffect.Static, bool force = false, TimeSpan? now = null, PixelTextAlignment alignment = PixelTextAlignment.Left)
    {
        if (!Ready || (!force && text == lastText && effect == lastEffect && (effect != TextDisplayEffect.Static || alignment == activeDeviceAlignment))) return false;
        try
        {
            WriteText(text, effect, alignment);
            RecordSuccess();
            Console.WriteLine($"USB 写入完成 #{SuccessfulWrites}，UTF-8字节数={Encoding.UTF8.GetByteCount(text)}（不代表屏幕可见，需人工确认）。");
            lastText = text;
            lastEffect = effect;
            return true;
        }
        catch (Exception ex)
        {
            Failed(ex, now);
            return false;
        }
    }

    internal static string FitText(string text)
    {
        var result = new StringBuilder();
        int bytes = 0;
        var elements = StringInfo.GetTextElementEnumerator(text);
        while (elements.MoveNext())
        {
            string element = elements.GetTextElement();
            if (element.EnumerateRunes().Any(rune => Rune.IsControl(rune))) continue;
            int size = Encoding.UTF8.GetByteCount(element);
            if (bytes + size > TextReportEncoder.MaxUtf8Bytes) break;
            result.Append(element);
            bytes += size;
        }
        return result.ToString();
    }
}
