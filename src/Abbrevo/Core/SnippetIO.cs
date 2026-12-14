using System.Text;
using System.Text.Json;

namespace Abbrevo.Core;

/// <summary>Import and export: CSV, tab-separated TXT, JSON and a printable HTML list.</summary>
public static class SnippetIO
{
    private static readonly string[] CsvHeader = { "abbreviation", "text", "description", "folder", "instant", "case_sensitive", "enabled" };
    private static readonly JsonSerializerOptions Json = new() { WriteIndented = true };

    // ── CSV (RFC 4180) ──
    public static string ToCsv(IEnumerable<Snippet> snippets)
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(',', CsvHeader));
        foreach (var s in snippets)
            sb.AppendLine(string.Join(',', new[] { s.Abbreviation, s.Text, s.Description, s.Folder, B(s.Instant), B(s.CaseSensitive), B(s.Enabled) }.Select(Q)));
        return sb.ToString();
    }

    private static string B(bool b) => b ? "true" : "false";
    private static string Q(string v) => v.IndexOfAny(new[] { ',', '"', '\n', '\r' }) >= 0 ? "\"" + v.Replace("\"", "\"\"") + "\"" : v;

    public static List<Snippet> FromCsv(string csv)
    {
        var rows = ParseCsv(csv);
        if (rows.Count == 0) return new();
        var header = rows[0].Select(h => h.Trim().ToLowerInvariant()).ToList();
        bool hasHeader = header.Contains("abbreviation");
        int Col(string name, int fallback) => hasHeader ? header.IndexOf(name) : fallback;
        int ia = Col("abbreviation", 0), it = Col("text", 1), id = Col("description", 2), iff = Col("folder", 3),
            ii = Col("instant", 4), ic = Col("case_sensitive", 5), ie = Col("enabled", 6);
        string Get(List<string> r, int i) => i >= 0 && i < r.Count ? r[i] : "";
        bool Bool(List<string> r, int i, bool def) => bool.TryParse(Get(r, i).Trim(), out var b) ? b : def;
        return rows.Skip(hasHeader ? 1 : 0)
            .Where(r => Get(r, ia).Trim().Length > 0)
            .Select(r => new Snippet
            {
                Abbreviation = Get(r, ia).Trim(), Text = Get(r, it).ReplaceLineEndings("\n"), Description = Get(r, id),
                Folder = Scope.Norm(Get(r, iff)), Instant = Bool(r, ii, false), CaseSensitive = Bool(r, ic, true), Enabled = Bool(r, ie, true),
            }).ToList();
    }

    public static List<List<string>> ParseCsv(string csv)
    {
        var rows = new List<List<string>>();
        var row = new List<string>();
        var cell = new StringBuilder();
        bool quoted = false;
        for (int i = 0; i < csv.Length; i++)
        {
            char c = csv[i];
            if (quoted)
            {
                if (c == '"' && i + 1 < csv.Length && csv[i + 1] == '"') { cell.Append('"'); i++; }
                else if (c == '"') quoted = false;
                else cell.Append(c);
            }
            else if (c == '"') quoted = true;
            else if (c == ',') { row.Add(cell.ToString()); cell.Clear(); }
            else if (c == '\n' || c == '\r')
            {
                if (c == '\r' && i + 1 < csv.Length && csv[i + 1] == '\n') i++;
                row.Add(cell.ToString()); cell.Clear();
                if (row.Count > 1 || row[0].Length > 0) rows.Add(row);
                row = new List<string>();
            }
            else cell.Append(c);
        }
        row.Add(cell.ToString());
        if (row.Count > 1 || row[0].Length > 0) rows.Add(row);
        return rows;
    }

    // ── TXT: one snippet per line, "abbreviation<TAB>text" (or "abbreviation = text"); \n = new line, # = comment ──
    public static List<Snippet> FromTxt(string txt)
    {
        var list = new List<Snippet>();
        foreach (var raw in txt.ReplaceLineEndings("\n").Split('\n'))
        {
            var line = raw.TrimEnd();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            int tab = line.IndexOf('\t');
            int sep = tab >= 0 ? tab : line.IndexOf(" = ", StringComparison.Ordinal);
            if (sep <= 0) continue;
            int skip = tab >= 0 ? 1 : 3;
            list.Add(new Snippet { Abbreviation = line[..sep].Trim(), Text = line[(sep + skip)..].Replace("\\n", "\n").Replace("\\t", "\t") });
        }
        return list;
    }

    public static string ToJson(IEnumerable<Snippet> snippets) => JsonSerializer.Serialize(snippets.ToList(), Json);
    public static List<Snippet> FromJson(string json) => JsonSerializer.Deserialize<List<Snippet>>(json) ?? new();

    public static List<Snippet> Import(string path)
    {
        string content = File.ReadAllText(path, Encoding.UTF8);
        return Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".csv" => FromCsv(content),
            ".json" => FromJson(content),
            _ => FromTxt(content),
        };
    }

    private static string H(string s) => s.Replace("&", "&amp;").Replace("<", "&lt;").Replace(">", "&gt;").Replace("\"", "&quot;");

    /// <summary>A self-contained, printable HTML page (no scripts, no external resources).</summary>
    public static string ToHtml(IEnumerable<Snippet> snippets, string title)
    {
        var sb = new StringBuilder();
        sb.Append("<!DOCTYPE html><html><head><meta charset=\"utf-8\"><title>").Append(H(title)).Append("</title><style>")
          .Append("body{font:14px 'Segoe UI',sans-serif;margin:32px;color:#1d1d1f}h1{font-size:22px}h2{font-size:15px;margin-top:24px;color:#6e6e73}")
          .Append("table{border-collapse:collapse;width:100%}td,th{border-bottom:1px solid #ddd;padding:6px 8px;text-align:left;vertical-align:top}")
          .Append("td.a{font-weight:600;white-space:nowrap}td.t{white-space:pre-wrap;font-family:Consolas,monospace}")
          .Append("</style></head><body><h1>").Append(H(title)).Append("</h1>");
        foreach (var g in snippets.GroupBy(s => s.Folder).OrderBy(g => g.Key, StringComparer.OrdinalIgnoreCase))
        {
            sb.Append("<h2>").Append(H(g.Key.Length > 0 ? g.Key : "Top level")).Append("</h2><table><tr><th>Abbreviation</th><th>Description</th><th>Text</th></tr>");
            foreach (var s in g.OrderBy(s => s.Abbreviation, StringComparer.OrdinalIgnoreCase))
                sb.Append("<tr><td class=a>").Append(H(s.Abbreviation)).Append("</td><td>").Append(H(s.Description))
                  .Append("</td><td class=t>").Append(H(s.Text)).Append("</td></tr>");
            sb.Append("</table>");
        }
        return sb.Append("</body></html>").ToString();
    }
}
