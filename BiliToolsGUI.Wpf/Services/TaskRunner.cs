using System.IO;
using System.Threading;

namespace BiliToolsGUI.Wpf.Services;

/// <summary>单个任务的处理结果。</summary>
public enum TaskOutcome
{
    Completed,
    Skipped,
    Failed,
    Canceled
}

/// <summary>一次批量处理的汇总结果。</summary>
public sealed class TaskRunSummary
{
    public int Total;
    public int Succeeded;
    public int Skipped;
    public int Failed;
    public int Canceled;

    public List<string> Failures { get; } = new();

    public string Text
    {
        get
        {
            string value = "总计 " + Total + " 个，成功 " + Succeeded + "，跳过 " + Skipped + "，失败 " + Failed;
            if (Canceled > 0) value += "，取消 " + Canceled;
            return value;
        }
    }
}

/// <summary>
/// 以有限并发度（多线程）批量执行 VideoTask。
/// 并发度默认取 CPU 核数（最多 8），避免同时开几十个 ffmpeg 把磁盘和 CPU 打满。
/// </summary>
public sealed class TaskRunner
{
    public const int DefaultMaxParallel = 8;

    private readonly List<VideoTask> _tasks;
    private readonly string _outFolder;
    private readonly int _maxParallel;
    private readonly CancellationTokenSource _cancelSource = new();

    private int _finished;
    private int _succeeded;
    private int _skipped;
    private int _failed;
    private int _canceled;

    private readonly object _failureLock = new();
    private readonly List<string> _failures = new();

    /// <summary>每个任务结束时触发（可能在后台线程触发）。</summary>
    public event Action<VideoTask, TaskOutcome, string>? TaskFinished;

    /// <summary>每完成一个任务时触发，用于刷新进度（可能在后台线程触发）。</summary>
    public event Action<int, int, int, int, int>? ProgressChanged;

    /// <summary>全部任务结束时触发。</summary>
    public event Action<TaskRunSummary>? AllCompleted;

    public TaskRunner(IEnumerable<VideoTask> tasks, string outFolder, int maxParallel = 0)
    {
        if (tasks is null) throw new ArgumentNullException(nameof(tasks));
        _tasks = new List<VideoTask>(tasks);
        _outFolder = outFolder;
        if (maxParallel <= 0)
        {
            maxParallel = Math.Min(Math.Max(Environment.ProcessorCount, 2), DefaultMaxParallel);
        }
        if (_tasks.Count > 0 && maxParallel > _tasks.Count) maxParallel = _tasks.Count;
        _maxParallel = Math.Max(1, maxParallel);
    }

    /// <summary>实际使用的最大并行数。</summary>
    public int MaxParallel => _maxParallel;

    public int Total => _tasks.Count;

    /// <summary>请求取消：排队中的任务不再开始，正在运行的任务会跑完当前文件。</summary>
    public void Cancel() => _cancelSource.Cancel();

    public bool IsCanceled => _cancelSource.IsCancellationRequested;

    /// <summary>
    /// 在当前线程上阻塞执行全部任务，全部结束后触发 AllCompleted。
    /// 调用方应该在后台线程调用本方法，以免卡住界面。
    /// </summary>
    public void Run()
    {
        var summary = new TaskRunSummary { Total = _tasks.Count };

        if (_tasks.Count == 0)
        {
            AllCompleted?.Invoke(summary);
            return;
        }

        var throttler = new SemaphoreSlim(_maxParallel);
        var allDone = new ManualResetEventSlim(false);
        int total = _tasks.Count;

        foreach (VideoTask item in _tasks)
        {
            throttler.Wait();
            ThreadPool.QueueUserWorkItem(RunOne, new object[] { item, throttler, allDone, total });
        }

        allDone.Wait();
        throttler.Dispose();

        summary.Succeeded = _succeeded;
        summary.Skipped = _skipped;
        summary.Failed = _failed;
        summary.Canceled = _canceled;
        lock (_failureLock)
        {
            summary.Failures.AddRange(_failures);
        }

        AllCompleted?.Invoke(summary);
    }

    /// <summary>线程池工作项：执行单个任务并更新计数、触发事件。</summary>
    private void RunOne(object? state)
    {
        var args = (object[])state!;
        var current = (VideoTask)args[0];
        var throttler = (SemaphoreSlim)args[1];
        var allDone = (ManualResetEventSlim)args[2];
        int total = (int)args[3];

        TaskOutcome outcome = TaskOutcome.Failed;
        string message = string.Empty;

        try
        {
            if (_cancelSource.IsCancellationRequested)
            {
                outcome = TaskOutcome.Canceled;
                message = "已取消";
                Interlocked.Increment(ref _canceled);
                try
                {
                    current.ReportStatus(message);
                }
                catch
                {
                }
            }
            else
            {
                try
                {
                    current.ReportStatus("开始处理…");
                    if (current.Start(_outFolder))
                    {
                        outcome = TaskOutcome.Completed;
                        message = current.Status;
                        Interlocked.Increment(ref _succeeded);
                    }
                    else
                    {
                        outcome = TaskOutcome.Skipped;
                        message = current.Status;
                        Interlocked.Increment(ref _skipped);
                    }
                }
                catch (Exception ex)
                {
                    outcome = TaskOutcome.Failed;
                    message = "失败：" + ex.Message;
                    Interlocked.Increment(ref _failed);
                    lock (_failureLock)
                    {
                        _failures.Add(Path.GetFileName(current.VideoPath) + "：" + ex.Message);
                    }
                    try
                    {
                        current.ReportStatus(message);
                    }
                    catch
                    {
                    }
                }
            }
        }
        catch
        {
            // 兜底：任何意外都不能让线程池线程崩掉，否则整个程序会退出。
        }
        finally
        {
            try
            {
                throttler.Release();
            }
            catch
            {
            }

            int finishedCount = Interlocked.Increment(ref _finished);
            try
            {
                TaskFinished?.Invoke(current, outcome, message);
                ProgressChanged?.Invoke(_succeeded, _skipped, _failed, finishedCount, total);
            }
            catch
            {
                // 事件处理（例如窗口已关闭）里的异常同样不能外泄。
            }

            if (finishedCount >= total) allDone.Set();
        }
    }
}
