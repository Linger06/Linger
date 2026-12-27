namespace Linger.Excel.Contracts.Attributes;

/// <summary>
///     Excel 自动导出时，指定属性的列名
/// </summary>
[AttributeUsage(AttributeTargets.Property, AllowMultiple = true)]
public class ExcelColumnAttribute : Attribute
{
    #region 公开属性

    /// <summary>
    ///     列名
    /// </summary>
    public string? ColumnName { set; get; }

    /// <summary>
    ///     索引
    /// </summary>
    public int Index { set; get; }

    /// <summary>
    ///     列级数字/日期格式；为 <c>null</c> 时按单元格类型使用默认格式，为 <c>"@"</c> 时按文本导出
    /// </summary>
    public string? Format { set; get; }

    #endregion 公开属性
}