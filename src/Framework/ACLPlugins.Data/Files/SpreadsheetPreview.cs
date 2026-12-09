using MiniExcelLibs;

namespace ACLPlugins.Data.Files;

/// <summary>
/// 把 Excel 读成有限行的表格，供附件预览使用。
/// </summary>
public static class SpreadsheetPreview
{
    public const int MaxSheets = 3;
    public const int MaxRows = 200;

    public static SpreadsheetPreviewModel Read(Stream stream)
    {
        var model = new SpreadsheetPreviewModel();
        if (stream.CanSeek)
            stream.Position = 0;

        var names = MiniExcel.GetSheetNames(stream);
        if (names.Count == 0)
            names.Add("Sheet1");
        if (names.Count > MaxSheets)
        {
            model.Truncated = true;
            names = names.Take(MaxSheets).ToList();
        }

        foreach (var name in names)
        {
            if (stream.CanSeek)
                stream.Position = 0;

            var sheet = new SpreadsheetSheetModel { Name = name };
            List<string>? columns = null;
            var count = 0;
            foreach (var row in MiniExcel.Query(stream, useHeaderRow: true, sheetName: name))
            {
                if (row is not IDictionary<string, object> map)
                    continue;
                columns ??= map.Keys.ToList();
                if (count >= MaxRows)
                {
                    model.Truncated = true;
                    break;
                }

                sheet.Rows.Add(columns.Select(column => Format(map.TryGetValue(column, out var value) ? value : null)).ToList());
                count++;
            }

            sheet.Columns = columns ?? new List<string>();
            model.Sheets.Add(sheet);
        }

        return model;
    }

    private static string Format(object? value) => value switch
    {
        null => "",
        DateTime date => date.ToString("yyyy-MM-dd HH:mm:ss"),
        bool flag => flag ? "是" : "否",
        _ => Convert.ToString(value, System.Globalization.CultureInfo.InvariantCulture) ?? ""
    };
}

public sealed class SpreadsheetPreviewModel
{
    public bool Truncated { get; set; }
    public List<SpreadsheetSheetModel> Sheets { get; } = new();
}

public sealed class SpreadsheetSheetModel
{
    public string Name { get; set; } = "";
    public List<string> Columns { get; set; } = new();
    public List<List<string>> Rows { get; } = new();
}
