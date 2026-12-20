using UwDiff.Core.Diff;

namespace UwDiff.Core;

/// <summary>比べなかった列・部分と許容差を、画面と報告書に出す文にする（指定したときだけ。「同じ」を誤解させないため、どの見せ方でも必ず出す）。</summary>
public static class ResultRules
{
    public static List<string> Lines(ResultPackage p, bool ja)
    {
        var lines = new List<string>();
        string Join(IReadOnlyList<string> names) => names.Count > 0 ? string.Join(", ", names) : ja ? "なし" : "none";
        if (p.IgnoreColumns.Count + p.OnlyColumns.Count > 0)
            lines.Add((ja ? "比べていない列: " : "Columns not compared: ") + Join(p.NotCompared));
        if (p.NumericColumns.Count > 0)
            lines.Add(ja
                ? $"数として比べた列: {Join(p.NumericColumns)}（許容差 {p.Tolerance ?? "0"}）／許容差の中で同じとみなした値 {p.NearValues:N0}／数として読めず文字で比べた値 {p.UnreadableNumbers:N0}"
                : $"Columns compared as numbers: {Join(p.NumericColumns)} (tolerance {p.Tolerance ?? "0"}) / treated as equal within the tolerance: {p.NearValues:N0} / not readable as numbers, compared as text: {p.UnreadableNumbers:N0}");
        foreach (string part in p.IgnoreParts) lines.Add((ja ? "比べていない部分（正規表現）: " : "Parts not compared (regular expression): ") + part);
        return lines;
    }
}

/// <summary>比べる 2 本の表の見出し（列の指定を一覧から選ぶため）。</summary>
public static class TableHeadings
{
    /// <summary>
    /// 旧・新の見出しを、旧の並び→新にだけある列の順に返す。名前に , を含む列と、名前の無い列は、指定に使える列番号（#3）の形で返す。
    /// Excel は全部のシートの見出しを合わせる（列番号はシートで違うので、名前で指定できる列だけ）。
    /// </summary>
    public static List<string> Read(string oldPath, string newPath, string? tempDir = null)
    {
        var result = new List<string>();
        foreach (string path in new[] { oldPath, newPath })
        {
            InputFile f = InputFile.Probe(path);
            if (f.Office == UwView.Core.Documents.OfficeKind.Xlsx)
            {
                string dir = Path.Combine(tempDir ?? Path.GetTempPath(), $"uvd-headings-{Guid.NewGuid():N}");
                Directory.CreateDirectory(dir);
                try
                {
                    int n = 0;
                    foreach (var (_, sheet) in ExcelSheets.Split(f.Source, false, () => Path.Combine(dir, $"{++n}.tsv")))
                        foreach (string name in CsvFile.Probe(sheet, FileEncoding.Utf8, (byte)'\t', false).Header)
                            if (Plain(name) && !result.Contains(name)) result.Add(name);
                }
                finally { try { Directory.Delete(dir, true); } catch (IOException) { } }
                continue;
            }
            if (f.IsOffice) throw new ArgumentException($"{f.KindName} は表として照合できません: {f.Path}");
            string[] header = CsvFile.Probe(f.Path, null, null, true, false, f.IsCompressed ? f.OpenContent : null, f.ContentLength).Header;
            for (int i = 0; i < header.Length; i++)
            {
                string name = Plain(header[i]) ? header[i] : ReferenceEquals(path, oldPath) ? $"#{i + 1}" : "";
                if (name.Length > 0 && !result.Contains(name)) result.Add(name);
            }
        }
        return result;
    }

    private static bool Plain(string name) => name.Length > 0 && name.Trim() == name && !name.Contains(',') && !name.Contains('\n');
}
