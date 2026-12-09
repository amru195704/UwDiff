using System.Runtime.InteropServices;
using UwDiff.Core.Folders;

namespace UwDiff.UiTests;

/// <summary>
/// フォルダの比較: 通常のファイルでない物（名前付きパイプ・デバイス）が旧・新の両方に同じ名前であっても返る
/// （開くと、名前付きパイプは書き手を待って返らない。2026-12-09 検査 -04 の 8-2）。
/// </summary>
public class FolderDiffTests
{
    [DllImport("libc", EntryPoint = "mkfifo")]
    private static extern int mkfifo([MarshalAs(UnmanagedType.LPUTF8Str)] string path, uint mode);

    private static (string Old, string New, string Root) NewDirs()
    {
        string root = Path.Combine(Path.GetTempPath(), $"uvd-folder-{Environment.ProcessId}-{Guid.NewGuid():N}");
        string o = Path.Combine(root, "old"), n = Path.Combine(root, "new");
        Directory.CreateDirectory(o);
        Directory.CreateDirectory(n);
        return (o, n, root);
    }

    private static FolderDiffResult RunInTime(string o, string n)
    {
        var task = Task.Run(() => FolderDiff.Run(new FolderDiffOptions { OldDir = o, NewDir = n }));
        Assert.True(task.Wait(TimeSpan.FromSeconds(10)), "フォルダの比較が 10 秒たっても返らない");
        return task.Result;
    }

    [Fact]
    public void 通常のファイルだけなら今までどおり()
    {
        var (o, n, root) = NewDirs();
        try
        {
            File.WriteAllText(Path.Combine(o, "same.txt"), "a");
            File.WriteAllText(Path.Combine(n, "same.txt"), "a");
            File.WriteAllText(Path.Combine(o, "diff.txt"), "a");
            File.WriteAllText(Path.Combine(n, "diff.txt"), "b");
            File.WriteAllText(Path.Combine(o, "old.txt"), "a");
            File.WriteAllText(Path.Combine(n, "new.txt"), "a");
            FolderDiffResult r = RunInTime(o, n);
            Assert.Equal((1, 1, 1, 1, 0), (r.OnlyOld, r.OnlyNew, r.Same, r.Different, r.NotComparable));
            Assert.DoesNotContain(r.Entries, e => e.Kind == FolderEntryKind.NotComparable);
        }
        finally { Directory.Delete(root, true); }
    }

    [Fact]
    public void 両方に同じ名前の名前付きパイプやデバイスがあっても返り_比べられない物として出す()
    {
        if (OperatingSystem.IsWindows()) return;
        var (o, n, root) = NewDirs();
        try
        {
            foreach (string d in new[] { o, n })
            {
                Assert.Equal(0, mkfifo(Path.Combine(d, "data.pipe"), 0x1A4));
                File.CreateSymbolicLink(Path.Combine(d, "zero"), "/dev/zero");
                Assert.Equal(0, mkfifo(Path.Combine(d, ".gitignore"), 0x1A4));
                File.WriteAllText(Path.Combine(d, "same.txt"), "a");
            }
            // 片方は通常のファイル・片方はパイプ（大きさが違っても「違う」にせず、比べられない物に）
            File.WriteAllText(Path.Combine(o, "mixed"), "abc");
            Assert.Equal(0, mkfifo(Path.Combine(n, "mixed"), 0x1A4));
            // 権限が無く開けないファイル（大きさは同じ）も、比較全体を止めずに比べられない物に
            File.WriteAllText(Path.Combine(o, "locked"), "abc");
            File.WriteAllText(Path.Combine(n, "locked"), "abd");
            bool locked = !Environment.IsPrivilegedProcess;
            if (locked) File.SetUnixFileMode(Path.Combine(n, "locked"), UnixFileMode.None);
            // 片方にだけあるパイプは、今までどおり「旧だけ」
            Assert.Equal(0, mkfifo(Path.Combine(o, "only.pipe"), 0x1A4));

            FolderDiffResult r = RunInTime(o, n);

            string[] notComparable = r.Entries.Where(e => e.Kind == FolderEntryKind.NotComparable).Select(e => e.RelPath).ToArray();
            if (locked) File.SetUnixFileMode(Path.Combine(n, "locked"), UnixFileMode.UserRead | UnixFileMode.UserWrite);
            Assert.Equal(locked ? new[] { ".gitignore", "data.pipe", "locked", "mixed", "zero" } : new[] { ".gitignore", "data.pipe", "mixed", "zero" }, notComparable);
            Assert.Equal((1, 0, 1, locked ? 0 : 1, locked ? 5 : 4), (r.OnlyOld, r.OnlyNew, r.Same, r.Different, r.NotComparable));
            Assert.Equal("only.pipe", Assert.Single(r.Entries, e => e.Kind == FolderEntryKind.OnlyOld).RelPath);
            Assert.Equal("比べられない", FolderEntry.KindName(FolderEntryKind.NotComparable));
        }
        finally { Directory.Delete(root, true); }
    }
}
