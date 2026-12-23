using TrayFolder.Core;
using TrayFolder.ViewModels;

namespace TrayFolder.Tests;

[TestClass]
public sealed class FolderSettingsViewModelTests
{
    private readonly TestProfiles _test = new(folders: 1);
    private readonly TestFolders _folders = new();
    private readonly TestIcons _icons = new();
    private readonly TestNavigation _navigation = new();
    private readonly TestErrors _errors = new();

    private FolderProfile Second => _test.Store.Profiles[1];

    private FolderSettingsViewModel Show(FolderProfile profile)
    {
        FolderSettingsViewModel vm = new(profile, _test.Store, _folders, _test.Hotkeys, _test.NameOf, _icons, _navigation, new TestTextProvider(), _errors);
        vm.OnShown();
        return vm;
    }

    [TestMethod]
    public async Task ChooseFolder_Picked_ChangesTheFolder()
    {
        _navigation.PickedFolder = @"C:\Picked";
        using FolderSettingsViewModel vm = Show(Second);

        await vm.ChooseFolderCommand.ExecuteAsync(null);

        Assert.AreEqual(@"C:\Picked", _folders.RootPath);
        Assert.AreEqual(@"C:\Picked", vm.FolderPath);
        Assert.AreEqual("Picked", vm.Name);
        Assert.IsTrue(vm.CanResetFolder);
    }

    [TestMethod]
    public void ResetFolder_ReturnsToDownloads()
    {
        using FolderSettingsViewModel vm = Show(Second);

        vm.ResetFolderCommand.Execute(null);

        Assert.AreEqual(_folders.DownloadsPath, vm.FolderPath);
        Assert.IsFalse(vm.CanResetFolder);
    }

    [TestMethod]
    public void OnShown_DoesNotChangeTheIcon()
    {
        int writes = _test.Storage.Writes;

        using FolderSettingsViewModel vm = Show(Second);

        Assert.AreEqual(writes, _test.Storage.Writes);
        Assert.AreEqual("Automatic", vm.SelectedColor!.Name);
        Assert.IsNotNull(vm.Image);
    }

    [TestMethod]
    public void SelectedColor_Preset_SavesItAndRedraws()
    {
        using FolderSettingsViewModel vm = Show(Second);

        vm.SelectedColor = vm.Colors.Single(c => c.Id == "blue");

        Assert.AreEqual("blue", Second.Icon.Color);
        Assert.AreEqual("Blue", vm.IconDescription);
        Assert.AreEqual(new TrayIconStyle("blue"), _icons.Loads[^1]);
    }

    [TestMethod]
    public void Colors_LightTaskbar_ShowTheShadesForIt()
    {
        _icons.IsTaskbarLight = true;

        using FolderSettingsViewModel vm = Show(Second);

        Assert.AreEqual(IconColors.Resolve("blue", lightTaskbar: true), vm.Colors.Single(c => c.Id == "blue").Color);
    }

    [TestMethod]
    public void SetCustomColor_ClearsTheSwatchAndNamesTheColor()
    {
        using FolderSettingsViewModel vm = Show(Second);

        vm.SetCustomColor(0x12, 0xAB, 0x0F);

        Assert.AreEqual("#12AB0F", Second.Icon.Color);
        Assert.IsNull(vm.SelectedColor);
        Assert.AreEqual(0xFF12AB0F, vm.CurrentColor);
        Assert.AreEqual("Custom color #12AB0F", vm.IconDescription);
    }

    [TestMethod]
    public void OnShown_ColorFromANewerVersion_LooksAutomaticButIsKept()
    {
        Second.Icon = new TrayIconStyle("chartreuse");

        using FolderSettingsViewModel vm = Show(Second);

        Assert.AreEqual("Automatic", vm.SelectedColor!.Name);
        Assert.AreEqual("chartreuse", Second.Icon.Color);
    }

    [TestMethod]
    public async Task ChooseIcon_Picked_UsesItAndTurnsColorsOff()
    {
        _icons.Picked = new TrayIconStyle("red", @"C:\icons\star.ico", 2);
        using FolderSettingsViewModel vm = Show(Second);

        await vm.ChooseIconCommand.ExecuteAsync(null);

        Assert.AreEqual(_icons.Picked, Second.Icon);
        Assert.IsTrue(vm.HasOwnIcon);
        Assert.IsFalse(vm.CanChooseColor);
        StringAssert.Contains(vm.IconDescription, "star.ico");
        Assert.AreEqual((1, 1), (_navigation.KeepOpenCount, _navigation.KeepOpenReleased));
    }

    [TestMethod]
    public async Task ChooseIcon_DialogFails_SaysSoAndLeavesTheIconAlone()
    {
        _icons.PickError = new EntryPointNotFoundException("PickIconDlg");
        using FolderSettingsViewModel vm = Show(Second);

        await vm.ChooseIconCommand.ExecuteAsync(null);

        Assert.IsTrue(vm.HasError);
        Assert.AreEqual(new TrayIconStyle(), Second.Icon);
        Assert.AreEqual(1, _navigation.KeepOpenReleased);
    }

    [TestMethod]
    public void UseFolderIcon_KeepsTheColor()
    {
        Second.Icon = new TrayIconStyle("red", @"C:\icons\star.ico", 2);
        using FolderSettingsViewModel vm = Show(Second);

        vm.UseFolderIconCommand.Execute(null);

        Assert.AreEqual(new TrayIconStyle("red"), Second.Icon);
        Assert.IsTrue(vm.CanChooseColor);
        Assert.AreEqual("Red", vm.IconDescription);
    }

    [TestMethod]
    public void Image_OlderLoadFinishesLast_KeepsTheNewest()
    {
        TaskCompletionSource<object?> old = new();
        _icons.PendingLoads.Enqueue(old);
        using FolderSettingsViewModel vm = Show(Second);
        vm.SelectedColor = vm.Colors.Single(c => c.Id == "red");

        old.SetResult(new object());

        Assert.AreSame(_icons.Image, vm.Image);
    }

    [TestMethod]
    public void IconSizeIndex_Changed_ReachesTheFolder()
    {
        using FolderSettingsViewModel vm = Show(Second);

        vm.IconSizeIndex = 2;

        Assert.AreEqual(IconSize.Large, Second.View.IconSize);
        Assert.AreEqual(IconSize.Medium, _test.Store.First.View.IconSize, "Each folder has a look of its own.");
    }

    [TestMethod]
    public void IconSizeIndex_NoSelection_KeepsTheSize()
    {
        using FolderSettingsViewModel vm = Show(Second);
        Second.View.IconSize = IconSize.Large;

        vm.IconSizeIndex = -1;

        Assert.AreEqual(IconSize.Large, Second.View.IconSize);
    }

    [TestMethod]
    public void MakeFirst_MovesTheFolderAndTurnsItselfOff()
    {
        FolderProfile second = Second;
        using FolderSettingsViewModel vm = Show(second);
        Assert.IsTrue(vm.MakeFirstCommand.CanExecute(null));

        vm.MakeFirstCommand.Execute(null);

        Assert.AreSame(second, _test.Store.First);
        Assert.IsTrue(vm.IsFirst);
        Assert.IsFalse(vm.MakeFirstCommand.CanExecute(null));
    }

    [TestMethod]
    public async Task Remove_Confirmed_ForgetsTheFolderAndGoesBack()
    {
        FolderProfile second = Second;
        using FolderSettingsViewModel vm = Show(second);

        await vm.RemoveCommand.ExecuteAsync(null);

        StringAssert.Contains(_navigation.Confirmations.Single().Message, "files stay");
        Assert.IsNull(_test.Store.Find(second.Id));
        Assert.AreEqual(1, _navigation.SettingsCalls);
    }

    [TestMethod]
    public async Task Remove_Declined_KeepsTheFolder()
    {
        _navigation.ConfirmAnswer = false;
        using FolderSettingsViewModel vm = Show(Second);

        await vm.RemoveCommand.ExecuteAsync(null);

        Assert.AreEqual(2, _test.Store.Profiles.Count);
        Assert.AreEqual(0, _navigation.SettingsCalls);
    }

    [TestMethod]
    public void Remove_LastFolder_IsOff()
    {
        _test.Store.Remove(Second);

        using FolderSettingsViewModel vm = Show(_test.Store.First);

        Assert.IsFalse(vm.RemoveCommand.CanExecute(null));
    }

    [TestMethod]
    public void OnHidden_WhileRecording_StopsRecording()
    {
        using FolderSettingsViewModel vm = Show(Second);
        vm.Hotkey.StartCommand.Execute(null);

        vm.OnHidden();

        Assert.IsFalse(vm.Hotkey.IsRecording);
    }
}
