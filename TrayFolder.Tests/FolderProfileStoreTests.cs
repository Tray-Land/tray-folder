using TrayFolder.Core;

namespace TrayFolder.Tests;

[TestClass]
public sealed class FolderProfileStoreTests
{
    [TestMethod]
    public void Constructor_NothingSaved_CarriesOverTheOneFolderAndItsOptions()
    {
        // The options as version 1.1 saved them: every enum a number, and none of the newer options.
        TestProfileStorage storage = new()
        {
            LegacyPath = @"D:\Work",
            LegacyViewOptions = """{"SortBy":0,"Descending":false,"GroupBy":0,"View":1,"Date":0,"Kinds":[],"ShowFolders":true,"ShowHidden":true,"ShowExtensions":false,"IsFiltered":false}""",
        };

        FolderProfileStore store = new(storage, new TestErrors());

        FolderProfile folder = store.Profiles.Single();
        Assert.AreEqual(FolderProfileStore.FirstId, folder.Id);
        Assert.AreEqual(@"D:\Work", folder.Path);
        Assert.AreEqual(SortField.Name, folder.View.SortBy);
        Assert.AreEqual(ViewMode.Tiles, folder.View.View);
        Assert.IsTrue(folder.View.ShowHidden);
        Assert.IsFalse(folder.View.ShowExtensions);
        CollectionAssert.AreEqual(new List<uint> { FolderProfileStore.FirstId }, storage.Order);
    }

    [TestMethod]
    public void Constructor_OptionsFromBeforeTheNewOnes_KeepTodaysLook()
    {
        FolderViewOptions view = new FolderProfileStore(new TestProfileStorage(), new TestErrors()).First.View;

        Assert.AreEqual(IconSize.Medium, view.IconSize);
        Assert.IsTrue(view.ShowDetails);
        Assert.IsTrue(view.ShowFolderName);
        Assert.IsTrue(view.ShowControls);
        Assert.IsFalse(view.FoldersAsMenus);
    }

    [TestMethod]
    public void Constructor_AfterChanges_ReadsEverythingBack()
    {
        TestProfileStorage storage = new() { LegacyPath = @"C:\one" };
        FolderProfileStore store = new(storage, new TestErrors());
        FolderProfile added = store.Add(@"C:\two");
        added.Hotkey = "Ctrl+Alt+2";
        added.Icon = new TrayIconStyle("Blue", @"C:\Windows\System32\imageres.dll", -109);
        added.View.IconSize = IconSize.Large;
        added.View.ShowDetails = false;
        added.View.Kinds = [FileKind.Image];
        store.MakeFirst(added);

        FolderProfileStore reopened = new(storage, new TestErrors());

        Assert.AreEqual(2, reopened.Profiles.Count);
        FolderProfile first = reopened.First;
        Assert.AreEqual(added.Id, first.Id);
        Assert.AreEqual(@"C:\two", first.Path);
        Assert.AreEqual("Ctrl+Alt+2", first.Hotkey);
        Assert.AreEqual(added.Icon, first.Icon);
        Assert.AreEqual(IconSize.Large, first.View.IconSize);
        Assert.IsFalse(first.View.ShowDetails);
        CollectionAssert.AreEqual(new List<FileKind> { FileKind.Image }, first.View.Kinds);
        Assert.AreEqual(@"C:\one", reopened.Profiles[1].Path);
    }

    [TestMethod]
    public void Constructor_UnreadableProfile_SkipsItAndKeepsTheRest()
    {
        TestProfileStorage storage = new();
        FolderProfileStore store = new(storage, new TestErrors());
        FolderProfile kept = store.Add(@"C:\two");
        storage.Saved.Remove(FolderProfileStore.FirstId);

        FolderProfileStore reopened = new(storage, new TestErrors());

        Assert.AreEqual(kept.Id, reopened.Profiles.Single().Id);
    }

    [TestMethod]
    public void Constructor_ProfileSavedWithoutOptions_UsesDefaults()
    {
        TestProfileStorage storage = new() { Order = [5] };
        storage.Saved[5] = """{"Id":5,"Path":"C:\\five"}""";

        FolderProfile folder = new FolderProfileStore(storage, new TestErrors()).First;

        Assert.AreEqual(IconSize.Medium, folder.View.IconSize);
        Assert.AreEqual(new TrayIconStyle(), folder.Icon);
    }

    [TestMethod]
    public void Constructor_IconShape_ReadsBack()
    {
        TestProfileStorage storage = new();
        new FolderProfileStore(storage, new TestErrors()).First.Icon = new TrayIconStyle("blue", Glyph: "camera");

        FolderProfile folder = new FolderProfileStore(storage, new TestErrors()).First;

        Assert.AreEqual(new TrayIconStyle("blue", Glyph: "camera"), folder.Icon);
    }

    [TestMethod]
    public void Constructor_IconSavedBeforeThereWereShapes_KeepsItsLook()
    {
        TestProfileStorage storage = new() { Order = [5] };
        storage.Saved[5] = """{"Id":5,"Path":"C:\\five","Icon":{"Color":"blue","File":null,"Index":0}}""";

        FolderProfile folder = new FolderProfileStore(storage, new TestErrors()).First;

        Assert.AreEqual(new TrayIconStyle("blue"), folder.Icon);
    }

    [TestMethod]
    public void Add_AfterRemovingTheNewest_DoesNotReuseItsId()
    {
        TestProfileStorage storage = new();
        FolderProfileStore store = new(storage, new TestErrors());
        FolderProfile removed = store.Add(@"C:\two");
        store.Remove(removed);

        FolderProfile next = new FolderProfileStore(storage, new TestErrors()).Add(@"C:\three");

        Assert.IsTrue(next.Id > removed.Id);
    }

    [TestMethod]
    public void Remove_LastFolder_IsRefused()
    {
        FolderProfileStore store = new(new TestProfileStorage(), new TestErrors());

        store.Remove(store.First);

        Assert.IsFalse(store.CanRemove);
        Assert.AreEqual(1, store.Profiles.Count);
    }

    [TestMethod]
    public void Remove_Folder_ForgetsItAndStopsSavingIt()
    {
        TestProfileStorage storage = new();
        FolderProfileStore store = new(storage, new TestErrors());
        FolderProfile removed = store.Add(@"C:\two");

        store.Remove(removed);
        removed.Path = @"C:\elsewhere";
        removed.View.ShowHidden = true;

        Assert.IsFalse(storage.Saved.ContainsKey(removed.Id));
        Assert.IsNull(store.Find(removed.Id));
    }

    [TestMethod]
    public void Changed_RaisedForTheIconButNotForViewOptions()
    {
        TestProfileStorage storage = new();
        FolderProfileStore store = new(storage, new TestErrors());
        int changes = 0;
        store.Changed += (_, _) => changes++;
        int writes = storage.Writes;

        store.First.View.ShowDetails = false;
        Assert.AreEqual(0, changes);
        Assert.AreEqual(writes + 1, storage.Writes);

        store.First.Icon = new TrayIconStyle("Red");
        Assert.AreEqual(1, changes);
    }

    [TestMethod]
    public void Save_StorageFails_ReportsItAndKeepsTheChange()
    {
        TestErrors errors = new();
        TestProfileStorage storage = new();
        FolderProfileStore store = new(storage, errors);
        storage.WriteError = new IOException("Full");

        store.First.Path = @"C:\new";

        Assert.AreEqual(@"C:\new", store.First.Path);
        Assert.AreEqual(1, errors.Exceptions.Count);
    }
}
