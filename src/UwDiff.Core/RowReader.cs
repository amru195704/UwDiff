using System.Text;

namespace UwDiff.Core;

/// <summary>
/// ストリームを先頭から 1 行ずつ読む（引用符の中の改行は行の区切りにしない）。行と、その行の改行（\r\n・\n・ファイルの終わりなら空）を返す。
/// 返した行は次に Next を呼ぶまで有効。反映（apply）のように 1 本を順に読むだけの処理で使う。
/// </summary>
public sealed class RowReader
{
    private const int MaxRow = 256 << 20;
    private readonly Stream _s;
    private readonly bool _quotes;
    private byte[] _buf = new byte[1 << 20];
    private int _start, _end;
    private bool _eof;
    private byte[]? _raw;      // 改行が CR だけのとき: 読み替える前のバイト（位置は _buf と同じ）
    private bool _heldCr;      // _end の所に、次が LF かどうかまだ分からない CR がある
    private int _rowStart, _rowLength, _newLineLength;

    /// <param name="crOnly">改行が CR だけ（<see cref="CsvFile.CrOnly"/>）。行に切るときは CR を LF とみなす（返す行・改行もそうなる）。</param>
    public RowReader(Stream s, bool quotes, bool crOnly = false)
    {
        _s = s;
        _quotes = quotes;
        if (crOnly) _raw = new byte[_buf.Length];
    }

    /// <summary>いまの行の、ファイルにあるままのバイト（<see cref="Next"/> の行と同じ長さ。改行が CR だけのときに、中の CR を保って写すため）。</summary>
    public ReadOnlySpan<byte> RawRow => (_raw ?? _buf).AsSpan(_rowStart, _rowLength);
    /// <summary>いまの行の改行の、ファイルにあるままのバイト。</summary>
    public ReadOnlySpan<byte> RawNewLine => (_raw ?? _buf).AsSpan(_rowStart + _rowLength, _newLineLength);

    /// <summary>
    /// ファイルを開き、BOM を飛ばし、UTF-8・CP932・EUC-JP ならそのまま、UTF-16 なら UTF-8 に直して読むストリームを返す。
    /// </summary>
    public static Stream OpenWork(CsvFile f)
    {
        Stream fs = f.Open();
        Skip(fs, f.BomLength);
        if (TextEncodings.IsAsciiCompatible(f.Encoding)) return fs;
        return Encoding.CreateTranscodingStream(fs, TextEncodings.Get(f.Encoding), new UTF8Encoding(false), leaveOpen: false);
    }

    /// <summary>先頭の n バイトを読み捨てる（展開したストリームは Seek できないので）。</summary>
    public static void Skip(Stream s, int n)
    {
        Span<byte> tmp = stackalloc byte[16];
        while (n > 0)
        {
            int k = s.Read(tmp[..Math.Min(n, tmp.Length)]);
            if (k == 0) return;
            n -= k;
        }
    }

    public bool Next(out ReadOnlySpan<byte> row, out ReadOnlySpan<byte> newline)
    {
        while (true)
        {
            int nl = CsvBytes.FindRowEnd(_buf.AsSpan(0, _end), _start, _quotes);
            if (nl >= 0)
            {
                int len = nl - _start;
                bool cr = len > 0 && _buf[nl - 1] == (byte)'\r';
                row = _buf.AsSpan(_start, cr ? len - 1 : len);
                newline = _buf.AsSpan(cr ? nl - 1 : nl, cr ? 2 : 1);
                (_rowStart, _rowLength, _newLineLength) = (_start, row.Length, newline.Length);
                _start = nl + 1;
                return true;
            }
            if (_eof)
            {
                if (_start >= _end)
                {
                    row = default;
                    newline = default;
                    return false;
                }
                row = _buf.AsSpan(_start, _end - _start);
                newline = default;
                (_rowStart, _rowLength, _newLineLength) = (_start, row.Length, 0);
                _start = _end;
                return true;
            }
            Fill();
        }
    }

    private void Fill()
    {
        if (_raw != null) { FillCr(); return; }
        if (_start > 0)
        {
            Buffer.BlockCopy(_buf, _start, _buf, 0, _end - _start);
            _end -= _start;
            _start = 0;
        }
        if (_end == _buf.Length)
        {
            if (_buf.Length >= MaxRow) throw new InvalidDataException($"1 行が {MaxRow >> 20}MB を超えています。引用符の閉じ忘れなら -quote off を試してください");
            Array.Resize(ref _buf, _buf.Length * 2);
        }
        int n = _s.Read(_buf, _end, _buf.Length - _end);
        if (n == 0) _eof = true;
        _end += n;
    }

    private void FillCr()
    {
        int have = _end + (_heldCr ? 1 : 0);
        if (_start > 0)
        {
            Buffer.BlockCopy(_raw!, _start, _raw!, 0, have - _start);
            Buffer.BlockCopy(_buf, _start, _buf, 0, _end - _start);
            _end -= _start;
            have -= _start;
            _start = 0;
        }
        if (have == _buf.Length)
        {
            if (_buf.Length >= MaxRow) throw new InvalidDataException($"1 行が {MaxRow >> 20}MB を超えています。引用符の閉じ忘れなら -quote off を試してください");
            Array.Resize(ref _buf, _buf.Length * 2);
            Array.Resize(ref _raw, _buf.Length);
        }
        int n = _s.Read(_raw!, have, _raw!.Length - have);
        if (n == 0) _eof = true;
        have += n;
        // 読めた分の終わりが CR なら、次が LF かどうか分かるまで待つ
        _heldCr = !_eof && have > _end && _raw[have - 1] == (byte)'\r';
        int end = _heldCr ? have - 1 : have;
        _raw.AsSpan(_end, end - _end).CopyTo(_buf.AsSpan(_end));
        CrLines.Replace(_buf.AsSpan(_end, end - _end));
        _end = end;
    }
}
