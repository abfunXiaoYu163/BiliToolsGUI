using System.IO;
using System.Text;

namespace BiliToolsGUI.Transcribe.Common;

/// <summary>
/// ffmpeg 相关的路径 / 文件名约束：不允许空格，也不允许 Windows 路径不支持的字符。
/// </summary>
public static class PathRules
{
    private static readonly char[] InvalidFileNameChars = Path.GetInvalidFileNameChars();

    /// <summary>
    /// 去掉空格（包括制表符/换行）、控制字符和 Windows 文件名非法字符。
    /// 用于自动填充输出文件名以及输入框的实时校验。
    /// </summary>
    public static string SanitizeFileName(string? input)
    {
        if (string.IsNullOrEmpty(input)) return string.Empty;

        var sb = new StringBuilder(input.Length);
        foreach (char c in input)
        {
            if (char.IsWhiteSpace(c) || char.IsControl(c)) continue;
            if (Array.IndexOf(InvalidFileNameChars, c) >= 0) continue;
            sb.Append(c);
        }

        return sb.ToString().TrimEnd('.', ' ');
    }

    /// <summary>校验文件名 / 扩展名；返回 null 表示合法，空字符串允许（运行时会回退默认值）。</summary>
    public static string? ValidateFileName(string? name)
    {
        if (string.IsNullOrEmpty(name)) return null;
        if (name.Any(char.IsWhiteSpace)) return "不能包含空格";
        foreach (char c in name)
        {
            if (char.IsControl(c) || Array.IndexOf(InvalidFileNameChars, c) >= 0)
            {
                return "包含不支持的字符（\\ / : * ? \" < > | 等）";
            }
        }
        if (name is "." or "..") return "文件名无效";
        return null;
    }

    /// <summary>校验目录路径（缓存源目录、子目录、输出目录）；返回 null 表示合法。</summary>
    public static string? ValidatePath(string? path)
    {
        if (string.IsNullOrWhiteSpace(path)) return "路径不能为空";
        foreach (char c in path)
        {
            if (char.IsWhiteSpace(c)) return "路径不能包含空格";
            if (char.IsControl(c)) return "路径不能包含控制字符";
        }
        if (path.IndexOfAny(Path.GetInvalidPathChars()) >= 0) return "路径包含不支持的字符";

        string rest = path;
        if (rest.Length >= 2 && char.IsLetter(rest[0]) && rest[1] == ':')
        {
            rest = rest.Substring(2);
        }
        foreach (string segment in rest.Split(new[] { '\\', '/' }, StringSplitOptions.RemoveEmptyEntries))
        {
            if (segment.IndexOfAny(InvalidFileNameChars) >= 0)
            {
                return "路径包含不支持的字符（如 : * ? \" < > |）";
            }
        }
        if (rest.IndexOf(':') >= 0) return "路径包含不支持的字符（如 : * ? \" < > |）";
        return null;
    }
}
