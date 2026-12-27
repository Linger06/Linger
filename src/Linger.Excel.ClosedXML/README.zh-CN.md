# Linger.Excel.ClosedXML

> 破坏性变更与 2.0 迁移说明见 [Linger 迁移指南](../Linger/MIGRATION.zh-CN.md)。

## 概述

Linger.Excel.ClosedXML 是基于 [ClosedXML](https://github.com/ClosedXML/ClosedXML) 实现的 `Linger.Excel.Contracts` Excel 操作接口，提供高性能的 .xlsx 读写能力。

## 功能特点

- 通过简单直观的 API 读写 Excel 文件（.xlsx 格式）
- DataTable、对象集合与 DataSet 的导入导出
- 显式列定义导出与模板生成，支持 AOT 友好路径
- 按数据类型自动分配格式，并支持全局/列级格式覆盖
- 通过 `IExcel<IXLWorksheet>` 回调访问原生 ClosedXML 对象
- 多工作表导入导出与全面的错误处理

## 安装

```shell
dotnet add package Linger.Excel.ClosedXML
```

## 使用方法

### 基本设置

```csharp
// 直接创建实例
var excel = new ClosedXmlExcel(new ExcelOptions
{
    AutoFitColumns = true,
    StyleOptions = new ExcelStyleOptions
    {
        DataStyle = new DataStyle { DateFormat = "yyyy-MM-dd" }
    }
});

// 在 DI 容器中注册
services.AddSingleton<IExcelService>(excel);
services.AddSingleton<IExcel<IXLWorksheet>>(excel);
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
// 通过 IExcel<IXLWorksheet> 回调访问原生 ClosedXML 工作表
IExcel<IXLWorksheet> advanced = excel;
advanced.CollectionToExcel(
    orders,
    "sales_report.xlsx",
    action: (worksheet, properties) =>
    {
        worksheet.Row(1).Height = 24;
    },
    sheetsName: "订单",
    title: "订单报表",
    styleAction: worksheet =>
    {
        worksheet.Column(1).Width = 20;
        worksheet.SheetView.FreezeRows(2);
    });

// 多工作表导出：每个 DataTable 对应一个工作表
excel.DataSetToExcel(dataSet, "company_data.xlsx");
```

## 依赖项

- ClosedXML (v0.105.0+)
- Linger.Excel.Contracts

## 相关包

- [Linger.Excel.Contracts](../Linger.Excel.Contracts/) - 核心接口和抽象
- [Linger.Excel.Npoi](../Linger.Excel.Npoi/) - 使用 NPOI 库的替代实现

## 目标框架

- .NET Framework 4.7.2+
- .NET Standard 2.0+
- .NET 8.0+
- .NET 9.0+
- .NET 10.0+
- .NET 11.0+
