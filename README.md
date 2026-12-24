# Tray Folder

**A folder in your system tray.** Click the icon and your Downloads (or any folder you pick) pops up as a flyout, so you can drag the file you just saved straight into an email, a chat or a document, without opening File Explorer.

Want more than one folder at hand? Add as many as you like. Each gets its own icon, color, shortcut and layout.

Tray Folder is a small, tray-only WinUI 3 app for Windows 10 and 11. It has no main window. It only does work while the flyout is open.

<p align="center">
  <img src="docs/flyout.png" alt="The Tray Folder flyout showing the Downloads folder, grouped by Yesterday and Last week, with thumbnails, a search box, and sort, filter and view buttons" width="420">
</p>

## Features

- **Drag files out.** Drag one or many files from the flyout into Outlook, Teams, Slack, a browser upload box, a Word document or any other drop target. Drags are copy-only, so nothing moves or gets deleted. You can also select files and press <kbd>Ctrl</kbd>+<kbd>C</kbd>.
- **Drop files in.** Drag files or folders from File Explorer, or from another folder's flyout, onto the list to copy them there, or onto a subfolder to copy them into that. The flyout stays open while you drag. Or paste with <kbd>Ctrl</kbd>+<kbd>V</kbd>: copied files are copied, and cut files move. Windows asks what to do when a name is taken, and what arrived is selected so you can see where it went.
- **Newest first.** By default the list is sorted by date modified, newest first, and grouped the way Explorer groups Downloads (Today, Yesterday, Earlier this week, and so on).
- **Delete to the Recycle Bin.** Press <kbd>Delete</kbd> on a focused row, use the row's context menu, or drag files onto the bin that appears at the bottom while you drag. Files go to the Recycle Bin like in Explorer, and an "Undo delete" pill restores them for a few seconds. Before anything is touched, you're asked to confirm a large delete (10 or more items, or 1 GB or more) or one that includes folders, programs or scripts, system files or read-only files. Drags to other apps stay copy-only.
- **Pin it open.** The pin button keeps the flyout open while you drag several files, one after another.
- **Explorer-style view options.** Sort by name, date, type or size. Group by name, date, kind or size. Filter by kind (image, video, audio, document, archive, program) or by age (today, last week, month, year). Show or hide folders, hidden files and file extensions. Switch between a list and tiles.
- **Search.** Type to filter the folder as you go.
- **Real thumbnails.** Rows show the same shell thumbnails as Explorer.
- **Built-in preview.** Open a file's detail page to see an image, SVG, text file, audio or video clip, or PDF, along with its file info, without leaving the flyout. Large files fall back to info only, so a huge log or a 200 MP photo never stalls the flyout.
- **Context menu.** Preview, Open, Open with…, Cut, Copy, Copy as path, Paste, Show in File Explorer and Delete.
- **Any folder, and several of them.** Point it at Downloads, a screenshots folder, a project's output folder or anywhere else. Add more folders in settings and each gets its own tray icon and flyout. Recent folders are remembered. A tray icon's tooltip shows which folder it opens.
- **Icons you can tell apart.** Choose from 22 icons, such as a camera, a music note or a calendar, in one of ten colors or your own. Or pick any icon from an `.ico`, `.exe` or `.dll` file.
- **As simple as you like.** Choose small, medium or large icons, and hide the date and size, the folder name, or all the buttons and the search box. With the buttons hidden, clicking a file opens it instead of previewing it. Each folder keeps its own choices.
- **Folders as menus** (optional). Clicking a folder shows what is in it as a menu beside the list, with a submenu for each folder inside.
- **Shortcuts.** <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>F</kbd> shows or hides the first folder from anywhere. Change it or turn it off in settings, and give any folder a shortcut of its own.
- **Start with Windows** (optional) so the icon is ready after you sign in.
- **Light and dark.** The tray icon and flyout follow the system theme.
- **Private and light.** The app has no network access, no accounts and no telemetry. While the flyout is hidden it does nothing: no polling and no file watcher. It reads the folder when you open the flyout and watches it only while the flyout is visible.

## Using it

| Do this | To get this |
|---|---|
| Click the tray icon | Show or hide the flyout |
| Right-click the tray icon | Open, Folder settings, Settings, Exit |
| <kbd>Ctrl</kbd>+<kbd>Alt</kbd>+<kbd>F</kbd> | Show or hide the first folder in the list |
| Drag a row out of the list | Copy that file into whatever you drop it on |
| Drop files on the list, or on a subfolder in it | Copy them into that folder |
| <kbd>Ctrl</kbd>+<kbd>V</kbd> | Paste files into the open folder |
| Right-click a row | Preview, Open, Open with…, Cut, Copy, Copy as path, Paste, Show in File Explorer, Delete |
| <kbd>Esc</kbd> | Step back: a folder's settings to all settings, detail or settings to the list, then clear the search, then hide the flyout |

## Install

[<img src="docs/MSIX.svg" alt="Install TrayFolder (MSIX)" width="212">](https://github.com/Tray-Land/tray-folder/releases/latest/download/TrayFolder.appinstaller)

Download [TrayFolder.appinstaller](https://github.com/Tray-Land/tray-folder/releases/latest/download/TrayFolder.appinstaller) and open it. Windows installs the right version for your PC (x64 or ARM64) and keeps it updated.

Requires Windows 10 (2004) or later, or Windows 11.

## Several folders

Open settings (the gear in the flyout, or **Settings** in a tray icon's menu) and choose **Add a folder icon to the system tray…**. Each folder in the list has settings of its own: which folder it shows, its icon, its shortcut and how its list looks. You can also put it first or remove it. Removing a folder only removes its icon and settings, never your files.

Windows may put a new icon in the overflow, behind the arrow next to the other icons. Drag it onto the taskbar to keep it in view; apps can't do that for you.

## Build from source

You need Windows 10 (1809) or later, the .NET 10 SDK, and **Developer Mode** turned on (Settings → System → For developers).

```powershell
git clone https://github.com/Tray-Land/tray-folder.git
cd tray-folder

# Build and run with package identity. The winapp integration registers a loose-layout package for you.
dotnet run -c Debug -p:Platform=x64      # use ARM64 on Arm machines

# Test first-run behaviour with a clean slate
winapp run .\bin\x64\Debug\net10.0-windows10.0.26100.0 --clean
```

The app must run with package identity, so use `dotnet run` or `winapp run` and don't launch the exe directly. If an old instance is still running, `taskkill /IM TrayFolder.exe /F` before relaunching.

### Tests

The sort, filter and group logic is pure and has no WinRT dependency, so it runs in a plain `net10.0` test project:

```powershell
dotnet test TrayFolder.Tests
```

### Releasing

`build-msix-for-gh.ps1` builds a signed x64 + ARM64 `.msixbundle` and the auto-updating `.appinstaller` feed, verifies the signatures, tags the commit and creates a **draft** GitHub release for you to review. Signing uses a local `sign-msix` profile function that lives outside this repo.

1. Bump `Identity/@Version` in `Package.appxmanifest`, commit and push (updates only move to a higher version).
2. Run `.\build-msix-for-gh.ps1`, then review the draft.
3. Publish it as the latest release **without changing the tag**; the feed's addresses contain the tag.
4. Run `.\build-msix-for-gh.ps1 -VerifyPublished`.

Use `-SkipRelease` to build and sign only, or `-SkipRelease -NoSign` to check the build without signing.

## How it's built

| | |
|---|---|
| UI | WinUI 3 on Windows App SDK 2.5, [WinUIEx](https://github.com/dotMorten/WinUIEx) for windowing |
| Runtime | .NET 10, `net10.0-windows10.0.26100.0`, x64 and ARM64 |
| Packaging | MSIX, built and run with the [`winapp` CLI](https://github.com/microsoft/WinAppCli) |
| Native calls | [CsWin32](https://github.com/microsoft/CsWin32), plus raw vtable calls for shell thumbnails |

```
App.xaml.cs        One flyout per folder, tray menu, single instance, and the only exit path (no main window)
Views/             TrayFlyoutWindow hosts FlyoutPage (list), DetailPage (preview + info), SettingsPage and FolderSettingsPage
ViewModels/        State and behavior of each page and row, with the MVVM Toolkit; no WinRT types
Core/              Pure logic: folder profiles, FolderViewPolicy (sort/filter/group), shortcuts, icon colors and shapes, layout, service interfaces
Services/          Tray icons and their drawing, folder reading and watching, previews, drag data, copying files in, shell thumbnails, settings (JSON), startup, placement
TrayFolder.Tests/  Unit tests for Core and ViewModels
```

A few design choices worth knowing about:

- **Dragging can't await.** Rows resolve their `StorageItem` ahead of time (on thumbnail load, pointer press and selection) so the drag data can be filled in synchronously.
- **Only rows on or near the screen hold anything.** A row frees its thumbnail and `StorageItem` when it scrolls away and loads them again when it comes back, so a folder of photos costs about the same however far you scroll.
- **Shell calls stay off the UI thread.** Calling them inside layout callbacks pumps messages and XAML fails fast with a reentrancy error.
- **The flyout cleans up after itself.** It is hidden on dismiss and closed after a minute hidden. Anything it starts, it stops in `OnHidden` or `Dispose`.
- **Trim-safe COM.** `ShellThumbnail` avoids `[ComImport]` because trimmed Release builds drop built-in COM marshalling.
- **Submenus that load on demand.** WinUI submenus have no event for opening, so each starts with a "Loading…" line, and that line being loaded is the signal to read the folder.

See [`CLAUDE.md`](CLAUDE.md) and [`AGENTS.md`](AGENTS.md) for the full conventions used when working in this repo.

## License

[MIT](LICENSE) © 2026 Joseph Finney
