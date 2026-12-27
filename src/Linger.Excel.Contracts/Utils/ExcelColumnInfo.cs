namespace Linger.Excel.Contracts.Utils;

/// <summary>
/// Excel列信息
/// </summary>
public class ExcelColumnInfo
{
    public string PropertyName { get; set; } = null!;
    public string DisplayName { get; set; } = null!;
    public bool Required { get; set; }
    public Type PropertyType { get; set; } = null!;
    public int Order { get; set; }

    /// <summary>
    /// 列级数字/日期格式；为 <c>null</c> 时按单元格类型使用默认格式，为 <c>"@"</c> 时按文本导出
    /// </summary>
    public string? NumberFormat { get; set; }
}