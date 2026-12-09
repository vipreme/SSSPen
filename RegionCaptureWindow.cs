using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;
using WPath = System.Windows.Shapes.Path;

namespace SSSPen;

/// <summary>Выделение области: рамка, ползунки по краям, размер, рисование на скриншоте.</summary>
public sealed class RegionCaptureWindow : Window
{
    private const double HandleHit = 9;

    private static readonly Cursor[] HandleCursors =
    {
        Cursors.SizeNWSE, Cursors.SizeNS, Cursors.SizeNESW, Cursors.SizeWE,
        Cursors.SizeNWSE, Cursors.SizeNS, Cursors.SizeNESW, Cursors.SizeWE,
    };

    private enum Drag { None, New, Move, Resize, Draw, Erase }

    private readonly AppSettings _s;
    private readonly Action<string, string> _notify;
    private readonly BitmapSource _bg;
    private readonly double _w, _h;            // размер окна в DIP
    private readonly double _scaleX, _scaleY;  // физические пиксели / DIP

    private readonly Canvas _root = new();
    private readonly WPath _dim = new() { Fill = new SolidColorBrush(Color.FromArgb(150, 0, 0, 0)), IsHitTestVisible = false };
    private readonly Canvas _annot = new() { IsHitTestVisible = false };
    // рамка выделения: тонкая пунктирная линия; белые штрихи поверх чёрных (со сдвигом), чтобы было видно на любом фоне
    private const double EdgeThickness = 0.75;   // толщина рамки (в DIP); длина штриха = 5 толщин
    private readonly Rectangle _borderBack = new()
    {
        Stroke = Brushes.Black, StrokeThickness = EdgeThickness,
        StrokeDashArray = new DoubleCollection { 5, 5 }, StrokeDashOffset = 5,
        IsHitTestVisible = false, Visibility = Visibility.Hidden,
    };
    private readonly Rectangle _border = new()
    {
        Stroke = Brushes.White, StrokeThickness = EdgeThickness,
        StrokeDashArray = new DoubleCollection { 5, 5 },
        IsHitTestVisible = false, Visibility = Visibility.Hidden,
    };
    private readonly Rectangle[] _handles = new Rectangle[8];
    private readonly Border _sizeLabel;
    private readonly TextBlock _sizeText;
    private readonly Canvas _hit = new() { Background = Brushes.Transparent, Cursor = CursorKit.Current };
    private Border _toolbar = null!;
    private readonly Dictionary<Tool, Border> _toolBtns = new();
    private readonly List<(Border Sw, string Hex)> _swatches = new();

    private Rect _sel;
    private bool _hasSel;
    private Drag _drag = Drag.None;
    private Point _dragStart;
    private Rect _dragSel;
    private int _handle;
    private Tool? _tool;
    private bool _toolbarMoved;     // панель перетащили вручную — не двигаем её автоматически
    private bool _tbDragging;
    private Vector _tbGrab;
    private Shape? _cur;
    private double _curThickness;
    private ImageBrush? _blurBrush;
    private ImageBrush? _pixelBrush;
    private const double PixelBlock = 10;   // размер «пикселя» при пикселизации (DIP)
    private const double BlurRadius = 14;   // сила размытия (DIP)
    private readonly List<Shape> _history = new();

    public RegionCaptureWindow(System.Drawing.Bitmap bmp, AppSettings s, Action<string, string> notify)
    {
        _s = s;
        _notify = notify;

        _w = SystemParameters.VirtualScreenWidth;
        _h = SystemParameters.VirtualScreenHeight;
        _scaleX = bmp.Width / _w;
        _scaleY = bmp.Height / _h;
        _bg = ScreenCapture.ToBitmapSource(bmp, 96 * _scaleX, 96 * _scaleY);
        bmp.Dispose();

        WindowStyle = WindowStyle.None;
        ResizeMode = ResizeMode.NoResize;
        Topmost = true;
        ShowInTaskbar = false;
        Background = Brushes.Black;
        Left = SystemParameters.VirtualScreenLeft;
        Top = SystemParameters.VirtualScreenTop;
        Width = _w;
        Height = _h;

        _root.Width = _w;
        _root.Height = _h;
        _annot.Width = _w;
        _annot.Height = _h;
        _hit.Width = _w;
        _hit.Height = _h;
        Content = _root;

        _root.Children.Add(new Image
        {
            Source = _bg, Width = _w, Height = _h, Stretch = Stretch.Fill, IsHitTestVisible = false,
        });
        _root.Children.Add(_dim);
        _root.Children.Add(_annot);
        _root.Children.Add(_borderBack);
        _root.Children.Add(_border);

        for (int i = 0; i < 8; i++)
        {
            _handles[i] = new Rectangle
            {
                Width = 7, Height = 7,
                Fill = Brushes.White,
                Stroke = new SolidColorBrush(Color.FromRgb(0x20, 0x20, 0x20)),
                StrokeThickness = 1,
                IsHitTestVisible = false,
                Visibility = Visibility.Hidden,
            };
            _root.Children.Add(_handles[i]);
        }

        _sizeText = new TextBlock { Foreground = Brushes.White, FontSize = 12 };
        _sizeLabel = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xCC, 0x20, 0x21, 0x24)),
            CornerRadius = new CornerRadius(4),
            Padding = new Thickness(6, 2, 6, 2),
            Child = _sizeText,
            IsHitTestVisible = false,
            Visibility = Visibility.Hidden,
        };
        _root.Children.Add(_sizeLabel);

        _root.Children.Add(_hit);
        BuildToolbar();
        _root.Children.Add(_toolbar);

        _hit.MouseLeftButtonDown += OnDown;
        _hit.MouseMove += OnMove;
        _hit.MouseLeftButtonUp += OnUp;

        PreviewKeyDown += OnKey;
        Loaded += (_, _) => { Activate(); Focus(); };

        UpdateChrome();
    }

    // ---------- панель инструментов редактора ----------

    private bool _toolbarVertical;

    private void BuildToolbar()
    {
        _toolbar = new Border
        {
            Background = new SolidColorBrush(Color.FromArgb(0xF2, 0x20, 0x21, 0x24)),
            BorderBrush = new SolidColorBrush(Color.FromRgb(0x44, 0x46, 0x4B)),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(4),
            Visibility = Visibility.Hidden,
        };
        SetToolbarOrientation(false);
    }

    /// <summary>Горизонтальная панель — снизу/внутри выделения, вертикальная — сбоку.</summary>
    private void SetToolbarOrientation(bool vertical)
    {
        if (_toolbar.Child != null && _toolbarVertical == vertical) return;

        _toolbarVertical = vertical;
        _toolBtns.Clear();
        _swatches.Clear();
        _toolbar.Child = BuildPanel(vertical);
        RefreshToolbar();
    }

    private Size MeasureToolbar()
    {
        _toolbar.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        return _toolbar.DesiredSize;
    }

    private StackPanel BuildPanel(bool vertical)
    {
        var panel = new StackPanel { Orientation = vertical ? Orientation.Vertical : Orientation.Horizontal };

        var grip = new Border
        {
            Width = vertical ? double.NaN : 12,
            Height = vertical ? 12 : double.NaN,
            Background = Brushes.Transparent,
            Cursor = Cursors.SizeAll,
            ToolTip = Loc.T("tb.drag"),
            Child = new TextBlock
            {
                Text = vertical ? "\u22EF" : "\u22EE",
                FontSize = 16,
                Foreground = new SolidColorBrush(Color.FromRgb(0x80, 0x84, 0x8A)),
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Center,
            },
        };
        grip.MouseLeftButtonDown += (_, e) =>
        {
            _tbDragging = true;
            _tbGrab = e.GetPosition(_root) - new Point(Canvas.GetLeft(_toolbar), Canvas.GetTop(_toolbar));
            grip.CaptureMouse();
            e.Handled = true;
        };
        grip.MouseMove += (_, e) =>
        {
            if (!_tbDragging) return;
            Point q = e.GetPosition(_root);
            Canvas.SetLeft(_toolbar, Clamp(q.X - _tbGrab.X, 0, Math.Max(0, _w - _toolbar.ActualWidth)));
            Canvas.SetTop(_toolbar, Clamp(q.Y - _tbGrab.Y, 0, Math.Max(0, _h - _toolbar.ActualHeight)));
        };
        grip.MouseLeftButtonUp += (_, _) =>
        {
            _tbDragging = false;
            _toolbarMoved = true;
            grip.ReleaseMouseCapture();
        };
        panel.Children.Add(grip);

        void AddTool(Tool t, string icon, bool filled, string tip)
        {
            var b = UiKit.Button(icon, filled, tip, () => ToggleTool(t), 18, 30);
            _toolBtns[t] = b;
            panel.Children.Add(b);
        }

        AddTool(Tool.Pen, Icons.Pencil, true, Loc.T("tool.pen"));
        AddTool(Tool.Line, Icons.Line, false, Loc.T("tool.line"));
        AddTool(Tool.Arrow, Icons.Arrow, false, Loc.T("tool.arrow"));
        AddTool(Tool.Rect, Icons.Rect, false, Loc.T("tool.rect"));
        AddTool(Tool.Ellipse, Icons.Ellipse, false, Loc.T("tool.ellipse"));
        AddTool(Tool.Eraser, Icons.Eraser, false, Loc.T("tool.eraser"));
        AddTool(Tool.Blur, Icons.Blur, false, Loc.T("tool.blur"));
        AddTool(Tool.Pixelate, Icons.Pixelate, false, Loc.T("tool.pixelate"));
        panel.Children.Add(Sep(vertical));

        // цвета: в вертикальной панели — в два столбца, чтобы она была короче
        Panel swatchHost = vertical
            ? new System.Windows.Controls.Primitives.UniformGrid { Columns = 2, HorizontalAlignment = HorizontalAlignment.Center }
            : panel;

        foreach (string hex in _s.Palette)
        {
            Color c;
            try { c = (Color)ColorConverter.ConvertFromString(hex); }
            catch { c = Colors.Gray; }

            var sw = new Border
            {
                Width = 18, Height = 18,
                CornerRadius = new CornerRadius(9),
                Margin = vertical ? new Thickness(2) : new Thickness(2, 0, 2, 0),
                Background = new SolidColorBrush(c),
                BorderThickness = new Thickness(2),
                BorderBrush = Brushes.Transparent,
                Cursor = Cursors.Hand,
                VerticalAlignment = VerticalAlignment.Center,
            };
            string h = hex;
            sw.MouseLeftButtonUp += (_, _) =>
            {
                _s.CurrentColor = h;
                _s.Save();
                RefreshToolbar();
            };
            _swatches.Add((sw, hex));
            swatchHost.Children.Add(sw);
        }
        if (vertical) panel.Children.Add(swatchHost);
        panel.Children.Add(Sep(vertical));

        panel.Children.Add(UiKit.Button(Icons.Undo, false, Loc.T("ed.undo"), Undo, 18, 30));
        panel.Children.Add(Sep(vertical));
        panel.Children.Add(UiKit.Button(Icons.Save, false, Loc.T("ed.save"), SaveAndClose, 18, 30));
        panel.Children.Add(UiKit.Button(Icons.Copy, false, Loc.T("ed.copy"), CopyAndClose, 18, 30));
        panel.Children.Add(UiKit.Button(Icons.Close, false, Loc.T("ed.close"), Close, 18, 30));

        return panel;
    }

    private static Border Sep(bool vertical) => vertical
        ? new Border
        {
            Height = 1,
            Margin = new Thickness(4, 5, 4, 5),
            Background = new SolidColorBrush(Color.FromRgb(0x55, 0x58, 0x5E)),
        }
        : new Border
        {
            Width = 1, Height = 20,
            Margin = new Thickness(5, 0, 5, 0),
            Background = new SolidColorBrush(Color.FromRgb(0x55, 0x58, 0x5E)),
            VerticalAlignment = VerticalAlignment.Center,
        };

    private void ToggleTool(Tool t)
    {
        _tool = _tool == t ? null : t;
        RefreshToolbar();
    }

    private void RefreshToolbar()
    {
        foreach (var kv in _toolBtns)
            UiKit.SetActive(kv.Value, _tool == kv.Key);

        foreach (var (sw, hex) in _swatches)
            sw.BorderBrush = string.Equals(hex, _s.CurrentColor, StringComparison.OrdinalIgnoreCase)
                ? Brushes.White : Brushes.Transparent;
    }

    // прямоугольники мониторов в координатах окна (DIP)
    private List<Rect> MonitorRects()
    {
        var list = new List<Rect>();
        ScreenCapture.GetVirtualOrigin(out int vx, out int vy);
        foreach (var scr in System.Windows.Forms.Screen.AllScreens)
        {
            var b = scr.Bounds;
            list.Add(new Rect((b.X - vx) / _scaleX, (b.Y - vy) / _scaleY, b.Width / _scaleX, b.Height / _scaleY));
        }
        if (list.Count == 0) list.Add(new Rect(0, 0, _w, _h));
        return list;
    }

    // монитор, на котором больше всего выделения: панель всегда ищет место только в его пределах
    private Rect AreaFor(Rect sel)
    {
        Rect best = new Rect(0, 0, _w, _h);
        double bestArea = -1;
        foreach (Rect m in MonitorRects())
        {
            Rect i = Rect.Intersect(sel, m);
            double a = i.IsEmpty ? 0 : i.Width * i.Height;
            if (a > bestArea) { bestArea = a; best = m; }
        }
        return best;
    }

    private void PlaceToolbar()
    {
        if (!_hasSel) { _toolbar.Visibility = Visibility.Hidden; return; }

        _toolbar.Visibility = Visibility.Visible;
        const double gap = 8;

        Rect area = AreaFor(_sel);
        Rect inner = Rect.Intersect(_sel, area);
        if (inner.IsEmpty) inner = _sel;

        double x, y;
        Size sz;

        if (_toolbarMoved)
        {
            // панель перетащили вручную — оставляем место и вид как есть
            sz = MeasureToolbar();
            x = Canvas.GetLeft(_toolbar);
            y = Canvas.GetTop(_toolbar);
        }
        else
        {
            // 1. горизонтальная снизу
            SetToolbarOrientation(false);
            sz = MeasureToolbar();
            double w = sz.Width, h = sz.Height;

            if (_sel.Bottom + gap >= area.Top && _sel.Bottom + gap + h <= area.Bottom)
            {
                x = _sel.Right - w;
                y = _sel.Bottom + gap;
            }
            else
            {
                // 2-3. справа, затем слева — вертикальная (она узкая и помещается между выделением и краем монитора)
                SetToolbarOrientation(true);
                Size vs = MeasureToolbar();
                bool tallEnough = vs.Height <= area.Height;

                if (tallEnough && _sel.Right + gap >= area.Left && _sel.Right + gap + vs.Width <= area.Right)
                {
                    sz = vs;
                    x = _sel.Right + gap;
                    y = _sel.Bottom - vs.Height;
                }
                else if (tallEnough && _sel.Left - gap - vs.Width >= area.Left && _sel.Left - gap <= area.Right)
                {
                    sz = vs;
                    x = _sel.Left - gap - vs.Width;
                    y = _sel.Bottom - vs.Height;
                }
                else
                {
                    // 4. нигде нет места — горизонтальная внутри выделения, справа снизу
                    SetToolbarOrientation(false);
                    sz = MeasureToolbar();
                    x = inner.Right - sz.Width - gap;
                    y = inner.Bottom - sz.Height - gap;
                }
            }
        }

        if (double.IsNaN(x)) x = 0;
        if (double.IsNaN(y)) y = 0;

        // не выходим за пределы своего монитора и окна
        x = Clamp(x, area.Left, area.Right - sz.Width);
        y = Clamp(y, area.Top, area.Bottom - sz.Height);
        Canvas.SetLeft(_toolbar, Clamp(x, 0, Math.Max(0, _w - sz.Width)));
        Canvas.SetTop(_toolbar, Clamp(y, 0, Math.Max(0, _h - sz.Height)));
    }

    // Ctrl+A — выделить монитор под курсором, Ctrl+F — всё рабочее пространство (все мониторы)
    private void SelectMonitor()
    {
        if (_drag != Drag.None) return;

        var b = System.Windows.Forms.Screen.FromPoint(System.Windows.Forms.Cursor.Position).Bounds;
        ScreenCapture.GetVirtualOrigin(out int vx, out int vy);
        var r = new Rect((b.X - vx) / _scaleX, (b.Y - vy) / _scaleY, b.Width / _scaleX, b.Height / _scaleY);
        r.Intersect(new Rect(0, 0, _w, _h));
        ApplySelection(r);
    }

    private void SelectEverything()
    {
        if (_drag != Drag.None) return;
        ApplySelection(new Rect(0, 0, _w, _h));
    }

    private void ApplySelection(Rect r)
    {
        if (r.IsEmpty || r.Width < 1 || r.Height < 1) return;
        _sel = r;
        _hasSel = true;
        _toolbarMoved = false;
        UpdateChrome();
        PlaceToolbar();
    }

    // ---------- мышь ----------

    private static double Clamp(double v, double lo, double hi) => Math.Max(lo, Math.Min(hi, v));

    private Point ClampToWindow(Point p) => new(Clamp(p.X, 0, _w), Clamp(p.Y, 0, _h));

    private Point HandlePoint(int i)
    {
        double l = _sel.Left, t = _sel.Top, r = _sel.Right, b = _sel.Bottom;
        double cx = (l + r) / 2, cy = (t + b) / 2;
        return i switch
        {
            0 => new Point(l, t),
            1 => new Point(cx, t),
            2 => new Point(r, t),
            3 => new Point(r, cy),
            4 => new Point(r, b),
            5 => new Point(cx, b),
            6 => new Point(l, b),
            _ => new Point(l, cy),
        };
    }

    private int HitHandle(Point p)
    {
        for (int i = 0; i < 8; i++)
        {
            Point hp = HandlePoint(i);
            if (Math.Abs(p.X - hp.X) <= HandleHit && Math.Abs(p.Y - hp.Y) <= HandleHit)
                return i;
        }
        return -1;
    }

    private void OnDown(object sender, MouseButtonEventArgs e)
    {
        Point p = ClampToWindow(e.GetPosition(_hit));
        _dragStart = p;
        _dragSel = _sel;

        if (_hasSel)
        {
            int h = HitHandle(p);
            if (h >= 0)
            {
                _drag = Drag.Resize;
                _handle = h;
                _toolbar.Visibility = Visibility.Hidden;
            }
            else if (_sel.Contains(p))
            {
                if (_tool == Tool.Eraser)
                {
                    _drag = Drag.Erase;
                    EraseAt(p);
                }
                else if (_tool != null)
                {
                    BeginDraw(p);
                }
                else
                {
                    _drag = Drag.Move;
                    _toolbar.Visibility = Visibility.Hidden;
                }
            }
            else
            {
                BeginNew();
            }
        }
        else
        {
            BeginNew();
        }

        _hit.CaptureMouse();
    }

    private void BeginNew()
    {
        _drag = Drag.New;
        _hasSel = false;
        _toolbarMoved = false;
        ClearAnnotations();
        _toolbar.Visibility = Visibility.Hidden;
        UpdateChrome();
    }

    private void BeginDraw(Point p)
    {
        Brush brush;
        if (_tool == Tool.Blur || _tool == Tool.Pixelate)
        {
            // кисть, «закрашивающая» размытой / пикселизованной копией скриншота
            brush = _tool == Tool.Blur ? GetBlurBrush() : GetPixelBrush();
            _curThickness = _s.BlurBrushSize;
        }
        else
        {
            var solid = new SolidColorBrush(CurrentColor());
            solid.Freeze();
            brush = solid;
            _curThickness = _s.DrawThickness;
        }

        _cur = ShapeFactory.Create(_tool!.Value, p, brush, _curThickness);
        _annot.Children.Add(_cur);
        ShapeFactory.Update(_cur, _tool.Value, p, p, _curThickness);
        _drag = Drag.Draw;
    }

    // пикселизованная копия всего скриншота: уменьшаем в PixelBlock раз и растягиваем обратно без сглаживания
    private ImageBrush GetPixelBrush()
    {
        if (_pixelBrush != null) return _pixelBrush;

        int pxW = _bg.PixelWidth, pxH = _bg.PixelHeight;
        double dpiX = 96.0 * pxW / _w, dpiY = 96.0 * pxH / _h;
        int block = Math.Max(2, (int)Math.Round(PixelBlock * _scaleX));

        var small = new TransformedBitmap(_bg, new ScaleTransform(1.0 / block, 1.0 / block));
        var img = new Image { Source = small, Width = _w, Height = _h, Stretch = Stretch.Fill };
        RenderOptions.SetBitmapScalingMode(img, BitmapScalingMode.NearestNeighbor);
        img.Measure(new Size(_w, _h));
        img.Arrange(new Rect(0, 0, _w, _h));

        var rtb = new RenderTargetBitmap(pxW, pxH, dpiX, dpiY, PixelFormats.Pbgra32);
        rtb.Render(img);
        rtb.Freeze();

        _pixelBrush = new ImageBrush(rtb)
        {
            ViewportUnits = BrushMappingMode.Absolute,
            Viewport = new Rect(0, 0, _w, _h),
            Stretch = Stretch.Fill,
            TileMode = TileMode.None,
        };
        _pixelBrush.Freeze();
        return _pixelBrush;
    }

    // размытая копия всего скриншота; штрих блюра рисует её кусок в тех же координатах
    private ImageBrush GetBlurBrush()
    {
        if (_blurBrush != null) return _blurBrush;

        int pxW = _bg.PixelWidth, pxH = _bg.PixelHeight;
        double dpiX = 96.0 * pxW / _w, dpiY = 96.0 * pxH / _h;

        var img = new Image
        {
            Source = _bg, Width = _w, Height = _h, Stretch = Stretch.Fill,
            Effect = new BlurEffect { Radius = BlurRadius, KernelType = KernelType.Gaussian },
        };
        img.Measure(new Size(_w, _h));
        img.Arrange(new Rect(0, 0, _w, _h));

        var blurred = new RenderTargetBitmap(pxW, pxH, dpiX, dpiY, PixelFormats.Pbgra32);
        blurred.Render(img);

        // поверх оригинала: у краёв размытие полупрозрачное, и без подложки там просвечивала бы пустота
        var dv = new DrawingVisual();
        using (DrawingContext dc = dv.RenderOpen())
        {
            dc.DrawImage(_bg, new Rect(0, 0, _w, _h));
            dc.DrawImage(blurred, new Rect(0, 0, _w, _h));
        }
        var composed = new RenderTargetBitmap(pxW, pxH, dpiX, dpiY, PixelFormats.Pbgra32);
        composed.Render(dv);
        composed.Freeze();

        _blurBrush = new ImageBrush(composed)
        {
            ViewportUnits = BrushMappingMode.Absolute,
            Viewport = new Rect(0, 0, _w, _h),
            Stretch = Stretch.Fill,
            TileMode = TileMode.None,
        };
        _blurBrush.Freeze();
        return _blurBrush;
    }

    private void OnMove(object sender, MouseEventArgs e)
    {
        Point p = ClampToWindow(e.GetPosition(_hit));

        switch (_drag)
        {
            case Drag.None:
                UpdateHoverCursor(p);
                return;

            case Drag.New:
                _sel = new Rect(_dragStart, p);
                _hasSel = _sel.Width > 1 && _sel.Height > 1;
                UpdateChrome();
                break;

            case Drag.Move:
            {
                double x = Clamp(_dragSel.X + (p.X - _dragStart.X), 0, _w - _dragSel.Width);
                double y = Clamp(_dragSel.Y + (p.Y - _dragStart.Y), 0, _h - _dragSel.Height);
                _sel = new Rect(x, y, _dragSel.Width, _dragSel.Height);
                UpdateChrome();
                break;
            }

            case Drag.Resize:
            {
                double l = _dragSel.Left, t = _dragSel.Top, r = _dragSel.Right, b = _dragSel.Bottom;
                switch (_handle)
                {
                    case 0: l = p.X; t = p.Y; break;
                    case 1: t = p.Y; break;
                    case 2: r = p.X; t = p.Y; break;
                    case 3: r = p.X; break;
                    case 4: r = p.X; b = p.Y; break;
                    case 5: b = p.Y; break;
                    case 6: l = p.X; b = p.Y; break;
                    default: l = p.X; break;
                }
                _sel = new Rect(new Point(l, t), new Point(r, b));
                UpdateChrome();
                break;
            }

            case Drag.Erase:
                EraseAt(p);
                break;

            case Drag.Draw:
            {
                if (_cur == null) break;
                var q = new Point(Clamp(p.X, _sel.Left, _sel.Right), Clamp(p.Y, _sel.Top, _sel.Bottom));
                ShapeFactory.Update(_cur, _tool!.Value, ClampToSel(_dragStart), q, _curThickness);
                break;
            }
        }
    }

    private Point ClampToSel(Point p) =>
        new(Clamp(p.X, _sel.Left, _sel.Right), Clamp(p.Y, _sel.Top, _sel.Bottom));

    private void OnUp(object sender, MouseButtonEventArgs e)
    {
        _hit.ReleaseMouseCapture();

        switch (_drag)
        {
            case Drag.New:
                if (_sel.Width < 4 || _sel.Height < 4)
                    _hasSel = false;
                else
                    _hasSel = true;
                UpdateChrome();
                PlaceToolbar();
                break;

            case Drag.Move:
            case Drag.Resize:
                PlaceToolbar();
                break;

            case Drag.Draw:
                if (_cur != null)
                {
                    _history.Add(_cur);
                    _cur = null;
                }
                break;
        }

        _drag = Drag.None;
    }

    private void UpdateHoverCursor(Point p)
    {
        if (!_hasSel) { _hit.Cursor = CursorKit.Current; return; }

        int h = HitHandle(p);
        if (h >= 0) _hit.Cursor = HandleCursors[h];
        else if (_sel.Contains(p)) _hit.Cursor = _tool != null ? CursorKit.Current : Cursors.SizeAll;
        else _hit.Cursor = CursorKit.Current;
    }

    // ---------- отрисовка рамки ----------

    private void UpdateChrome()
    {
        var full = new RectangleGeometry(new Rect(0, 0, _w, _h));
        if (!_hasSel)
        {
            _dim.Data = full;
            _border.Visibility = Visibility.Hidden;
            _borderBack.Visibility = Visibility.Hidden;
            _sizeLabel.Visibility = Visibility.Hidden;
            foreach (var h in _handles) h.Visibility = Visibility.Hidden;
            return;
        }

        _dim.Data = new CombinedGeometry(GeometryCombineMode.Exclude, full, new RectangleGeometry(_sel));
        _annot.Clip = new RectangleGeometry(_sel);

        foreach (Rectangle edge in new[] { _borderBack, _border })
        {
            edge.Visibility = Visibility.Visible;
            Canvas.SetLeft(edge, _sel.Left);
            Canvas.SetTop(edge, _sel.Top);
            edge.Width = _sel.Width;
            edge.Height = _sel.Height;
        }

        for (int i = 0; i < 8; i++)
        {
            Point hp = HandlePoint(i);
            _handles[i].Visibility = Visibility.Visible;
            Canvas.SetLeft(_handles[i], hp.X - 3.5);
            Canvas.SetTop(_handles[i], hp.Y - 3.5);
        }

        _sizeText.Text = $"{Math.Round(_sel.Width * _scaleX)} × {Math.Round(_sel.Height * _scaleY)}";
        _sizeLabel.Visibility = Visibility.Visible;
        double ly = _sel.Top - 26;
        if (ly < 0) ly = _sel.Top + 4;
        Canvas.SetLeft(_sizeLabel, _sel.Left);
        Canvas.SetTop(_sizeLabel, ly);
    }

    // ---------- рисование на скриншоте ----------

    private Color CurrentColor()
    {
        try { return (Color)ColorConverter.ConvertFromString(_s.CurrentColor); }
        catch { return Colors.Red; }
    }

    private void EraseAt(Point p)
    {
        for (int i = _history.Count - 1; i >= 0; i--)
        {
            if (ShapeFactory.Hits(_history[i], _annot, p))
            {
                _annot.Children.Remove(_history[i]);
                _history.RemoveAt(i);
            }
        }
    }

    private void Undo()
    {
        if (_history.Count == 0) return;
        var last = _history[^1];
        _history.RemoveAt(_history.Count - 1);
        _annot.Children.Remove(last);
    }

    private void ClearAnnotations()
    {
        _annot.Children.Clear();
        _history.Clear();
    }

    // ---------- сохранить / копировать ----------

    private BitmapSource RenderResult()
    {
        int pxW = _bg.PixelWidth, pxH = _bg.PixelHeight;
        var rtb = new RenderTargetBitmap(pxW, pxH, 96.0 * pxW / _w, 96.0 * pxH / _h, PixelFormats.Pbgra32);

        var dv = new DrawingVisual();
        using (var dc = dv.RenderOpen())
            dc.DrawImage(_bg, new Rect(0, 0, _w, _h));
        rtb.Render(dv);
        rtb.Render(_annot);

        int x = (int)Math.Round(_sel.X * _scaleX);
        int y = (int)Math.Round(_sel.Y * _scaleY);
        int w = Math.Max(1, (int)Math.Round(_sel.Width * _scaleX));
        int h = Math.Max(1, (int)Math.Round(_sel.Height * _scaleY));
        x = Math.Max(0, Math.Min(x, pxW - 1));
        y = Math.Max(0, Math.Min(y, pxH - 1));
        w = Math.Min(w, pxW - x);
        h = Math.Min(h, pxH - y);

        var crop = new CroppedBitmap(rtb, new Int32Rect(x, y, w, h));
        var conv = new FormatConvertedBitmap(crop, PixelFormats.Bgr32, null, 0);
        conv.Freeze();
        return conv;
    }

    private void SaveAndClose()
    {
        if (!_hasSel) return;
        try
        {
            string folder = string.IsNullOrWhiteSpace(_s.RegionFolder) ? AppSettings.DefaultRegionFolder() : _s.RegionFolder;
            string path = ScreenCapture.SavePng(RenderResult(), folder, "sss");
            _notify(Loc.T("n.saved"), path);
        }
        catch (Exception ex)
        {
            MessageBox.Show(Loc.T("err.save") + " " + ex.Message, "SSSPen");
            return;
        }
        Close();
    }

    private void CopyAndClose()
    {
        if (!_hasSel) return;
        var bs = RenderResult();

        // кладём в буфер и сами пиксели, и файл с именем ddMMyyyy-sss-HHmmss.png —
        // при вставке в проводник/мессенджер/загрузку файлов имя будет таким же, как при сохранении
        string? file = null;
        try { file = ScreenCapture.SavePng(bs, ScreenCapture.ClipboardDir(), "sss"); }
        catch { }

        for (int attempt = 0; attempt < 3; attempt++)
        {
            try
            {
                var data = new DataObject();
                data.SetImage(bs);
                if (file != null)
                    data.SetFileDropList(new System.Collections.Specialized.StringCollection { file });
                Clipboard.SetDataObject(data, true);
                break;
            }
            catch
            {
                System.Threading.Thread.Sleep(100);   // буфер обмена может быть занят
            }
        }

        _notify(Loc.T("n.copied"), file ?? Loc.T("n.copiedText"));
        Close();
    }

    private void OnKey(object sender, KeyEventArgs e)
    {
        if (e.Key == Key.Escape)
        {
            e.Handled = true;
            Close();
        }
        else if (Keyboard.Modifiers == ModifierKeys.Control)
        {
            if (e.Key == Key.S) { e.Handled = true; SaveAndClose(); }
            else if (e.Key == Key.C) { e.Handled = true; CopyAndClose(); }
            else if (e.Key == Key.Z) { e.Handled = true; Undo(); }
            else if (e.Key == Key.A) { e.Handled = true; SelectMonitor(); }
            else if (e.Key == Key.F) { e.Handled = true; SelectEverything(); }
        }
    }
}
