using System.Security.Cryptography;
using System.Text;

namespace PixelLyrics.Probe;

internal sealed record SavedSongTheme(
    string ThemeId,
    string Label,
    string ScreenColorHex,
    string LightColorHex,
    int LightMode,
    int LightSpeed);

internal sealed record SongTheme(
    string Id,
    string Label,
    string Reason,
    string ScreenColorHex,
    string LightColorHex,
    int LightMode,
    int LightSpeed,
    bool Custom = false);

internal static class SongThemeEngine
{
    internal sealed record ThemePreset(
        string Id,
        string Label,
        string ScreenColorHex,
        string LightColorHex,
        int LightMode,
        int LightSpeed,
        string[] Keywords);

    internal static readonly ThemePreset[] Presets =
    [
        new("sweet-pop", "甜美轻快", "#FF6B9D", "#FF6B9D", 4, 10,
            ["cake", "sugar", "candy", "sweet", "honey", "strawberry", "peach", "bubble", "pink", "cream", "milk", "latte", "lollipop", "cherry",
             "蛋糕", "甜", "蜜", "糖", "草莓", "桃", "泡泡", "奶油", "恋爱", "心动", "少女", "粉红", "棉花糖", "樱桃"]),
        new("ocean-breeze", "晴空海风", "#38BDF8", "#38BDF8", 2, 7,
            ["sea", "ocean", "wave", "blue", "sky", "cloud", "summer", "breeze", "wind", "island", "beach", "sunny", "clear", "whale",
             "海", "浪", "蓝", "天空", "云", "晴", "夏", "风", "岛", "鲸", "青空", "湛蓝", "潮汐", "海风"]),
        new("midnight-moon", "深夜月光", "#818CF8", "#818CF8", 1, 5,
            ["night", "midnight", "moon", "star", "galaxy", "dream", "sleep", "lullaby", "dark", "alone", "quiet", "shadow", "space",
             "夜", "月", "星", "银河", "梦", "晚安", "睡", "寂寞", "安静", "孤独", "失眠", "星空", "宇宙", "黑夜"]),
        new("rain-melancholy", "微雨听风", "#60A5FA", "#60A5FA", 1, 4,
            ["rain", "rainy", "tear", "cry", "gray", "grey", "mist", "fog", "drizzle", "umbrella", "goodbye", "sad",
             "雨", "泪", "哭", "雾", "烟雨", "淋雨", "伞", "阴天", "潮湿", "遗憾", "告别", "离别", "伤"]),
        new("rock-ignite", "炽热燃系", "#FF4D2E", "#FF4D2E", 6, 14,
            ["fire", "burn", "flame", "rock", "wild", "run", "fight", "power", "thunder", "storm", "live", "party", "dance", "rap", "crazy", "hero",
             "燃", "火", "火焰", "战", "狂", "倔强", "摇滚", "奔跑", "闪电", "风暴", "热血", "炽热", "现场", "炸", "英雄"]),
        new("cyber-neon", "都市霓虹", "#C084FC", "#C084FC", 5, 12,
            ["neon", "cyber", "city", "tokyo", "disco", "retro", "synth", "club", "electric", "laser", "velvet", "wine", "jazz", "funk", "vibe",
             "霓虹", "都市", "赛博", "午夜", "迷幻", "微醺", "爵士", "电子", "舞厅", "复古", "电音", "酒吧"]),
        new("sunset-warmth", "落日余晖", "#FF9F43", "#FF9F43", 1, 7,
            ["sunset", "dusk", "sun", "warm", "gold", "golden", "amber", "autumn", "fall", "memory", "time", "guitar", "acoustic", "orange",
             "落日", "黄昏", "夕阳", "暖", "秋", "枫", "橘", "回忆", "时光", "岁月", "吉他", "老歌", "温柔", "日落"]),
        new("forest-spring", "森屿春日", "#34D399", "#34D399", 2, 6,
            ["green", "forest", "tree", "leaf", "spring", "flower", "garden", "grass", "tea", "bamboo", "mountain", "river",
             "森", "树", "叶", "春", "花", "草", "稻香", "青花", "茶", "竹", "山", "溪", "田野", "清新", "绿"]),
        new("winter-frost", "冬雪极光", "#7DD3FC", "#7DD3FC", 3, 8,
            ["snow", "winter", "ice", "frost", "cold", "white", "crystal", "polar", "aurora", "silver",
             "雪", "冬", "冰", "霜", "寒", "白", "极光", "银白", "纯白", "凛冬"]),
        new("rose-romance", "玫瑰浪漫", "#FB7185", "#FB7185", 1, 8,
            ["love", "rose", "kiss", "heart", "darling", "baby", "forever", "romance", "red", "crimson", "miss",
             "爱", "玫瑰", "吻", "心", "浪漫", "红", "情", "想你", "喜欢", "告白", "恋人", "永远", "心动"]),
        new("gold-royal", "鎏金璀璨", "#FACC15", "#FACC15", 5, 9,
            ["king", "queen", "crown", "shine", "light", "glory", "symphony", "piano", "classical", "diamond", "champagne",
             "王", "光", "闪耀", "耀眼", "荣光", "交响", "钢琴", "传奇", "璀璨", "华丽", "金色", "皇冠"]),
        new("emerald-groove", "青柠律动", "#2DD4BF", "#2DD4BF", 4, 11,
            ["groove", "soul", "chill", "bounce", "rhythm", "beat", "mint", "lime", "holiday", "weekend", "free", "fly",
             "律动", "节奏", "轻松", "惬意", "漫步", "假日", "周末", "自由", "飞", "轻盈"])
    ];

    internal static string SongKey(string? title, string? artist)
    {
        string t = (title ?? string.Empty).Trim().ToLowerInvariant();
        string a = (artist ?? string.Empty).Trim().ToLowerInvariant();
        return string.IsNullOrEmpty(a) ? t : $"{t}|{a}";
    }

    internal static SongTheme Resolve(
        string? title,
        string? artist,
        string? album = null,
        IReadOnlyDictionary<string, SavedSongTheme>? savedThemes = null)
    {
        string key = SongKey(title, artist);
        if (!string.IsNullOrEmpty(key) && savedThemes is not null && savedThemes.TryGetValue(key, out var saved))
        {
            return new SongTheme(
                saved.ThemeId,
                saved.Label,
                "已为这首歌固定专属配色与动效",
                saved.ScreenColorHex,
                saved.LightColorHex,
                saved.LightMode,
                saved.LightSpeed,
                Custom: true);
        }

        string titleText = (title ?? string.Empty).Trim();
        string contextText = string.Join(' ', new[] { titleText, album ?? string.Empty, artist ?? string.Empty }).Trim();

        // 优先仅凭歌名命中意象，其次回退歌名+专辑+歌手语境
        if (TryMatchKeyword(titleText, out var byTitle, out var hitTitle))
        {
            return new SongTheme(
                byTitle.Id,
                byTitle.Label,
                $"按歌名意象「{hitTitle}」生成",
                byTitle.ScreenColorHex,
                byTitle.LightColorHex,
                byTitle.LightMode,
                byTitle.LightSpeed);
        }

        if (TryMatchKeyword(contextText, out var byContext, out var hitContext))
        {
            return new SongTheme(
                byContext.Id,
                byContext.Label,
                $"按曲目氛围「{hitContext}」生成",
                byContext.ScreenColorHex,
                byContext.LightColorHex,
                byContext.LightMode,
                byContext.LightSpeed);
        }

        // 未命中关键词：用歌名+歌手 SHA-256 确定性映射，保证同一首歌始终对应同一高颜值主题
        int index = DeterministicIndex(string.IsNullOrEmpty(key) ? "pixellyrics" : key, Presets.Length);
        var fallback = Presets[index];
        return new SongTheme(
            fallback.Id,
            fallback.Label,
            "按歌名专属声纹灵感生成",
            fallback.ScreenColorHex,
            fallback.LightColorHex,
            fallback.LightMode,
            fallback.LightSpeed);
    }

    internal static SongTheme NextPreset(string? currentId)
    {
        int current = Array.FindIndex(Presets, p => string.Equals(p.Id, currentId, StringComparison.OrdinalIgnoreCase));
        var next = Presets[(current + 1) % Presets.Length];
        return new SongTheme(
            next.Id,
            next.Label,
            "已切换并记住这首歌的专属灵感",
            next.ScreenColorHex,
            next.LightColorHex,
            next.LightMode,
            next.LightSpeed,
            Custom: true);
    }

    internal static SavedSongTheme ToSaved(SongTheme theme) => new(
        theme.Id,
        theme.Label,
        ProbeSettings.NormalizeHex(theme.ScreenColorHex),
        ProbeSettings.NormalizeHex(theme.LightColorHex),
        Math.Clamp(theme.LightMode, 1, 6),
        Math.Clamp(theme.LightSpeed, 1, 16));

    private static bool TryMatchKeyword(string input, out ThemePreset matched, out string keyword)
    {
        matched = Presets[0];
        keyword = string.Empty;
        if (string.IsNullOrWhiteSpace(input)) return false;
        string lower = input.ToLowerInvariant();
        foreach (var preset in Presets)
        {
            foreach (string kw in preset.Keywords)
            {
                if (IsAsciiWord(kw))
                {
                    if (ContainsAsciiWord(lower, kw))
                    {
                        matched = preset;
                        keyword = kw;
                        return true;
                    }
                }
                else if (lower.Contains(kw, StringComparison.Ordinal))
                {
                    matched = preset;
                    keyword = kw;
                    return true;
                }
            }
        }
        return false;
    }

    private static bool IsAsciiWord(string text) => text.All(char.IsAsciiLetterOrDigit);

    private static bool ContainsAsciiWord(string haystack, string word)
    {
        int pos = 0;
        while ((pos = haystack.IndexOf(word, pos, StringComparison.Ordinal)) >= 0)
        {
            bool leftOk = pos == 0 || !char.IsAsciiLetterOrDigit(haystack[pos - 1]);
            int end = pos + word.Length;
            bool rightOk = end == haystack.Length || !char.IsAsciiLetterOrDigit(haystack[end]);
            if (leftOk && rightOk) return true;
            pos = end;
        }
        return false;
    }

    private static int DeterministicIndex(string key, int modulo)
    {
        byte[] hash = SHA256.HashData(Encoding.UTF8.GetBytes(key));
        uint value = BitConverter.ToUInt32(hash, 0);
        return (int)(value % (uint)modulo);
    }
}
