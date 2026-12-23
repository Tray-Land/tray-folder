using TrayFolder.Core;
using static TrayFolder.Tests.TestProfiles;

namespace TrayFolder.Tests;

[TestClass]
public sealed class HotkeyAssignmentsTests
{
    [TestMethod]
    public void Constructor_RegistersTheGlobalAndEachFoldersShortcut()
    {
        TestProfiles test = new(folders: 1);
        FolderProfile folder = test.Store.Profiles[1];
        folder.Hotkey = "Ctrl+Alt+2";
        TestRegistrar registrar = new();

        HotkeyAssignments hotkeys = new(test.Store, registrar, HotkeyGesture.Default, _ => { }, test.Errors);

        Assert.AreEqual(2, registrar.Active.Count);
        Assert.AreEqual(HotkeyResult.Registered, hotkeys.StatusOf(IHotkeyService.Global));
        Assert.AreEqual(HotkeyResult.Registered, hotkeys.StatusOf(folder.Id));
        Assert.AreEqual(HotkeyResult.Disabled, hotkeys.StatusOf(test.Store.First.Id));
    }

    [TestMethod]
    public void Set_Folder_RegistersAndSavesIt()
    {
        TestProfiles test = new();

        HotkeyChange change = test.Hotkeys.Set(test.Store.First.Id, Gesture("Ctrl+Alt+1"));

        Assert.AreEqual(HotkeyResult.Registered, change.Result);
        Assert.AreEqual("Ctrl+Alt+1", test.Store.First.Hotkey);
        Assert.AreEqual(Gesture("Ctrl+Alt+1"), test.Registrar.Active[test.Store.First.Id]);
        Assert.AreEqual(0, test.SavedGlobal.Count);
    }

    [TestMethod]
    public void Set_HeldByTheGlobalShortcut_IsRefusedAndNamesIt()
    {
        TestProfiles test = new();

        HotkeyChange change = test.Hotkeys.Set(test.Store.First.Id, HotkeyGesture.Default);

        Assert.AreEqual(new HotkeyChange(HotkeyResult.Taken, IHotkeyService.Global), change);
        Assert.IsNull(test.Store.First.Hotkey);
        Assert.AreEqual(HotkeyResult.Registered, test.Hotkeys.StatusOf(IHotkeyService.Global));
    }

    [TestMethod]
    public void Set_GlobalHeldByAFolder_IsRefusedAndNamesTheFolder()
    {
        TestProfiles test = new(folders: 1);
        uint folder = test.Store.Profiles[1].Id;
        test.Hotkeys.Set(folder, Gesture("Ctrl+Alt+2"));

        HotkeyChange change = test.Hotkeys.Set(IHotkeyService.Global, Gesture("Ctrl+Alt+2"));

        Assert.AreEqual(new HotkeyChange(HotkeyResult.Taken, folder), change);
        Assert.AreEqual(HotkeyGesture.Default, test.Hotkeys.GestureOf(IHotkeyService.Global));
    }

    [TestMethod]
    public void Set_UsedByAnotherApp_KeepsTheOldOneWorking()
    {
        TestProfiles test = new();
        test.Registrar.OtherApps.Add("Ctrl+Alt+G");

        HotkeyChange change = test.Hotkeys.Set(IHotkeyService.Global, Gesture("Ctrl+Alt+G"));

        Assert.AreEqual(HotkeyResult.InUse, change.Result);
        Assert.AreEqual(HotkeyGesture.Default, test.Hotkeys.GestureOf(IHotkeyService.Global));
        Assert.AreEqual(HotkeyGesture.Default, test.Registrar.Active[IHotkeyService.Global]);
        Assert.AreEqual(0, test.SavedGlobal.Count);
    }

    [TestMethod]
    public void Set_SameShortcutAgain_StaysRegistered()
    {
        TestProfiles test = new();

        HotkeyChange change = test.Hotkeys.Set(IHotkeyService.Global, HotkeyGesture.Default);

        Assert.AreEqual(HotkeyResult.Registered, change.Result);
        Assert.AreEqual(1, test.Registrar.Active.Count);
    }

    [TestMethod]
    public void Set_Null_FreesTheShortcutForAnotherFolder()
    {
        TestProfiles test = new(folders: 1);
        test.Hotkeys.Set(test.Store.First.Id, Gesture("Ctrl+Alt+1"));

        test.Hotkeys.Set(test.Store.First.Id, null);

        Assert.IsNull(test.Store.First.Hotkey);
        Assert.AreEqual(HotkeyResult.Registered, test.Hotkeys.Set(test.Store.Profiles[1].Id, Gesture("Ctrl+Alt+1")).Result);
    }

    [TestMethod]
    public void RemoveFolder_FreesItsShortcut()
    {
        TestProfiles test = new(folders: 1);
        FolderProfile folder = test.Store.Profiles[1];
        test.Hotkeys.Set(folder.Id, Gesture("Ctrl+Alt+2"));

        test.Store.Remove(folder);

        Assert.IsFalse(test.Registrar.Active.ContainsKey(folder.Id));
        Assert.AreEqual(HotkeyResult.Registered, test.Hotkeys.Set(IHotkeyService.Global, Gesture("Ctrl+Alt+2")).Result);
    }

    [TestMethod]
    public void Suspend_ReleasesEverythingUntilTheLastOneEnds()
    {
        TestProfiles test = new();
        test.Hotkeys.Set(test.Store.First.Id, Gesture("Ctrl+Alt+1"));

        IDisposable outer = test.Hotkeys.Suspend();
        IDisposable inner = test.Hotkeys.Suspend();
        Assert.AreEqual(0, test.Registrar.Active.Count);
        inner.Dispose();
        inner.Dispose();
        Assert.AreEqual(0, test.Registrar.Active.Count);
        outer.Dispose();

        Assert.AreEqual(2, test.Registrar.Active.Count);
    }

    [TestMethod]
    public void Suspend_AnotherAppTakesOneMeanwhile_ReportsItInUse()
    {
        TestProfiles test = new();

        IDisposable suspension = test.Hotkeys.Suspend();
        test.Registrar.OtherApps.Add(HotkeyGesture.Default.ToString());
        suspension.Dispose();

        Assert.AreEqual(HotkeyResult.InUse, test.Hotkeys.StatusOf(IHotkeyService.Global));
    }
}
