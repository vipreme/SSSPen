using System;
using System.Collections.Generic;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace SSSPen;

public sealed class SettingsWindow : Window
{
    private static readonly string[] HotkeyRows =
    {
        "ToggleDraw", "ToggleToolbar", "ScreenshotFull", "ScreenshotRegion",
        "Line", "Rect", "Ellipse", "Arrow", "Eraser", "Undo", "Clear",
        "Color1", "Color2", "Color3", "Color4", "Color5", "Color6",
        "OpenSettings",
    };

    private readonly AppSettings _settings;
    private readonly Action _onSaved;
    private readonly Dictionary<string, TextBox> _boxes = new();
    private readonly List<string> _palette;
    private readonly List<Button> _paletteButtons = new();
    private readonly Slider _thickness;
    private readonly Slider _blur;
    private readonly Slider _toolbarScale;
    private readonly Slider _delay;
    private readonly CheckBox _startup;
    private readonly CheckBox _admin;
    private int _cursorStyle;
    private string _cursorFill;
    private string _cursorOutline;
    private double _cursorWidth;
    private readonly WrapPanel _tileHost = new() { Margin = new Thickness(0, 6, 0, 8) };
    private readonly Button _fillBtn = new() { Width = 150, Height = 30, Margin = new Thickness(0, 0, 10, 0) };
    private readonly Button _outlineBtn = new() { Width = 150, Height = 30 };
    private readonly ComboBox _lang;
    private readonly TextBox _fullFolder;
    private readonly TextBox _regionFolder;

    public SettingsWindow(AppSettings settings, Action onSaved)
    {
        _settings = settings;
        _onSaved = onSaved;
        _palette = new List<string>(settings.Palette);

        Title = Loc.T("s.title");
        Width = 500;
        MaxHeight = 780;
        SizeToContent = SizeToContent.Height;
        ResizeMode = ResizeMode.NoResize;
        Topmost = true;
        WindowStartupLocation = WindowStartupLocation.CenterScreen;

        var root = new StackPanel { Margin = new Thickness(16) };

        // --- горячие клавиши ---
        root.Children.Add(Header(Loc.T("s.hotkeys")));
        var grid = new Grid { Margin = new Thickness(0, 6, 0, 12) };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(220) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });

        int row = 0;
        foreach (string key in HotkeyRows)
        {
            grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            var tb1 = new TextBlock { Text = Loc.T("hk." + key), Margin = new Thickness(0, 4, 8, 4), VerticalAlignment = VerticalAlignment.Center };
            Grid.SetRow(tb1, row);
            Grid.SetColumn(tb1, 0);
            grid.Children.Add(tb1);

            settings.Hotkeys.TryGetValue(key, out string? combo);
            var box = new TextBox { Text = combo ?? "", IsReadOnly = true, Margin = new Thickness(0, 2, 0, 2), Padding = new Thickness(4) };
            box.PreviewKeyDown += CaptureKey;
            box.PreviewKeyUp += (sender, e) => { if (e.Key == Key.Snapshot) CaptureKey(sender, e); };   // PrintScreen часто приходит только как KeyUp
            _boxes[key] = box;
            Grid.SetRow(box, row);
            Grid.SetColumn(box, 1);
            grid.Children.Add(box);
            row++;
        }
        root.Children.Add(grid);

        // --- папки скриншотов ---
        root.Children.Add(Header(Loc.T("s.folders")));
        _fullFolder = FolderRow(root, Loc.T("s.fullFolder"), settings.FullFolder);
        _regionFolder = FolderRow(root, Loc.T("s.regionFolder"), settings.RegionFolder);

        // --- курсор для рисования ---
        _cursorStyle = settings.CursorStyle;
        _cursorFill = settings.CursorFill;
        _cursorOutline = settings.CursorOutline;
        _cursorWidth = settings.CursorOutlineWidth;

        var curHeader = Header(Loc.T("s.cursor"));
        curHeader.Margin = new Thickness(0, 14, 0, 0);
        root.Children.Add(curHeader);
        root.Children.Add(_tileHost);

        var curColors = new StackPanel { Orientation = Orientation.Horizontal, Margin = new Thickness(0, 0, 0, 12) };
        _fillBtn.Click += (_, _) =>
        {
            string? hex = PickHex(_cursorFill);
            if (hex != null) { _cursorFill = hex; RefreshCursorUi(); }
        };
        _outlineBtn.Click += (_, _) =>
        {
            string? hex = PickHex(_cursorOutline);
            if (hex != null) { _cursorOutline = hex; RefreshCursorUi(); }
        };
        curColors.Children.Add(_fillBtn);
        curColors.Children.Add(_outlineBtn);
        root.Children.Add(curColors);

        root.Children.Add(new TextBlock { Text = Loc.T("s.curWidth"), Margin = new Thickness(0, 0, 0, 2) });
        var widthSlider = new Slider
        {
            Minimum = 0, Maximum = 4, Value = _cursorWidth,
            TickFrequency = 0.5, IsSnapToTickEnabled = true,
            AutoToolTipPlacement = System.Windows.Controls.Primitives.AutoToolTipPlacement.TopLeft,
            AutoToolTipPrecision = 1,
            Margin = new Thickness(0, 0, 0, 12),
        };
        widthSlider.ValueChanged += (_, e) =>
        {
            _cursorWidth = e.NewValue;
            RefreshCursorUi();   // превью обновляются сразу
        };
        root.Children.Add(widthSlider);
        RefreshCursorUi();

        // --- палитра ---
        var palHeader = Header(Loc.T("s.colors"));
        palHeader.Margin = new Thickness(0, 14, 0, 0);
        root.Children.Add(palHeader);
        var wrap = new WrapPanel { Margin = new Thickness(0, 6, 0, 12) };
        for (int i = 0; i < _palette.Count; i++)
        {
            int idx = i;
            var btn = new Button { Width = 56, Height = 32, Margin = new Thickness(0, 0, 8, 0), Content = (i + 1).ToString() };
            btn.Click += (_, _) => PickColor(idx);
            _paletteButtons.Add(btn);
            wrap.Children.Add(btn);
            PaintButton(idx);
        }
        root.Children.Add(wrap);

        // --- толщина ---
        root.Children.Add(Header(Loc.T("s.thickness")));
        _thickness = new Slider
        {
            Minimum = 1, Maximum = 30, Value = settings.Thickness,
            TickFrequency = 1, IsSnapToTickEnabled = true,
            Margin = new Thickness(0, 6, 0, 12),
        };
        root.Children.Add(_thickness);

        // --- размер кисти блюра ---
        root.Children.Add(Header(Loc.T("s.blur")));
        _blur = new Slider
        {
            Minimum = 10, Maximum = 150, Value = settings.BlurBrushSize,
            TickFrequency = 2, IsSnapToTickEnabled = true,
            AutoToolTipPlacement = System.Windows.Controls.Primitives.AutoToolTipPlacement.TopLeft,
            AutoToolTipPrecision = 0,
            Margin = new Thickness(0, 6, 0, 12),
        };
        root.Children.Add(_blur);

        // --- размер панели ---
        root.Children.Add(Header(Loc.T("s.scale")));
        _toolbarScale = new Slider
        {
            Minimum = 0.6, Maximum = 2.0, Value = settings.ToolbarScale,
            TickFrequency = 0.05, IsSnapToTickEnabled = true,
            AutoToolTipPlacement = System.Windows.Controls.Primitives.AutoToolTipPlacement.TopLeft,
            AutoToolTipPrecision = 2,
            Margin = new Thickness(0, 6, 0, 12),
        };
        root.Children.Add(_toolbarScale);

        // --- задержка скриншота ---
        root.Children.Add(Header(Loc.T("s.delay")));
        _delay = new Slider
        {
            Minimum = 0, Maximum = 500, Value = settings.ScreenshotDelayMs,
            TickFrequency = 10, IsSnapToTickEnabled = true,
            AutoToolTipPlacement = System.Windows.Controls.Primitives.AutoToolTipPlacement.TopLeft,
            AutoToolTipPrecision = 0,
            Margin = new Thickness(0, 6, 0, 12),
        };
        root.Children.Add(_delay);

        // --- запуск с Windows ---
        _startup = new CheckBox
        {
            Content = Loc.T("s.startup"),
            IsChecked = settings.RunAtStartup,
            Margin = new Thickness(0, 0, 0, 12),
        };
        root.Children.Add(_startup);

        // --- права администратора ---
        _admin = new CheckBox
        {
            Content = Loc.T("s.admin"),
            IsChecked = settings.RunAsAdmin,
            Margin = new Thickness(0, 0, 0, 2),
        };
        root.Children.Add(_admin);
        root.Children.Add(new TextBlock
        {
            Text = Loc.T("s.adminHint"),
            TextWrapping = TextWrapping.Wrap,
            Foreground = Brushes.Gray,
            Margin = new Thickness(20, 0, 0, 12),
        });

        // --- язык ---
        root.Children.Add(Header(Loc.T("s.language")));
        _lang = new ComboBox { Margin = new Thickness(0, 6, 0, 14) };
        _lang.Items.Add("English");
        _lang.Items.Add("Русский");
        _lang.SelectedIndex = Loc.Lang == "ru" ? 1 : 0;
        root.Children.Add(_lang);

        // --- кнопки ---
        var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right };
        var save = new Button { Content = Loc.T("s.save"), Width = 100, Padding = new Thickness(6), Margin = new Thickness(0, 0, 8, 0), IsDefault = true };
        var cancel = new Button { Content = Loc.T("s.cancel"), Width = 100, Padding = new Thickness(6), IsCancel = true };
        save.Click += (_, _) => Save();
        cancel.Click += (_, _) => Close();   // IsCancel закрывает окно только в ShowDialog, а у нас Show — закрываем вручную
        buttons.Children.Add(save);
        buttons.Children.Add(cancel);
        root.Children.Add(buttons);

        Content = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Content = root };
    }

    private static TextBlock Header(string text) =>
        new() { Text = text, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };

    private static TextBox FolderRow(StackPanel parent, string label, string value)
    {
        parent.Children.Add(new TextBlock { Text = label, Margin = new Thickness(0, 6, 0, 2) });

        var dock = new DockPanel();
        var btn = new Button { Content = Loc.T("s.browse"), Padding = new Thickness(8, 2, 8, 2), Margin = new Thickness(6, 0, 0, 0) };
        DockPanel.SetDock(btn, Dock.Right);
        var tb = new TextBox { Text = value, Padding = new Thickness(4) };
        btn.Click += (_, _) =>
        {
            using var d = new System.Windows.Forms.FolderBrowserDialog { SelectedPath = tb.Text };
            if (d.ShowDialog() == System.Windows.Forms.DialogResult.OK)
                tb.Text = d.SelectedPath;
        };
        dock.Children.Add(btn);
        dock.Children.Add(tb);
        parent.Children.Add(dock);
        return tb;
    }

    private void CaptureKey(object sender, KeyEventArgs e)
    {
        e.Handled = true;
        var tb = (TextBox)sender;
        Key key = e.Key == Key.System ? e.SystemKey : e.Key;

        if (key == Key.Escape || key == Key.Delete || key == Key.Back)
        {
            tb.Text = "";
            HighlightDuplicates();
            return;
        }

        if (key is Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
            or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin
            or Key.None or Key.DeadCharProcessed or Key.ImeProcessed)
            return;

        var mods = Keyboard.Modifiers;
        var parts = new List<string>();
        if (mods.HasFlag(ModifierKeys.Control)) parts.Add("Ctrl");
        if (mods.HasFlag(ModifierKeys.Alt)) parts.Add("Alt");
        if (mods.HasFlag(ModifierKeys.Shift)) parts.Add("Shift");
        if (mods.HasFlag(ModifierKeys.Windows)) parts.Add("Win");
        parts.Add(HotkeyFormat.KeyName(key));
        tb.Text = string.Join("+", parts);
        HighlightDuplicates();
    }

    // ---------- курсор ----------

    private static string? PickHex(string current)
    {
        Color c = CursorKit.ParseColor(current, Colors.Black);
        using var dlg = new System.Windows.Forms.ColorDialog
        {
            FullOpen = true,
            Color = System.Drawing.Color.FromArgb(c.R, c.G, c.B),
        };
        if (dlg.ShowDialog() != System.Windows.Forms.DialogResult.OK) return null;
        var d = dlg.Color;
        return $"#{d.R:X2}{d.G:X2}{d.B:X2}";
    }

    private static void PaintColorButton(Button b, string label, string hex)
    {
        Color c = CursorKit.ParseColor(hex, Colors.Gray);
        b.Content = label;
        b.Background = new SolidColorBrush(c);
        double lum = 0.299 * c.R + 0.587 * c.G + 0.114 * c.B;
        b.Foreground = lum > 140 ? Brushes.Black : Brushes.White;
    }

    private void RefreshCursorUi()
    {
        PaintColorButton(_fillBtn, Loc.T("s.curFill"), _cursorFill);
        PaintColorButton(_outlineBtn, Loc.T("s.curOutline"), _cursorOutline);

        _tileHost.Children.Clear();
        for (int i = 0; i < CursorKit.Count; i++)
        {
            int idx = i;
            bool selected = idx == _cursorStyle;

            // серая «сцена», чтобы и чёрный, и белый цвет были видны в превью
            var stage = new Border
            {
                Background = new SolidColorBrush(Color.FromRgb(0x8A, 0x8F, 0x98)),
                CornerRadius = new CornerRadius(6),
                Padding = new Thickness(6),
                Child = MakeCursorPreview(idx),
            };
            var tile = new Border
            {
                Margin = new Thickness(0, 0, 10, 0),
                Padding = new Thickness(4),
                CornerRadius = new CornerRadius(10),
                BorderThickness = new Thickness(2),
                Cursor = Cursors.Hand,
                ToolTip = Loc.T("cur." + idx),
                Child = stage,
                // выбранный курсор — «горит» подложка и рамка
                Background = selected ? new SolidColorBrush(Color.FromRgb(0xCC, 0xE4, 0xF7)) : Brushes.Transparent,
                BorderBrush = selected ? new SolidColorBrush(Color.FromRgb(0x00, 0x78, 0xD7)) : Brushes.Transparent,
            };
            tile.MouseLeftButtonUp += (_, _) =>
            {
                _cursorStyle = idx;
                RefreshCursorUi();
            };
            _tileHost.Children.Add(tile);
        }
    }

    private FrameworkElement MakeCursorPreview(int style)
    {
        var group = new DrawingGroup();
        using (DrawingContext dc = group.Open())
        {
            // невидимый квадрат 32x32 фиксирует масштаб у всех превью
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, 32, 32));
            CursorKit.DrawShape(dc, style,
                CursorKit.ParseColor(_cursorFill, Colors.Black),
                CursorKit.ParseColor(_cursorOutline, Colors.White),
                _cursorWidth);
        }
        return new Image { Source = new DrawingImage(group), Width = 48, Height = 48, Stretch = Stretch.Fill };
    }

    private void PaintButton(int idx)
    {
        Color c;
        try { c = (Color)ColorConverter.ConvertFromString(_palette[idx]); }
        catch { c = Colors.Gray; }

        var btn = _paletteButtons[idx];
        btn.Background = new SolidColorBrush(c);
        double lum = 0.299 * c.R + 0.587 * c.G + 0.114 * c.B;
        btn.Foreground = lum > 140 ? Brushes.Black : Brushes.White;
    }

    private void PickColor(int idx)
    {
        Color c;
        try { c = (Color)ColorConverter.ConvertFromString(_palette[idx]); }
        catch { c = Colors.Red; }

        using var dlg = new System.Windows.Forms.ColorDialog
        {
            FullOpen = true,
            Color = System.Drawing.Color.FromArgb(c.R, c.G, c.B),
        };
        if (dlg.ShowDialog() == System.Windows.Forms.DialogResult.OK)
        {
            var d = dlg.Color;
            _palette[idx] = $"#{d.R:X2}{d.G:X2}{d.B:X2}";
            PaintButton(idx);
        }
    }

    // одинаковые сочетания вводить можно, но сохранить — нельзя
    private Dictionary<string, List<string>> FindDuplicates()
    {
        var map = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var kv in _boxes)
        {
            string combo = HotkeyFormat.Normalize(kv.Value.Text.Trim());
            if (combo.Length == 0) continue;
            if (!map.TryGetValue(combo, out var list))
                map[combo] = list = new List<string>();
            list.Add(kv.Key);
        }

        var dups = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);
        foreach (var kv in map)
            if (kv.Value.Count > 1)
                dups[kv.Key] = kv.Value;
        return dups;
    }

    private void HighlightDuplicates()
    {
        var bad = new HashSet<string>();
        foreach (var list in FindDuplicates().Values)
            foreach (string k in list)
                bad.Add(k);

        foreach (var kv in _boxes)
        {
            if (bad.Contains(kv.Key))
            {
                kv.Value.BorderBrush = Brushes.Red;
                kv.Value.BorderThickness = new Thickness(2);
            }
            else
            {
                kv.Value.ClearValue(Control.BorderBrushProperty);
                kv.Value.ClearValue(Control.BorderThicknessProperty);
            }
        }
    }

    private void Save()
    {
        var dups = FindDuplicates();
        if (dups.Count > 0)
        {
            HighlightDuplicates();
            var lines = new List<string>();
            foreach (var kv in dups)
            {
                var names = new List<string>();
                foreach (string k in kv.Value) names.Add(Loc.T("hk." + k));
                lines.Add(kv.Key + "  —  " + string.Join(", ", names));
            }
            MessageBox.Show(this,
                Loc.T("s.dupHeader") + "\n\n" + string.Join("\n", lines) + "\n\n" + Loc.T("s.dupFooter"),
                "SSSPen", MessageBoxButton.OK, MessageBoxImage.Warning);
            return;
        }

        foreach (var kv in _boxes)
            _settings.Hotkeys[kv.Key] = HotkeyFormat.Normalize(kv.Value.Text.Trim());

        _settings.FullFolder = string.IsNullOrWhiteSpace(_fullFolder.Text)
            ? AppSettings.DefaultFullFolder() : _fullFolder.Text.Trim();
        _settings.RegionFolder = string.IsNullOrWhiteSpace(_regionFolder.Text)
            ? AppSettings.DefaultRegionFolder() : _regionFolder.Text.Trim();

        _settings.Palette = new List<string>(_palette);
        if (Math.Abs(_settings.Thickness - _thickness.Value) > 0.001)
            _settings.CurrentThickness = null;   // базовая толщина изменилась — ползунок на панели снова вокруг неё
        _settings.Thickness = _thickness.Value;
        _settings.BlurBrushSize = _blur.Value;
        _settings.ToolbarScale = Math.Round(_toolbarScale.Value, 2);
        _settings.ScreenshotDelayMs = (int)Math.Round(_delay.Value);
        _settings.RunAtStartup = _startup.IsChecked == true;
        _settings.RunAsAdmin = _admin.IsChecked == true;
        _settings.CursorStyle = _cursorStyle;
        _settings.CursorFill = _cursorFill;
        _settings.CursorOutline = _cursorOutline;
        _settings.CursorOutlineWidth = _cursorWidth;
        _settings.Language = _lang.SelectedIndex == 1 ? "ru" : "en";
        _settings.Save();
        _onSaved();
        Close();
    }
}
