using System.Diagnostics;
using System.Runtime.InteropServices;
using PixelLyrics.Core;
using Windows.Media.Control;
using Microsoft.Win32;

namespace PixelLyrics.Probe;

internal sealed record MediaSnapshot(SongIdentity Song, TimeSpan Position, TimeSpan Start,
    TimeSpan End, DateTimeOffset Updated, GlobalSystemMediaTransportControlsSessionPlaybackStatus Status,
    double Rate, long Revision, bool Stable, TimeSpan TimelineAgeAtSample, long SampleTimestamp, string? SourceSongId = null,
    MusicPlayer Player = MusicPlayer.QQMusic, bool DurationLagSuspected = false)
{
    public TimeSpan TimelineAge => TimelineAgeAtSample + Stopwatch.GetElapsedTime(SampleTimestamp);

    // 仅在时间戳异常/远超曲目总长时视为真正过期，避免播放超过 5 秒未重推时间戳就中断歌词。
    public bool IsStale
    {
        get
        {
            if (Updated == default) return true;
            var age = TimelineAge;
            if (age < TimeSpan.FromSeconds(-2)) return true;
            if (Status == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused) return false;
            var duration = End > Start ? End - Start : TimeSpan.Zero;
            var maxAge = duration > TimeSpan.Zero ? duration + TimeSpan.FromSeconds(30) : TimeSpan.FromMinutes(15);
            return age > maxAge;
        }
    }

    public TimeSpan? GetPosition(bool extrapolateWhenChanging = false)
    {
        if (!Stable) return null;
        if (Status == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Paused)
            return Position;
        if (Updated == default) return null;
        var elapsed = TimelineAge;
        if (elapsed < TimeSpan.FromSeconds(-2)) return null;
        if (elapsed < TimeSpan.Zero) elapsed = TimeSpan.Zero;
        if (IsStale) return null;
        bool shouldExtrapolate = Status == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing
            || (extrapolateWhenChanging && Status == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Changing);
        if (!shouldExtrapolate) return Position;
        if (!double.IsFinite(Rate) || Rate < 0) return null;
        double ticks = Position.Ticks + elapsed.Ticks * Rate;
        return TimeSpan.FromTicks((long)Math.Clamp(ticks, Start.Ticks, End.Ticks));
    }
}

internal sealed class MediaProbe : IDisposable
{
    private readonly GlobalSystemMediaTransportControlsSessionManager manager;
    private GlobalSystemMediaTransportControlsSession? selected;
    private int resumePending;
    private long revision;
    private MusicPlayer player;
    internal PlayerMode Mode { get; set; }
    private readonly PlayerSelector selector = new();
    private readonly Stopwatch clock = Stopwatch.StartNew();
    private readonly SemaphoreSlim reads = new(1, 1);
    private string? lastTrackKey;
    private TimeSpan lastTrackEnd;
    internal string Notice => selector.Notice;
    internal string UnavailableReason
    {
        get
        {
            if (selector.Bound is null) return selector.Notice;
            var sessions = SafeGetSessions();
            int count = sessions.Count(s => SafeMatches(s, player));
            return count == 0 ? $"{player.DisplayName()}未检测到播放会话；请确认播放器已打开"
                : count > 1 ? $"{player.DisplayName()}检测到 {count} 个会话；正在等待唯一播放会话"
                : $"{player.DisplayName()}会话或进度不可用；请确认进度组件兼容";
        }
    }

    public MediaProbe(GlobalSystemMediaTransportControlsSessionManager manager, MusicPlayer player = MusicPlayer.QQMusic)
    {
        this.manager = manager;
        this.player = player;
        Mode = player.Mode();
        var sessions = SafeGetSessions();
        Console.WriteLine($"媒体会话：{sessions.Count}");
        foreach (var session in sessions) Console.WriteLine($"  AppId={SafeAppId(session)}");
        var matches = FilterPlayerSessions(sessions, player);
        if (matches.Length == 1)
        {
            selected = matches[0];
            TrySubscribe(selected);
        }
        else Console.WriteLine($"{player.DisplayName()}匹配数为 {matches.Length}，不自动选择或绑定歌词。");
        SystemEvents.PowerModeChanged += OnPowerModeChanged;
    }

    private IReadOnlyList<GlobalSystemMediaTransportControlsSession> SafeGetSessions()
    {
        try { return manager.GetSessions() ?? Array.Empty<GlobalSystemMediaTransportControlsSession>(); }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or NullReferenceException)
        { return Array.Empty<GlobalSystemMediaTransportControlsSession>(); }
    }

    private static string SafeAppId(GlobalSystemMediaTransportControlsSession? session)
    {
        if (session is null) return string.Empty;
        try { return session.SourceAppUserModelId ?? string.Empty; }
        catch (Exception ex) when (ex is COMException or InvalidOperationException) { return string.Empty; }
    }

    private static bool SafeMatches(GlobalSystemMediaTransportControlsSession? session, MusicPlayer target)
    {
        string appId = SafeAppId(session);
        return appId.Length > 0 && target.Matches(appId);
    }

    private static GlobalSystemMediaTransportControlsSessionPlaybackInfo? SafeGetPlaybackInfo(GlobalSystemMediaTransportControlsSession? session)
    {
        if (session is null) return null;
        try { return session.GetPlaybackInfo(); }
        catch (Exception ex) when (ex is COMException or InvalidOperationException) { return null; }
    }

    private static GlobalSystemMediaTransportControlsSession[] FilterPlayerSessions(
        IReadOnlyList<GlobalSystemMediaTransportControlsSession> sessions, MusicPlayer target)
    {
        var matches = sessions.Where(s => SafeMatches(s, target)).ToArray();
        if (matches.Length <= 1) return matches;
        // 若存在多个同名会话（例如浏览器标签/残留进程），优先收敛到唯一正在播放的会话。
        var playing = matches.Where(s => SafeGetPlaybackInfo(s)?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing).ToArray();
        return playing.Length == 1 ? playing : matches;
    }

    private void TrySubscribe(GlobalSystemMediaTransportControlsSession? session)
    {
        if (session is null) return;
        try { session.MediaPropertiesChanged += OnMediaChanged; }
        catch (Exception ex) when (ex is COMException or InvalidOperationException) { }
    }

    private void TryUnsubscribe(GlobalSystemMediaTransportControlsSession? session)
    {
        if (session is null) return;
        try { session.MediaPropertiesChanged -= OnMediaChanged; }
        catch (Exception ex) when (ex is COMException or InvalidOperationException) { }
    }

    private void OnPowerModeChanged(object sender, PowerModeChangedEventArgs args)
    {
        if (args.Mode != PowerModes.Resume) return;
        Interlocked.Increment(ref revision);
        Interlocked.Exchange(ref resumePending, 1);
    }

    internal static T? SelectSession<T>(T? current, T[] matches, bool afterResume) where T : class =>
        matches.Length == 1 && (afterResume || Equals(current, matches[0])) ? matches[0] : null;

    // 仅记录属性变化信号；不再无条件递增 revision，避免封面加载等无关事件清空当前歌词。
    private void OnMediaChanged(GlobalSystemMediaTransportControlsSession sender, MediaPropertiesChangedEventArgs args) { }

    public async Task<MediaSnapshot?> ReadAsync(CancellationToken cancellationToken)
    {
        await reads.WaitAsync(cancellationToken);
        try { return await ReadCoreAsync(cancellationToken); }
        finally { reads.Release(); }
    }

    private async Task<MediaSnapshot?> ReadCoreAsync(CancellationToken cancellationToken)
    {
        var sessions = SafeGetSessions();
        bool Playing(MusicPlayer source) => sessions.Any(s => SafeMatches(s, source)
            && SafeGetPlaybackInfo(s)?.PlaybackStatus == GlobalSystemMediaTransportControlsSessionPlaybackStatus.Playing);
        var source = selector.Observe(Mode, Playing(MusicPlayer.QQMusic), Playing(MusicPlayer.NetEaseMusic), clock.Elapsed);
        if (source is null) return null;
        if (player != source) { player = source.Value; Interlocked.Exchange(ref resumePending, 1); }
        var matches = FilterPlayerSessions(SafeGetSessions(), player);
        if (matches.Length != 1 || selected is null || !SafeEquals(selected, matches[0]))
            Interlocked.Exchange(ref resumePending, 1);
        if (Interlocked.Exchange(ref resumePending, 0) != 0)
        {
            TryUnsubscribe(selected);
            selected = SelectSession(selected, matches, afterResume: true);
            Interlocked.Increment(ref revision);
            if (selected is not null) TrySubscribe(selected);
            else Interlocked.Exchange(ref resumePending, 1);
        }
        var active = SelectSession(selected, matches, afterResume: false);
        if (active is null) return null;
        long before = Interlocked.Read(ref revision);
        try
        {
            var first = await active.TryGetMediaPropertiesAsync().AsTask(cancellationToken);
            if (first is null) return null;
            var timeline = active.GetTimelineProperties();
            if (timeline is null) return null;
            var timelineAge = DateTimeOffset.UtcNow - timeline.LastUpdatedTime;
            long sampleTimestamp = Stopwatch.GetTimestamp();
            var playback = active.GetPlaybackInfo();
            if (playback is null) return null;
            var second = await active.TryGetMediaPropertiesAsync().AsTask(cancellationToken);
            if (second is null) return null;

            string firstTitle = first.Title ?? string.Empty;
            string firstArtist = first.Artist ?? string.Empty;
            string firstAlbum = first.AlbumTitle ?? string.Empty;
            string secondTitle = second.Title ?? string.Empty;
            string secondArtist = second.Artist ?? string.Empty;
            string secondAlbum = second.AlbumTitle ?? string.Empty;
            var firstGenres = first.Genres ?? Array.Empty<string>();
            var secondGenres = second.Genres ?? Array.Empty<string>();

            bool stable = before == Interlocked.Read(ref revision)
                && (player != MusicPlayer.NetEaseMusic || MusicPlayers.NetEaseId(firstGenres) == MusicPlayers.NetEaseId(secondGenres))
                && firstTitle == secondTitle && firstArtist == secondArtist && firstAlbum == secondAlbum
                && !string.IsNullOrWhiteSpace(secondTitle)
                && timeline.StartTime >= TimeSpan.Zero && timeline.EndTime > timeline.StartTime
                && timeline.Position >= timeline.StartTime && timeline.Position <= timeline.EndTime;
            var duration = timeline.EndTime >= timeline.StartTime ? timeline.EndTime - timeline.StartTime : TimeSpan.Zero;

            // 检测切歌后歌名已更新但 EndTime 仍沿用上一首的短暂竞态窗口。
            string trackKey = player + "|" + secondTitle + "|" + secondArtist;
            bool durationLagSuspected = false;
            if (stable)
            {
                if (lastTrackKey is not null && lastTrackKey != trackKey
                    && lastTrackEnd > TimeSpan.Zero && timeline.EndTime == lastTrackEnd
                    && timeline.Position < TimeSpan.FromSeconds(3))
                {
                    durationLagSuspected = true;
                }
                else
                {
                    lastTrackKey = trackKey;
                    lastTrackEnd = timeline.EndTime;
                }
            }

            return new(new SongIdentity(secondTitle, secondArtist, secondAlbum, duration),
                timeline.Position, timeline.StartTime, timeline.EndTime, timeline.LastUpdatedTime,
                playback.PlaybackStatus, playback.PlaybackRate ?? 1d, before, stable, timelineAge, sampleTimestamp,
                player == MusicPlayer.NetEaseMusic ? MusicPlayers.NetEaseId(secondGenres) : null, player, durationLagSuspected);
        }
        catch (Exception ex) when (ex is COMException or InvalidOperationException or NullReferenceException)
        {
            Interlocked.Exchange(ref resumePending, 1);
            return null;
        }
    }

    private static bool SafeEquals(GlobalSystemMediaTransportControlsSession a, GlobalSystemMediaTransportControlsSession b)
    {
        try { return a.Equals(b); }
        catch (COMException) { return false; }
    }

    public bool IsCurrent(MediaSnapshot snapshot) => snapshot.Revision == Interlocked.Read(ref revision)
        && snapshot.Player == player
        && Volatile.Read(ref resumePending) == 0
        && selected is not null && FilterPlayerSessions(SafeGetSessions(), player) is var matches
        && matches.Length == 1 && SafeEquals(selected, matches[0]);

    public void Dispose()
    {
        SystemEvents.PowerModeChanged -= OnPowerModeChanged;
        TryUnsubscribe(selected);
    }
}
