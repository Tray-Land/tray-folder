using TrayFolder.Core;
using TrayFolder.ViewModels;

namespace TrayFolder.Tests;

[TestClass]
public sealed class SettingsViewModelTests
{
    private static SettingsViewModel Create(TestStartup startup, TestErrors? errors = null, TestFolders? folders = null,
        TestNavigation? navigation = null, TestProfiles? profiles = null, TestIcons? icons = null)
    {
        TestProfiles test = profiles ?? new TestProfiles();
        TestFolders shared = folders ?? new TestFolders();
        return new SettingsViewModel(test.Store, _ => shared, startup, test.Hotkeys, test.NameOf, icons ?? new TestIcons(),
            navigation ?? new TestNavigation(), new TestTextProvider(), errors ?? new TestErrors(), "Test");
    }

    private static async Task<SettingsViewModel> ShowAsync(TestStartup startup, TestErrors? errors = null, TestFolders? folders = null,
        TestNavigation? navigation = null, TestProfiles? profiles = null, TestIcons? icons = null)
    {
        SettingsViewModel vm = Create(startup, errors, folders, navigation, profiles, icons);
        vm.OnShown();
        await vm.LoadStartupCommand.ExecutionTask!;
        return vm;
    }

    [TestMethod]
    public async Task OnShown_EnabledState_DoesNotWriteProgrammaticToggle()
    {
        TestStartup startup = new() { State = StartupState.Enabled };

        using SettingsViewModel vm = await ShowAsync(startup);

        Assert.IsTrue(vm.IsStartupOn);
        Assert.IsTrue(vm.CanChangeStartup);
        Assert.AreEqual(0, startup.WriteCalls.Count);
    }

    [TestMethod]
    public async Task IsStartupOn_UserToggles_WritesTheNewState()
    {
        TestStartup startup = new();
        TaskCompletionSource<StartupState> write = new();
        startup.Writes.Enqueue(write);
        using SettingsViewModel vm = await ShowAsync(startup);

        vm.IsStartupOn = true;
        write.SetResult(StartupState.Enabled);
        await vm.SetStartupCommand.ExecutionTask!;

        Assert.IsTrue(startup.WriteCalls.Single().Enabled);
        Assert.IsTrue(vm.CanChangeStartup);
    }

    [TestMethod]
    public async Task CanChangeStartup_NotifiesWhenAWriteStartsAndEnds()
    {
        TestStartup startup = new();
        TaskCompletionSource<StartupState> write = new();
        startup.Writes.Enqueue(write);
        using SettingsViewModel vm = await ShowAsync(startup);
        List<bool> seen = [];
        vm.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(SettingsViewModel.CanChangeStartup))
            {
                seen.Add(vm.CanChangeStartup);
            }
        };

        vm.IsStartupOn = true;
        CollectionAssert.Contains(seen, false);
        write.SetResult(StartupState.Enabled);
        await vm.SetStartupCommand.ExecutionTask!;

        Assert.IsTrue(vm.CanChangeStartup);
    }

    [TestMethod]
    public async Task SetStartup_PendingWrite_DisablesToggleAndRejectsReentrantChange()
    {
        TestStartup startup = new();
        TaskCompletionSource<StartupState> write = new();
        startup.Writes.Enqueue(write);
        using SettingsViewModel vm = await ShowAsync(startup);

        vm.IsStartupOn = true;
        Task execution = vm.SetStartupCommand.ExecutionTask!;
        Assert.IsFalse(vm.CanChangeStartup);
        Assert.IsFalse(vm.SetStartupCommand.CanExecute(false));
        vm.IsStartupOn = false;
        Assert.AreEqual(1, startup.WriteCalls.Count);
        write.SetResult(StartupState.Enabled);
        await execution;

        Assert.IsTrue(vm.IsStartupOn);
        Assert.IsTrue(vm.CanChangeStartup);
    }

    [TestMethod]
    public async Task OnShown_ReopenedWithOlderRequestPending_DropsOldState()
    {
        TestStartup startup = new();
        TaskCompletionSource<StartupState> old = new();
        startup.Reads.Enqueue(old);
        using SettingsViewModel vm = Create(startup);
        vm.OnShown();
        Task first = vm.LoadStartupCommand.ExecutionTask!;
        vm.OnHidden();
        startup.State = StartupState.EnabledByPolicy;

        vm.OnShown();
        await vm.LoadStartupCommand.ExecutionTask!;
        old.SetResult(StartupState.Disabled);
        await first;

        Assert.IsTrue(startup.ReadTokens[0].IsCancellationRequested);
        Assert.IsTrue(vm.IsStartupOn);
        Assert.IsFalse(vm.CanChangeStartup);
        Assert.IsFalse(vm.LoadStartupCommand.IsRunning);
    }

    [TestMethod]
    public async Task SetStartup_ReopenedDuringCanceledWrite_PreventsSecondWriteUntilCompletion()
    {
        TestStartup startup = new();
        TaskCompletionSource<StartupState> write = new();
        startup.Writes.Enqueue(write);
        using SettingsViewModel vm = await ShowAsync(startup);
        vm.IsStartupOn = true;
        Task pending = vm.SetStartupCommand.ExecutionTask!;
        vm.OnHidden();

        vm.OnShown();
        await vm.LoadStartupCommand.ExecutionTask!;
        Assert.IsFalse(vm.CanChangeStartup);
        vm.IsStartupOn = true;
        Assert.AreEqual(1, startup.WriteCalls.Count);
        write.SetResult(StartupState.Enabled);
        await pending;

        Assert.IsTrue(startup.WriteCalls[0].Token.IsCancellationRequested);
        Assert.IsTrue(vm.CanChangeStartup);
    }

    [TestMethod]
    public async Task SetStartup_ServiceFails_RestoresKnownStateAndReportsError()
    {
        TestStartup startup = new();
        TaskCompletionSource<StartupState> write = new();
        startup.Writes.Enqueue(write);
        TestErrors errors = new();
        using SettingsViewModel vm = await ShowAsync(startup, errors);

        vm.IsStartupOn = true;
        Task execution = vm.SetStartupCommand.ExecutionTask!;
        write.SetException(new IOException("Failed to save"));
        await execution;

        Assert.IsFalse(vm.IsStartupOn);
        Assert.AreEqual(1, startup.WriteCalls.Count, "Restoring the known state is not a new write.");
        StringAssert.Contains(vm.ErrorMessage, "Failed to save");
        Assert.IsTrue(vm.HasError);
        Assert.AreEqual(1, errors.Exceptions.Count);
    }

    [TestMethod]
    public async Task OnShown_ListsEveryFolderWithItsIcon()
    {
        TestProfiles profiles = new(folders: 2);
        TestIcons icons = new();

        using SettingsViewModel vm = await ShowAsync(new TestStartup(), profiles: profiles, icons: icons);

        CollectionAssert.AreEqual(profiles.Store.Profiles.ToList(), vm.Folders.Select(f => f.Profile).ToList());
        Assert.IsTrue(vm.Folders.All(f => ReferenceEquals(f.Image, icons.Image)));
    }

    [TestMethod]
    public async Task OnShown_IconCannotBeDrawn_StillListsTheFolder()
    {
        TestIcons icons = new();
        TaskCompletionSource<object?> load = new();
        icons.PendingLoads.Enqueue(load);
        TestErrors errors = new();
        using SettingsViewModel vm = await ShowAsync(new TestStartup(), errors, icons: icons);

        load.SetException(new IOException("No icon"));

        Assert.AreEqual(1, vm.Folders.Count);
        Assert.IsFalse(vm.HasError, "A missing picture isn't worth a warning.");
        Assert.AreEqual(1, errors.Exceptions.Count);
    }

    [TestMethod]
    public async Task OpenFolder_ShowsItsSettings()
    {
        TestProfiles profiles = new(folders: 1);
        TestNavigation navigation = new();
        using SettingsViewModel vm = await ShowAsync(new TestStartup(), navigation: navigation, profiles: profiles);

        vm.Folders[1].OpenCommand.Execute(null);

        Assert.AreSame(profiles.Store.Profiles[1], navigation.FolderSettings.Single());
    }

    [TestMethod]
    public async Task AddFolder_Picked_AddsItAndShowsItsSettings()
    {
        TestProfiles profiles = new();
        TestNavigation navigation = new() { PickedFolder = @"C:\Picked" };
        using SettingsViewModel vm = await ShowAsync(new TestStartup(), navigation: navigation, profiles: profiles);

        await vm.AddFolderCommand.ExecuteAsync(null);

        Assert.AreEqual(@"C:\Picked", profiles.Store.Profiles[1].Path);
        Assert.AreSame(profiles.Store.Profiles[1], navigation.FolderSettings.Single());
    }

    [TestMethod]
    public async Task AddFolder_Picked_KeepsTheFlyoutOpenWhileTheIconIsAdded()
    {
        TestProfiles profiles = new();
        TestNavigation navigation = new() { PickedFolder = @"C:\Picked" };
        (int Held, int Released) duringAdd = default;
        profiles.Store.Changed += (_, _) => duringAdd = (navigation.KeepOpenCount, navigation.KeepOpenReleased);
        using SettingsViewModel vm = await ShowAsync(new TestStartup(), navigation: navigation, profiles: profiles);

        await vm.AddFolderCommand.ExecuteAsync(null);

        Assert.AreEqual((1, 0), duringAdd, "The new tray icon takes focus from the flyout.");
        Assert.AreEqual((1, 1), (navigation.KeepOpenCount, navigation.KeepOpenReleased));
    }

    [TestMethod]
    public async Task AddFolder_Canceled_AddsNothing()
    {
        TestProfiles profiles = new();
        using SettingsViewModel vm = await ShowAsync(new TestStartup(), profiles: profiles);

        await vm.AddFolderCommand.ExecuteAsync(null);

        Assert.AreEqual(1, profiles.Store.Profiles.Count);
    }

    [TestMethod]
    public void OnHidden_WhileRecording_StopsRecording()
    {
        using SettingsViewModel vm = Create(new TestStartup());
        vm.OnShown();
        vm.Hotkey.StartCommand.Execute(null);

        vm.OnHidden();

        Assert.IsFalse(vm.Hotkey.IsRecording);
    }

    [TestMethod]
    public async Task ClearRecent_EmptiesAndDisablesItself()
    {
        TestFolders folders = new() { RecentFolders = [@"C:\one", @"C:\two"] };
        using SettingsViewModel vm = await ShowAsync(new TestStartup(), folders: folders);
        Assert.IsTrue(vm.ClearRecentCommand.CanExecute(null));
        Assert.AreEqual("2 folders in the folder menu.", vm.RecentText);

        vm.ClearRecentCommand.Execute(null);

        Assert.IsFalse(vm.ClearRecentCommand.CanExecute(null));
        Assert.AreEqual("None yet.", vm.RecentText);
    }
}
