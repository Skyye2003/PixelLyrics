using System.Diagnostics;
using System.IO;
using System.Media;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Microsoft.Win32;
using PixelBar.Sdk.Protocol;
using PixelLyrics.Core;
using PixelLyrics.OnlineProbe;
using Drawing = System.Drawing;
using Forms = System.Windows.Forms;

namespace PixelLyrics.Probe;

internal sealed class WebViewDesktopWindow : Window, IDisposable
{
    private const string VirtualHost = "app.pixellyrics.local";
    private const int WmDeviceChange = 0x0219;
    private const int WmQueryEndSession = 0x0011;
    private const int WmEndSession = 0x0016;
    private const int DwmwaUseImmersiveDarkMode = 20;
    private const int MaxLogs = 200;

    private static readonly JsonSerializerOptions JsonOpts = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull,
        Converters = { new JsonStringEnumConverter(JsonNamingPolicy.CamelCase) }
    };

    private readonly string _settingsPath;
    private readonly LoginStartup _loginStartup = new(new CurrentUserLoginStartupStore(), LoginStartup.CurrentExecutablePath);
    private readonly WebView2 _webView = new();
    private readonly Forms.NotifyIcon _tray;
    private readonly Drawing.Icon _trayIcon;
    private readonly Drawing.Icon _blankIcon;
    private readonly DispatcherTimer _uiTimer;
    private readonly DispatcherTimer _flashTimer;
    private readonly object _logLock = new();
    private readonly List<string> _logs = new();
    private readonly object _stateLock = new();

    private ProbeSettings _settings = new();
    private DesktopSession? _session;
    private CancellationTokenSource? _runCancellation;
    private Task<int>? _runTask;
    private DeviceDiagnostics _idleDevice = ScreenOutput.ProbeDiagnostics();
    private DateTimeOffset _lastIdleDeviceProbe = DateTimeOffset.MinValue;
    private bool _webReady;
    private bool _exiting;
    private bool _disposed;
    private bool _flashState;
    private bool _notifiedNeedsSource;
    private long _lastPushedLyricsKey = -1;
    private string? _lastPushedSongId;
    private string? _lastPushedStateHash;
    private HwndSource? _hwndSource;
    private IntPtr _hidNotifyHandle;
    private RegisteredWaitHandle? _wakeWaitHandle;

    internal WebViewDesktopWindow(bool startInTray = false, EventWaitHandle? wakeEvent = null)
    {
        _settingsPath = ProbeSettings.DefaultUserSettingsPath();
        ProbeSettings.MigrateLegacySettingsIfNeeded(_settingsPath, Path.Combine(AppContext.BaseDirectory, "desktop-settings.json"));
        LoadSettingsSafe();

        Title = "PixelLyrics";
        Width = 1020;
        Height = 700;
        MinWidth = 860;
        MinHeight = 600;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Icon = AppIcon.CreateImage();
        Content = _webView;

        _trayIcon = AppIcon.CreateTrayIcon();
        _blankIcon = CreateTransparentIcon();
        _tray = new Forms.NotifyIcon
        {
            Icon = _trayIcon,
            Text = "PixelLyrics · 未运行",
            Visible = true,
            ContextMenuStrip = BuildTrayMenu()
        };
        _tray.MouseClick += (_, e) =>
        {
            if (e.Button != Forms.MouseButtons.Left) return;
            if (_session?.Latest.NeedsSource == true)
            {
                RestoreFromTray();
                PostEvent("openSourcePicker", new { });
            }
        };
        _tray.DoubleClick += (_, _) => RestoreFromTray();

        _uiTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
        _uiTimer.Tick += (_, _) => OnUiTick();
        _uiTimer.Start();

        _flashTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(500) };
        _flashTimer.Tick += (_, _) =>
        {
            _flashState = !_flashState;
            _tray.Icon = _flashState ? _blankIcon : _trayIcon;
        };

        Program.DesktopLog += OnDesktopLog;
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
        SystemEvents.UserPreferenceChanged += OnUserPreferenceChanged;

        Loaded += async (_, _) => await InitializeWebViewAsync();
        Closing += OnWindowClosing;

        if (startInTray)
        {
            ShowInTaskbar = false;
            WindowState = WindowState.Minimized;
            Visibility = Visibility.Hidden;
        }

        if (wakeEvent is not null)
        {
            _wakeWaitHandle = ThreadPool.RegisterWaitForSingleObject(
                wakeEvent,
                (_, timedOut) =>
                {
                    if (!timedOut && !_disposed)
                        _ = Dispatcher.BeginInvoke(RestoreFromTray);
                },
                null,
                Timeout.Infinite,
                executeOnlyOnce: false);
        }
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        var helper = new WindowInteropHelper(this);
        _hwndSource = HwndSource.FromHwnd(helper.Handle);
        _hwndSource?.AddHook(WndProc);
        RegisterHidNotifications(helper.Handle);
        ApplyTitleBarTheme();
    }

    private void ApplyTitleBarTheme()
    {
        try
        {
            var handle = new WindowInteropHelper(this).Handle;
            if (handle == IntPtr.Zero) return;
            bool dark = ResolveIsDarkTheme();
            int value = dark ? 1 : 0;
            DwmSetWindowAttribute(handle, DwmwaUseImmersiveDarkMode, ref value, sizeof(int));
        }
        catch { }
    }

    private bool ResolveIsDarkTheme() => _settings.ThemePreference switch
    {
        "dark" => true,
        "light" => false,
        _ => !IsSystemLightTheme()
    };

    private static bool IsSystemLightTheme()
    {
        try
        {
            using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
            return key?.GetValue("AppsUseLightTheme") is int v && v != 0;
        }
        catch { return false; }
    }

    private async Task InitializeWebViewAsync()
    {
        try
        {
            string userDataDir = Path.Combine(
                Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "PixelLyrics", "WebView2");
            Directory.CreateDirectory(userDataDir);
            var env = await CoreWebView2Environment.CreateAsync(null, userDataDir);
            await _webView.EnsureCoreWebView2Async(env);

            var core = _webView.CoreWebView2;
            core.Settings.IsStatusBarEnabled = false;
            core.Settings.AreDefaultContextMenusEnabled = false;
            core.Settings.IsZoomControlEnabled = false;
            core.Settings.AreDevToolsEnabled = !string.IsNullOrEmpty(Environment.GetEnvironmentVariable("PIXELLYRICS_DEV_URL"));

            core.WebMessageReceived += OnWebMessageReceived;
            core.NavigationCompleted += (_, _) =>
            {
                _webReady = true;
                _lastPushedStateHash = null;
                PushStateToWeb(force: true);
            };

            string? devUrl = Environment.GetEnvironmentVariable("PIXELLYRICS_DEV_URL");
            if (!string.IsNullOrWhiteSpace(devUrl))
            {
                core.Navigate(devUrl);
            }
            else
            {
                string wwwroot = Path.Combine(AppContext.BaseDirectory, "wwwroot");
                if (!File.Exists(Path.Combine(wwwroot, "index.html")))
                {
                    string fallback = Path.GetFullPath(Path.Combine(AppContext.BaseDirectory, "..", "..", "..", "..", "frontend", "dist"));
                    if (File.Exists(Path.Combine(fallback, "index.html"))) wwwroot = fallback;
                }
                if (File.Exists(Path.Combine(wwwroot, "index.html")))
                {
                    core.SetVirtualHostNameToFolderMapping(VirtualHost, wwwroot, CoreWebView2HostResourceAccessKind.Allow);
                    core.Navigate($"https://{VirtualHost}/index.html");
                }
                else
                {
                    core.NavigateToString("<html><body style='background:#0D0E11;color:#F2F2F0;font-family:sans-serif;padding:40px'><h2>PixelLyrics 前端资源未找到</h2><p>请先运行 frontend 构建。</p></body></html>");
                }
            }

            if (_settings.AutoRun && _settings.Authorized)
                StartFollowSession();
        }
        catch (Exception ex)
        {
            Program.ReportDesktopLog($"WebView2 初始化失败：{ex.GetType().Name}。");
            System.Windows.MessageBox.Show(
                "WebView2 运行时初始化失败，请确认系统已安装 Microsoft Edge WebView2 Runtime。",
                "PixelLyrics",
                MessageBoxButton.OK,
                MessageBoxImage.Error);
        }
    }

    private Forms.ContextMenuStrip BuildTrayMenu()
    {
        var menu = new Forms.ContextMenuStrip();
        menu.Items.Add("打开主界面", null, (_, _) => Dispatcher.Invoke(RestoreFromTray));
        menu.Items.Add("停止并显示时钟", null, (_, _) => Dispatcher.Invoke(() => _ = StopFollowSessionAsync()));
        menu.Items.Add(new Forms.ToolStripSeparator());
        menu.Items.Add("退出 PixelLyrics", null, (_, _) => Dispatcher.Invoke(() => _ = ExitAppAsync()));
        return menu;
    }

    internal void RestoreFromTray()
    {
        ShowInTaskbar = true;
        Visibility = Visibility.Visible;
        Show();
        if (WindowState == WindowState.Minimized) WindowState = WindowState.Normal;
        Activate();
        Topmost = true;
        Topmost = false;
        Focus();
    }

    private void OnWindowClosing(object? sender, System.ComponentModel.CancelEventArgs e)
    {
        if (_exiting) return;
        e.Cancel = true;
        Hide();
        ShowInTaskbar = false;
    }

    private void LoadSettingsSafe()
    {
        try
        {
            lock (ProbeSettings.FileSync)
            {
                _settings = ProbeSettings.Load(_settingsPath);
                if (_settings.AutoRun && !_settings.Authorized) _settings.Authorized = true;
            }
        }
        catch (Exception ex)
        {
            Program.ReportDesktopLog($"加载配置失败，已回退默认配置：{ex.GetType().Name}。");
            _settings = new ProbeSettings();
        }
    }

    private void SaveSettingsSafe()
    {
        lock (ProbeSettings.FileSync)
        {
            var disk = File.Exists(_settingsPath) ? ProbeSettings.Load(_settingsPath) : new ProbeSettings();
            _session?.MergeBindings(disk);
            disk.ApplyRuntimeOverrides(_settings);
            disk.OffsetMs = _settings.OffsetMs;
            disk.DisplayWidthUnits = _settings.DisplayWidthUnits;
            disk.PageHoldMs = _settings.PageHoldMs;
            disk.Save(_settingsPath);
            _settings = disk;
        }
    }

    private void StartFollowSession()
    {
        if (_runTask is { IsCompleted: false }) return;
        _settings.Authorized = true;
        try { SaveSettingsSafe(); } catch { }

        var session = new DesktopSession();
        var cts = new CancellationTokenSource();
        _session = session;
        _runCancellation = cts;
        _notifiedNeedsSource = false;
        _lastPushedLyricsKey = -1;
        _lastPushedSongId = null;

        var snapshotSettings = CloneSettings(_settings);
        _runTask = Task.Run(async () =>
        {
            try
            {
                return await Program.RunDesktopAsync(
                    snapshotSettings.OffsetMs,
                    _settingsPath,
                    save: true,
                    cts.Token,
                    snapshotSettings.DisplayWidthUnits,
                    snapshotSettings.PageHoldMs,
                    snapshotSettings,
                    session);
            }
            finally
            {
                session.End();
                _ = Dispatcher.BeginInvoke(() =>
                {
                    if (_session == session) _lastIdleDeviceProbe = DateTimeOffset.MinValue;
                    PushStateToWeb(force: true);
                });
            }
        });
        PushStateToWeb(force: true);
    }

    private async Task StopFollowSessionAsync()
    {
        var cts = _runCancellation;
        var task = _runTask;
        var session = _session;
        if (cts is not null)
        {
            session?.Stop();
            try { await cts.CancelAsync(); } catch { }
        }
        if (task is not null)
        {
            try { await Task.WhenAny(task, Task.Delay(3000)); } catch { }
        }
        cts?.Dispose();
        _runCancellation = null;
        _runTask = null;
        _lastIdleDeviceProbe = DateTimeOffset.MinValue;
        StopTrayFlash();
        PushStateToWeb(force: true);
    }

    private async Task ExitAppAsync()
    {
        _exiting = true;
        await StopFollowSessionAsync();
        Dispose();
        Close();
        System.Windows.Application.Current?.Shutdown();
    }

    private static ProbeSettings CloneSettings(ProbeSettings s)
    {
        var copy = new ProbeSettings
        {
            AutoRun = s.AutoRun,
            Authorized = s.Authorized,
            DisplayContentMode = s.DisplayContentMode,
            AutoSongTheme = s.AutoSongTheme,
            ScrollLongTitle = s.ScrollLongTitle,
            CrossPlatformFallback = s.CrossPlatformFallback,
            PaginationMode = s.PaginationMode,
            ThemePreference = s.ThemePreference,
            ScreenColorHex = s.ScreenColorHex,
            SyncAtmosphereLight = s.SyncAtmosphereLight,
            LightMode = s.LightMode,
            LightColorHex = s.LightColorHex,
            LightSpeed = s.LightSpeed,
            Player = s.Player,
            Mode = s.Mode,
            OffsetMs = s.OffsetMs,
            DisplayWidthUnits = s.DisplayWidthUnits,
            PageHoldMs = s.PageHoldMs,
            ClockStyle = s.ClockStyle,
            IdleClockEnabled = s.IdleClockEnabled,
            IdleClockDelayMs = s.IdleClockDelayMs,
            TrackIntroEnabled = s.TrackIntroEnabled,
            TrackIntroHoldMs = s.TrackIntroHoldMs,
            NoLyricsTitleHoldMs = s.NoLyricsTitleHoldMs,
            PollIntervalMs = s.PollIntervalMs,
            TrackSettleMs = s.TrackSettleMs,
            RequestTimeoutMs = s.RequestTimeoutMs
        };
        foreach (var kv in s.Bindings) copy.Bindings[kv.Key] = kv.Value;
        foreach (var kv in s.NetEaseBindings) copy.NetEaseBindings[kv.Key] = kv.Value;
        foreach (var kv in s.SourceMappings) copy.SourceMappings[kv.Key] = kv.Value;
        foreach (var kv in s.SongThemes) copy.SongThemes[kv.Key] = kv.Value;
        return copy;
    }

    private void OnUiTick()
    {
        var snap = _session?.Latest;
        bool running = snap is { Running: true };

        if (!running && DateTimeOffset.UtcNow - _lastIdleDeviceProbe > TimeSpan.FromSeconds(2.5))
        {
            _lastIdleDeviceProbe = DateTimeOffset.UtcNow;
            _ = Task.Run(() =>
            {
                var diag = ScreenOutput.ProbeDiagnostics();
                lock (_stateLock) _idleDevice = diag;
            });
        }

        UpdateTrayStatus(snap, running);
        PushStateToWeb(force: false);
    }

    private void UpdateTrayStatus(DesktopSnapshot? snap, bool running)
    {
        string text = !running ? "PixelLyrics · 待机"
            : snap!.Stopping ? "PixelLyrics · 停止中"
            : !snap.DeviceReady ? "PixelLyrics · 等待设备"
            : snap.NeedsSource ? "PixelLyrics · 待选择歌词来源"
            : snap.Playback == "Playing" ? "PixelLyrics · 同步中"
            : "PixelLyrics · 等待播放";
        if (_tray.Text != text) _tray.Text = text.Length <= 63 ? text : text[..63];

        bool needsSource = running && snap is { NeedsSource: true };
        if (needsSource && !_notifiedNeedsSource)
        {
            _notifiedNeedsSource = true;
            StartTrayFlash();
            PlayNotificationSound();
        }
        else if (!needsSource && _notifiedNeedsSource)
        {
            _notifiedNeedsSource = false;
            StopTrayFlash();
        }
    }

    private void StartTrayFlash()
    {
        if (!_flashTimer.IsEnabled) _flashTimer.Start();
    }

    private void StopTrayFlash()
    {
        if (_flashTimer.IsEnabled) _flashTimer.Stop();
        _flashState = false;
        _tray.Icon = _trayIcon;
    }

    private static void PlayNotificationSound()
    {
        try
        {
            using var stream = Assembly.GetExecutingAssembly().GetManifestResourceStream("PixelLyrics.Notification.wav");
            if (stream is null) return;
            using var player = new SoundPlayer(stream);
            player.Play();
        }
        catch { }
    }

    private void PushStateToWeb(bool force)
    {
        if (!_webReady || _webView.CoreWebView2 is null) return;

        var snap = _session?.Latest;
        bool running = snap is { Running: true };
        DeviceDiagnostics device;
        lock (_stateLock) device = running && snap?.Device is not null ? snap.Device : _idleDevice;

        string? songId = snap?.Song?.Id;
        long attemptId = snap?.AttemptId ?? 0;
        bool includeLines = force || songId != _lastPushedSongId || attemptId != _lastPushedLyricsKey;
        if (includeLines)
        {
            _lastPushedSongId = songId;
            _lastPushedLyricsKey = attemptId;
        }

        string[] logsSnapshot;
        lock (_logLock) logsSnapshot = _logs.ToArray();

        var payload = new
        {
            type = "state",
            running,
            stopping = snap?.Stopping ?? false,
            playback = running ? snap!.Playback : "Stopped",
            title = snap?.Title,
            artist = snap?.Artist,
            album = snap?.Album,
            song = snap?.Song is { } s ? new { s.Id, s.Title, s.Artist, s.Album, durationSec = s.Duration.TotalSeconds } : null,
            track = snap?.Track is { } t ? new { t.RunId, t.Generation, t.SongId, t.Revision } : null,
            positionMs = snap?.PositionMs ?? 0,
            durationMs = snap?.DurationMs ?? 0,
            check = running ? snap!.Check : "未运行",
            display = running ? snap!.Display : "待机中",
            busy = snap?.Busy ?? false,
            settled = snap?.Settled ?? false,
            needsSource = snap?.NeedsSource ?? false,
            trial = snap?.Trial ?? false,
            source = snap?.Source?.ToString(),
            lyricsPlatform = snap?.LyricsPlatform?.ToString(),
            lyricsProvider = snap?.LyricsProvider,
            fallbackUsed = snap?.FallbackUsed ?? false,
            sourceNotice = snap?.SourceNotice ?? "",
            currentFrameText = snap?.CurrentFrameText,
            screenTextEffect = snap?.ScreenTextEffect ?? "static",
            screenMode = running ? (snap?.ScreenMode ?? "idle") : "idle",
            activeClockStyle = running ? (snap?.ActiveClockStyle ?? _settings.ClockStyle) : _settings.ClockStyle,
            activeSongTheme = snap?.ActiveSongTheme is { } th ? new
            {
                id = th.Id,
                label = th.Label,
                reason = th.Reason,
                screenColorHex = th.ScreenColorHex,
                lightColorHex = th.LightColorHex,
                lightMode = th.LightMode,
                lightSpeed = th.LightSpeed,
                custom = th.Custom
            } : null,
            activeLineIndex = snap?.ActiveLineIndex ?? -1,
            liveLines = includeLines ? (snap?.LiveLines ?? Array.Empty<LiveLyricLine>()) : null,
            linesUpdated = includeLines,
            mapping = snap?.Mapping is { } m ? new { platform = m.Platform.ToString(), m.SongId } : null,
            device = new
            {
                device.Connected,
                device.Status,
                device.ReasonCode,
                device.Detail,
                device.DevicePath,
                device.EndpointCount,
                device.CandidateCount,
                device.SuccessfulWrites,
                device.ConsecutiveFailures,
                device.LastError
            },
            settings = BuildSettingsDto(),
            diagnostics = new
            {
                runId = snap?.RunId.ToString("N")[..8] ?? "—",
                parameterVersion = snap?.ParameterVersion ?? 0,
                settingsPath = _settingsPath,
                logsPath = SafetyLog.DirectoryPath,
                logs = logsSnapshot
            }
        };

        string json = JsonSerializer.Serialize(payload, JsonOpts);
        if (!force && json == _lastPushedStateHash) return;
        _lastPushedStateHash = json;
        try { _webView.CoreWebView2.PostWebMessageAsJson(json); } catch { }
    }

    private object BuildSettingsDto() => new
    {
        autoRun = _settings.AutoRun,
        authorized = _settings.Authorized,
        displayContentMode = _settings.DisplayContentMode.ToString(),
        autoSongTheme = _settings.AutoSongTheme,
        scrollLongTitle = _settings.ScrollLongTitle,
        savedThemeCount = _settings.SongThemes.Count,
        mode = _settings.Mode.ToString(),
        offsetMs = _settings.OffsetMs,
        displayWidthUnits = _settings.DisplayWidthUnits,
        pageHoldMs = _settings.PageHoldMs,
        paginationMode = _settings.PaginationMode.ToString(),
        crossPlatformFallback = _settings.CrossPlatformFallback,
        clockStyle = _settings.ClockStyle,
        idleClockEnabled = _settings.IdleClockEnabled,
        idleClockDelayMs = _settings.IdleClockDelayMs,
        trackIntroEnabled = _settings.TrackIntroEnabled,
        trackIntroHoldMs = _settings.TrackIntroHoldMs,
        noLyricsTitleHoldMs = _settings.NoLyricsTitleHoldMs,
        pollIntervalMs = _settings.PollIntervalMs,
        trackSettleMs = _settings.TrackSettleMs,
        requestTimeoutMs = _settings.RequestTimeoutMs,
        themePreference = _settings.ThemePreference,
        systemTheme = IsSystemLightTheme() ? "light" : "dark",
        screenColorHex = _settings.ScreenColorHex,
        syncAtmosphereLight = _settings.SyncAtmosphereLight,
        lightMode = _settings.LightMode,
        lightColorHex = _settings.LightColorHex,
        lightSpeed = _settings.LightSpeed,
        loginStartup = SafeReadLoginStartup()
    };

    private bool SafeReadLoginStartup()
    {
        try { return _loginStartup.ReadEnabled(); }
        catch { return false; }
    }

    private void PostEvent(string eventName, object data)
    {
        if (!_webReady || _webView.CoreWebView2 is null) return;
        try
        {
            _webView.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new { type = "event", name = eventName, data }, JsonOpts));
        }
        catch { }
    }

    private void Reply(string id, bool ok, object? data = null, string? error = null)
    {
        if (!_webReady || _webView.CoreWebView2 is null) return;
        try
        {
            _webView.CoreWebView2.PostWebMessageAsJson(JsonSerializer.Serialize(new { type = "reply", id, ok, data, error }, JsonOpts));
        }
        catch { }
    }

    private async void OnWebMessageReceived(object? sender, CoreWebView2WebMessageReceivedEventArgs e)
    {
        string id = "";
        try
        {
            using var doc = JsonDocument.Parse(e.WebMessageAsJson);
            var root = doc.RootElement;
            if (!root.TryGetProperty("action", out var actionEl)) return;
            string action = actionEl.GetString() ?? "";
            id = root.TryGetProperty("id", out var idEl) ? idEl.GetString() ?? "" : "";
            JsonElement payload = root.TryGetProperty("payload", out var p) ? p.Clone() : default;

            object? result = await HandleCommandAsync(action, payload);
            Reply(id, true, result);
            PushStateToWeb(force: true);
        }
        catch (Exception ex)
        {
            Reply(id, false, error: ex.Message);
        }
    }

    private async Task<object?> HandleCommandAsync(string action, JsonElement payload)
    {
        switch (action)
        {
            case "getState":
                PushStateToWeb(force: true);
                return new { ok = true };

            case "start":
                if (payload.ValueKind == JsonValueKind.Object && payload.TryGetProperty("authorize", out var auth) && auth.GetBoolean())
                    _settings.Authorized = true;
                if (!_settings.Authorized) throw new InvalidOperationException("请先同意联网获取歌词与 USB 输出授权。");
                StartFollowSession();
                return new { started = true };

            case "stop":
                await StopFollowSessionAsync();
                return new { stopped = true };

            case "recheck":
                if (_session is null || !_session.Latest.Running) return new { queued = false };
                bool queued = _session.QueueRecheck(_session.Latest.Track, _session.Clock.Elapsed);
                return new { queued };

            case "updateSettings":
                await ApplySettingsPatchAsync(payload);
                return BuildSettingsDto();

            case "hardware":
                return await HandleHardwareCommandAsync(payload);

            case "rerollSongTheme":
                return HandleRerollSongTheme();

            case "saveSongTheme":
                return HandleSaveSongTheme(payload);

            case "resetSongTheme":
                return HandleResetSongTheme();

            case "searchSources":
                return await SearchSourcesAsync(payload);

            case "trialSource":
                return await ApplySourceSelectionAsync(payload, trial: true);

            case "confirmSource":
                return await ApplySourceSelectionAsync(payload, trial: false);

            case "forgetSource":
                return await ForgetSourceAsync(payload);

            case "getHistory":
                return GetHistoryDto();

            case "hideHistory":
                if (payload.TryGetProperty("keys", out var keysEl) && keysEl.ValueKind == JsonValueKind.Array)
                {
                    var keys = keysEl.EnumerateArray().Select(x => x.GetString() ?? "").Where(x => x.Length > 0).ToArray();
                    SourceHistory.Hide(_settingsPath, keys);
                }
                return GetHistoryDto();

            case "removeHistory":
                {
                    var playback = Enum.Parse<MusicPlayer>(payload.GetProperty("playback").GetString()!, ignoreCase: true);
                    var songEl = payload.GetProperty("song");
                    var song = new SongIdentity(
                        songEl.GetProperty("title").GetString()!,
                        songEl.GetProperty("artist").GetString()!,
                        songEl.GetProperty("album").GetString() ?? "",
                        TimeSpan.FromSeconds(songEl.GetProperty("durationSec").GetDouble()));
                    SourceHistory.Forget(_settingsPath, playback, song);
                    string mapKey = LyricSourceMappings.Key(playback, song.Id);
                    lock (ProbeSettings.FileSync)
                    {
                        var disk = ProbeSettings.Load(_settingsPath);
                        disk.SourceMappings.Remove(mapKey);
                        disk.Save(_settingsPath);
                        _settings.SourceMappings.Remove(mapKey);
                    }
                    _session?.RememberSource(mapKey, null);
                    return GetHistoryDto();
                }

            case "clearLogs":
                lock (_logLock) _logs.Clear();
                return new { cleared = true };

            case "openLogsFolder":
                Directory.CreateDirectory(SafetyLog.DirectoryPath);
                Process.Start(new ProcessStartInfo("explorer.exe", SafetyLog.DirectoryPath) { UseShellExecute = true });
                return new { opened = true };

            case "minimizeToTray":
                Hide();
                ShowInTaskbar = false;
                return new { hidden = true };

            case "exitApp":
                _ = Dispatcher.InvokeAsync(ExitAppAsync);
                return new { exiting = true };

            default:
                throw new InvalidOperationException($"未知指令：{action}");
        }
    }

    private async Task ApplySettingsPatchAsync(JsonElement patch)
    {
        if (patch.ValueKind != JsonValueKind.Object) return;
        bool themeChanged = false;
        bool? loginStartupNext = null;

        if (patch.TryGetProperty("displayContentMode", out var v))
            _settings.DisplayContentMode = Enum.Parse<DisplayContentMode>(v.GetString()!, ignoreCase: true);
        if (patch.TryGetProperty("autoSongTheme", out v)) _settings.AutoSongTheme = v.GetBoolean();
        if (patch.TryGetProperty("scrollLongTitle", out v)) _settings.ScrollLongTitle = v.GetBoolean();
        if (patch.TryGetProperty("mode", out v))
        {
            _settings.Mode = Enum.Parse<PlayerMode>(v.GetString()!, ignoreCase: true);
            if (_settings.Mode != PlayerMode.Auto)
                _settings.Player = _settings.Mode == PlayerMode.NetEaseMusic ? MusicPlayer.NetEaseMusic : MusicPlayer.QQMusic;
        }
        if (patch.TryGetProperty("offsetMs", out v)) _settings.OffsetMs = Math.Clamp(v.GetInt32(), -5000, 5000);
        if (patch.TryGetProperty("displayWidthUnits", out v)) _settings.DisplayWidthUnits = Math.Clamp(v.GetInt32(), 8, 64);
        if (patch.TryGetProperty("pageHoldMs", out v)) _settings.PageHoldMs = Math.Clamp(v.GetInt32(), 500, 10000);
        if (patch.TryGetProperty("paginationMode", out v)) _settings.PaginationMode = Enum.Parse<LyricPaginationMode>(v.GetString()!, ignoreCase: true);
        if (patch.TryGetProperty("crossPlatformFallback", out v)) _settings.CrossPlatformFallback = v.GetBoolean();
        if (patch.TryGetProperty("clockStyle", out v)) _settings.ClockStyle = Math.Clamp(v.GetInt32(), 1, 11);
        if (patch.TryGetProperty("idleClockEnabled", out v)) _settings.IdleClockEnabled = v.GetBoolean();
        if (patch.TryGetProperty("idleClockDelayMs", out v)) _settings.IdleClockDelayMs = Math.Clamp(v.GetInt32(), 1000, 60000);
        if (patch.TryGetProperty("trackIntroEnabled", out v)) _settings.TrackIntroEnabled = v.GetBoolean();
        if (patch.TryGetProperty("trackIntroHoldMs", out v)) _settings.TrackIntroHoldMs = Math.Clamp(v.GetInt32(), 1000, 15000);
        if (patch.TryGetProperty("noLyricsTitleHoldMs", out v)) _settings.NoLyricsTitleHoldMs = Math.Clamp(v.GetInt32(), 1000, 60000);
        if (patch.TryGetProperty("pollIntervalMs", out v)) _settings.PollIntervalMs = Math.Clamp(v.GetInt32(), 100, 1000);
        if (patch.TryGetProperty("trackSettleMs", out v)) _settings.TrackSettleMs = Math.Clamp(v.GetInt32(), 200, 5000);
        if (patch.TryGetProperty("requestTimeoutMs", out v)) _settings.RequestTimeoutMs = Math.Clamp(v.GetInt32(), 2000, 30000);
        if (patch.TryGetProperty("autoRun", out v)) _settings.AutoRun = v.GetBoolean();
        if (patch.TryGetProperty("authorized", out v)) _settings.Authorized = v.GetBoolean();
        if (patch.TryGetProperty("themePreference", out v)) { _settings.ThemePreference = v.GetString() ?? "system"; themeChanged = true; }
        if (patch.TryGetProperty("screenColorHex", out v)) _settings.ScreenColorHex = ProbeSettings.NormalizeHex(v.GetString());
        if (patch.TryGetProperty("syncAtmosphereLight", out v)) _settings.SyncAtmosphereLight = v.GetBoolean();
        if (patch.TryGetProperty("lightMode", out v)) _settings.LightMode = Math.Clamp(v.GetInt32(), 1, 6);
        if (patch.TryGetProperty("lightColorHex", out v)) _settings.LightColorHex = ProbeSettings.NormalizeHex(v.GetString());
        if (patch.TryGetProperty("lightSpeed", out v)) _settings.LightSpeed = Math.Clamp(v.GetInt32(), 1, 16);
        if (patch.TryGetProperty("loginStartup", out v)) loginStartupNext = v.GetBoolean();

        SaveSettingsSafe();
        if (loginStartupNext is bool enableLogin) _loginStartup.Apply(enableLogin);
        if (themeChanged) ApplyTitleBarTheme();

        if (_session is { Latest.Running: true })
            await _session.QueueParametersReplace(DesktopParameters.From(_settings));
    }

    private async Task<object> HandleHardwareCommandAsync(JsonElement payload)
    {
        string kind = payload.GetProperty("kind").GetString() ?? "";
        int? style = payload.TryGetProperty("style", out var sEl) && sEl.ValueKind == JsonValueKind.Number ? sEl.GetInt32() : null;
        string? colorHex = payload.TryGetProperty("colorHex", out var cEl) && cEl.ValueKind == JsonValueKind.String ? ProbeSettings.NormalizeHex(cEl.GetString()) : null;
        bool syncAtm = payload.TryGetProperty("syncAtmosphere", out var saEl) && saEl.GetBoolean();
        int? lightMode = payload.TryGetProperty("lightMode", out var lmEl) && lmEl.ValueKind == JsonValueKind.Number ? lmEl.GetInt32() : null;
        int? lightSpeed = payload.TryGetProperty("lightSpeed", out var lsEl) && lsEl.ValueKind == JsonValueKind.Number ? lsEl.GetInt32() : null;

        // 同步保存偏好值
        bool saveNeeded = false;
        if (kind == "showClock" && style is >= 1 and <= 11) { _settings.ClockStyle = style.Value; saveNeeded = true; }
        if (kind == "setScreenColor" && colorHex is not null) { _settings.ScreenColorHex = colorHex; _settings.SyncAtmosphereLight = syncAtm; saveNeeded = true; }
        if (kind == "setLight" && colorHex is not null)
        {
            if (lightMode is >= 1 and <= 6) _settings.LightMode = lightMode.Value;
            if (lightSpeed is >= 1 and <= 16) _settings.LightSpeed = lightSpeed.Value;
            _settings.LightColorHex = colorHex;
            saveNeeded = true;
        }
        if (saveNeeded) SaveSettingsSafe();

        if (_session is { Latest.Running: true })
        {
            var cmd = new HardwareCommand(kind, style, colorHex, syncAtm, lightMode, lightSpeed);
            bool ok = await _session.QueueHardwareCommand(cmd);
            return new { ok, device = _session.Latest.Device };
        }

        // 未运行跟随循环时直接执行一次性 HID 命令
        return await Task.Run<object>(() =>
        {
            var diag = ScreenOutput.ProbeDiagnostics();
            lock (_stateLock) _idleDevice = diag;
            if (kind == "reconnect") return new { ok = diag.Connected, device = diag };
            var screen = ScreenOutput.Enumerate(true);
            if (screen is null) return new { ok = false, device = diag };
            bool ok = kind switch
            {
                "testScreen" => screen.Test(),
                "clearScreen" => screen.ClearLyrics(force: true),
                "showClock" => screen.ShowClock(style ?? _settings.ClockStyle),
                "setScreenColor" => colorHex is not null && screen.SetScreenColor(RgbColor.FromHex(colorHex), syncAtm),
                "setLight" => colorHex is not null && screen.SetLight((LightMode)(lightMode ?? _settings.LightMode), RgbColor.FromHex(colorHex), (byte)Math.Clamp(lightSpeed ?? _settings.LightSpeed, 1, 16)),
                "showSpectrum" => screen.ShowSpectrum(style ?? 1),
                _ => false
            };
            var after = screen.GetDiagnostics();
            lock (_stateLock) _idleDevice = after;
            return new { ok, device = after };
        });
    }

    private object HandleRerollSongTheme()
    {
        var snap = _session?.Latest;
        if (snap is null || string.IsNullOrWhiteSpace(snap.Title))
            throw new InvalidOperationException("当前没有正在播放的歌曲。");
        string key = SongThemeEngine.SongKey(snap.Title, snap.Artist);
        var current = snap.ActiveSongTheme ?? SongThemeEngine.Resolve(snap.Title, snap.Artist, snap.Album, _settings.SongThemes);
        var next = SongThemeEngine.NextPreset(current.Id);
        var saved = SongThemeEngine.ToSaved(next);
        _settings.SongThemes[key] = saved;
        SaveSettingsSafe();
        _session?.QueueSongThemeUpdate(key, saved);
        return new { theme = next };
    }

    private object HandleSaveSongTheme(JsonElement payload)
    {
        var snap = _session?.Latest;
        if (snap is null || string.IsNullOrWhiteSpace(snap.Title))
            throw new InvalidOperationException("当前没有正在播放的歌曲。");
        string key = SongThemeEngine.SongKey(snap.Title, snap.Artist);
        string screenHex = ProbeSettings.NormalizeHex(payload.GetProperty("screenColorHex").GetString());
        string lightHex = payload.TryGetProperty("lightColorHex", out var lh) && lh.ValueKind == JsonValueKind.String
            ? ProbeSettings.NormalizeHex(lh.GetString()) : screenHex;
        int lightMode = Math.Clamp(payload.GetProperty("lightMode").GetInt32(), 1, 6);
        int lightSpeed = payload.TryGetProperty("lightSpeed", out var ls) && ls.ValueKind == JsonValueKind.Number
            ? Math.Clamp(ls.GetInt32(), 1, 16) : 8;
        string label = payload.TryGetProperty("label", out var lb) && lb.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(lb.GetString())
            ? lb.GetString()!.Trim() : "专属方案";
        string themeId = payload.TryGetProperty("themeId", out var tid) && tid.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(tid.GetString())
            ? tid.GetString()!.Trim() : "custom";

        var saved = new SavedSongTheme(themeId, label, screenHex, lightHex, lightMode, lightSpeed);
        _settings.SongThemes[key] = saved;
        SaveSettingsSafe();
        _session?.QueueSongThemeUpdate(key, saved);
        return new { saved = true };
    }

    private object HandleResetSongTheme()
    {
        var snap = _session?.Latest;
        if (snap is null || string.IsNullOrWhiteSpace(snap.Title))
            throw new InvalidOperationException("当前没有正在播放的歌曲。");
        string key = SongThemeEngine.SongKey(snap.Title, snap.Artist);
        _settings.SongThemes.Remove(key);
        SaveSettingsSafe();
        _session?.QueueSongThemeUpdate(key, null);
        return new { reset = true };
    }

    private async Task<object> SearchSourcesAsync(JsonElement payload)
    {
        var platform = Enum.Parse<MusicPlayer>(payload.GetProperty("platform").GetString()!, ignoreCase: true);
        string query = (payload.GetProperty("query").GetString() ?? "").Trim();
        if (string.IsNullOrWhiteSpace(query)) return new { candidates = Array.Empty<object>() };

        var snapSong = _session?.Latest.Song;
        SongIdentity song = payload.TryGetProperty("song", out var songEl) && songEl.ValueKind == JsonValueKind.Object
            ? new SongIdentity(
                songEl.GetProperty("title").GetString()!,
                songEl.GetProperty("artist").GetString() ?? "",
                songEl.GetProperty("album").GetString() ?? "",
                TimeSpan.FromSeconds(songEl.GetProperty("durationSec").GetDouble()))
            : snapSong ?? new SongIdentity(query, "", "", TimeSpan.FromMinutes(3));

        return await Task.Run(async () =>
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(_settings.RequestTimeoutMs));
            var detailsList = new List<SongDetails>();
            string? linkId = LyricSourceMappings.ParseLink(query, platform);

            if (platform == MusicPlayer.NetEaseMusic)
            {
                using var client = new NetEaseLyricsClient(_settings.RequestTimeoutMs);
                if (_session is not null) client.Recovery = _session.Recoveries[platform];
                string[] ids = linkId is not null ? [linkId] : await client.SearchIdsAsync(query, cts.Token);
                foreach (string id in ids.Take(8))
                {
                    try { detailsList.Add(await client.GetDetailsAsync(id, cts.Token)); }
                    catch (CandidateMetadataException) { }
                }
            }
            else
            {
                using var client = new OnlineLyricsClient(_settings.RequestTimeoutMs);
                if (_session is not null) client.Recovery = _session.Recoveries[platform];
                string[] mids = linkId is not null
                    ? [linkId]
                    : (await client.SearchAsync(query, cts.Token)).Select(s => s.Mid).Distinct().Take(8).ToArray();
                foreach (string mid in mids)
                {
                    try { detailsList.Add(await client.GetDetailsAsync(mid, cts.Token)); }
                    catch (CandidateMetadataException) { }
                }
            }

            var evaluated = detailsList.Select(d => SongMatcher.EvaluateTrial(d, song.Title, song.Artist, song.Album, song.Duration.TotalSeconds));
            var ranked = LyricSourceMappings.RankCandidates(evaluated, song);
            return new
            {
                candidates = ranked.Select(r => new
                {
                    songId = r.Details.Mid,
                    title = r.Details.Title,
                    singers = string.Join(" / ", r.Details.Singers),
                    album = r.Details.Album,
                    durationSec = r.Details.Interval,
                    accepted = r.Category == MatchCategory.Accepted,
                    reason = r.Reason,
                    platform = platform.ToString()
                }).ToArray()
            };
        });
    }

    private async Task<object> ApplySourceSelectionAsync(JsonElement payload, bool trial)
    {
        var platform = Enum.Parse<MusicPlayer>(payload.GetProperty("platform").GetString()!, ignoreCase: true);
        string songId = payload.GetProperty("songId").GetString()!;
        var mapping = new LyricSourceMapping(platform, songId);

        var snap = _session?.Latest;
        if (snap is null || !snap.Running || snap.Track is null || snap.Song is null || snap.Source is null)
            throw new InvalidOperationException("当前没有正在同步的曲目，无法应用来源。");

        var doc = await Task.Run(async () =>
        {
            using var cts = new CancellationTokenSource(TimeSpan.FromMilliseconds(_settings.RequestTimeoutMs));
            if (platform == MusicPlayer.NetEaseMusic)
            {
                using var client = new NetEaseLyricsClient(_settings.RequestTimeoutMs);
                client.Recovery = _session!.Recoveries[platform];
                return (await client.FetchAsync(songId, cts.Token)).Document;
            }
            else
            {
                using var client = new OnlineLyricsClient(_settings.RequestTimeoutMs);
                client.Recovery = _session!.Recoveries[platform];
                return (await client.FetchAsync(songId, cts.Token)).Document;
            }
        });

        bool applied = await _session!.QueueSource(new SourceChoice(snap.Track, snap.Song, snap.Source.Value, mapping, doc, trial));
        if (!applied) throw new InvalidOperationException(trial ? "试用未生效（可能已切歌或设备未就绪）。" : "保存来源未生效。");
        return new { applied = true };
    }

    private async Task<object> ForgetSourceAsync(JsonElement payload)
    {
        var snap = _session?.Latest;
        if (snap is { Running: true, Track: not null, Song: not null, Source: not null })
        {
            bool ok = await _session!.QueueSource(new SourceChoice(snap.Track, snap.Song, snap.Source.Value, null, null, false));
            return new { ok };
        }
        return new { ok = false };
    }

    private object GetHistoryDto()
    {
        try
        {
            var entries = SourceHistory.ForDisplay(SourceHistory.Read(_settingsPath));
            return new
            {
                entries = entries.Select(e => new
                {
                    key = LyricSourceMappings.Key(e.Playback, e.Song.Id),
                    playback = e.Playback.ToString(),
                    song = new { e.Song.Id, e.Song.Title, e.Song.Artist, e.Song.Album, durationSec = e.Song.Duration.TotalSeconds },
                    mapping = e.Mapping is { } m ? new { platform = m.Platform.ToString(), m.SongId } : null,
                    confirmed = e.Confirmed,
                    updated = e.Updated.ToString("yyyy-MM-dd HH:mm")
                }).ToArray()
            };
        }
        catch { return new { entries = Array.Empty<object>() }; }
    }

    private void OnDesktopLog(string line)
    {
        string entry = $"[{DateTime.Now:HH:mm:ss}] {line}";
        lock (_logLock)
        {
            _logs.Add(entry);
            if (_logs.Count > MaxLogs) _logs.RemoveAt(0);
        }
    }

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs e)
    {
        if (e.Mode == PowerModes.Suspend) _session?.Lifecycle.Pause();
        else if (e.Mode == PowerModes.Resume) _session?.Lifecycle.Resume();
    }

    private void OnUserPreferenceChanged(object sender, UserPreferenceChangedEventArgs e)
    {
        if (e.Category == UserPreferenceCategory.General)
            Dispatcher.BeginInvoke(() => { ApplyTitleBarTheme(); PushStateToWeb(force: true); });
    }

    private IntPtr WndProc(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
    {
        if (msg == WmDeviceChange)
        {
            _session?.Lifecycle.DeviceChanged();
            _lastIdleDeviceProbe = DateTimeOffset.MinValue;
        }
        else if (msg == WmQueryEndSession || msg == WmEndSession)
        {
            _session?.Lifecycle.EndSession();
        }
        return IntPtr.Zero;
    }

    private void RegisterHidNotifications(IntPtr hwnd)
    {
        try
        {
            var filter = new DevBroadcastDeviceInterface
            {
                Size = Marshal.SizeOf<DevBroadcastDeviceInterface>(),
                DeviceType = 5, // DBT_DEVTYP_DEVICEINTERFACE
                ClassGuid = new Guid("4D1E55B2-F16F-11CF-88CB-001111000030") // GUID_DEVINTERFACE_HID
            };
            IntPtr buffer = Marshal.AllocHGlobal(filter.Size);
            try
            {
                Marshal.StructureToPtr(filter, buffer, false);
                _hidNotifyHandle = RegisterDeviceNotification(hwnd, buffer, 0);
            }
            finally { Marshal.FreeHGlobal(buffer); }
        }
        catch { }
    }

    private static Drawing.Icon CreateTransparentIcon()
    {
        using var bmp = new Drawing.Bitmap(16, 16);
        return Drawing.Icon.FromHandle(bmp.GetHicon());
    }

    public void Dispose()
    {
        if (_disposed) return;
        _disposed = true;
        _wakeWaitHandle?.Unregister(null);
        _wakeWaitHandle = null;
        Program.DesktopLog -= OnDesktopLog;
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        SystemEvents.UserPreferenceChanged -= OnUserPreferenceChanged;
        _uiTimer.Stop();
        _flashTimer.Stop();
        if (_hidNotifyHandle != IntPtr.Zero)
        {
            UnregisterDeviceNotification(_hidNotifyHandle);
            _hidNotifyHandle = IntPtr.Zero;
        }
        _hwndSource?.RemoveHook(WndProc);
        _tray.Visible = false;
        _tray.Dispose();
        _trayIcon.Dispose();
        _blankIcon.Dispose();
        _webView.Dispose();
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct DevBroadcastDeviceInterface
    {
        public int Size;
        public int DeviceType;
        public int Reserved;
        public Guid ClassGuid;
        public short Name;
    }

    [DllImport("user32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern IntPtr RegisterDeviceNotification(IntPtr hRecipient, IntPtr notificationFilter, int flags);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnregisterDeviceNotification(IntPtr handle);

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int attrValue, int attrSize);
}
