using TrayFolder.Core;

namespace TrayFolder.Tests;

[TestClass]
public sealed class FolderMenuTests
{
    private static readonly DateTime Now = new(2026, 11, 3, 12, 0, 0);

    [TestMethod]
    public void From_MixedEntries_FollowsTheListsOrderWithFoldersFirst()
    {
        FolderViewOptions options = new() { SortBy = SortField.Name, Descending = false, GroupBy = GroupField.Kind };

        FolderMenu menu = FolderMenu.From([TestEntries.File("b.txt"), TestEntries.File("a.txt"), TestEntries.Folder("sub")], options, Now);

        CollectionAssert.AreEqual(new[] { "sub", "a.txt", "b.txt" }, menu.Entries.Select(e => e.Name).ToArray());
        Assert.IsTrue(menu.Entries[0].IsFolder);
        Assert.AreEqual(@"C:\files\a.txt", menu.Entries[1].Path);
        Assert.IsFalse(menu.IsCutShort);
    }

    [TestMethod]
    public void From_ListHidesSome_HidesTheSame()
    {
        FolderViewOptions options = new() { ShowExtensions = false };

        FolderMenu menu = FolderMenu.From([TestEntries.File("a.txt"), TestEntries.File("secret.txt") with { IsHidden = true }], options, Now);

        Assert.AreEqual("a", menu.Entries.Single().Name);
        Assert.AreEqual(1, menu.Total, "A hidden file isn't counted either.");
    }

    [TestMethod]
    [DataRow(50, 50, false)]
    [DataRow(51, 50, true)]
    public void From_ManyEntries_StopsAtFiftyAndKeepsTheTotal(int count, int shown, bool isCutShort)
    {
        FolderMenu menu = FolderMenu.From(Enumerable.Range(1, count).Select(i => TestEntries.File($"{i}.txt")), new FolderViewOptions(), Now);

        Assert.AreEqual(shown, menu.Entries.Count);
        Assert.AreEqual(count, menu.Total);
        Assert.AreEqual(isCutShort, menu.IsCutShort);
    }

    [TestMethod]
    public void Shorten_ShortName_StaysAsItIs() =>
        Assert.AreEqual(new string('a', FolderMenu.MaxLabelLength), FolderMenu.Shorten(new string('a', FolderMenu.MaxLabelLength)));

    [TestMethod]
    public void Shorten_LongName_LosesItsMiddleAndKeepsTheExtension()
    {
        string label = FolderMenu.Shorten("Quarterly report for the whole of the northern region, final version (12).pdf");

        Assert.AreEqual("Quarterly report for the whole…version (12).pdf", label);
        Assert.IsTrue(label.Length <= FolderMenu.MaxLabelLength);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(1)]
    public void Shorten_Emoji_AreNeverCutInHalf(int offset)
    {
        string label = FolderMenu.Shorten(new string('a', offset) + string.Concat(Enumerable.Repeat("😀", 60)));

        for (int i = 0; i < label.Length; i++)
        {
            Assert.AreEqual(char.IsHighSurrogate(label[i]), i + 1 < label.Length && char.IsLowSurrogate(label[i + 1]), $"at {i}");
        }
    }
}
