using System.Collections.Concurrent;
using System.Text;
using System.Text.RegularExpressions;

namespace UwDiff.Core.Text;

/// <summary>行の比べ方（空白・改行コード・大文字小文字の違いを無視するか）。</summary>
public sealed class LineCompare
{
    /// <summary>改行コード（\r\n と \n）の違いを無視する（行末の \r を比べない）。</summary>
    public bool IgnoreEol { get; init; } = true;
    /// <summary>空白の量の違いを無視する（続いた空白・タブを 1 つとみなし、行末の空白を無視）。</summary>
    public bool IgnoreSpaceChange { get; init; }
    /// <summary>空白・タブをすべて無視する。</summary>
    public bool IgnoreAllSpace { get; init; }
    /// <summary>ASCII の大文字・小文字を区別しない。</summary>
    public bool IgnoreCase { get; init; }

    /// <summary>比べない部分（正規表現。合った所を、比べるときだけ無いものとみなす。差分には元の文を出す）。行ごとに当てる。</summary>
    public IReadOnlyList<Regex> IgnoreParts { get; init; } = [];

    /// <summary>行の文字コード（式を当てるために文字に直すとき）。</summary>
    internal Encoding LineEncoding { get; init; } = StrictUtf8;

    private static readonly Encoding StrictUtf8 = new UTF8Encoding(false, throwOnInvalidBytes: true);

    /// <summary>1 行に 1 つの式を当てる時間の上限（終わらない式で止まらないように）。</summary>
    public static readonly TimeSpan PartTimeout = TimeSpan.FromSeconds(5);

    /// <summary>比べない部分の式を作る。式の誤りは ArgumentException。</summary>
    public static Regex Part(string pattern)
    {
        if (pattern.Length == 0) throw new ArgumentException("-ignore-re の式が空です");
        try { return new Regex(pattern, RegexOptions.CultureInvariant, PartTimeout); }
        catch (ArgumentException ex) { throw new ArgumentException($"-ignore-re の式を読めません: {pattern}（{ex.Message}）"); }
    }

    /// <summary>
    /// 行が CP932 のバイト列のまま（UTF-8 に直さずに比べる）か。CP932 の 2 バイト目は 0x40〜0x7E にもなり、
    /// 英字の A〜Z（0x41〜0x5A）と重なるので、大文字・小文字をそろえるときに 2 バイト目を変えてはいけない
    /// （変えると「、」0x8141 と「∥」0x8161 が同じになる）。空白・タブは 2 バイト目に出ない（0x40 未満）。
    /// </summary>
    internal bool Cp932 { get; init; }

    /// <summary>行の文字コードに合わせた写し（CP932 のまま比べるときは Cp932 を立てる）。</summary>
    internal LineCompare For(bool cp932, Encoding? encoding = null) => cp932 == Cp932 && IgnoreParts.Count == 0 ? this : new LineCompare
    {
        IgnoreParts = IgnoreParts,
        LineEncoding = encoding == null ? StrictUtf8 : Encoding.GetEncoding(encoding.CodePage, EncoderFallback.ExceptionFallback, DecoderFallback.ExceptionFallback),
        IgnoreEol = IgnoreEol, IgnoreSpaceChange = IgnoreSpaceChange, IgnoreAllSpace = IgnoreAllSpace, IgnoreCase = IgnoreCase, Cp932 = cp932,
    };

    internal bool Plain => !IgnoreSpaceChange && !IgnoreAllSpace && !IgnoreCase && IgnoreParts.Count == 0;
    private bool KeepsBytes => !IgnoreSpaceChange && !IgnoreAllSpace && !IgnoreCase;

    /// <summary>比べる中身（改行を除いた行から、無視する部分を除いたもの）。Plain なら tmp を使わない。</summary>
    internal ReadOnlySpan<byte> Normalize(ReadOnlySpan<byte> line, ref byte[] tmp)
    {
        if (IgnoreEol && line.Length > 0 && line[^1] == (byte)'\r') line = line[..^1];
        if (Plain) return line;
        if (IgnoreParts.Count > 0) line = RemoveParts(line);
        if (KeepsBytes) return line;
        if (tmp.Length < line.Length) tmp = new byte[line.Length * 2];
        int o = 0;
        bool space = false;
        bool trail = false;   // CP932: いまのバイトは 2 バイト文字の 2 バイト目
        foreach (byte b0 in line)
        {
            byte b = b0;
            if (Cp932 && (trail || (b >= 0x81 && b <= 0x9F) || (b >= 0xE0 && b <= 0xFC)))
            {
                // 2 バイト文字は 1 バイト目も 2 バイト目もそのまま（大文字・小文字の変換をしない）
                if (space && IgnoreSpaceChange && o > 0) tmp[o++] = (byte)' ';
                space = false;
                tmp[o++] = b;
                trail = !trail;
                continue;
            }
            bool isSpace = b == (byte)' ' || b == (byte)'\t' || (b == (byte)'\r' && !IgnoreEol);
            if (isSpace && (IgnoreAllSpace || IgnoreSpaceChange))
            {
                space = true;
                continue;
            }
            if (space && IgnoreSpaceChange && o > 0) tmp[o++] = (byte)' ';
            space = false;
            if (IgnoreCase && b >= (byte)'A' && b <= (byte)'Z') b = (byte)(b + 32);
            tmp[o++] = b;
        }
        return tmp.AsSpan(0, o);
    }

    /// <summary>
    /// 式に合う所を除いた行。文字に直して式を当て、合った範囲を元のバイト列から切り取る（直した文字をバイトに戻して比べると、
    /// 別のバイト列が同じになることがあるため）。文字コードとして読めない行は、1 バイトを 1 文字とみなして当てる。
    /// 式が複数なら、書いた順に 1 つずつ（前の式で除いた後の行に次の式を当てる）。
    /// </summary>
    private ReadOnlySpan<byte> RemoveParts(ReadOnlySpan<byte> line)
    {
        foreach (Regex part in IgnoreParts)
        {
            if (line.Length == 0) return line;
            Encoding enc = LineEncoding;
            string text;
            try { text = enc.GetString(line); }
            catch (DecoderFallbackException) { enc = Encoding.Latin1; text = enc.GetString(line); }
            byte[]? kept = null;
            int length = 0, from = 0, fromByte = 0;
            try
            {
                for (Match m = part.Match(text); m.Success; m = m.NextMatch())
                {
                    if (m.Length == 0) continue;
                    int start, end;
                    try
                    {
                        start = fromByte + enc.GetByteCount(text.AsSpan(from, m.Index - from));
                        end = start + enc.GetByteCount(text.AsSpan(m.Index, m.Length));
                    }
                    catch (EncoderFallbackException) { continue; }   // サロゲートの片方だけに合った: 切り取れないので残す
                    kept ??= new byte[line.Length];
                    line[fromByte..start].CopyTo(kept.AsSpan(length));
                    length += start - fromByte;
                    from = m.Index + m.Length;
                    fromByte = end;
                }
            }
            catch (RegexMatchTimeoutException)
            {
                throw new InvalidDataException($"-ignore-re の式を当てるのに時間がかかりすぎる行があります（{PartTimeout.TotalSeconds:F0} 秒で止めました）。式を見直してください: {part}");
            }
            if (kept == null) continue;
            line[fromByte..].CopyTo(kept.AsSpan(length));
            length += line.Length - fromByte;
            line = kept.AsSpan(0, length);
        }
        return line;
    }
}

/// <summary>読み込んだ行の塊（1 つの読み込み単位）。行は Data の中の位置で持つ（改行の \n は含まない。\r は含む）。</summary>
internal sealed class LineChunk
{
    public byte[] Data = Array.Empty<byte>();
    public int[] Start = new int[4096];
    public int[] Length = new int[4096];
    public ulong[] Hash = new ulong[4096];
    public int Count;
    /// <summary>この塊の最後の行が、ファイルの終わりで改行が無いまま終わっている。</summary>
    public bool LastUnterminated;

    public void Add(int start, int length, ulong hash)
    {
        if (Count == Start.Length)
        {
            int n = Count * 2;
            Array.Resize(ref Start, n);
            Array.Resize(ref Length, n);
            Array.Resize(ref Hash, n);
        }
        Start[Count] = start;
        Length[Count] = length;
        Hash[Count] = hash;
        Count++;
    }
}

/// <summary>
/// 1 本を先頭から読み、行に切ってハッシュを付け、塊にして渡す（ファイルごとに 1 本のスレッド）。
/// </summary>
internal sealed class LineProducer
{
    private readonly Stream _s;
    private readonly LineCompare _cmp;
    private readonly int _chunkBytes;
    public long BytesRead;
    /// <summary>LineIndex.Every 行ごとの、行の先頭の位置（読んだストリームの中の位置）。記録するときだけ。</summary>
    public List<long>? LineStarts;
    public long Lines;
    /// <summary>改行コードが相手と違う（改行のある行を、同じ中身でも別の行として扱う）。</summary>
    public bool OtherNewLine;
    private long _chunkBase;   // いまの塊の Data[0] のストリームの中の位置

    /// <param name="startLine">ストリームの先頭が何行目（0 始まり）か。先頭の同じ部分を飛ばしたときはその行数</param>
    /// <param name="startOffset">ストリームの先頭の、もとの位置（行の位置の索引用）</param>
    public LineProducer(Stream s, LineCompare cmp, int chunkBytes, long startLine = 0, long startOffset = 0)
    {
        _s = s;
        _cmp = cmp;
        _chunkBytes = chunkBytes;
        Lines = startLine;
        _chunkBase = startOffset;
        BytesRead = startOffset;
    }

    public void Run(BlockingCollection<LineChunk> output, CancellationToken ct)
    {
        try
        {
            byte[] carry = Array.Empty<byte>();
            int carryLen = 0;
            byte[] tmp = new byte[256];
            bool eof = false;
            while (!eof)
            {
                ct.ThrowIfCancellationRequested();
                var c = new LineChunk();
                int size = Math.Max(_chunkBytes, carryLen * 2);
                c.Data = GC.AllocateUninitializedArray<byte>(size);
                carry.AsSpan(0, carryLen).CopyTo(c.Data);
                int end = carryLen;
                while (end < size)
                {
                    int n = _s.Read(c.Data, end, size - end);
                    if (n == 0) { eof = true; break; }
                    end += n;
                    BytesRead += n;
                }
                ReadOnlySpan<byte> all = c.Data.AsSpan(0, end);
                int pos = 0;
                while (pos < end)
                {
                    int k = all[pos..].IndexOf((byte)'\n');
                    if (k < 0) break;
                    AddLine(c, pos, k, ref tmp, OtherNewLine ? OtherNewLineSalt : 0);
                    pos += k + 1;
                }
                if (eof && pos < end)
                {
                    // 改行で終わらない最後の行は、改行のある同じ中身の行とは別の行として扱う（unified diff で「改行なし」を表せるように）
                    AddLine(c, pos, end - pos, ref tmp, UnterminatedSalt);
                    c.LastUnterminated = true;
                    pos = end;
                }
                carryLen = end - pos;
                _chunkBase += pos;
                if (carryLen > 0)
                {
                    if (carry.Length < carryLen) carry = new byte[Math.Max(carryLen, carry.Length * 2)];
                    c.Data.AsSpan(pos, carryLen).CopyTo(carry);
                }
                if (c.Count > 0 || eof) output.Add(c, ct);
            }
        }
        finally
        {
            output.CompleteAdding();
        }
    }

    private const ulong UnterminatedSalt = 0x5A17_0F_E0F0_0001UL;
    private const ulong OtherNewLineSalt = 0x5A17_0F_E0F0_0002UL;

    private void AddLine(LineChunk c, int start, int len, ref byte[] tmp, ulong seed = 0)
    {
        if (LineStarts != null && Lines % LineIndex.Every == 0) LineStarts.Add(_chunkBase + start);
        Lines++;
        ReadOnlySpan<byte> v = _cmp.Normalize(c.Data.AsSpan(start, len), ref tmp);
        c.Add(start, len, Hashing.Hash(v, seed));
    }
}

/// <summary>
/// 比べる側から見た、まだ済んでいない行の並び（先頭から順に済ませて捨てる）。必要な分だけ塊を取り込む。
/// </summary>
internal sealed class LineWindow
{
    private readonly BlockingCollection<LineChunk> _q;
    private readonly List<LineChunk> _chunks = new();
    private int _head;
    private int _avail;
    private bool _eof;
    private bool _lastUnterminated;
    private readonly CancellationToken _ct;

    /// <summary>先頭の行の行番号（1 始まり）。</summary>
    public long LineNo { get; private set; }
    public int Available => _avail;
    /// <summary>もう取り込む塊が無い（Available が残りのすべて）。</summary>
    public bool Eof => _eof;
    /// <summary>取り込んでいる行のバイト数（見積もり）。</summary>
    public long BufferedBytes { get; private set; }

    /// <param name="startLine">先頭の行の行番号（1 始まり）。先頭の同じ部分を飛ばしたときは、飛ばした行数 + 1</param>
    public LineWindow(BlockingCollection<LineChunk> q, CancellationToken ct, long startLine = 1)
    {
        _q = q;
        _ct = ct;
        LineNo = startLine;
    }

    /// <summary>n 行が使えるようにする（足りなければ終わりまで）。使える行数を返す。</summary>
    public int Ensure(int n)
    {
        while (_avail < n && !_eof)
        {
            if (_q.TryTake(out LineChunk? c, Timeout.Infinite, _ct))
            {
                _chunks.Add(c);
                _avail += c.Count;
                BufferedBytes += c.Data.Length;
                if (c.LastUnterminated) _lastUnterminated = true;
            }
            else _eof = true;
        }
        return Math.Min(n, _avail);
    }

    public bool AtEnd => _avail == 0 && Ensure(1) == 0;

    /// <summary>i 番目（先頭から）の行。</summary>
    public void Get(int i, out byte[] data, out int start, out int length, out ulong hash)
    {
        i += _head;
        foreach (LineChunk c in _chunks)
        {
            if (i < c.Count)
            {
                data = c.Data;
                start = c.Start[i];
                length = c.Length[i];
                hash = c.Hash[i];
                return;
            }
            i -= c.Count;
        }
        throw new ArgumentOutOfRangeException(nameof(i));
    }

    public ReadOnlySpan<byte> Line(int i)
    {
        Get(i, out byte[] d, out int s, out int l, out _);
        return d.AsSpan(s, l);
    }

    public ulong HashAt(int i)
    {
        Get(i, out _, out _, out _, out ulong h);
        return h;
    }

    /// <summary>
    /// i 番目の行がファイルの最後の行で、改行が無いまま終わっているか。
    /// 改行の無い最後の行は最後の塊にしかないので、その塊を取り込んだ時点で決まる（「もう塊が無い」と分かるのを待たない。
    /// 待つと、文脈を広く取ったときに最後の行の印が欠けた）。
    /// </summary>
    public bool IsUnterminated(int i) => _lastUnterminated && i == _avail - 1;

    /// <summary>先頭の chunk 内で、続けて使える行（塊の境目まで）。速い一致の走査用。</summary>
    internal LineChunk? FirstChunk(out int index)
    {
        index = _head;
        return _chunks.Count > 0 ? _chunks[0] : null;
    }

    public void Consume(int n)
    {
        _head += n;
        _avail -= n;
        LineNo += n;
        while (_chunks.Count > 0 && _head >= _chunks[0].Count)
        {
            _head -= _chunks[0].Count;
            BufferedBytes -= _chunks[0].Data.Length;
            _chunks.RemoveAt(0);
        }
    }
}
