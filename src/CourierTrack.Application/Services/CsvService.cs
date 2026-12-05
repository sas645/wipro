using System.Text;

namespace CourierTrack.Application.Services;

/// <summary>Describes one CSV column: a header and a delegate that pulls the value from a row.</summary>
public sealed record CsvColumn<T>(string Header, Func<T, object?> Value);

public interface ICsvService
{
    byte[] Write<T>(IEnumerable<T> rows, params CsvColumn<T>[] columns);
    Task<IReadOnlyList<T>> ReadAsync<T>(Stream stream, Func<string[], int, T?> map, CancellationToken ct = default) where T : class;
}

/// <summary>Generic CSV reader/writer (generics + delegates + file I/O), RFC 4180 quoting.</summary>
public sealed class CsvService : ICsvService
{
    public byte[] Write<T>(IEnumerable<T> rows, params CsvColumn<T>[] columns)
    {
        var sb = new StringBuilder();
        sb.AppendLine(string.Join(',', columns.Select(c => Escape(c.Header))));
        foreach (var row in rows)
            sb.AppendLine(string.Join(',', columns.Select(c => Escape(Format(c.Value(row))))));
        return Encoding.UTF8.GetPreamble().Concat(Encoding.UTF8.GetBytes(sb.ToString())).ToArray();
    }

    public async Task<IReadOnlyList<T>> ReadAsync<T>(Stream stream, Func<string[], int, T?> map, CancellationToken ct = default) where T : class
    {
        var result = new List<T>();
        using var reader = new StreamReader(stream, Encoding.UTF8);
        var lineNo = 0;
        while (await reader.ReadLineAsync(ct) is { } line)
        {
            lineNo++;
            if (lineNo == 1 || string.IsNullOrWhiteSpace(line)) continue; // header
            var item = map(Split(line), lineNo);
            if (item is not null) result.Add(item);
        }
        return result;
    }

    internal static string[] Split(string line)
    {
        var cols = new List<string>();
        var sb = new StringBuilder();
        var quoted = false;
        for (var i = 0; i < line.Length; i++)
        {
            var ch = line[i];
            if (quoted)
            {
                if (ch == '"' && i + 1 < line.Length && line[i + 1] == '"') { sb.Append('"'); i++; }
                else if (ch == '"') quoted = false;
                else sb.Append(ch);
            }
            else if (ch == '"') quoted = true;
            else if (ch == ',') { cols.Add(sb.ToString().Trim()); sb.Clear(); }
            else sb.Append(ch);
        }
        cols.Add(sb.ToString().Trim());
        return cols.ToArray();
    }

    private static string Format(object? v) => v switch
    {
        null => string.Empty,
        DateTime d => d.ToString("yyyy-MM-dd HH:mm"),
        decimal m => m.ToString(System.Globalization.CultureInfo.InvariantCulture),
        _ => v.ToString() ?? string.Empty
    };

    private static string Escape(string s)
    {
        // Guard against CSV/formula injection when opened in Excel.
        if (s.Length > 0 && "=+-@".Contains(s[0])) s = "'" + s;
        return s.IndexOfAny([',', '"', '\n', '\r']) >= 0 ? $"\"{s.Replace("\"", "\"\"")}\"" : s;
    }
}
