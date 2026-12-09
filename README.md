<p align="center">
  <img src="pencil.svg" width="96" alt="SSSPen icon">
</p>

<h1 align="center">SSSPen</h1>

<p align="center">
  Draw on top of any window and take screenshots — one small tray app for Windows.
</p>

---

**SSSPen** combines two tools that usually live in separate programs:

- **Screen annotation** (like Epic Pen): draw lines, arrows, shapes and freehand strokes right over your apps, presentations and video calls, then switch back to your mouse and keep working.
- **Screenshots**: grab the whole screen instantly, or select a region, annotate it, and save or copy it.
- This forms the name of the application: **S**creen**S**creen**S**hots**Pen**

Everything is driven by **global hotkeys** that you can rebind, plus a compact toolbar that you show or hide with one click on the tray icon.

## Features

**Drawing overlay**
- Draw over any window; clicks pass through to your apps when you are not drawing
- Pencil, line, arrow (with a filled, sharp head), rectangle, ellipse
- Eraser that removes whole strokes or shapes you touch
- **Blur brush** and **pixelate brush** in the region editor (several times larger than the normal brush; their size is set in Settings) to hide sensitive parts of a screenshot
- Six color slots (pure red, green, blue, yellow, white, black by default), editable; your last color is remembered
- Adjustable line thickness: the base value is set in Settings, and the toolbar slider adjusts it within ±50% so it is easy to fine-tune
- Three drawing cursors defined as SVG (a simple two-stroke arrow, a brush, a quill pen; see `assets/cursors/`), with configurable inner color, outer color and outline thickness — pick one in Settings
- Undo / clear all
- **Quick shapes:** press a hotkey, draw one shape, and SSSPen switches back to the mouse automatically
- **Persistent tools** from the toolbar: pick one and keep drawing until you choose the cursor

**Screenshots**
- **Full screen:** one hotkey, saved straight to a folder (monitor under the cursor). When the toolbar is hidden the screenshot is instant; when it is open, a short configurable delay lets it disappear first
- **Region:** select an area, drag the edge handles to resize it, move it, see its size in pixels, draw on it (pencil, line, arrow, rectangle, ellipse, eraser), then
  - `Ctrl+S` — save to your "captures" folder
  - `Ctrl+C` — copy to clipboard
  - `Ctrl+Z` — undo, `Esc` — cancel
  - `Ctrl+A` — select the monitor under the cursor, `Ctrl+F` — select the whole desktop (all monitors)
  - The toolbar always stays visible: below the selection; if there is no room, to the right (vertical); then to the left (vertical); and inside the selection when it fills the screen (you can also drag it by its handle)
- Separate, configurable save folders for full-screen and region screenshots
- Unique, server-friendly file names, the same for saving and copying: `ddMMyyyy-sss-HHmmss.png` for regions and `ddMMyyyy-sssf-HHmmss.png` for full screen (for example `29112026-sss-143005.png`). When you copy a region, the clipboard holds both the image and a file with that name, so pasting into a file manager or uploader keeps the name

**App**
- Toolbar: vertical strip, draggable, remembers its position, adjustable size, SVG icons
- Left-click the tray icon to show / hide the toolbar
- Rebindable hotkeys (click a field in Settings and press the new combination)
- Start with Windows (optional)
- **Launch as administrator** (optional): fixes screenshots in some fullscreen games; Windows asks for permission on every start, including autostart
- English (default) and Russian interface
- Settings are stored in `%AppData%\SSSPen\settings.json`

## Default hotkeys

All of these can be changed in **Settings**.

| Action | Hotkey |
|---|---|
| Pen on / off | `Ctrl+Alt+E` |
| Show / hide toolbar | `Ctrl+Alt+Q` |
| Quick line | `Ctrl+Alt+W` |
| Quick rectangle | `Ctrl+Alt+R` |
| Quick ellipse | `Ctrl+Alt+D` |
| Quick arrow | `Ctrl+Alt+A` |
| Eraser (stays on until you switch tools) | `Ctrl+Alt+X` |
| Undo / Clear all | `Ctrl+Alt+Z` / `Ctrl+Alt+C` |
| Color 1 – 6 | `Ctrl+Alt+1` … `Ctrl+Alt+6` |
| Full-screen screenshot | `Ctrl+PrintScreen` |
| Region screenshot | `PrintScreen` |
| Open settings | `Ctrl+Alt+S` |

Right mouse button while drawing also undoes the last stroke.

You can type the same combination into several fields while editing, but Settings will not let you save duplicates (they are highlighted in red). While Settings is open, all hotkeys are disabled and the toolbar is hidden, so pressing an existing combination just records it.

On Windows 11 the `PrintScreen` key may be reserved for the Snipping Tool; if SSSPen reports it as taken, turn off *Settings → Accessibility → Keyboard → Use the Print screen button to open screen capture*, or pick another combination.

If a hotkey is already taken by another program, SSSPen tells you at startup which ones failed so you can change them.

## Build from source

Requirements: **Windows 10 / 11** and the **[.NET 8 SDK](https://dotnet.microsoft.com/download/dotnet/8.0)**.

```bash
git clone <your-repo-url>
cd SSSPen
dotnet run
```

Build a single-file executable:

```bash
dotnet publish -c Release -r win-x64 --self-contained false -p:PublishSingleFile=true
```

The result is in `bin/Release/net8.0-windows/win-x64/publish/SSSPen.exe` (needs the .NET 8 Desktop Runtime on the target machine). Use `--self-contained true` if you want an exe that runs without installing .NET.

## How it works

- **WPF + a bit of WinAPI**, no third-party packages.
- The overlay is a transparent, topmost, full-screen window. In mouse mode it gets `WS_EX_TRANSPARENT`, so clicks go through; in drawing mode that flag is removed. It never takes focus (`WS_EX_NOACTIVATE`), so the app you are annotating stays active.
- Hotkeys use `RegisterHotKey`; screenshots use `BitBlt` with `CAPTUREBLT`, so your drawings end up in the capture too.
- Icons are plain SVG path data rendered by WPF; the executable icon is `spen.ico`.

## Project layout

| File | What it does |
|---|---|
| `Program.cs`, `AppController.cs` | startup, tray, hotkey wiring, screenshot flow |
| `OverlayWindow.cs` | the transparent drawing surface, tools, eraser |
| `ToolbarWindow.cs` | the vertical toolbar |
| `RegionCaptureWindow.cs` | Region selection and annotation |
| `ShapeFactory.cs` | shape creation (shared by overlay and region editor) |
| `SettingsWindow.cs`, `AppSettings.cs` | settings UI and JSON storage |
| `HotkeyManager.cs`, `Native.cs`, `Autostart.cs`, `Elevation.cs`, `ScreenCapture.cs` | WinAPI helpers |
| `Loc.cs` | English / Russian strings |

## Known limitations

- Windows only.
- Multi-monitor setups with **different DPI scaling** per monitor can misalign the overlay and region selection.
- The eraser removes whole strokes/shapes, not individual pixels, and erasing cannot be undone.
- No cloud upload of screenshots.
- Screenshots are saved as PNG.

## Contributing

Issues and pull requests are welcome. Ideas that would be nice to have: pixel eraser, highlighter/marker, text tool, blur/pixelate in region mode, screenshot upload.

## License

Add a license of your choice (for example MIT) before publishing.

---

## По-русски

**SSSPen** — маленькая программа для Windows в трее, которая объединяет рисование поверх экрана (как Epic Pen) и скриншоты.

- Рисование поверх любых окон: карандаш, линия, стрелка, прямоугольник, эллипс, ластик, 6 настраиваемых цветов, толщина, отмена.
- Быстрые фигуры по хоткею: нажал, нарисовал одну, и программа сама вернулась на мышь. Инструменты на панели — постоянные.
- Скриншот всего экрана (мгновенный, если панель скрыта) и скриншот области: рамка с маркерами, размер в пикселях, рисование на выделении, `Ctrl+S` — сохранить, `Ctrl+C` — копировать.
- Панель-полоска как в Epic Pen: открывается и скрывается кликом по иконке в трее, размер настраивается.
- Все бинды меняются в настройках, есть автозапуск с Windows и переключение языка (English по умолчанию, Русский).

Сборка: поставь .NET 8 SDK и выполни `dotnet run` в папке проекта. Подробности и таблица хоткеев — выше.
