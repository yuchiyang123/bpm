using System.Globalization;
using System.IO.Compression;
using System.Text;
using ExcelDataReader;

namespace Bpm.Api.Import;

/// <param name="Number">在原本檔案裡是第幾列，從 1 開始。</param>
public sealed record SheetRow(int Number, string[] Cells);
public sealed record Sheet(string Name, List<string[]> Rows);

/// <summary>把 CSV、XLSX、XLS 讀成一格一格的文字。Excel 的日期轉成 yyyy-MM-dd。</summary>
public static class SheetReader
{
    public const int MaxRows = 20_000, MaxColumns = 100, MaxSheets = 30;

    static SheetReader() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    /// <summary>第一張工作表。</summary>
    public static List<string[]> Read(string name, byte[] bytes) => ReadAll(name, bytes)[0].Rows;

    public static List<Sheet> ReadAll(string name, byte[] bytes, IReadOnlySet<string>? words = null)
    {
        var sheets = Path.GetExtension(name).ToLowerInvariant() switch
        {
            ".csv" or ".txt" or ".tsv" => [new("", Csv(Decode(bytes, words)))],
            ".xlsx" or ".xls" => Excel(bytes),
            _ => throw AppException.Invalid(L.T("只能匯入 Excel（xlsx、xls）或 CSV。")),
        };
        foreach (var (_, rows) in sheets)
            while (rows.Count > 0 && rows[^1].All(string.IsNullOrWhiteSpace)) rows.RemoveAt(rows.Count - 1);
        return sheets;
    }

    /// <summary>不是 UTF-8 的，各國編碼都試一次，挑認得最多欄位名稱的；都一樣就當 Big5。</summary>
    /// <param name="words">認得的欄位名稱。</param>
    private static string Decode(byte[] bytes, IReadOnlySet<string>? words)
    {
        if (bytes is [0xFF, 0xFE, ..]) return Encoding.Unicode.GetString(bytes)[1..];
        if (bytes is [0xFE, 0xFF, ..]) return Encoding.BigEndianUnicode.GetString(bytes)[1..];
        try { return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes).TrimStart('\uFEFF'); }
        catch (DecoderFallbackException) { }
        int Score(string text) => words is null ? 0 : text.Split('\n', 11).Take(10).SelectMany(l => l.Split(',', '\t', ';')).Count(c => words.Contains(Cleaner.Header(c.Trim('"', '\r'))));
        // Big5、GB18030、Shift-JIS、韓文、西歐
        return new[] { 950, 54936, 932, 949, 1252 }.Select(page => Encoding.GetEncoding(page).GetString(bytes)).MaxBy(Score)!;
    }

    private static List<string[]> Csv(string text)
    {
        // 第一列可能只是標題，所以看前面幾列
        var head = string.Join('\n', text.Split('\n', 21).Take(20));
        var separator = new[] { ',', '\t', ';' }.MaxBy(c => head.Count(x => x == c));
        var rows = new List<string[]>();
        var row = new List<string>();
        var cell = new StringBuilder();
        var quoted = false;
        void EndRow() { row.Add(cell.ToString()); cell.Clear(); Add(rows, [.. row]); row.Clear(); }
        for (var i = 0; i < text.Length; i++)
        {
            var c = text[i];
            if (quoted)
            {
                if (c != '"') cell.Append(c);
                else if (i + 1 < text.Length && text[i + 1] == '"') { cell.Append('"'); i++; }
                else quoted = false;
            }
            else if (c == '"' && cell.Length == 0) quoted = true;
            else if (c == separator) { row.Add(cell.ToString()); cell.Clear(); }
            else if (c == '\n') EndRow();
            else if (c != '\r') cell.Append(c);
        }
        if (cell.Length > 0 || row.Count > 0) EndRow();
        return rows;
    }

    private static List<Sheet> Excel(byte[] bytes)
    {
        try
        {
            // xlsx 是壓縮檔，先看解開有多大，避免小檔案撐爆記憶體
            if (bytes is [0x50, 0x4B, ..])
                using (var zip = new ZipArchive(new MemoryStream(bytes)))
                    if (zip.Entries.Sum(e => e.Length) > 200L * 1024 * 1024) throw AppException.Invalid(L.T("這個 Excel 內容太大，請拆成幾個檔案。"));
            using var reader = ExcelReaderFactory.CreateReader(new MemoryStream(bytes));
            var sheets = new List<Sheet>();
            do
            {
                var rows = new List<string[]>();
                while (reader.Read()) Add(rows, [.. Enumerable.Range(0, Math.Min(reader.FieldCount, MaxColumns)).Select(i => Show(reader.GetValue(i)))]);
                // 部門常把好幾列合併成一格，值只存在第一列
                foreach (var m in reader.MergeCells ?? [])
                    for (var r = m.FromRow + 1; r <= Math.Min(m.ToRow, rows.Count - 1); r++)
                        if (m.FromColumn < rows[r].Length && m.FromColumn < rows[m.FromRow].Length) rows[r][m.FromColumn] = rows[m.FromRow][m.FromColumn];
                sheets.Add(new(reader.Name ?? "", rows));
            } while (sheets.Count < MaxSheets && reader.NextResult());
            return sheets;
        }
        catch (Exception e) when (e is not AppException) { throw AppException.Invalid(L.T("打不開這個 Excel，可能有密碼或檔案壞了。")); }
    }

    private static void Add(List<string[]> rows, string[] row)
    {
        if (rows.Count >= MaxRows) throw AppException.Invalid(L.T($"一次最多 {MaxRows} 列，請拆成幾個檔案。"));
        rows.Add(row.Length > MaxColumns ? row[..MaxColumns] : row);
    }

    private static string Show(object? v) => v switch
    {
        null => "",
        DateTime d => d.TimeOfDay == TimeSpan.Zero ? d.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : d.ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture),
        double n => ((decimal)n).ToString("0.##########", CultureInfo.InvariantCulture),
        bool b => b ? "是" : "否",
        _ => Convert.ToString(v, CultureInfo.InvariantCulture) ?? "",
    };
}
