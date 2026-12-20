using System.Globalization;
using System.Net;
using System.Text;
using System.Text.RegularExpressions;

namespace PixelLyrics.Core;

public sealed record LrcParseError(int LineNumber, string Source, string Message);

public sealed record LrcParseResult(LyricsDocument Document, IReadOnlyList<LrcParseError> Errors);

public static class LrcParser
{
    private static readonly Regex Timestamp = new(
        @"^(?<minutes>\d+):(?<seconds>\d{2})(?:[.:](?<fraction>\d{1,7}))?$",
        RegexOptions.CultureInvariant);

    private static readonly Regex EnhancedWordTag = new(
        @"<\d+:\d{2}(?:[.:]\d{1,7})?>",
        RegexOptions.CultureInvariant);

    private static readonly Regex PlaceholderLyricsPattern = new(
        @"纯音乐.{0,8}(请欣赏|请您欣赏|无歌词)|此歌曲为没有填词|没有填词的纯音乐|暂无歌词|暂不支持歌词|该歌曲为纯音乐|instrumental\s*(only|track|version)?(\s*[,，\-:]\s*no\s*lyrics)?",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static LrcParseResult Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        using var reader = new StringReader(text.TrimStart('\uFEFF'));
        return Parse(reader);
    }

    public static LrcParseResult ParseTolerant(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        string decoded = WebUtility.HtmlDecode(text.TrimStart('\uFEFF'))
            .Replace("\r\n", "\n")
            .Replace('\r', '\n');

        var cleanedLines = new List<string>();
        foreach (string rawLine in decoded.Split('\n'))
        {
            string line = rawLine.TrimStart('\uFEFF').Trim();
            if (line.Length == 0) continue;
            // 跳过网易云等接口附带的 JSON 词曲署名行（如 {"t":0,"c":[...]}）。
            if (line.StartsWith('{') && line.EndsWith('}')) continue;
            // 规范化网易云实测零秒标签 [00:00.00-1]。
            if (line.StartsWith("[00:00.00-1]", StringComparison.Ordinal))
                line = "[00:00.00]" + line[12..];
            // 剥离行内逐字增强时间标签 <00:12.34>，防止原文显示到点阵屏。
            line = EnhancedWordTag.Replace(line, string.Empty);
            cleanedLines.Add(line);
        }

        using var reader = new StringReader(string.Join('\n', cleanedLines));
        return ParseCore(reader, tolerant: true);
    }

    public static bool IsPlaceholderLyrics(LyricsDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var nonEmpty = document.Lines
            .Select(l => l.Text.Trim())
            .Where(t => t.Length > 0)
            .ToArray();
        if (nonEmpty.Length == 0) return true;
        if (nonEmpty.Length > 3) return false;
        return nonEmpty.All(t => PlaceholderLyricsPattern.IsMatch(t)
            || Regex.IsMatch(t, @"^(作词|作曲|编曲|制作人|混音|录音|出品)\s*[:：]", RegexOptions.CultureInvariant));
    }

    public static LrcParseResult Parse(Stream stream, bool leaveOpen = true)
    {
        ArgumentNullException.ThrowIfNull(stream);
        using var reader = new StreamReader(stream, new UTF8Encoding(false, true), true, 1024, leaveOpen);
        return Parse(reader);
    }

    public static LrcParseResult Parse(TextReader reader) => ParseCore(reader, tolerant: false);

    private static LrcParseResult ParseCore(TextReader reader, bool tolerant)
    {
        ArgumentNullException.ThrowIfNull(reader);
        var lines = new List<(TimeSpan Time, string Text, int Number, string Source)>();
        var errors = new List<LrcParseError>();
        long offsetTicks = 0;
        int number = 0;
        string? source;
        while ((source = reader.ReadLine()) is not null)
        {
            number++;
            string input = source.TrimStart('\uFEFF').Trim();
            if (input.Length == 0) continue;
            int cursor = 0;
            var times = new List<TimeSpan>();
            bool hadTag = false;
            while (cursor < input.Length && input[cursor] == '[')
            {
                hadTag = true;
                int close = input.IndexOf(']', cursor + 1);
                if (close < 0)
                {
                    if (!tolerant) errors.Add(new(number, source, "标签缺少右方括号。"));
                    cursor = input.Length;
                    break;
                }
                string tag = input[(cursor + 1)..close];
                // Bracketed prose after a timestamp belongs to the lyric, not the tag list.
                // Keep malformed time-like tags subject to validation.
                if (times.Count > 0 && !TryTimestamp(tag, out _) && !IsMetadata(tag, tolerant)
                    && !tag.StartsWith("offset:", StringComparison.OrdinalIgnoreCase)
                    && !Regex.IsMatch(tag, @"^\d+:", RegexOptions.CultureInvariant))
                    break;
                cursor = close + 1;
                if (tag.StartsWith("offset:", StringComparison.OrdinalIgnoreCase))
                {
                    if (long.TryParse(tag[7..].Trim(), NumberStyles.Integer, CultureInfo.InvariantCulture, out long milliseconds)
                        && milliseconds >= long.MinValue / TimeSpan.TicksPerMillisecond
                        && milliseconds <= long.MaxValue / TimeSpan.TicksPerMillisecond)
                        offsetTicks = milliseconds * TimeSpan.TicksPerMillisecond;
                    else if (!tolerant) errors.Add(new(number, source, "offset 必须是有效的有符号毫秒整数。"));
                }
                else if (TryTimestamp(tag, out var time))
                    times.Add(time);
                else if (!IsMetadata(tag, tolerant))
                {
                    if (!tolerant) errors.Add(new(number, source, $"无效标签：[{tag}]。"));
                }
            }
            if (!hadTag && !tolerant)
                errors.Add(new(number, source, "缺少时间标签。"));
            string content = input[cursor..];
            foreach (var time in times) lines.Add((time, content, number, source));
        }

        var adjusted = new List<LyricLine>();
        foreach (var line in lines)
        {
            try
            {
                // LRC offset 为正时，歌词相对于播放位置提前。
                adjusted.Add(new(TimeSpan.FromTicks(checked(line.Time.Ticks - offsetTicks)), line.Text));
            }
            catch (OverflowException)
            {
                if (!tolerant) errors.Add(new(line.Number, line.Source, "应用 offset 后时间超出范围。"));
            }
        }
        return new(new LyricsDocument(adjusted), errors.AsReadOnly());
    }

    private static bool IsMetadata(string tag, bool tolerant = false)
    {
        int colon = tag.IndexOf(':');
        if (colon <= 0) return false;
        string key = tag[..colon].Trim().ToLowerInvariant();
        if (key is "ar" or "ti" or "al" or "by" or "re" or "ve" or "length" or "au")
            return true;
        if (tolerant)
            return key is "kana" or "hash" or "sign" or "total" or "qq" or "id" or "lyricist" or "composer" or "arranger" or "language";
        return false;
    }

    private static bool TryTimestamp(string tag, out TimeSpan time)
    {
        time = default;
        var match = Timestamp.Match(tag);
        if (!match.Success
            || !long.TryParse(match.Groups["minutes"].Value, CultureInfo.InvariantCulture, out long minutes)
            || !int.TryParse(match.Groups["seconds"].Value, out int seconds)
            || seconds >= 60)
            return false;
        string fraction = match.Groups["fraction"].Value;
        long fractionTicks = fraction.Length == 0 ? 0 : long.Parse(fraction.PadRight(7, '0'), CultureInfo.InvariantCulture);
        try
        {
            time = TimeSpan.FromTicks(checked(minutes * TimeSpan.TicksPerMinute + seconds * TimeSpan.TicksPerSecond + fractionTicks));
            return true;
        }
        catch (OverflowException)
        {
            return false;
        }
    }
}
