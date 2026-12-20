using System.Text;
using UwDiff.Core.Text;
using UwView.Core;
using UwView.Core.Documents;

namespace UwDiff.Core;

/// <summary>
/// 比べる 1 本のファイルの種類と、中身の開き方。
/// 圧縮（gz・bz2・xz・lzma・zst・lz4・br）は展開した中身、Word・PDF は取り出した文字、Excel はシートごとの表か取り出した文字を比べる。
/// 見分けと取り出しは UwView.Core の部品（UwView.Formats に写したもの）を使う。
/// </summary>
public sealed class InputFile
{
    public required string Path { get; init; }
    /// <summary>
    /// 中身を実際に開く場所（省けば <see cref="Path"/>）。<see cref="Path"/> は名前（表示・種類や区切りの見分け）に使い、開くのはこちら。
    /// <see cref="Resolver"/> が、名前と開く場所の違う入力を返すときに使う。
    /// </summary>
    public string? OpenPath { get; init; }
    /// <summary>開く場所（<see cref="OpenPath"/> が無ければ <see cref="Path"/>）。</summary>
    public string Source => OpenPath ?? Path;
    public CompressedKind Compression { get; init; }
    public OfficeKind Office { get; init; }
    /// <summary>ファイルの大きさ（圧縮なら圧縮したまま）。</summary>
    public long Length { get; init; }

    /// <summary>
    /// 中身を先頭から読む開き方（<see cref="Resolver"/> が返す入力だけが持つ）。あれば <see cref="Path"/> のファイルは開かず、これを読む。
    /// 中身は圧縮と同じ扱い（行の位置の索引は作らない・画面は中身を取り出して出す）。
    /// </summary>
    public Func<Stream>? Content { get; init; }
    /// <summary><see cref="Content"/> の中身の大きさ（分かっていれば）。</summary>
    public long? KnownContentLength { get; init; }
    /// <summary><see cref="Content"/> の中身の名前（表かどうかの見分けに使う）。</summary>
    public string? ContentName { get; init; }
    /// <summary><see cref="Content"/> の種類の表示名。</summary>
    public string? ContentKindName { get; init; }
    /// <summary><see cref="Content"/> の中身の更新日時（分かっていれば）。</summary>
    public DateTime? ContentModified { get; init; }

    public bool IsCompressed => Compression != CompressedKind.None || Content != null;
    public bool IsOffice => Office != OfficeKind.None;

    /// <summary>中身の名前（圧縮なら拡張子を除いた名前。表かどうかの見分けに使う）。</summary>
    public string InnerName => ContentName ?? (IsCompressed ? CompressedFormats.PlainPath(Path, Compression) : Path);

    /// <summary>中身が CSV・TSV らしい名前か。</summary>
    public bool LooksTable => System.IO.Path.GetExtension(InnerName).ToLowerInvariant() is ".csv" or ".tsv" or ".tab";

    /// <summary>種類の表示名。</summary>
    public string KindName => ContentKindName ?? (IsOffice ? Office switch { OfficeKind.Docx => "Word", OfficeKind.Xlsx => "Excel", _ => "PDF" }
        : IsCompressed ? CompressedFormats.Name(Compression) + " の中身" : "テキスト");

    /// <summary>
    /// ファイルそのものでない入力（別の入れ物の中身など）を読ませるための差し込み口。既定は無し＝今までどおりファイルを読む。
    /// 渡された名前を自分が扱うなら <see cref="Content"/> を持つ入力を返し、扱わないなら null を返す。
    /// </summary>
    public static Func<string, InputFile?>? Resolver { get; set; }

    public static InputFile Probe(string path)
    {
        if (Resolver?.Invoke(path) is { } resolved) return resolved;
        var fi = new FileInfo(path);
        if (!fi.Exists) throw new FileNotFoundException("ファイルが見つかりません", path);
        OfficeKind office = OfficeText.Check(path);   // 読めない Word・Excel・PDF は OfficeRejectedException
        CompressedKind comp = office == OfficeKind.None ? CompressedFormats.Sniff(path) : CompressedKind.None;
        if (CompressedFormats.IsSingleStream(comp) && !FormatReaders.CanReadCompressed)
            throw Unavailable(path, comp);
        if (comp == CompressedKind.Zip)   // zip を比べる製品は無いので、ほかの製品は案内しない
            throw new OfficeRejectedException($"{System.IO.Path.GetFileName(path)} は zip です。展開してから比べてください",
                                              $"{System.IO.Path.GetFileName(path)} is a zip file; extract it before comparing");
        return new InputFile { Path = path, Compression = comp, Office = office, Length = fi.Length };
    }

    /// <summary>利用者に見せる誤りの文の言語。コマンドの出力は日本語なので既定は日本語で、画面は起動のときに画面の言語へ替える。</summary>
    public static Func<bool> Japanese { get; set; } = () => true;

    /// <summary>利用者に見せる誤りの文。日本語と英語の両方を持つものは <see cref="Japanese"/> で選ぶ。</summary>
    public static string ErrorText(Exception e) => e is OfficeRejectedException r ? r.Text(Japanese()) : e.Message;

    static InputFile() => FormatReaders.UnavailableText = (name, format, japanese) => japanese
        ? $"{name}（{format}）は、このアプリでは比べられません。この形式は UwVCmp（追加機能）の機能です"
        : $"This app cannot compare {name} ({format}); this format is an add-on feature of UwVCmp";

    private static OfficeRejectedException Unavailable(string path, CompressedKind kind)
    {
        string name = System.IO.Path.GetFileName(path), format = CompressedFormats.Name(kind);
        return new OfficeRejectedException(FormatReaders.UnavailableText(name, format, true) + FormatReaders.TarHint(path, true),
                                           FormatReaders.UnavailableText(name, format, false) + FormatReaders.TarHint(path, false));
    }

    /// <summary>中身（展開したもの）を先頭から読むストリーム。Word・Excel・PDF には使わない。</summary>
    public Stream OpenContent() => Content != null ? Content()
        : IsCompressed ? CompressedFormats.Open(Source, Compression)
        : new FileStream(Source, FileMode.Open, FileAccess.Read, FileShare.Read, 1 << 16, FileOptions.SequentialScan);

    /// <summary>中身の大きさの見積もり（圧縮は展開後の見積もり）。</summary>
    public long ContentLength => KnownContentLength ?? (IsCompressed ? Math.Max(Length, CompressedInput.GuessPlainSize(Source)) : Length);

    /// <summary>テキストとして比べるときの読み方。Word・Excel・PDF は取り出した文字（UTF-8）。</summary>
    public TextSource AsText(FileEncoding? encoding, bool raw = false) => new()
    {
        Name = Path,
        Open = IsOffice ? () => OfficeText.OpenStream(Source, Office, raw) : OpenContent,
        Encoding = IsOffice ? FileEncoding.Utf8 : encoding,
        Length = IsOffice ? Length : ContentLength,
        Modified = ContentModified ?? File.GetLastWriteTime(Path),
    };
}

/// <summary>
/// Excel のシートを、1 枚ずつ表（TSV・UTF-8・引用符なし）にして一時ファイルに書く。シートの 1 行目を見出しとする。
/// セルの値は UwView.Core の取り出し（既定は表示されている値、raw なら元の値）のまま。セルの中のタブ・改行は空白になっている。
/// </summary>
public static class ExcelSheets
{
    /// <summary>シート名 → 一時ファイルのパス（ブックの順）。</summary>
    public static List<(string Sheet, string Path)> Split(string xlsxPath, bool raw, Func<string> newTempPath)
    {
        var result = new List<(string, string)>();
        string? current = null;
        StreamWriter? w = null;
        try
        {
            foreach (string line in OfficeText.Lines(xlsxPath, OfficeKind.Xlsx, raw))
            {
                // 「シート名!行番号<TAB>A<TAB>B…」。シート名に ! があってもよいように、タブの前の最後の ! で切る
                int tab = line.IndexOf('\t');
                string label = tab < 0 ? line : line[..tab];
                int bang = label.LastIndexOf('!');
                string sheet = bang < 0 ? label : label[..bang];
                string cells = tab < 0 ? "" : line[(tab + 1)..];
                if (sheet != current)
                {
                    w?.Dispose();
                    current = sheet;
                    string p = newTempPath();
                    result.Add((sheet, p));
                    w = new StreamWriter(p, false, new UTF8Encoding(false), 1 << 16) { NewLine = "\n" };
                }
                w!.WriteLine(cells);
            }
        }
        finally
        {
            w?.Dispose();
        }
        return result;
    }
}
