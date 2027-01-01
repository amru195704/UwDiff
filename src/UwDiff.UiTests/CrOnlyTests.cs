using System.Text;
using UwDiff.App;
using UwDiff.Core;
using UwDiff.Core.Text;

namespace UwDiff.UiTests;

/// <summary>
/// 改行が CR だけのファイル。前はファイル全体を 1 行と数えた（表では見出しだけの 0 行）。
/// 同じ中身の LF のファイルと、同じ差分・同じ件数・同じ画面の行になることを見る。
/// </summary>
public class CrOnlyTests : IDisposable
{
    private readonly string _dir = Path.Combine(Path.GetTempPath(), "uvd-cr-" + Guid.NewGuid().ToString("N")[..8]);
    public CrOnlyTests() => Directory.CreateDirectory(_dir);
    public void Dispose() { try { Directory.Delete(_dir, true); } catch (IOException) { } GC.SuppressFinalize(this); }

    private string P(string name) => Path.Combine(_dir, name);

    private static Encoding Enc(string name) => name switch
    {
        "sjis" => TextEncodings.Get(FileEncoding.Cp932), "euc" => TextEncodings.Get(FileEncoding.EucJp),
        "utf16le" => new UnicodeEncoding(false, true), "utf16be" => new UnicodeEncoding(true, true),
        "utf8bom" => new UTF8Encoding(true), _ => new UTF8Encoding(false),
    };

    private string Write(string name, string text, string enc = "utf8")
    {
        File.WriteAllBytes(P(name), [.. Enc(enc).GetPreamble(), .. Enc(enc).GetBytes(text)]);
        return P(name);
    }

    private static async Task<(int Code, string Out)> Uvd(params string[] args)
    {
        var o = await UvdRunner.RunAsync([.. args, "-q"], null);
        Assert.True(o.ExitCode < 2, o.Output + o.Error);
        return (o.ExitCode, string.Join("\n", o.Output.Split('\n').Where(l => !l.Contains("時間:") && !l.Contains("内訳:") && !l.Contains("待ち行の最大"))));
    }

    /// <summary>「上」「不」は、UTF-16 の片方のバイトが 0x0A・0x0D の字。</summary>
    private static (List<string> Old, List<string> New) Rows(int n)
    {
        var o = new List<string> { "id,名前,値" };
        o.AddRange(Enumerable.Range(1, n).Select(i => $"{i},上不 東京{i % 7},{i * 10}"));
        var w = new List<string>(o);
        w[n / 2] = $"{n / 2},上不 変更,1";
        w.RemoveAt(n / 3);
        w.Add($"{n + 1},追加,5");
        return (o, w);
    }

    [Theory]
    [InlineData("utf8")]
    [InlineData("utf8bom")]
    [InlineData("sjis")]
    [InlineData("euc")]
    [InlineData("utf16le")]
    [InlineData("utf16be")]
    public async Task どの比べ方でもLFのファイルと同じ差分になる(string enc)
    {
        foreach (int n in new[] { 30, 9000 })
            foreach (bool last in new[] { true, false })
            {
                var (o, w) = Rows(n);
                string Text(List<string> l, string nl) => string.Join(nl, l) + (last ? nl : "");
                var made = new Dictionary<string, (int, string, string)>();
                foreach (string[] mode in new[] { Array.Empty<string>(), ["-U", "0"], ["-i", "-w"], ["-strict-eol"], ["-key", "id"], ["-unordered"] })
                {
                    foreach (var (kind, nl) in new[] { ("lf", "\n"), ("cr", "\r") })
                    {
                        Directory.CreateDirectory(P(kind));
                        string a = Write(kind + "/a.csv", Text(o, nl), enc), b = Write(kind + "/b.csv", Text(w, nl), enc);
                        var time = new DateTime(2026, 1, 2, 3, 4, 5);
                        File.SetLastWriteTime(a, time); File.SetLastWriteTime(b, time);
                        var r = await Uvd([a, b, "-o", P(kind + "/d.txt"), .. mode]);
                        string d = File.ReadAllText(P(kind + "/d.txt"));
                        if (mode.Contains("-key") || mode.Contains("-unordered")) d = string.Join("\n", d.Split('\n').Order(StringComparer.Ordinal));
                        made[kind] = (r.Code, r.Out.Replace(P(kind), ""), d.Replace(P(kind), ""));
                    }
                    Assert.Equal(made["lf"], made["cr"]);
                    Assert.Equal(1, made["cr"].Item1);
                    Assert.DoesNotContain('\r', made["cr"].Item3);
                }
            }
    }

    [Fact]
    public async Task 改行だけが違うファイルは同じ_改行も比べるなら違う()
    {
        string text = "1,a\n2,b\n3,c\n";
        string lf = Write("lf.txt", text), cr = Write("cr.txt", text.Replace('\n', '\r')), crlf = Write("crlf.txt", text.Replace("\n", "\r\n"));
        Assert.Equal(0, (await Uvd(lf, cr)).Code);
        Assert.Equal(0, (await Uvd(crlf, cr)).Code);
        foreach (string other in new[] { lf, crlf })
        {
            var r = await Uvd(cr, other, "-strict-eol");
            Assert.Equal(1, r.Code);
            Assert.Contains("削除 3 行／追加 3 行", r.Out);
        }
        Assert.Equal(0, (await Uvd(cr, cr, "-strict-eol")).Code);
    }

    [Theory]
    [InlineData("utf8")]
    [InlineData("utf8bom")]
    [InlineData("sjis")]
    [InlineData("utf16le")]
    [InlineData("utf16be")]
    public void 画面と報告書に出す行も同じ(string enc)
    {
        var (o, _) = Rows(5000);
        string a = Write("a.txt", string.Join("\r", o) + "\r", enc);
        DisplayFile f = DisplayFile.Prepare(a, null, false, _dir);
        Assert.Equal(o.Count, f.Index.Lines);
        Encoding e = TextEncodings.Get(f.Encoding);
        foreach (int first in new[] { 1, 2, 1023, 1024, 1025, 2048, 2049, 4097, o.Count - 2 })
            Assert.Equal(o.Skip(first - 1).Take(300).ToList(), f.Index.Read(first, 300).Select(x => e.GetString(x)).ToList());

        // 比べたときの索引・保存して読み直した索引
        TextDiffResult r = new TextDiffEngine(new TextDiffOptions { RecordLineIndex = true, ChunkBytes = 4096 })
            .Run(TextSource.FromFile(a), TextSource.FromFile(Write("n.txt", "別\n")), new HunkRecorder());
        Assert.Equal(o.Count, r.OldLines);
        if (!r.OldRaw || enc == "sjis") return;
        LineIndex rec = LineIndex.FromStarts(a, r.OldLineStarts!, r.OldLines, enc == "utf8bom" ? 3 : 0);
        rec.Save(P("a.idx"));
        foreach (LineIndex x in new[] { rec, LineIndex.Load(P("a.idx"), a)! })
            Assert.Equal(o.Skip(2046).Take(10).ToList(), x.Read(2047, 10).Select(b => e.GetString(b)).ToList());
    }

    /// <summary>改行の決め方は画面（UwView）と同じ: 先頭 64KB に LF があれば LF、無くて CR があれば CR。</summary>
    [Fact]
    public void 改行の決め方の境目()
    {
        const int K = 64 << 10;
        bool Cr(string s, FileEncoding e = FileEncoding.Utf8) => CrLines.IsCrOnly(TextEncodings.Get(e).GetBytes(s), e);
        foreach (FileEncoding e in new[] { FileEncoding.Utf8, FileEncoding.Utf16Le, FileEncoding.Utf16Be })
        {
            int n = e == FileEncoding.Utf8 ? K : K / 2;
            Assert.True(Cr("a\rb", e));
            Assert.True(Cr("a\r", e));
            Assert.False(Cr("", e));
            Assert.False(Cr("abc", e));
            Assert.False(Cr("a\rb\n", e));
            Assert.False(Cr("a\r\nb", e));
            Assert.True(Cr(new string('a', n - 1) + "\rb", e));
            Assert.False(Cr(new string('a', n - 1) + "\r\nb", e));       // CRLF の間で範囲が終わる
            Assert.False(Cr(new string('a', n) + "\rb", e));             // 範囲の後ろ
            Assert.True(Cr("a\r" + new string('b', n) + "\n", e));       // 範囲の後ろの LF
            Assert.False(Cr("上\u0A0D不", e));                            // 片方のバイトだけが 0x0A・0x0D
        }
    }

    [Fact]
    public void 読み替えは切れ目によらず_CRLFと長さを変えない()
    {
        var random = new Random(3);
        for (int round = 0; round < 2000; round++)
        {
            byte[] data = new byte[random.Next(0, 40)];
            for (int i = 0; i < data.Length; i++) data[i] = "\r\r\r\nab"u8[random.Next(6)];
            byte[] expected = [.. data];
            for (int i = 0; i < data.Length; i++)
                if (data[i] == '\r' && (i + 1 >= data.Length || data[i + 1] != '\n')) expected[i] = (byte)'\n';
            using var s = new CrToLfStream(new Bits(data, random));
            var got = new List<byte>();
            byte[] buf = new byte[8];
            int n;
            while ((n = s.Read(buf, 0, random.Next(1, 9))) > 0) got.AddRange(buf[..n]);
            Assert.Equal(expected, got);

            // 行ごとの読み手: 元のバイトを順につなぐと、元のファイルに戻る
            foreach (bool quotes in new[] { false, true })
            {
                var back = new List<byte>();
                var rr = new RowReader(new Bits(data, random), quotes, crOnly: true);
                while (rr.Next(out var row, out _))
                {
                    Assert.Equal(row.Length, rr.RawRow.Length);
                    back.AddRange(rr.RawRow); back.AddRange(rr.RawNewLine);
                }
                Assert.Equal(data, back);
            }
        }
    }

    private sealed class Bits(byte[] data, Random random) : MemoryStream(data)
    {
        public override int Read(byte[] buffer, int offset, int count) => base.Read(buffer, offset, count == 0 ? 0 : random.Next(1, count + 1));
        public override int Read(Span<byte> buffer) => base.Read(buffer.Length == 0 ? buffer : buffer[..random.Next(1, buffer.Length + 1)]);
    }
}
