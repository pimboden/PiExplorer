# PiExplorer

A small multi-pane file explorer for Windows. Open as many folder panes as you like side by side,
copy or move files between them, and save sets of panes as named profiles so you can bring back
the same working layout for repetitive tasks.

![PiExplorer main window](docs/main-window.png)

## Download

Get the latest `PiExplorer.exe` from the [Releases page](https://github.com/pimboden/PiExplorer/releases/latest) –
no need to clone or compile. You only need the [.NET 11 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/11.0) (x64);
if it is missing, the app tells you and offers the download.

## Features

- **Multiple panes** side by side; drag a pane's grip to reorder, duplicate a pane, close it.
  Right-click a pane's grip or title for *Close all panes to the right* and *Close all but this pane*.
- **Resizable panes**: drag the bar between two panes to widen one of them; all other panes shrink
  in proportion to their width. Double-click a bar, or click *Equal pane widths* at the right end of
  the toolbar (shown only while the widths differ), to make all panes equally wide. Widths are kept
  in the session and in profiles.
- **Pane names** (optional): double-click a pane's grip (or right-click it, or use the list's context menu)
  to give the pane a name. The name is shown above the path bar and is kept in the session and in profiles.
- **Copy / move between panes** (F5 / F6) – files go to the pane you used before, else the neighbour.
- **Clipboard like Windows Explorer**: Ctrl+C / Ctrl+X / Ctrl+V (also in the list's context menu) copy,
  cut and paste the selected files and folders. It works both ways with Explorer. Pasting into the same
  folder creates `name - Copy`, `name - Copy (2)`, …; elsewhere, name conflicts show the usual Windows prompt.
- **Favorites / navigation panel** on the left with pinned folders, drives and libraries.
- **Profiles** (menu *Profiles*): save the currently open panes and their folders under a name,
  load them later, update a profile with the current panes, or delete it.
  Profiles are stored in `%AppData%\PiExplorer\profiles.json`.

  ![Profiles menu](docs/profiles-menu.png)

- **Path bar** at the bottom showing the full path of the selected item (or the active pane's folder).
- Remembers the last session (panes, window position, options).
- **Dark mode**: follows the Windows setting by default; choose System / Light / Dark under *Settings → Color mode* (the app restarts and restores your panes).
- **Updates**: on start the app checks GitHub for a newer release and asks whether to install it
  (declining a version means it is not offered again automatically). *Settings → Check for updates…*
  checks on demand. The new exe replaces the current one and the app restarts.
- Languages: English, German, Spanish (follows the Windows language by default).

  ![Language menu](docs/language-menu.png)

### Shortcuts

| Key | Action |
| --- | --- |
| Ctrl+T / Ctrl+W | New pane / close pane |
| Ctrl+Tab | Switch pane |
| F5 / F6 | Copy / move to the other pane |
| Ctrl+C / Ctrl+X / Ctrl+V | Copy / cut / paste files (clipboard, Explorer-compatible) |
| Ctrl+A | Select all |
| F7 | New folder |
| F2 / Del | Rename / delete |
| Alt+Left / Backspace | Back / up one folder |
| Ctrl+L | Edit the path |

## Requirements

The published exe is small because it does **not** bundle .NET. It needs the
**.NET 11 Desktop Runtime** (x64). If the runtime is missing, Windows shows a dialog with a link
to download it, and the app exits.

![Missing .NET runtime dialog](docs/missing-runtime.png)

## Build

Debug build:

```powershell
dotnet build
```

Publish the small single-file exe (framework-dependent, ~180 KB):

```powershell
dotnet publish PiExplorer.csproj -c Release -o publish
```

The result is `publish\PiExplorer.exe`.

## Release

Releases are built automatically by GitHub Actions. Push a version tag and the exe is attached to a new release:

```powershell
git tag v1.0.0
git push origin v1.0.0
```

## Simulate a missing .NET runtime

Point `DOTNET_ROOT` at an empty folder so the exe cannot find any runtime. The variable only
applies to the current PowerShell window.

```powershell
$env:DOTNET_ROOT = "$env:TEMP\no_dotnet"
New-Item -ItemType Directory -Force $env:DOTNET_ROOT | Out-Null
.\publish\PiExplorer.exe
```

The "install .NET" dialog appears instead of the app. To go back to normal:

```powershell
Remove-Item Env:DOTNET_ROOT
```
