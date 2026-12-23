using TrayFolder.Core;
using TrayFolder.ViewModels;
using static TrayFolder.Tests.TestProfiles;

namespace TrayFolder.Tests;

[TestClass]
public sealed class HotkeyRecorderViewModelTests
{
    private static HotkeyRecorderViewModel Create(TestProfiles test, uint owner = IHotkeyService.Global)
    {
        HotkeyRecorderViewModel vm = new(test.Hotkeys, owner, new TestTextProvider(), test.NameOf);
        vm.Refresh();
        return vm;
    }

    [TestMethod]
    public void Refresh_DefaultGlobal_ShowsCtrlAltF()
    {
        HotkeyRecorderViewModel vm = Create(new TestProfiles());

        Assert.AreEqual("Ctrl+Alt+F", vm.GestureText);
        Assert.IsFalse(vm.CanReset);
        Assert.IsTrue(vm.CanTurnOff);
    }

    [TestMethod]
    public void Refresh_FolderWithoutOne_OffersNoResetOrTurnOff()
    {
        TestProfiles test = new();

        HotkeyRecorderViewModel vm = Create(test, test.Store.First.Id);

        Assert.AreEqual("None", vm.GestureText);
        Assert.IsFalse(vm.CanReset);
        Assert.IsFalse(vm.CanTurnOff);
    }

    [TestMethod]
    public void Record_ValidGesture_AppliesItAndStopsRecording()
    {
        TestProfiles test = new();
        HotkeyRecorderViewModel vm = Create(test);
        vm.StartCommand.Execute(null);

        vm.Record(Gesture("Ctrl+Shift+K"));

        Assert.AreEqual(Gesture("Ctrl+Shift+K"), test.Registrar.Active[IHotkeyService.Global]);
        Assert.AreEqual("Ctrl+Shift+K", vm.GestureText);
        Assert.IsFalse(vm.IsRecording);
        Assert.IsTrue(vm.CanReset);
    }

    [TestMethod]
    public void Record_NoModifier_IsRejectedAndKeepsRecording()
    {
        TestProfiles test = new();
        HotkeyRecorderViewModel vm = Create(test);
        vm.StartCommand.Execute(null);

        vm.Record(new HotkeyGesture(HotkeyModifiers.None, 'K'));

        Assert.AreEqual(HotkeyGesture.Default, test.Hotkeys.GestureOf(IHotkeyService.Global));
        Assert.IsTrue(vm.IsRecording);
        StringAssert.Contains(vm.Description, "Ctrl, Alt, Shift or Win");
    }

    [TestMethod]
    public void Record_UsedByAnotherApp_ExplainsItAndKeepsTheOldOne()
    {
        TestProfiles test = new();
        test.Registrar.OtherApps.Add("Ctrl+Alt+G");
        HotkeyRecorderViewModel vm = Create(test);

        vm.Record(Gesture("Ctrl+Alt+G"));

        StringAssert.Contains(vm.Description, "Ctrl+Alt+G is used by another app");
        Assert.AreEqual("Ctrl+Alt+F", vm.GestureText);
    }

    [TestMethod]
    public void Record_UsedByAnotherFolder_NamesTheFolder()
    {
        TestProfiles test = new(folders: 1);
        test.Hotkeys.Set(test.Store.Profiles[1].Id, Gesture("Ctrl+Alt+2"));
        HotkeyRecorderViewModel vm = Create(test, test.Store.First.Id);

        vm.Record(Gesture("Ctrl+Alt+2"));

        Assert.AreEqual("Ctrl+Alt+2 already opens folder2. Choose a different one.", vm.Description);
        Assert.AreEqual("None", vm.GestureText);
    }

    [TestMethod]
    public void Record_UsedByTheGlobalShortcut_SaysSo()
    {
        TestProfiles test = new();
        HotkeyRecorderViewModel vm = Create(test, test.Store.First.Id);

        vm.Record(HotkeyGesture.Default);

        StringAssert.Contains(vm.Description, "already the global shortcut");
    }

    [TestMethod]
    public void Start_SuspendsShortcutsUntilCanceled()
    {
        TestProfiles test = new();
        HotkeyRecorderViewModel vm = Create(test);

        vm.StartCommand.Execute(null);
        Assert.AreEqual(0, test.Registrar.Active.Count);
        vm.CancelCommand.Execute(null);

        Assert.AreEqual(1, test.Registrar.Active.Count);
        Assert.IsFalse(vm.IsRecording);
        StringAssert.Contains(vm.Description, "Press Ctrl+Alt+F");
    }

    [TestMethod]
    public void TurnOffAndReset_RoundTrip()
    {
        TestProfiles test = new();
        HotkeyRecorderViewModel vm = Create(test);

        vm.TurnOffCommand.Execute(null);
        Assert.AreEqual(0, test.Registrar.Active.Count);
        Assert.AreEqual("Off", vm.GestureText);
        Assert.IsFalse(vm.CanTurnOff);

        vm.ResetCommand.Execute(null);
        Assert.AreEqual("Ctrl+Alt+F", vm.GestureText);
        CollectionAssert.AreEqual(new HotkeyGesture?[] { null, HotkeyGesture.Default }, test.SavedGlobal);
    }
}
