using System.Net;
using System.Text.Json;
using System.Text.RegularExpressions;
using PixelLyrics.Core;

namespace PixelLyrics.OnlineProbe;

public sealed record LrclibMatch(SongDetails Details, VerifiedLyrics Lyrics);

public sealed class LrclibLyricsClient : IDisposable
{
    private const string BaseUrl = "https://lrclib.net";
    private readonly HttpClient client;
    private readonly int timeoutMs;
    public RequestRecovery Recovery { get; set; } = new();
    public Func<CancellationToken, Task>? BeforeRequest { get; set; }
    public Action<RequestNotice>? Report { get; set; }

    public LrclibLyricsClient(int timeoutMs = 10000) : this(new SocketsHttpHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false,
        UseProxy = false,
        Credentials = null,
        ConnectTimeout = TimeSpan.FromMilliseconds(timeoutMs)
    }, timeoutMs) { }

    internal LrclibLyricsClient(HttpMessageHandler handler, int timeoutMs = 10000)
    {
        if (timeoutMs is < 2000 or > 30000) throw new ArgumentOutOfRangeException(nameof(timeoutMs));
        this.timeoutMs = timeoutMs;
        client = new HttpClient(handler)
        {
            Timeout = Timeout.InfiniteTimeSpan,
            MaxResponseContentBufferSize = 2 * 1024 * 1024
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("PixelLyrics/0.3.1 (https://github.com/Skyye2003/PixelLyrics)");
    }

    public async Task<LrclibMatch?> FindVerifiedLyricsAsync(
        string title,
        string artist,
        string? album,
        double seconds,
        CancellationToken token = default,
        Action? ensureNetworkAllowed = null,
        string? artistAlias = null)
    {
        if (string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(artist) || !double.IsFinite(seconds) || seconds <= 0)
            return null;

        void CheckNetwork()
        {
            token.ThrowIfCancellationRequested();
            ensureNetworkAllowed?.Invoke();
            token.ThrowIfCancellationRequested();
        }

        var entriesById = new Dictionary<string, (SongDetails Details, VerifiedLyrics Lyrics)>(StringComparer.Ordinal);

        // 1) 精确查询 /api/get（歌名 + 歌手 + 时长）
        CheckNetwork();
        var exact = await TryGetExactAsync(title, artistAlias ?? artist, seconds, token);
        if (exact is not null)
        {
            AddIfValid(entriesById, exact);
            var exactSelection = SongMatcher.Rank(entriesById.Values.Select(v => v.Details), title, artist, album, seconds, artistAlias);
            if (exactSelection.Winner is { } exactWinner && entriesById.TryGetValue(exactWinner.Details.Mid, out var exactMatched))
                return new LrclibMatch(exactMatched.Details, exactMatched.Lyrics);
        }

        // 2) 关键词召回 /api/search（最多 2 个精简查询）
        var queries = new[]
        {
            title + " " + (artistAlias ?? artist),
            SongMatcher.RecallBaseTitle(title) + " " + (artistAlias ?? artist)
        }.Distinct(StringComparer.OrdinalIgnoreCase).Take(2);

        foreach (string query in queries)
        {
            CheckNetwork();
            var list = await SearchEntriesAsync(query, token);
            foreach (var item in list) AddIfValid(entriesById, item);
            if (entriesById.Count == 0) continue;

            var selection = SongMatcher.Rank(entriesById.Values.Select(v => v.Details), title, artist, album, seconds, artistAlias);
            if (selection.Winner is { } winner && Math.Abs(winner.Details.Interval - seconds) <= 1.5
                && entriesById.TryGetValue(winner.Details.Mid, out var matched))
                return new LrclibMatch(matched.Details, matched.Lyrics);
        }

        if (entriesById.Count == 0) return null;
        var finalSelection = SongMatcher.Rank(entriesById.Values.Select(v => v.Details), title, artist, album, seconds, artistAlias);
        if (finalSelection.Winner is { } finalWinner && entriesById.TryGetValue(finalWinner.Details.Mid, out var finalMatched))
            return new LrclibMatch(finalMatched.Details, finalMatched.Lyrics);
        return null;
    }

    private async Task<LrclibRawEntry?> TryGetExactAsync(string title, string artist, double seconds, CancellationToken token)
    {
        int roundedSeconds = Math.Max(1, (int)Math.Round(seconds));
        string url = $"{BaseUrl}/api/get?track_name={Uri.EscapeDataString(title)}&artist_name={Uri.EscapeDataString(artist)}&duration={roundedSeconds}";
        try
        {
            return await Recovery.ExecuteAsync(
                client,
                () => new HttpRequestMessage(HttpMethod.Get, url),
                ParseSingleEntry,
                RequestStage.Lyrics,
                timeoutMs,
                token,
                BeforeRequest,
                Report);
        }
        catch (LyricsRequestException ex) when (ex.Status == HttpStatusCode.NotFound)
        {
            return null;
        }
    }

    private async Task<IReadOnlyList<LrclibRawEntry>> SearchEntriesAsync(string query, CancellationToken token)
    {
        string url = $"{BaseUrl}/api/search?q={Uri.EscapeDataString(query)}";
        return await Recovery.ExecuteAsync(
            client,
            () => new HttpRequestMessage(HttpMethod.Get, url),
            ParseSearchEntries,
            RequestStage.Search,
            timeoutMs,
            token,
            BeforeRequest,
            Report);
    }

    internal sealed record LrclibRawEntry(string Id, string TrackName, string ArtistName, string AlbumName, double Duration, bool Instrumental, string? SyncedLyrics);

    internal static LrclibRawEntry? ParseSingleEntry(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Object) return null;
        return ReadEntry(doc.RootElement);
    }

    internal static List<LrclibRawEntry> ParseSearchEntries(string json)
    {
        using var doc = JsonDocument.Parse(json);
        if (doc.RootElement.ValueKind != JsonValueKind.Array)
            throw new ProbeException("LRCLIB 搜索响应不是数组。");
        var list = new List<LrclibRawEntry>();
        foreach (var item in doc.RootElement.EnumerateArray())
        {
            if (item.ValueKind != JsonValueKind.Object) continue;
            var entry = ReadEntry(item);
            if (entry is not null) list.Add(entry);
        }
        return list;
    }

    private static LrclibRawEntry? ReadEntry(JsonElement item)
    {
        string? id = null;
        if (item.TryGetProperty("id", out var idEl))
        {
            if (idEl.ValueKind == JsonValueKind.Number && idEl.TryGetInt64(out long numId) && numId > 0)
                id = "lrclib:" + numId;
            else if (idEl.ValueKind == JsonValueKind.String && !string.IsNullOrWhiteSpace(idEl.GetString()))
                id = "lrclib:" + idEl.GetString()!.Trim();
        }
        string? trackName = Protocol.String(item, "trackName");
        string? artistName = Protocol.String(item, "artistName");
        string albumName = Protocol.String(item, "albumName") ?? "";
        double duration = 0;
        if (item.TryGetProperty("duration", out var durEl) && durEl.ValueKind == JsonValueKind.Number)
            durEl.TryGetDouble(out duration);
        bool instrumental = item.TryGetProperty("instrumental", out var instEl) && instEl.ValueKind == JsonValueKind.True;
        string? synced = Protocol.String(item, "syncedLyrics");

        if (string.IsNullOrWhiteSpace(id) || string.IsNullOrWhiteSpace(trackName) || string.IsNullOrWhiteSpace(artistName)
            || !double.IsFinite(duration) || duration <= 0)
            return null;

        return new LrclibRawEntry(id, trackName.Trim(), artistName.Trim(), albumName.Trim(), duration, instrumental, synced);
    }

    private static void AddIfValid(Dictionary<string, (SongDetails Details, VerifiedLyrics Lyrics)> map, LrclibRawEntry entry)
    {
        if (entry.Instrumental || string.IsNullOrWhiteSpace(entry.SyncedLyrics)) return;
        if (map.ContainsKey(entry.Id)) return;

        string text = entry.SyncedLyrics.TrimStart('\uFEFF').Trim();
        var parsed = LrcParser.ParseTolerant(text);
        if (!parsed.Document.Lines.Any(l => !string.IsNullOrWhiteSpace(l.Text))) return;
        if (LrcParser.IsPlaceholderLyrics(parsed.Document)) return;

        var metadata = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (Match match in Regex.Matches(text, @"(?m)^\s*\[(ti|ar|al|by|re|ve|length|au|offset):([^\]\r\n]*)\]", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            metadata[match.Groups[1].Value] = match.Groups[2].Value;

        string normalizedAlbum = string.IsNullOrWhiteSpace(entry.AlbumName) ? "-" : entry.AlbumName;
        var details = new SongDetails(entry.Id, entry.TrackName, [entry.ArtistName], normalizedAlbum, entry.Duration);
        map[entry.Id] = (details, new VerifiedLyrics(text, parsed.Document, metadata));
    }

    public void Dispose() => client.Dispose();
}
