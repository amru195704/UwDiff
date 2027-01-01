namespace UwDiff.Core;

/// <summary>
/// 改行が CR だけのファイル（古い Mac など）。CR を同じ長さの LF に読み替えて、ほかのファイルと同じ処理（\n で行に切る）に渡す。
/// 長さが変わらないので、行の位置はもとのファイルの位置とそのまま合う。
/// </summary>
public static class CrLines
{
    /// <summary>改行を見分けるために見る量（先頭から。BOM を含む）。</summary>
    public const int SampleBytes = 64 << 10;

    /// <summary>
    /// 先頭 64KB に LF が無く、CR があるか。範囲がちょうど CR で終わるときは、CRLF の途中かもしれないので次の 1 字も見る。
    /// </summary>
    /// <param name="head">ファイルの先頭（64KB と次の 1 字より長ければ、後ろは見ない）。</param>
    public static bool IsCrOnly(ReadOnlySpan<byte> head, FileEncoding encoding)
    {
        if (TextEncodings.IsAsciiCompatible(encoding))
        {
            ReadOnlySpan<byte> s = head[..Math.Min(head.Length, SampleBytes)];
            if (s.Contains((byte)'\n') || !s.Contains((byte)'\r')) return false;
            return s[^1] != (byte)'\r' || head.Length == s.Length || head[s.Length] != (byte)'\n';
        }
        // UTF-16 は 2 バイトの字で見る（片方のバイトが 0x0A・0x0D の字があるため）
        int high = encoding == FileEncoding.Utf16Le ? 1 : 0, end = Math.Min(head.Length, SampleBytes) & ~1;
        bool cr = false, lastCr = false;
        for (int i = 0; i < end; i += 2)
        {
            byte low = head[i + 1 - high];
            lastCr = head[i + high] == 0 && low == '\r';
            if (head[i + high] == 0 && low == '\n') return false;
            cr |= lastCr;
        }
        bool nextLf = lastCr && end + 1 < head.Length && head[end + high] == 0 && head[end + 1 - high] == '\n';
        return cr && !nextLf;
    }

    /// <summary>ファイルを開いて見る（文字コードは ASCII と重なるもの）。</summary>
    internal static bool IsCrOnly(string path)
    {
        using var fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite, 1);
        byte[] head = new byte[SampleBytes + 1];
        return IsCrOnly(head.AsSpan(0, fs.ReadAtLeast(head, head.Length, throwOnEndOfStream: false)), FileEncoding.Utf8);
    }

    /// <summary>単独の CR を LF にする（CRLF はそのまま）。s が CR で終わるときは、続きの 1 バイト（無ければ -1）で決める。</summary>
    internal static void Replace(Span<byte> s, int next = -1)
    {
        int i = 0;
        while (true)
        {
            int k = s[i..].IndexOf((byte)'\r');
            if (k < 0) return;
            i += k;
            if ((i + 1 < s.Length ? s[i + 1] : next) != '\n') s[i] = (byte)'\n';
            i++;
        }
    }
}

/// <summary>単独の CR を LF に読み替えて読ませるストリーム（文字コードは ASCII と重なるもの）。長さは変わらない。</summary>
public sealed class CrToLfStream(Stream inner) : Stream
{
    private int _held = -1;   // 先に読んだ次の 1 バイト

    public override int Read(Span<byte> buffer)
    {
        if (buffer.Length == 0) return 0;
        int n;
        if (_held >= 0) { buffer[0] = (byte)_held; _held = -1; n = 1; }
        else n = inner.Read(buffer);
        if (n == 0) return 0;
        if (buffer[n - 1] == (byte)'\r')
        {
            Span<byte> one = stackalloc byte[1];
            if (inner.Read(one) == 1) _held = one[0];
        }
        CrLines.Replace(buffer[..n], _held);
        return n;
    }

    public override int Read(byte[] buffer, int offset, int count) => Read(buffer.AsSpan(offset, count));
    public override bool CanRead => true;
    public override bool CanSeek => false;
    public override bool CanWrite => false;
    public override long Length => throw new NotSupportedException();
    public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }
    public override void Flush() { }
    public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
    public override void SetLength(long value) => throw new NotSupportedException();
    public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

    protected override void Dispose(bool disposing)
    {
        if (disposing) inner.Dispose();
        base.Dispose(disposing);
    }
}
