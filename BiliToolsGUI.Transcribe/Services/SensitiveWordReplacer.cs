using System.Text.RegularExpressions;

namespace BiliToolsGUI.Transcribe.Services;

/// <summary>对 SRT 字幕文本应用敏感词替换规则，时间轴和序号保持不变。</summary>
public static class SensitiveWordReplacer
{
    public static string ApplyToSrt(string srt, IEnumerable<SensitiveWordRule>? rules, out int replacementCount)
    {
        replacementCount = 0;
        if (string.IsNullOrEmpty(srt) || rules is null) return srt;

        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (SensitiveWordRule? rule in rules)
        {
            if (rule is null || string.IsNullOrEmpty(rule.From)) continue;
            map[rule.From] = rule.To ?? string.Empty;
        }
        if (map.Count == 0) return srt;

        // 长词优先；单次 Regex.Replace 可避免规则之间互相级联替换。
        string pattern = string.Join("|", map.Keys
            .OrderByDescending(key => key.Length)
            .ThenBy(key => key, StringComparer.Ordinal)
            .Select(Regex.Escape));
        var regex = new Regex(pattern, RegexOptions.CultureInvariant);
        string[] lines = srt.Split('\n');
        int count = 0;
        for (int i = 0; i < lines.Length; i++)
        {
            string raw = lines[i];
            bool hasCr = raw.EndsWith('\r');
            string content = hasCr ? raw[..^1] : raw;
            if (content.Length == 0 ||
                content.Contains("-->", StringComparison.Ordinal) ||
                IsSubtitleIndex(lines, i))
            {
                continue;
            }

            string replaced = regex.Replace(content, match =>
            {
                count++;
                return map[match.Value];
            });
            lines[i] = hasCr ? replaced + "\r" : replaced;
        }
        replacementCount = count;
        return string.Join("\n", lines);
    }

    /// <summary>判断当前行是否是 SRT 序号行（后面紧跟时间轴），避免误改字幕正文中的纯数字。</summary>
    private static bool IsSubtitleIndex(string[] lines, int index)
    {
        if (!int.TryParse(lines[index].Trim(), out _)) return false;
        for (int i = index + 1; i < lines.Length; i++)
        {
            string next = lines[i].Trim();
            if (next.Length == 0) continue;
            return next.Contains("-->", StringComparison.Ordinal);
        }
        return false;
    }
}
