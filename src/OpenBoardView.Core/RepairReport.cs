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
            td.differs{background:#ffd9cc;font-weight:bold;-webkit-print-color-adjust:exact;print-color-adjust:exact}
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
        if (data.Measured.Count == 0)
            Section("Reference readings", ["Net", "Diode mode", "Voltage", "Resistance"], data.Readings
                .OrderBy(r => r.Key, NaturalOrder.Instance)
                .Select(r => new[] { r.Key, r.Value.Diode, r.Value.Voltage, r.Value.Resistance }));
        else Comparison();

        // What was measured on this unit beside the reference, with the values that are off marked.
        void Comparison()
        {
            html.Append("<h2>Readings</h2><p>Values that differ from the reference are marked.</p><table><tr>" +
                        "<th rowspan=\"2\">Net</th><th colspan=\"2\">Diode mode</th><th colspan=\"2\">Voltage</th>" +
                        "<th colspan=\"2\">Resistance</th></tr><tr>" +
                        string.Concat(Enumerable.Repeat("<th>Reference</th><th>Measured</th>", 3)) + "</tr>");
            static string Pair(string reference, string now) => $"<td>{E(reference)}</td>" +
                (RepairData.Differs(reference, now) ? "<td class=\"differs\">" : "<td>") + $"{E(now)}</td>";
            foreach (var net in data.Readings.Keys.Union(data.Measured.Keys).Order(NaturalOrder.Instance))
            {
                var (reference, now) = (data.Reading(net), data.Now(net));
                html.Append($"<tr><td>{E(net)}</td>{Pair(reference.Diode, now.Diode)}" +
                            $"{Pair(reference.Voltage, now.Voltage)}{Pair(reference.Resistance, now.Resistance)}</tr>");
            }
            html.Append("</table>");
        }

        return html.Append("</body></html>").ToString();
    }
}
