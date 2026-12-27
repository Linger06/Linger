# Linger.Excel.Npoi

> 破坏性变更与 2.0 迁移说明见 [Linger 迁移指南](../Linger/MIGRATION.zh-CN.md)。

## 概述

Linger.Excel.Npoi 是基于 [NPOI](https://github.com/nissl-lab/npoi) 实现的 `Linger.Excel.Contracts` Excel 操作接口，无需安装 Microsoft Office 即可读写 Excel 文件。

启用 `AutoFitColumns` 时，如果系统字体缺少测量列宽所需的字体表，导出会继续。受影响的列至少保留 12 个字符的宽度，已有更宽的列不会被缩小。

## 功能特点

- 通过简单直观的 API 读写 Excel 文件（读取支持 .xlsx 和 .xls，导出为 .xlsx）
- DataTable、对象集合与 DataSet 的导入导出
- 显式列定义导出与模板生成，支持 AOT 友好路径
- 按数据类型自动分配格式，并支持全局/列级格式覆盖
- 通过 `IExcel<ISheet>` 回调访问原生 NPOI 对象
- 单元格公式缓存值读取与多工作表管理
- `NpoiHelper` 提供 .xls 转 .xlsx 与跨工作簿复制工作表
- 全面的错误处理

## 安装

```shell
dotnet add package Linger.Excel.Npoi
```

## 使用方法

### 基本设置

```csharp
// 直接创建实例
var excel = new NpoiExcel(new ExcelOptions
{
    AutoFitColumns = true,
    StyleOptions = new ExcelStyleOptions
    {
        DataStyle = new DataStyle { DateFormat = "yyyy-MM-dd" }
    }
});

// 在 DI 容器中注册
services.AddSingleton<IExcelService>(excel);
services.AddSingleton<IExcel<ISheet>>(excel);
```

### 读取 Excel 文件

```csharp
// 将工作表转换为对象列表
var users = excel.ExcelToList<UserModel>("users.xlsx");

// 将工作表转换为 DataTable
var dataTable = excel.ExcelToDataTable("data.xlsx", sheetName: "Sheet1");

// 从流中读取
using var stream = File.OpenRead("data.xlsx");
var results = excel.StreamToList<ResultModel>(stream);
```

### 写入 Excel 文件

```csharp
// 将对象集合导出为 Excel 文件
var users = GetUsers();
excel.CollectionToExcel(users, "users.xlsx", "Users");

// 将 DataTable 导出为 Excel 文件
var dataTable = GetDataTable();
excel.DataTableToExcel(dataTable, "data.xlsx");

// 导出到内存流（用于 Web 下载等）
using var memoryStream = excel.CollectionToMemoryStream(products, "Products");
return File(
    memoryStream.ToArray(),
    "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
    "products.xlsx");
```

### 数字与日期格式

导出默认按数据类型分配格式：整数 `0`、小数 `General`、日期 `yyyy-MM-dd HH:mm:ss`。可通过 `ExcelOptions.StyleOptions.DataStyle` 全局调整，或按列覆盖：

```csharp
public class Order
{
    [ExcelColumn(ColumnName = "订单号", Index = 0, Format = "@")]
    public long OrderNo { get; set; }

    [ExcelColumn(ColumnName = "金额", Index = 1, Format = "¥#,##0.00")]
    public decimal Amount { get; set; }
}

// 显式列定义同样支持列级格式
var columns = new[]
{
    new ExcelExportColumn<Order>("金额", order => order.Amount, typeof(decimal))
    {
        NumberFormat = "¥#,##0.00"
    }
};
excel.CollectionToExcel(orders, columns, "orders.xlsx");
```

`Format = "@"` 按文本写入，适合订单号、手机号等不应参与计算的编码列。

### 高级功能

```csharp
// 通过 IExcel<ISheet> 回调访问原生 NPOI 工作表
IExcel<ISheet> advanced = excel;
advanced.CollectionToExcel(
    orders,
    "sales_report.xlsx",
    action: (sheet, properties) =>
    {
        sheet.GetRow(0).Height = 24 * 20;
    },
    sheetsName: "订单",
    title: "订单报表",
    styleAction: sheet =>
    {
        sheet.SetColumnWidth(0, 20 * 256);
        sheet.CreateFreezePane(0, 2);
    });

// 多工作表导出：每个 DataTable 对应一个工作表
excel.DataSetToExcel(dataSet, "company_data.xlsx");
```

## NPOI 特有功能

- `NpoiHelper.ConvertToXlsx` 按原名和顺序复制 `.xls` 的全部工作表，沿用源工作簿的日期系统，成功后才替换目标文件。转换与 `CrossCloneSheet` 保留错误单元格（如 `#DIV/0!`），不把错误码当成数值。它是工作表转换工具，不保证宏、图表等工作簿对象无损迁移。
- `CrossCloneSheet` 遇到同名表时创建 `_Copy`、`_Copy2` 等新表，必要时缩短名称以符合 31 字符限制，不改写已有副本。
- 导入日期格式的数值及公式缓存时遵循工作簿的 1900/1904 日期系统。

### 读取传统 Excel 格式

```csharp
// 读取 .xls 文件（导出统一生成 .xlsx）
var legacyData = excel.ExcelToList<LegacyData>("old_data.xls");
```

需要将 `.xls` 转换为 `.xlsx` 时，可使用 `NpoiHelper.ConvertToXlsx("old_data.xls", "new_data.xlsx")`。

## 依赖项

- NPOI (v2.7.3+)
- Linger.Excel.Contracts

## 相关包

- [Linger.Excel.Contracts](../Linger.Excel.Contracts/) - 核心接口和抽象
- [Linger.Excel.ClosedXML](../Linger.Excel.ClosedXML/) - 使用 ClosedXML 库的替代实现

## 目标框架

- .NET Framework 4.7.2+
- .NET Standard 2.0+
- .NET 8.0+
- .NET 9.0+
- .NET 10.0+
- .NET 11.0+
