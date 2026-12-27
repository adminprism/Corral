Corral is a free replacement for Stardock Fences. It keeps the real Windows 11 desktop icons inside translucent areas.

**[Download Corral-Setup.exe](https://github.com/adminprism/Corral/releases/download/v1.1.0/Corral-Setup.exe)**

The installer is attached to [release v1.1.0](https://github.com/adminprism/Corral/releases/tag/v1.1.0).

![Rolled-up areas on the desktop](docs/images/areas.png)

![The Programs area expanded](docs/images/areas-open.png)

## Features

A folder window shows a real folder on the desktop. Create one from the tray with New folder window.

Areas have twelve themes: Tide, Grove, Amber, Dusk, Slate, Berry, Ink, Lagoon, Moss, Clay, Night, and Plum. Color, corners, border, and opacity can also be chosen for a single area. The dark theme changes the program windows and leaves area colors as they are.

Layouts place the areas on the monitor under the pointer: Right, Left, Top and bottom, and Four corners. Save layout… stores a named arrangement for later.

Ctrl+Alt+D shows the areas above other windows. Escape puts them back. A rolled-up area shows its title. An open area shows its icons and their names. Clicks pass through that picture. Folder windows are raised for real, so you can use them.

## Install

Corral needs 64-bit Windows 11. A separate .NET install is not required.

1. Download [Corral-Setup.exe](https://github.com/adminprism/Corral/releases/download/v1.1.0/Corral-Setup.exe).
2. Run it. Administrator rights are not required. Choose the disk and folder. The suggested folder is `%LocalAppData%\Programs\Corral`.
3. Check “Create a desktop shortcut” to put a Corral icon on the desktop. Check “Create a Start menu shortcut” for the Start menu. Each shortcut is created only when its box is checked.

Uninstall it from Settings, Apps. The program files are removed. The saved layout in `%AppData%\Corral` stays.

The installer does not turn on startup. The “Start with Windows” checkbox in Settings does that, and it is saved only when you click Done.

## Use

The Corral icon sits next to the clock. Right-click it for a new area, a new folder window, hiding the windows, layouts, settings, and the Manual.

You can also create an area by right-dragging on empty desktop. A short right-click opens the Windows desktop menu.

Themes, color, corners, border, opacity, roll-up, fade, language, and the dark theme apply at once. The dark theme changes the program windows and does not change area colors.

### Icon rules

Open **Icon rules…** from the tray. Rules run from top to bottom. Use **Add**, **Remove**, **Up**, and **Down** to edit the list. The first enabled rule that matches the file name and passes its exclusions wins. **Leave in place** stops the search. Use commas or semicolons to separate masks. Matching ignores case. `*` matches any text and `?` matches one character.

| File name | Except | Example destination |
|---|---|---|
| `Screenshot*.png` | | Screenshots |
| `*.pdf, *.docx` | `Private*` | Documents |
| `*.zip, *.rar` | | Archives |
| `*` | | Incoming |

Create destination areas first. Folder windows cannot be destinations. By default, rules only affect new icons. Dropping an icon directly in an area takes precedence. To reorganize existing icons, including those in other areas, check **Also apply to existing icons** and confirm the proposed moves. File locations stay unchanged. Named layouts include the rules.

Corral watches the user and public desktop folders for changes and checks Explorer every five seconds as a fallback.

## Build from source

You need the .NET 8 SDK and Inno Setup 6.

Run `dotnet test Corral.sln -c Release` on Windows to check the layout logic and saved files. The tests use simulated icons and temporary layouts.

To measure the time and memory allocated per layout calculation, run the following command twice on the same machine before and after a change. The benchmark averages 100 calculations for each set of 100, 500, and 1,000 icons in five unchanged areas. Explorer and window rendering are outside the measurement.

```powershell
dotnet test Corral.sln -c Release -p:Platform=x64 --filter FullyQualifiedName~StableLayout --logger "console;verbosity=detailed"
```

To build the installer, run these commands from the repository root.

```
dotnet publish src/Corral/Corral.csproj -c Release -r win-x64 --self-contained true -p:Platform=x64
& "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe" installer/Corral.iss
```

If `iscc` is already on PATH, the second command can be `iscc installer/Corral.iss`.

The built installer is `installer/output/Corral-Setup.exe`.

## Updates

**1.1.0.** Open **Icon rules…** from the tray to sort new icons by filename, set priorities and exclusions, or preview changes to existing icons. Named layouts now include rules. Corral watches for desktop changes, caches layout calculations, and keeps keyboard focus in the current app when folder windows reappear.

**1.0.1.** A rolled-up icon area opens when a file or shortcut is dragged onto its title. Dragging a window does not open it.
