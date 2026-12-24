@AGENTS.md

## Tray app conventions

This is a tray-only WinUI 3 app built from the `winui-tray-app` skill scaffold on top of `winapp new`. Load that skill before changing app lifetime, the flyout, the tray icon, polling, settings, or secrets.

- Launch with `winapp run` (or `dotnet run`); never register the package by hand. Use `winapp run --clean` to test first-run behavior.
- `App.xaml.cs` owns the flyouts (one per folder), the tray menu, single instance, and the only exit path (the Exit menu). There is no main window. `Services/FolderTrayIcons` owns the tray icons.
- The flyout (`Views/TrayFlyoutWindow`) is hidden on dismiss and closed after a minute hidden. Anything a page starts, it must stop in `OnDeactivated` / `Dispose`.
- Nothing runs while the flyout is hidden: `VisibleViewModel.VisibleToken` ends a page's async work when it hides, and `FolderViewModel` re-reads the folder on show and watches it (`IFolderWatcher`) only while visible.
- No secrets: the app has no network access or keys. Settings are JSON in LocalSettings: `FolderProfileStorage` keeps one value per folder (a value holds 8 KB at most), `SettingsService` the recent folders and the app-wide shortcut.
- Put pure decision logic (parsing, policies, formatting) in classes with no WinRT dependency, so a plain `net10.0` test project can cover it.

## Tray Folder specifics

- The core interaction is dragging files out of the list. `Services/FileActions.FillDragData` puts StorageItems in the DataPackage (Copy only); rows (`FileItemViewModel`) resolve their StorageItem ahead of time (thumbnail load, pointer press, selection) because drag events cannot await.
- A row holds its thumbnail and StorageItem only while the list has a container for it: `FlyoutPage` calls `FolderViewModel.ReleaseRow` when the container is recycled (a selected row keeps its StorageItem, since a drag can take it along from off screen). Load for a row only if it is still in `_realizedItems`, or a fast scroll leaves it loaded for good.
- The list and grid set `CacheLength="0.5"` on their panels. Realized rows are most of an open flyout's memory, and the default keeps 4 screens of them each way. For the same reason, don't wrap rows in a control: a `SwipeControl` on each one cost about 16 MB with three flyouts open.
- Sort/filter/group logic is pure and lives in `Core/` (`FolderViewPolicy`, `FileKinds`), covered by `TrayFolder.Tests` (`dotnet test TrayFolder.Tests`).
- Each folder is a `FolderProfile` (id, path, icon, shortcut, view options) in `FolderProfileStore`. The id is also the tray icon's id, by which Windows remembers where the user put the icon: folder 1 keeps the id from when there was one icon, and ids are never reused. The first profile is what the global shortcut and a second launch open. The last one can't be removed, because a tray menu is the only way out of the app.
- Profiles and their `FolderViewOptions` outlive the flyouts. A ViewModel that subscribes to one must unsubscribe in `Dispose`, and a page that binds to one must call `Bindings.StopTracking()`, or the closed flyout stays in memory.
- `Core/HotkeyAssignments` decides who has which global shortcut (the app and each folder) and refuses one that is taken, saying by whom. `Services/HotkeyRegistrar` only talks to Windows.
- Tray icons are drawn by `Services/IconImages` on a worker thread: a shape tinted (`Core/IconColors`), or an icon from a file as it is. The shape is the app's own glyph or one of `Core/IconGlyphs`, which `Services/FontGlyphs` draws from Windows' icon font; pick only characters that both Segoe Fluent Icons and Segoe MDL2 Assets have. An icon that can't be loaded falls back to the shape, and a shape to the app's glyph. `FolderTrayIcons` frees the old handle after the new one is in place.
- `Core/ItemLayout` turns the icon size and details options into row and tile sizes; the templates bind to it through each row's `Layout`.
- `Views/SubfolderMenu` builds a folder's menu from `FolderViewModel.ReadMenuAsync`. Submenus have no opening event, so the disabled "Loading…" line's `Loaded` starts the read. Don't use `GotFocus` for that: it reads every folder arrowed past.
- Pages swap inside `TrayFlyoutWindow.PageHost`: `FlyoutPage` (list), `DetailPage` (preview + info, disposed on back), `SettingsPage` and `FolderSettingsPage` (one folder, built each time, disposed on leaving). Each implements `IFlyoutPage`. `GoBack` goes up one level.
- MVVM with the Toolkit. State and behavior go in `ViewModels/`, which the plain `net10.0` test project compiles, so no WinRT or WinUI types there. Platform objects a ViewModel holds (`Thumbnail`, `PreviewResult.Image`) are typed `object`, and XAML casts them: `{x:Bind (media:ImageSource)Thumbnail}`. Code-behind is for what only a view can do: raw input, focus, drag and drop, `SelectedItems`, and which rows are realized.
- The row context menu is built in code per right-click (`FlyoutPage.BuildItemMenu`); a single `MenuFlyout` shared by all rows through `ContextFlyout` opened empty after a page swap.
- Other menus are declared in XAML and bind to `FolderViewOptions`, which is observable. x:Bind function arguments can be enum members but not `x:True`/`x:False` for an `object` parameter: that crashes the XAML compiler (WMC9999).
- Delete goes through `IFileDeleter` (`Services/RecycleBinService`): `SHFileOperation` with ALLOWUNDO and WANTNUKEWARNING, so the shell prompts before it would delete for good. `Core/DeletePolicy` decides what must be confirmed first (`IFlyoutNavigation.ConfirmAsync`, default button Cancel). Undo works by reading the `$I` records in the user's `$Recycle.Bin` (`Core/RecycleRecord`) and moving the `$R` payload back; an item with no record is "deleted, no undo". The bin drop target accepts `Copy`, because the drag offers only Copy, and reads the drop as delete; it only shows for drags that started in the list (`BeginDrag`/`EndDrag`).
- Files come in through `IFileTransfer` (`Services/FileTransfer`), and `Core/TransferPlan` decides what is copied, moved or duplicated. A drop always copies. Don't accept a drop as Move: that tells the source app it may delete its originals, including ones the user skipped in the shell's conflict dialog. Cut and paste is how files move.
- The page takes drops, not the list: `AllowDrop` on a list makes it handle the drag itself. A drop holds its deferral only while the paths are read, because the source app hangs until it completes.
- `TrayFlyoutWindow` doesn't light-dismiss while a mouse button is down, because the press that took focus away may be the start of a drag onto the flyout. That is what lets files be dropped on a flyout that isn't pinned.
- Delete, copy and move all go through `Services/ShellFileOperation` (`SHFileOperation`), on a worker thread.
- Newest-wins async work uses `Core/LatestRequest`. Prefer `IAsyncRelayCommand.IsRunning` to a hand-kept busy flag.
- WinRT collection rule: don't target `IReadOnlyList<T>` with a non-empty collection expression (CsWinRT1032); use `List<T>`, an array, or `ToList()`.
- Shell and StorageFile calls run on a worker thread: made on the UI thread inside layout callbacks (ContainerContentChanging) they pump messages and XAML fails fast with a reentrancy error.
- Thumbnails come from `Services/ShellThumbnail` (IShellItemImageFactory via raw vtable calls). The shell answers `E_PENDING` for some files until it has warmed up, so `LoadAsync` asks again. Keep it free of `[ComImport]`: trimmed Release builds drop built-in COM marshalling.
- The group header uses `{Binding}` on a `[Bindable]` `FileGroupViewModel`; an `x:Bind` group header crashes the XAML compiler (WMC9999 with no message). The attribute is in `Views/FileGroupViewModel.Bindable.cs` because it is WinUI's.
