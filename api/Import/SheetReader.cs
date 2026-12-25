using System.Globalization;
using System.IO.Compression;
using System.Text;
using ExcelDataReader;

namespace Bpm.Api.Import;

/// <summary>把 CSV、XLSX、XLS 讀成一格一格的文字。Excel 的日期轉成 yyyy-MM-dd。</summary>
public static class SheetReader
{
    public const int MaxRows = 20_000, MaxColumns = 100;

    static SheetReader() => Encoding.RegisterProvider(CodePagesEncodingProvider.Instance);

    public static List<string[]> Read(string name, byte[] bytes)
    {
        var rows = Path.GetExtension(name).ToLowerInvariant() switch
        {
            ".csv" or ".txt" or ".tsv" => Csv(Decode(bytes)),
            ".xlsx" or ".xls" => Excel(bytes),
            _ => throw AppException.Invalid("只能匯入 Excel（xlsx、xls）或 CSV。"),
        };
        while (rows.Count > 0 && rows[^1].All(string.IsNullOrWhiteSpace)) rows.RemoveAt(rows.Count - 1);
        return rows;
    }

    /// <summary>台灣的系統常匯出 Big5；不是正確的 UTF-8 就當 Big5 讀。</summary>
    private static string Decode(byte[] bytes)
    {
        if (bytes is [0xFF, 0xFE, ..]) return Encoding.Unicode.GetString(bytes)[1..];
        try { return new UTF8Encoding(false, throwOnInvalidBytes: true).GetString(bytes).TrimStart('\uFEFF'); }
        catch (DecoderFallbackException) { return Encoding.GetEncoding(950).GetString(bytes); }
    }

    private static List<string[]> Csv(string text)
    {
        var first = text.Split('\n', 2)[0];
        var separator = new[] { ',', '\t', ';' }.MaxBy(c => first.Count(x => x == c));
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

    private static List<string[]> Excel(byte[] bytes)
    {
        try
        {
            // xlsx 是壓縮檔，先看解開有多大，避免小檔案撐爆記憶體
            if (bytes is [0x50, 0x4B, ..])
                using (var zip = new ZipArchive(new MemoryStream(bytes)))
                    if (zip.Entries.Sum(e => e.Length) > 200L * 1024 * 1024) throw AppException.Invalid("這個 Excel 內容太大，請拆成幾個檔案。");
            using var reader = ExcelReaderFactory.CreateReader(new MemoryStream(bytes));
            var rows = new List<string[]>();
            while (reader.Read()) Add(rows, [.. Enumerable.Range(0, Math.Min(reader.FieldCount, MaxColumns)).Select(i => Show(reader.GetValue(i)))]);
            return rows;
        }
        catch (Exception e) when (e is not AppException) { throw AppException.Invalid("打不開這個 Excel，可能有密碼或檔案壞了。"); }
    }

    private static void Add(List<string[]> rows, string[] row)
    {
        if (rows.Count >= MaxRows) throw AppException.Invalid($"一次最多 {MaxRows} 列，請拆成幾個檔案。");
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
