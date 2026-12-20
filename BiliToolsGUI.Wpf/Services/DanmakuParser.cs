using System.IO;
using System.Text;
using System.Text.RegularExpressions;
using BiliToolsGUI.Wpf.Models;

namespace BiliToolsGUI.Wpf.Services;

/// <summary>
/// 解析 B 站客户端缓存目录里的 dm1 / dm2 / ... 弹幕文件。
/// 文件内容是 DmSegMobileReply protobuf：field 1 是弹幕元素列表，
/// 弹幕元素里 field 2=progress(ms)、3=mode、4=fontsize、5=color、7=content。
/// </summary>
public static class DanmakuParser
{
    private static readonly Regex DmFileRegex = new(@"^dm\d+$", RegexOptions.IgnoreCase | RegexOptions.Compiled);

    public static List<DanmakuItem> LoadFromFolder(string folderPath)
    {
        var result = new List<DanmakuItem>();
        if (string.IsNullOrWhiteSpace(folderPath) || !Directory.Exists(folderPath)) return result;

        List<string> files;
        try
        {
            files = Directory.GetFiles(folderPath)
                .Where(f => DmFileRegex.IsMatch(Path.GetFileName(f)))
                .OrderBy(f => GetIndex(Path.GetFileName(f)))
                .ThenBy(f => f, StringComparer.OrdinalIgnoreCase)
                .ToList();
        }
        catch
        {
            return result;
        }

        foreach (string file in files)
        {
            try
            {
                ParseFile(File.ReadAllBytes(file), result);
            }
            catch
            {
                // 单个弹幕文件损坏不影响其它文件
            }
        }

        result.Sort((a, b) => a.TimeMs.CompareTo(b.TimeMs));
        return result;
    }

    private static int GetIndex(string fileName)
    {
        return int.TryParse(fileName.AsSpan(2), out int index) ? index : int.MaxValue;
    }

    private static void ParseFile(byte[] data, List<DanmakuItem> output)
    {
        int pos = 0;
        int length = data.Length;
        while (pos < length)
        {
            if (!TryReadVarint(data, ref pos, length, out ulong tag)) return;
            int field = (int)(tag >> 3);
            int wire = (int)(tag & 7);
            if (field == 1 && wire == 2)
            {
                if (!TryReadVarint(data, ref pos, length, out ulong len)) return;
                if (len > (ulong)(length - pos)) return;
                int end = pos + (int)len;
                DanmakuItem? item = ParseElement(data, pos, end);
                if (item is not null) output.Add(item);
                pos = end;
            }
            else
            {
                if (!TrySkip(data, ref pos, length, wire)) return;
            }
        }
    }

    private static DanmakuItem? ParseElement(byte[] data, int start, int end)
    {
        int pos = start;
        int progress = 0;
        int mode = 1;
        int fontSize = 25;
        uint color = 0xFFFFFF;
        ulong colorful = 0;
        string content = string.Empty;

        while (pos < end)
        {
            if (!TryReadVarint(data, ref pos, end, out ulong tag)) return null;
            int field = (int)(tag >> 3);
            int wire = (int)(tag & 7);
            if (wire == 0)
            {
                if (!TryReadVarint(data, ref pos, end, out ulong value)) return null;
                switch (field)
                {
                    case 2: progress = (int)value; break;
                    case 3: mode = (int)value; break;
                    case 4: fontSize = (int)value; break;
                    case 5: color = (uint)value; break;
                    case 24: colorful = value; break;
                }
            }
            else if (wire == 2)
            {
                if (!TryReadVarint(data, ref pos, end, out ulong len)) return null;
                if (len > (ulong)(end - pos)) return null;
                int byteLen = (int)len;
                if (field == 7)
                {
                    content = Encoding.UTF8.GetString(data, pos, byteLen);
                }
                else if (field == 24)
                {
                    // 兼容把 colorful 作为 DmColorful 子消息发送的情况
                    int sub = pos;
                    int subEnd = pos + byteLen;
                    while (sub < subEnd)
                    {
                        if (!TryReadVarint(data, ref sub, subEnd, out ulong subTag)) break;
                        int subField = (int)(subTag >> 3);
                        int subWire = (int)(subTag & 7);
                        if (subWire == 0)
                        {
                            if (!TryReadVarint(data, ref sub, subEnd, out ulong subValue)) break;
                            if (subField == 1) colorful = subValue;
                        }
                        else if (!TrySkip(data, ref sub, subEnd, subWire))
                        {
                            break;
                        }
                    }
                }
                pos += byteLen;
            }
            else
            {
                if (!TrySkip(data, ref pos, end, wire)) return null;
            }
        }

        if (string.IsNullOrWhiteSpace(content)) return null;
        if (progress < 0) return null;
        if (mode < 1 || mode > 6) return null; // 跳过高级/代码/BAS 弹幕

        content = content.Replace('\r', ' ').Replace('\n', ' ').Trim();
        if (content.Length == 0) return null;

        return new DanmakuItem
        {
            TimeMs = progress,
            Mode = mode,
            FontSize = fontSize <= 0 ? 25 : fontSize,
            Color = color,
            Content = content,
            IsVipGradient = colorful == 60001
        };
    }

    private static bool TryReadVarint(byte[] data, ref int pos, int end, out ulong value)
    {
        value = 0;
        int shift = 0;
        while (pos < end && shift < 64)
        {
            byte b = data[pos++];
            value |= (ulong)(b & 0x7F) << shift;
            if ((b & 0x80) == 0) return true;
            shift += 7;
        }
        return false;
    }

    private static bool TrySkip(byte[] data, ref int pos, int end, int wire)
    {
        switch (wire)
        {
            case 0:
                return TryReadVarint(data, ref pos, end, out _);
            case 1:
                pos += 8;
                return pos <= end;
            case 2:
                if (!TryReadVarint(data, ref pos, end, out ulong len)) return false;
                if (len > (ulong)(end - pos)) return false;
                pos += (int)len;
                return true;
            case 5:
                pos += 4;
                return pos <= end;
            default:
                return false;
        }
    }
}
