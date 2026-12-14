using System.Globalization;

namespace Abbrevo.Core;

/// <summary>Small safe calculator for {calc:…}: + - * / % ^ and brackets. No functions, no variables, no code.</summary>
public static class Calc
{
    public static bool TryEvaluate(string expr, out double value)
    {
        value = 0;
        try
        {
            int i = 0;
            value = Sum(expr.Replace(" ", "").Replace("×", "*").Replace("÷", "/").Replace(",", ""), ref i, out var s);
            return i == s.Length && !double.IsNaN(value) && !double.IsInfinity(value);
        }
        catch { return false; }
    }

    /// <summary>Formats like a calculator: up to 10 decimals, no trailing zeros. Optional .NET format, e.g. "0.00" or "N2".</summary>
    public static string Format(double v, string fmt, CultureInfo culture) =>
        fmt.Length > 0 ? v.ToString(fmt, culture) : Math.Round(v, 10).ToString("0.##########", culture);

    private static double Sum(string s, ref int i, out string src)
    {
        src = s;
        double v = Product(s, ref i);
        while (i < s.Length && s[i] is '+' or '-') { char op = s[i++]; double r = Product(s, ref i); v = op == '+' ? v + r : v - r; }
        return v;
    }

    private static double Product(string s, ref int i)
    {
        double v = Power(s, ref i);
        while (i < s.Length && s[i] is '*' or '/' or '%')
        {
            char op = s[i++];
            double r = Power(s, ref i);
            v = op switch { '*' => v * r, '/' => v / r, _ => v % r };
        }
        return v;
    }

    private static double Power(string s, ref int i)
    {
        double b = Unary(s, ref i);
        if (i < s.Length && s[i] == '^') { i++; return Math.Pow(b, Power(s, ref i)); } // right-associative
        return b;
    }

    private static double Unary(string s, ref int i)
    {
        if (i < s.Length && s[i] == '-') { i++; return -Unary(s, ref i); }
        if (i < s.Length && s[i] == '+') { i++; return Unary(s, ref i); }
        if (i < s.Length && s[i] == '(')
        {
            i++;
            double v = Sum(s, ref i, out _);
            if (i >= s.Length || s[i] != ')') throw new FormatException();
            i++;
            return v;
        }
        int start = i;
        while (i < s.Length && (char.IsDigit(s[i]) || s[i] == '.')) i++;
        if (start == i) throw new FormatException();
        return double.Parse(s.AsSpan(start, i - start), NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture);
    }

    /// <summary>{random:1-100} → whole number in range; {random:red|green|blue} → one of the items.</summary>
    public static string? Random(string arg, System.Random rng)
    {
        if (arg.Contains('|'))
        {
            var items = arg.Split('|');
            return items[rng.Next(items.Length)];
        }
        var m = System.Text.RegularExpressions.Regex.Match(arg.Trim(), @"^(-?\d+)\s*-\s*(-?\d+)$");
        if (!m.Success || !long.TryParse(m.Groups[1].Value, out var lo) || !long.TryParse(m.Groups[2].Value, out var hi)) return null;
        if (lo > hi) (lo, hi) = (hi, lo);
        return rng.NextInt64(lo, hi + 1).ToString(CultureInfo.InvariantCulture);
    }
}
