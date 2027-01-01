using System.Net;
using System.Text;

namespace OpenBoardView.Core;

/// <summary>A page for the customer, which any browser can print.</summary>
public static class RepairReport
{
    public static string Html(string board, DateTime date, byte[] picture, RepairData data, IReadOnlyList<Annotation> notes)
    {
        static string E(string text) => WebUtility.HtmlEncode(text);
        var html = new StringBuilder($$"""
            <!doctype html><html><head><meta charset="utf-8"><title>Repair report: {{E(board)}}</title>
            <style>body{font:13px sans-serif;margin:24px}img{max-width:100%;max-height:45vh}
            table{border-collapse:collapse}td,th{border:1px solid #999;padding:3px 8px;text-align:left}
            @page{margin:12mm}</style></head><body>
            <h1>Repair report</h1><p>{{E(board)}}, {{date:yyyy-MM-dd}}</p>
            <img alt="Board" src="data:image/png;base64,{{Convert.ToBase64String(picture)}}">
            """);

        void Section(string title, string[] head, IEnumerable<string[]> rows)
        {
            var all = rows.ToList();
            if (all.Count == 0) return;
            string Row(string tag, string[] cells) => "<tr>" + string.Concat(cells.Select(c => $"<{tag}>{E(c)}</{tag}>")) + "</tr>";
            html.Append($"<h2>{title}</h2><table>{Row("th", head)}{string.Concat(all.Select(r => Row("td", r)))}</table>");
        }

        Section("Parts", ["Part", "Status"], data.Marks.Where(m => m.Value is PartMark.Suspect or PartMark.Replaced)
            .OrderBy(m => m.Key, StringComparer.OrdinalIgnoreCase).Select(m => new[] { m.Key, m.Value.ToString() }));
        Section("Notes", ["Side", "Where", "Note"], notes.Select(n => new[]
        {
            n.Side == 0 ? "Top" : "Bottom",
            string.Join(" ", new[] { n.Part, n.Pin, n.Net }.Where(s => !string.IsNullOrEmpty(s))),
            n.Note,
        }));
        Section("Reference readings", ["Net", "Diode mode", "Voltage", "Resistance"], data.Readings
            .OrderBy(r => r.Key, StringComparer.OrdinalIgnoreCase)
            .Select(r => new[] { r.Key, r.Value.Diode, r.Value.Voltage, r.Value.Resistance }));
        return html.Append("</body></html>").ToString();
    }
}
