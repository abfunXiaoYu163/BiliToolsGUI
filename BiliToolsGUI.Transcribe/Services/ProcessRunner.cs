using System.Diagnostics;
using System.Text;

namespace BiliToolsGUI.Transcribe.Services;

/// <summary>外部进程执行结果。</summary>
public sealed class ProcessResult
{
    public int ExitCode;
    public string StandardError = string.Empty;

    public string LastError
    {
        get
        {
            string text = StandardError;
            if (string.IsNullOrEmpty(text)) return string.Empty;
            if (text.Length > 800) text = text.Substring(text.Length - 800);
            return text.Trim();
        }
    }
}

/// <summary>
/// 启动进程并等待结束；stdout/stderr 会被异步读干净，避免输出缓冲区写满导致死锁。
/// 同时支持逐行回调以及取消时结束整个子进程树。
/// </summary>
public static class ProcessRunner
{
    public static ProcessResult Run(string fileName, string arguments, bool createNoWindow,
        Action<string>? onOutputLine, Action<string>? onErrorLine, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var info = new ProcessStartInfo
        {
            FileName = fileName,
            Arguments = arguments,
            UseShellExecute = false,
            RedirectStandardError = true,
            RedirectStandardOutput = true,
            CreateNoWindow = createNoWindow,
            StandardErrorEncoding = Encoding.UTF8,
            StandardOutputEncoding = Encoding.UTF8
        };

        var standardError = new StringBuilder();
        var standardOutput = new StringBuilder();

        using (var p = new Process())
        {
            p.StartInfo = info;
            p.ErrorDataReceived += (_, e) =>
            {
                if (e.Data is null) return;
                lock (standardError)
                {
                    standardError.AppendLine(e.Data);
                }
                try
                {
                    onErrorLine?.Invoke(e.Data);
                }
                catch
                {
                }
            };
            p.OutputDataReceived += (_, e) =>
            {
                if (e.Data is null) return;
                lock (standardOutput)
                {
                    standardOutput.AppendLine(e.Data);
                }
                try
                {
                    onOutputLine?.Invoke(e.Data);
                }
                catch
                {
                }
            };

            p.Start();
            p.BeginErrorReadLine();
            p.BeginOutputReadLine();
            using (cancellationToken.Register(() =>
                   {
                       try
                       {
                           if (!p.HasExited) p.Kill(entireProcessTree: true);
                       }
                       catch
                       {
                       }
                   }))
            {
                p.WaitForExit();
            }

            cancellationToken.ThrowIfCancellationRequested();
            return new ProcessResult { ExitCode = p.ExitCode, StandardError = standardError.ToString() };
        }
    }
}
