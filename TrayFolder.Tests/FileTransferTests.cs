using TrayFolder.Core;
using TrayFolder.ViewModels;

namespace TrayFolder.Tests;

[TestClass]
public sealed class TransferPlanTests
{
    private const string Folder = @"C:\files";

    [TestMethod]
    public void ForPaste_CopiedFromElsewhere_Copies()
    {
        TransferPlan plan = TransferPlan.ForPaste(new ClipboardFiles([@"D:\a.txt", @"D:\photos"], IsCut: false, 1), Folder);

        Assert.AreEqual(Folder, plan.Folder);
        Assert.IsFalse(plan.IsMove);
        CollectionAssert.AreEqual(new[] { @"D:\a.txt", @"D:\photos" }, plan.Sources.ToArray());
        Assert.AreEqual(0, plan.Duplicates.Count);
    }

    [TestMethod]
    public void ForPaste_CopiedFromTheSameFolder_Duplicates()
    {
        TransferPlan plan = TransferPlan.ForPaste(new ClipboardFiles([@"C:\FILES\a.txt", @"D:\b.txt"], IsCut: false, 1), Folder + @"\");

        CollectionAssert.AreEqual(new[] { @"C:\FILES\a.txt" }, plan.Duplicates.ToArray());
        CollectionAssert.AreEqual(new[] { @"D:\b.txt" }, plan.Sources.ToArray());
    }

    [TestMethod]
    public void ForPaste_Cut_MovesAndLeavesFilesAlreadyThere()
    {
        TransferPlan plan = TransferPlan.ForPaste(new ClipboardFiles([@"C:\files\a.txt", @"D:\b.txt"], IsCut: true, 1), Folder);

        Assert.IsTrue(plan.IsMove);
        CollectionAssert.AreEqual(new[] { @"D:\b.txt" }, plan.Sources.ToArray());
        Assert.AreEqual(0, plan.Duplicates.Count);
    }

    [TestMethod]
    public void ForPaste_FromASubfolderOrADriveRoot_CountsAsElsewhere()
    {
        TransferPlan plan = TransferPlan.ForPaste(new ClipboardFiles([@"C:\files\sub\a.txt", @"E:\"], IsCut: false, 1), Folder);

        Assert.AreEqual(2, plan.Sources.Count);
        Assert.AreEqual(0, plan.Duplicates.Count);
    }

    [TestMethod]
    public void ForDrop_Always_CopiesAndLeavesFilesAlreadyThere()
    {
        TransferPlan plan = TransferPlan.ForDrop([@"C:\files\a.txt", @"C:\files\sub\", @"D:\b.txt"], Folder);

        Assert.IsFalse(plan.IsMove);
        CollectionAssert.AreEqual(new[] { @"D:\b.txt" }, plan.Sources.ToArray());
        Assert.AreEqual(0, plan.Duplicates.Count);
    }
}

[TestClass]
public sealed class FolderViewModelTransferTests
{
    private static readonly ClipboardFiles Copied = new([@"D:\new.txt"], IsCut: false, 7);
    private static readonly ClipboardFiles Cut = Copied with { IsCut = true };

    private static async Task<FolderViewModel> ShowAsync(
        TestFolders folders, TestTransfer transfer, TestNavigation? navigation = null, TestErrors? errors = null)
    {
        FolderViewModel vm = new(folders, new TestFileActions(), new TestDeleter(), transfer, new TestResources(), new TestWatcher(),
            navigation ?? new TestNavigation(), new TestTextProvider(), TestTime.Create(), errors ?? new TestErrors());
        vm.OnShown();
        await vm.RefreshCommand.ExecutionTask!;
        return vm;
    }

    [TestMethod]
    public async Task Paste_NoFilesOnTheClipboard_CannotRun()
    {
        TestTransfer transfer = new();
        using FolderViewModel vm = await ShowAsync(new TestFolders(), transfer);

        Assert.IsFalse(vm.PasteCommand.CanExecute(null));
        transfer.Clipboard = Copied;
        Assert.IsTrue(vm.PasteCommand.CanExecute(null));
    }

    [TestMethod]
    public async Task Paste_CopiedFiles_CopiesIntoTheFolderOnShow()
    {
        TestTransfer transfer = new() { Clipboard = Copied };
        TestNavigation navigation = new();
        TestFolders folders = new() { Entries = [TestEntries.Folder("sub")] };
        using FolderViewModel vm = await ShowAsync(folders, transfer, navigation);
        await vm.ActivateCommand.ExecuteAsync(vm.Items[0]);

        await vm.PasteCommand.ExecuteAsync(null);

        TransferPlan plan = transfer.Plans.Single();
        Assert.AreEqual(@"C:\files\sub", plan.Folder);
        Assert.IsFalse(plan.IsMove);
        Assert.AreEqual(0, transfer.EndedCuts.Count);
        Assert.AreEqual(1, navigation.KeepOpenCount);
        Assert.AreEqual(1, navigation.KeepOpenReleased);
    }

    [TestMethod]
    public async Task Paste_CutFiles_MovesThemOnce()
    {
        TestTransfer transfer = new() { Clipboard = Cut };
        using FolderViewModel vm = await ShowAsync(new TestFolders(), transfer);

        await vm.PasteCommand.ExecuteAsync(null);

        Assert.IsTrue(transfer.Plans.Single().IsMove);
        Assert.AreSame(Cut, transfer.EndedCuts.Single());
    }

    [TestMethod]
    public async Task Paste_CutFilesNotAllMoved_KeepsThemOnTheClipboard()
    {
        TestTransfer transfer = new() { Clipboard = Cut, IsComplete = false };
        using FolderViewModel vm = await ShowAsync(new TestFolders(), transfer);

        await vm.PasteCommand.ExecuteAsync(null);

        Assert.AreEqual(0, transfer.EndedCuts.Count);
    }

    [TestMethod]
    public async Task Paste_CutFilesWhereTheyAlreadyAre_KeepsThemOnTheClipboard()
    {
        TestTransfer transfer = new() { Clipboard = new ClipboardFiles([@"C:\files\a.txt"], IsCut: true, 7) };
        using FolderViewModel vm = await ShowAsync(new TestFolders { Entries = [TestEntries.File("a.txt")] }, transfer);

        await vm.PasteCommand.ExecuteAsync(null);

        Assert.AreEqual(0, transfer.EndedCuts.Count);
    }

    [TestMethod]
    public async Task Paste_NewAndReplacedFiles_AreSelected()
    {
        FileEntry kept = TestEntries.File("a.txt");
        FileEntry replaced = TestEntries.File("b.txt");
        TestFolders folders = new() { Entries = [kept, replaced] };
        TestTransfer transfer = new()
        {
            Clipboard = Copied,
            OnRun = () => folders.Entries = [kept, replaced with { Size = 5 }, TestEntries.File("new.txt")],
        };
        using FolderViewModel vm = await ShowAsync(folders, transfer);
        vm.SelectedItems.Add(vm.Items[0]);
        int arrivals = 0;
        vm.FilesArrived += (_, _) => arrivals++;

        await vm.PasteCommand.ExecuteAsync(null);

        CollectionAssert.AreEquivalent(new[] { "b.txt", "new.txt" }, vm.SelectedItems.Select(i => i.Entry.Name).ToArray());
        Assert.AreEqual(1, arrivals);
    }

    [TestMethod]
    public async Task Paste_NothingArrived_LeavesTheSelection()
    {
        TestFolders folders = new() { Entries = [TestEntries.File("a.txt")] };
        using FolderViewModel vm = await ShowAsync(folders, new TestTransfer { Clipboard = Copied, IsComplete = false });
        vm.SelectedItems.Add(vm.Items[0]);
        vm.FilesArrived += (_, _) => Assert.Fail("Nothing arrived.");

        await vm.PasteCommand.ExecuteAsync(null);

        Assert.AreEqual("a.txt", vm.SelectedItems.Single().Entry.Name);
    }

    [TestMethod]
    public async Task Paste_Fails_SaysSoAndLetsGoOfTheFlyout()
    {
        TestNavigation navigation = new();
        TestErrors errors = new();
        using FolderViewModel vm = await ShowAsync(
            new TestFolders(), new TestTransfer { Clipboard = Cut, Error = new IOException("disk full") }, navigation, errors);

        await vm.PasteCommand.ExecuteAsync(null);

        Assert.IsTrue(vm.IsStatusOpen);
        Assert.AreEqual("disk full", vm.StatusMessage);
        Assert.AreEqual(1, errors.Exceptions.Count);
        Assert.AreEqual(1, navigation.KeepOpenReleased);
    }

    [TestMethod]
    public async Task Paste_FolderIsGone_TransfersNothing()
    {
        TestFolders folders = new();
        TestTransfer transfer = new() { Clipboard = Copied };
        using FolderViewModel vm = await ShowAsync(folders, transfer);
        folders.ReadError = new DirectoryNotFoundException("gone");

        await vm.PasteCommand.ExecuteAsync(null);

        Assert.AreEqual(0, transfer.Plans.Count);
        Assert.IsTrue(vm.IsStatusOpen);
    }

    [TestMethod]
    public async Task Drop_WhilePathsAreRead_HoldsTheFlyoutOpen()
    {
        TestNavigation navigation = new();
        TestTransfer transfer = new();
        using FolderViewModel vm = await ShowAsync(new TestFolders(), transfer, navigation);
        TaskCompletionSource<IReadOnlyList<string>> paths = new();

        Task drop = vm.DropAsync(paths.Task, @"C:\files");
        Assert.AreEqual(1, navigation.KeepOpenCount);
        Assert.AreEqual(0, navigation.KeepOpenReleased);
        paths.SetResult([@"D:\new.txt"]);
        await drop;

        Assert.AreEqual(1, navigation.KeepOpenReleased);
        Assert.AreEqual(@"D:\new.txt", transfer.Plans.Single().Sources.Single());
    }

    [TestMethod]
    public async Task Drop_OnASubfolder_CopiesThereAndSelectsNothing()
    {
        TestFolders folders = new() { Entries = [TestEntries.Folder("sub")] };
        TestTransfer transfer = new();
        using FolderViewModel vm = await ShowAsync(folders, transfer);

        // The subfolder's own date changes when something is copied into it.
        transfer.OnRun = () => folders.Entries = [folders.Entries[0] with { Modified = new DateTime(2026, 11, 3, 12, 0, 0) }];
        await vm.DropAsync(Task.FromResult<IReadOnlyList<string>>([@"D:\new.txt"]), vm.Items[0].FullPath);

        Assert.AreEqual(@"C:\files\sub", transfer.Plans.Single().Folder);
        Assert.AreEqual(0, vm.SelectedItems.Count);
    }

    [TestMethod]
    public async Task Drop_PathsCannotBeRead_SaysSo()
    {
        TestTransfer transfer = new();
        using FolderViewModel vm = await ShowAsync(new TestFolders(), transfer);

        await vm.DropAsync(Task.FromException<IReadOnlyList<string>>(new IOException("no path")), @"C:\files");

        Assert.AreEqual(0, transfer.Plans.Count);
        Assert.AreEqual("no path", vm.StatusMessage);
    }

    [TestMethod]
    public async Task DropCaption_NamesTheFolderAsTheFlyoutDoes()
    {
        using FolderViewModel vm = await ShowAsync(new TestFolders(), new TestTransfer());

        Assert.AreEqual("Copy to Files", vm.DropCaption(@"C:\files"));
        Assert.AreEqual("Copy to sub", vm.DropCaption(@"C:\files\sub"));
    }
}
