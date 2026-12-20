using System.Diagnostics;
using System.Globalization;
using System.Text;
using UwDiff.Core;
using UwDiff.Core.Folders;
using UwView.Core;
using static Uvd.Cli.Program;

namespace Uvd.Cli;

/// <summary>
/// フォルダどうしの比較。-o で一覧（区分,パス,旧の大きさ,新の大きさ,旧の更新日時,新の更新日時・UTF-8）を書く。
/// 区分は 旧だけ・新だけ・違う・同じ と、比べられない（両方にあるが、通常のファイルでない・開けない・読めない物。あるときだけ要約にも出し、終了コードは 1）。
/// -detail で中身が違うファイルの差分を 1 本ずつ書く（テキストは .diff、-key があり表なら .csv）。
/// </summary>
internal static class FolderCommand
{
    public static int Run(CliArgs a)
    {
        // 明細のフォルダが比べるフォルダの中だと、明細が比べるファイルを上書きしうる
        OutputGuard.CheckOutsideFolders(a.DetailDir, "明細（-detail）", a.Positional[0], a.Positional[1]);
        var sw = Stopwatch.StartNew();
        long lastShown = 0;
        FolderDiffResult r = FolderDiff.Run(new FolderDiffOptions
        {
            OldDir = a.Positional[0],
            NewDir = a.Positional[1],
            Include = a.Include,
            Exclude = a.Exclude,
            IgnoreFiles = a.IgnoreFiles,
            Workers = a.Workers,
            Progress = a.Quiet ? null : (done, total) =>
            {
                long now = sw.ElapsedMilliseconds;
                if (now - lastShown < 1000) return;
                lastShown = now;
                Console.Error.Write($"\r  中身の比較 {done * 100.0 / Math.Max(1, total),5:F1}%  {sw.Elapsed.TotalSeconds,6:F1} 秒");
            },
        });
        if (!a.Quiet) Console.Error.WriteLine();
        // 書き出し先（一覧・要約）が、比べたファイルのどれかなら書く前に止める（フォルダの中のファイルを上書きしないように）
        IEnumerable<string> compared = r.Entries.SelectMany(e => new[]
        {
            e.Kind == FolderEntryKind.OnlyNew ? null : Path.Combine(a.Positional[0], e.RelPath),
            e.Kind == FolderEntryKind.OnlyOld ? null : Path.Combine(a.Positional[1], e.RelPath),
        }).OfType<string>();
        OutputGuard.CheckAgainst(a.OutPath, "一覧（-o）", compared);
        OutputGuard.CheckAgainst(a.JsonPath, "要約（-json）", compared);
        OutputGuard.CheckAgainst(a.HtmlPath, "報告書（-html）", compared);
        if (a.ResultDir != null)
        {
            a.OutPath ??= Path.Combine(a.ResultDir, "folder.csv");
            a.NewResult("folder", a.OutPath).Counts = new ResultCounts
            {
                Deleted = r.OnlyOld, Added = r.OnlyNew, Changed = r.Different, Same = r.Same, NotComparable = r.NotComparable,
            };
        }

        if (a.OutPath != null)
        {
            using OutputGuard.SafeFile file = OutputGuard.SafeFile.Create(a.OutPath);
            // 書き手は入れ替える前に 1 回だけ閉じる（StreamWriter は 2 回目に閉じるときも書き出そうとする）。
            // 途中で失敗したら、file を閉じるときに一時ファイルが消える
            var w = new StreamWriter(file, new UTF8Encoding(false), 1 << 16, leaveOpen: true) { NewLine = "\n" };
            w.WriteLine("区分,パス,旧の大きさ,新の大きさ,旧の更新日時,新の更新日時");
            static string T(DateTime? t) => t?.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture) ?? "";
            static string Q(string s) => s.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
            foreach (FolderEntry e in r.Entries)
                w.WriteLine($"{FolderEntry.KindName(e.Kind)},{Q(e.RelPath)},{(e.Kind == FolderEntryKind.OnlyNew ? "" : e.OldSize)},{(e.Kind == FolderEntryKind.OnlyOld ? "" : e.NewSize)},{T(e.OldTime)},{T(e.NewTime)}");
            w.Dispose();     // 書き手を閉じてから（中身を書き出して）入れ替える
            file.Commit();
        }

        Console.WriteLine($"ファイル: 旧だけ {r.OnlyOld:N0}／新だけ {r.OnlyNew:N0}／違う {r.Different:N0}／同じ {r.Same:N0}"
            + (r.NotComparable > 0 ? $"／比べられない {r.NotComparable:N0}" : ""));
        if (r.NotComparable > 0 && !a.Quiet)
            Console.Error.WriteLine($"  中身を読めない物（名前付きパイプ・デバイス・権限の無いファイルなど）が {r.NotComparable:N0} 件あり、中身を比べていません"
                + (a.OutPath != null ? "（一覧の「比べられない」）" : "（-o の一覧の「比べられない」で分かります）"));
        Console.WriteLine($"時間: {r.Total.TotalSeconds:F2} 秒（中身を読んで比べた量 {Mb(r.BytesCompared)}）");

        long detailed = 0, detailFailed = 0;
        if (a.DetailDir != null && r.Different > 0)
        {
            Directory.CreateDirectory(a.DetailDir);
            var diffs = r.Entries.Where(e => e.Kind == FolderEntryKind.Different).ToList();
            int par = Math.Max(1, Environment.ProcessorCount / 4);
            Parallel.ForEach(diffs, new ParallelOptions { MaxDegreeOfParallelism = par }, e =>
            {
                string po = Path.Combine(a.Positional[0], e.RelPath), pn = Path.Combine(a.Positional[1], e.RelPath);
                try
                {
                    InputFile io = InputFile.Probe(po), inew = InputFile.Probe(pn);
                    bool table = a.Keys.Count > 0 && (io.LooksTable || io.Office == OfficeKind.Xlsx) && !io.IsOffice;
                    string outPath = Path.Combine(a.DetailDir, e.RelPath + (table ? ".csv" : ".diff"));
                    Directory.CreateDirectory(Path.GetDirectoryName(outPath)!);
                    if (table) TableCommand.DiffQuiet(a, io, inew, outPath);
                    else TextCommand.DiffQuiet(a, io, inew, outPath);
                    Interlocked.Increment(ref detailed);
                }
                catch (Exception ex) when (ex is ArgumentException or IOException or InvalidDataException or InvalidOperationException or NotSupportedException
                                           or UnauthorizedAccessException or UwView.Core.Documents.OfficeRejectedException)
                {
                    Interlocked.Increment(ref detailFailed);
                    lock (r) Console.Error.WriteLine($"  明細を作れない: {e.RelPath}（{InputFile.ErrorText(ex)}）");
                }
            });
            Console.WriteLine($"明細: {detailed:N0} 本を {a.DetailDir} に書いた" + (detailFailed > 0 ? $"（作れなかった {detailFailed:N0} 本）" : ""));
        }

        if (a.JsonPath != null)
            OutputGuard.WriteAllText(a.JsonPath, "{" +
                $"\"old\":{J(a.Positional[0])},\"new\":{J(a.Positional[1])},\"mode\":\"folder\",\"onlyOld\":{r.OnlyOld},\"onlyNew\":{r.OnlyNew}," +
                $"\"different\":{r.Different},\"same\":{r.Same}," + (r.NotComparable > 0 ? $"\"notComparable\":{r.NotComparable}," : "") + $"\"bytesCompared\":{r.BytesCompared},\"detailed\":{detailed},\"detailFailed\":{detailFailed}," +
                $"\"totalSec\":{F(r.Total.TotalSeconds)}" + "}\n");
        return r.OnlyOld + r.OnlyNew + r.Different + r.NotComparable > 0 ? 1 : 0;
    }
}
