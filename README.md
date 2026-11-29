Corral keeps the real Windows 11 desktop icons inside translucent areas.

**Download:** [Corral-Setup.exe](https://github.com/adminprism/Corral/releases/download/v1.0.0/Corral-Setup.exe)

The installer is attached to [release v1.0.0](https://github.com/adminprism/Corral/releases/tag/v1.0.0). It is not stored in the source tree.

![Rolled-up areas on the desktop](docs/images/areas.png)

![The Programs area expanded](docs/images/areas-open.png)

## Install

Corral needs 64-bit Windows 11. A separate .NET install is not required.

1. Download [Corral-Setup.exe](https://github.com/adminprism/Corral/releases/download/v1.0.0/Corral-Setup.exe).
2. Run it. Administrator rights are not required. Choose the disk and folder. The suggested folder is `%LocalAppData%\Programs\Corral`.
3. Check “Create a Start menu shortcut” if you want a Corral shortcut in the Start menu. The shortcut is created only when that box is checked.

Uninstall it from Settings, Apps. The program files are removed. The saved layout in `%AppData%\Corral` stays.

The installer does not turn on startup. The “Start with Windows” checkbox in Settings does that, and it is saved only when you click Done.

## Use

The Corral icon sits next to the clock. Right-click it for a new area, a folder window, hiding the windows, layouts, settings, and the guide.

You can also create an area by right-dragging on empty desktop. A short right-click opens the Windows desktop menu.

Themes, color, corners, border, opacity, roll-up, fade, language, and the dark theme apply at once. The dark theme changes the program windows and does not change area colors.

## Build from source

You need the .NET 8 SDK and Inno Setup 6.

```
dotnet publish src/Corral/Corral.csproj -c Release -r win-x64 --self-contained true -p:Platform=x64
& "$env:LOCALAPPDATA\Programs\Inno Setup 6\ISCC.exe" installer/Corral.iss
```

If `iscc` is already on PATH, the second command can be `iscc installer/Corral.iss`.

The built installer is `installer/output/Corral-Setup.exe`.
