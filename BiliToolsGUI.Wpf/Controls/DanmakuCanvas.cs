using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Animation;
using System.Windows.Media.Imaging;
using BiliToolsGUI.Wpf.Models;

namespace BiliToolsGUI.Wpf.Controls;

/// <summary>
/// GPU 合成驱动的弹幕层：
/// - 每条弹幕首次出现时预渲染成带黑色描边的小位图（缓存，限制数量）；
/// - 显示元素是 Image，滚动用 WPF 独立动画驱动其 TranslateTransform.X，由渲染/合成线程推进；
/// - UI 线程只在弹幕进入/离开屏幕时增删 Image，不再逐帧绘制文字或位图。
/// </summary>
public sealed class DanmakuCanvas : Canvas
{
    private const int StaticLaneCount = 4;
    private const double ScrollDurationMs = 6500;
    private const double StaticDurationMs = 4500;
    private const double ScrollLaneIntervalMs = 1800;
    private const double BitmapPadding = 3;
    private const int BitmapCacheLimit = 400;

    private sealed class VisualInfo
    {
        public BitmapSource Bitmap = null!;
        public double TextWidth;
        public double TextHeight;
        public double DrawWidth;
        public double DrawHeight;
    }

    private sealed class ActiveItem
    {
        public Image Image = null!;
        public TranslateTransform Transform = null!;
        public double TextWidth;
        public double DurationMs;
        public bool IsStatic;
    }

    private readonly Dictionary<DanmakuItem, VisualInfo> _bitmapCache = new();
    private readonly Dictionary<DanmakuItem, ActiveItem> _active = new();
    private readonly Stack<Image> _pool = new();
    private readonly Typeface _typeface = new(new FontFamily("Microsoft YaHei UI"), FontStyles.Normal,
        FontWeights.Bold, FontStretches.Normal);
    private readonly Dictionary<uint, SolidColorBrush> _brushes = new();
    private static readonly LinearGradientBrush VipStrokeBrush = CreateVipStrokeBrush();
    private IReadOnlyList<DanmakuItem>? _items;
    private double _currentMs;
    private double _lastSetMs;
    private bool _paused;
    private bool _enabled = true;
    private int _scrollLaneCount = 8;
    private double _lanePitch = 32;

    public DanmakuCanvas()
    {
        IsHitTestVisible = false;
        ClipToBounds = true;
    }

    private static LinearGradientBrush CreateVipStrokeBrush()
    {
        var brush = new LinearGradientBrush
        {
            StartPoint = new Point(0, 0),
            EndPoint = new Point(1, 0),
            MappingMode = BrushMappingMode.RelativeToBoundingBox
        };
        brush.GradientStops.Add(new GradientStop(Color.FromRgb(0xF2, 0x50, 0x9E), 0));
        brush.GradientStops.Add(new GradientStop(Color.FromRgb(0x30, 0x8B, 0xCD), 1));
        brush.Freeze();
        return brush;
    }

    public bool DanmakuEnabled
    {
        get => _enabled;
        set
        {
            if (_enabled == value) return;
            _enabled = value;
            ClearActive();
            if (_enabled) SpawnActive();
        }
    }

    public int Count => _items?.Count ?? 0;

    public void SetItems(IReadOnlyList<DanmakuItem>? items)
    {
        _items = items;
        _paused = false;
        _bitmapCache.Clear();
        ClearActive();
        PrepareLanes();
    }

    /// <summary>播放过程中由 UI 计时器按媒体位置调用；只在时间跨越弹幕起点/终点时增删元素。</summary>
    public void SetTime(double milliseconds)
    {
        if (Math.Abs(milliseconds - _lastSetMs) < 1) return;
        _lastSetMs = milliseconds;
        bool jumped = milliseconds + 100 < _currentMs || milliseconds > _currentMs + 1500;
        _currentMs = milliseconds;
        if (!_enabled || _items is null) return;
        if (jumped)
        {
            ClearActive();
            SpawnActive();
            return;
        }
        SpawnActive();
        RemoveExpired();
    }

    /// <summary>拖动进度条 / 跳转时重建当前时刻的弹幕。</summary>
    public void SeekTo(double milliseconds)
    {
        _lastSetMs = milliseconds;
        _currentMs = milliseconds;
        if (!_enabled || _items is null)
        {
            ClearActive();
            return;
        }
        ClearActive();
        SpawnActive();
    }

    public void Pause()
    {
        if (_paused) return;
        _paused = true;
        foreach (KeyValuePair<DanmakuItem, ActiveItem> pair in _active)
        {
            ActiveItem item = pair.Value;
            if (item.IsStatic) continue;
            double elapsed = _currentMs - pair.Key.TimeMs;
            item.Transform.BeginAnimation(TranslateTransform.XProperty, null);
            item.Transform.X = ComputeScrollX(pair.Key.Mode, elapsed, item.DurationMs, item.TextWidth) - BitmapPadding;
        }
    }

    public void Resume()
    {
        if (!_paused) return;
        _paused = false;
        foreach (KeyValuePair<DanmakuItem, ActiveItem> pair in _active)
        {
            ActiveItem item = pair.Value;
            if (item.IsStatic) continue;
            StartAnimation(pair.Key, item);
        }
    }

    protected override void OnRenderSizeChanged(SizeChangedInfo sizeInfo)
    {
        base.OnRenderSizeChanged(sizeInfo);
        if (_items is null) return;
        PrepareLanes();
        _bitmapCache.Clear();
        ClearActive();
        SpawnActive();
    }

    private double ComputeLanePitch()
    {
        double baseSize = ActualHeight > 0 ? Math.Clamp(ActualHeight / 30.0, 14, 24) : 20;
        var probe = new FormattedText("测", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            _typeface, baseSize, Brushes.White, 1.0);
        return probe.Height + 4;
    }

    private void PrepareLanes()
    {
        if (_items is null) return;
        _lanePitch = ComputeLanePitch();
        _scrollLaneCount = ActualHeight > 8
            ? Math.Max(1, (int)Math.Floor((ActualHeight - 8) / _lanePitch))
            : 8;
        var scrollFree = new double[_scrollLaneCount];
        var topFree = new double[StaticLaneCount];
        var bottomFree = new double[StaticLaneCount];
        for (int i = 0; i < _scrollLaneCount; i++) scrollFree[i] = double.NegativeInfinity;
        for (int i = 0; i < StaticLaneCount; i++)
        {
            topFree[i] = double.NegativeInfinity;
            bottomFree[i] = double.NegativeInfinity;
        }

        foreach (DanmakuItem d in _items)
        {
            d.Lane = -1;
            d.Visible = false;
            double t = d.TimeMs;
            if (d.Mode == 6 || d.Mode is 1 or 2 or 3)
            {
                int lane = -1;
                for (int i = 0; i < _scrollLaneCount; i++)
                {
                    if (scrollFree[i] <= t) { lane = i; break; }
                }
                if (lane < 0) continue;
                // 滚动弹幕轨道占用间隔（比顶部/底部固定弹幕更紧凑）
                scrollFree[lane] = t + ScrollLaneIntervalMs;
                d.Lane = lane;
                d.Visible = true;
            }
            else if (d.Mode == 5)
            {
                int lane = -1;
                for (int i = 0; i < StaticLaneCount; i++)
                {
                    if (topFree[i] <= t) { lane = i; break; }
                }
                if (lane < 0) continue;
                topFree[lane] = t + StaticDurationMs;
                d.Lane = lane;
                d.Visible = true;
            }
            else if (d.Mode == 4)
            {
                int lane = -1;
                for (int i = 0; i < StaticLaneCount; i++)
                {
                    if (bottomFree[i] <= t) { lane = i; break; }
                }
                if (lane < 0) continue;
                bottomFree[lane] = t + StaticDurationMs;
                d.Lane = lane;
                d.Visible = true;
            }
        }
    }

    private void SpawnActive()
    {
        if (_items is null || _items.Count == 0 || ActualWidth <= 0 || ActualHeight <= 0) return;
        double now = _currentMs;
        double baseSize = Math.Clamp(ActualHeight / 30.0, 14, 24);
        int start = LowerBound(now - ScrollDurationMs);
        for (int i = start; i < _items.Count; i++)
        {
            DanmakuItem d = _items[i];
            if (d.TimeMs > now) break;
            if (!d.Visible || d.Lane < 0) continue;
            if (_active.ContainsKey(d)) continue;
            double duration = d.Mode is 4 or 5 ? StaticDurationMs : ScrollDurationMs;
            double elapsed = now - d.TimeMs;
            if (elapsed < 0 || elapsed >= duration) continue;
            Spawn(d, baseSize, elapsed, duration);
        }
    }

    private void Spawn(DanmakuItem d, double baseSize, double elapsed, double duration)
    {
        VisualInfo visual = GetVisual(d, baseSize);
        Image image = _pool.Count > 0 ? _pool.Pop() : new Image();
        image.Source = visual.Bitmap;
        image.Width = visual.DrawWidth;
        image.Height = visual.DrawHeight;
        image.Stretch = Stretch.Fill;
        image.IsHitTestVisible = false;
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.LowQuality);
        var transform = new TranslateTransform();
        image.RenderTransform = transform;
        bool isStatic = d.Mode is 4 or 5;
        if (isStatic)
        {
            double x = (ActualWidth - visual.TextWidth) / 2;
            double y = d.Mode == 5
                ? 8 + d.Lane * _lanePitch
                : ActualHeight - 8 - (d.Lane + 1) * _lanePitch;
            SetLeft(image, x - BitmapPadding);
            SetTop(image, y - BitmapPadding);
        }
        else
        {
            SetLeft(image, 0);
            SetTop(image, 4 + d.Lane * _lanePitch - BitmapPadding);
            transform.X = ComputeScrollX(d.Mode, elapsed, duration, visual.TextWidth) - BitmapPadding;
        }
        Children.Add(image);
        var active = new ActiveItem
        {
            Image = image,
            Transform = transform,
            TextWidth = visual.TextWidth,
            DurationMs = duration,
            IsStatic = isStatic
        };
        _active[d] = active;
        if (!isStatic && !_paused)
        {
            StartAnimation(d, active);
        }
    }

    private VisualInfo GetVisual(DanmakuItem d, double baseSize)
    {
        if (_bitmapCache.TryGetValue(d, out VisualInfo? cached)) return cached;
        if (_bitmapCache.Count >= BitmapCacheLimit) _bitmapCache.Clear();
        double pixelsPerDip = VisualTreeHelper.GetDpi(this).PixelsPerDip;
        double fontSize = Math.Max(12, baseSize * (d.FontSize > 0 ? d.FontSize / 25.0 : 1.0));
        Brush fillBrush = d.IsVipGradient ? Brushes.White : BrushFor(d.Color);
        var fill = new FormattedText(d.Content, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            _typeface, fontSize, fillBrush, pixelsPerDip);
        var shadow = new FormattedText(d.Content, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight,
            _typeface, fontSize, Brushes.Black, pixelsPerDip);
        double textW = fill.WidthIncludingTrailingWhitespace;
        double textH = fill.Height;
        double scale = Math.Max(1.0, pixelsPerDip);
        double drawW = textW + BitmapPadding * 2;
        double drawH = textH + BitmapPadding * 2;
        int pw = Math.Max(1, (int)Math.Ceiling(drawW * scale));
        int ph = Math.Max(1, (int)Math.Ceiling(drawH * scale));
        var bitmap = new RenderTargetBitmap(pw, ph, 96 * scale, 96 * scale, PixelFormats.Pbgra32);
        var dv = new DrawingVisual();
        using (DrawingContext ctx = dv.RenderOpen())
        {
            if (d.IsVipGradient)
            {
                Geometry? geometry = fill.BuildGeometry(new Point(BitmapPadding, BitmapPadding));
                if (geometry is not null)
                {
                    double penWidth = Math.Max(0.5, fontSize * 0.05);
                    var pen = new Pen(VipStrokeBrush, penWidth) { LineJoin = PenLineJoin.Round };
                    pen.Freeze();
                    ctx.DrawGeometry(Brushes.White, pen, geometry);
                }
            }
            else
            {
                double p = BitmapPadding;
                ctx.DrawText(shadow, new Point(p - 1, p));
                ctx.DrawText(shadow, new Point(p + 1, p));
                ctx.DrawText(shadow, new Point(p, p - 1));
                ctx.DrawText(shadow, new Point(p, p + 1));
                ctx.DrawText(fill, new Point(p, p));
            }
        }
        bitmap.Render(dv);
        bitmap.Freeze();
        var visual = new VisualInfo
        {
            Bitmap = bitmap,
            TextWidth = textW,
            TextHeight = textH,
            DrawWidth = drawW,
            DrawHeight = drawH
        };
        _bitmapCache[d] = visual;
        return visual;
    }

    private void StartAnimation(DanmakuItem d, ActiveItem item)
    {
        double elapsed = Math.Clamp(_currentMs - d.TimeMs, 0, item.DurationMs);
        double remaining = item.DurationMs - elapsed;
        if (remaining <= 1) return;
        double startX = ComputeScrollX(d.Mode, elapsed, item.DurationMs, item.TextWidth) - BitmapPadding;
        double endX = (d.Mode == 6 ? ActualWidth : -item.TextWidth) - BitmapPadding;
        item.Transform.BeginAnimation(TranslateTransform.XProperty, null);
        item.Transform.X = startX;
        var animation = new DoubleAnimation(startX, endX, TimeSpan.FromMilliseconds(remaining))
        {
            FillBehavior = FillBehavior.HoldEnd
        };
        item.Transform.BeginAnimation(TranslateTransform.XProperty, animation);
    }

    private void RemoveExpired()
    {
        if (_active.Count == 0) return;
        List<DanmakuItem>? expired = null;
        foreach (DanmakuItem d in _active.Keys)
        {
            double duration = d.Mode is 4 or 5 ? StaticDurationMs : ScrollDurationMs;
            if (_currentMs - d.TimeMs >= duration)
            {
                expired ??= new List<DanmakuItem>();
                expired.Add(d);
            }
        }
        if (expired is null) return;
        foreach (DanmakuItem d in expired)
        {
            if (_active.TryGetValue(d, out ActiveItem? item))
            {
                Release(item);
                _active.Remove(d);
            }
        }
    }

    private void ClearActive()
    {
        foreach (ActiveItem item in _active.Values) Release(item);
        _active.Clear();
    }

    private void Release(ActiveItem item)
    {
        item.Transform.BeginAnimation(TranslateTransform.XProperty, null);
        Children.Remove(item.Image);
        item.Image.Source = null;
        item.Image.RenderTransform = null;
        _pool.Push(item.Image);
    }

    private double ComputeScrollX(int mode, double elapsed, double duration, double width)
    {
        double progress = Math.Clamp(elapsed / duration, 0, 1);
        return mode == 6
            ? -width + progress * (ActualWidth + width)
            : ActualWidth - progress * (ActualWidth + width);
    }

    private int LowerBound(double target)
    {
        int lo = 0, hi = _items!.Count;
        while (lo < hi)
        {
            int mid = (lo + hi) / 2;
            if (_items[mid].TimeMs < target) lo = mid + 1;
            else hi = mid;
        }
        return lo;
    }

    private Brush BrushFor(uint color)
    {
        if (_brushes.TryGetValue(color, out SolidColorBrush? cached)) return cached;
        byte r = (byte)(color >> 16);
        byte g = (byte)(color >> 8);
        byte b = (byte)color;
        int luminance = (r * 299 + g * 587 + b * 114) / 1000;
        if (luminance < 60)
        {
            r = 255;
            g = 255;
            b = 255;
        }
        var brush = new SolidColorBrush(Color.FromRgb(r, g, b));
        brush.Freeze();
        _brushes[color] = brush;
        return brush;
    }
}
