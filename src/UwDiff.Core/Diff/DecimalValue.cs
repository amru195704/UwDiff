using System.Globalization;

namespace UwDiff.Core.Diff;

/// <summary>
/// 表の値を 10 進の数として読む（<c>-num</c>）。2 進の小数にすると 0.1 と 0.2 の差などで丸めの誤差が出るので、decimal のまま計算する。
/// 読むのは「符号・数字・小数点・指数」だけ（前後の空白は無視）。桁区切りの , や単位・全角の数字は数として読まない（文字として比べる）。
/// decimal で正確に持てない数（28 桁を超える・小数点以下が 28 桁を超える）も、丸めて同じとみなさないよう、読まない。
/// </summary>
public static class DecimalValue
{
    public static bool TryParse(ReadOnlySpan<byte> s, out decimal value)
    {
        value = 0;
        while (s.Length > 0 && s[0] is (byte)' ' or (byte)'\t') s = s[1..];
        while (s.Length > 0 && s[^1] is (byte)' ' or (byte)'\t') s = s[..^1];
        if (s.Length is 0 or > 200) return false;

        // 有効な桁の数と小数点以下の桁数を先に数える（decimal.Parse は入りきらない桁を黙って丸める）
        int i = s[0] is (byte)'+' or (byte)'-' ? 1 : 0;
        int digits = 0, trailingZeros = 0, fraction = 0, seen = 0;
        bool point = false;
        for (; i < s.Length; i++)
        {
            byte b = s[i];
            if (b == (byte)'.')
            {
                if (point) return false;
                point = true;
                continue;
            }
            if (b is < (byte)'0' or > (byte)'9') break;
            seen++;
            if (point) fraction++;
            if (b != (byte)'0') { digits += trailingZeros + 1; trailingZeros = 0; }
            else if (digits > 0) trailingZeros++;
        }
        if (seen == 0) return false;
        int exponent = 0;
        if (i < s.Length)
        {
            if (s[i] is not ((byte)'e' or (byte)'E')) return false;
            if (!int.TryParse(s[(i + 1)..], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out exponent) || exponent is < -1000 or > 1000) return false;
        }
        if (digits == 0) return true;   // 0・-0・0.000
        // 末尾の 0 を除いた小数点以下の桁数
        int scale = fraction - trailingZeros - exponent;
        if (digits > 28 || scale > 28) return false;
        if (!decimal.TryParse(s, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent,
                              CultureInfo.InvariantCulture, out value)) return false;
        return value != 0;
    }

    /// <summary>差が tolerance 以下か（ちょうどの差は同じとみなす）。差が decimal に入らないほど大きければ違う。</summary>
    public static bool Near(decimal a, decimal b, decimal tolerance)
    {
        if (a == b) return true;
        if (tolerance == 0) return false;
        try { return Math.Abs(a - b) <= tolerance; }
        catch (OverflowException) { return false; }
    }
}
