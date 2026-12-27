# Linger.Excel.Npoi

> Breaking changes and 2.0 migration notes are documented in the [Linger migration guide](../Linger/MIGRATION.md).

## Overview

Linger.Excel.Npoi implements the Excel interfaces defined in `Linger.Excel.Contracts` using [NPOI](https://github.com/nissl-lab/npoi), so Excel files can be read and written without Microsoft Office installed.

With `AutoFitColumns` enabled, export continues if a system font lacks a table required to measure text. Affected columns keep their existing width or a minimum of 12 characters, whichever is greater.

## Features

- Simple, intuitive API for reading .xlsx and .xls files and writing .xlsx files
- Import and export DataTables, object collections, and DataSets
- Explicit column export and template generation with AOT-friendly paths
- Type-based default cell formats with global and per-column overrides
- Access native NPOI objects through `IExcel<ISheet>` callbacks
- Cached formula value reading and multi-worksheet management
- `NpoiHelper` for .xls-to-.xlsx conversion and cross-workbook worksheet cloning
- Comprehensive error handling

## Installation

```shell
dotnet add package Linger.Excel.Npoi
```

## Usage

### Basic Setup

```csharp
// Create an instance directly
var excel = new NpoiExcel(new ExcelOptions
{
    AutoFitColumns = true,
    StyleOptions = new ExcelStyleOptions
    {
        DataStyle = new DataStyle { DateFormat = "yyyy-MM-dd" }
    }
});

// Register in a DI container
services.AddSingleton<IExcelService>(excel);
services.AddSingleton<IExcel<ISheet>>(excel);
```

### Reading Excel Files

```csharp
// Convert a worksheet to a list of objects
var users = excel.ExcelToList<UserModel>("users.xlsx");

// Convert a worksheet to a DataTable
var dataTable = excel.ExcelToDataTable("data.xlsx", sheetName: "Sheet1");

// Read from a stream
using var stream = File.OpenRead("data.xlsx");
var results = excel.StreamToList<ResultModel>(stream);
```

### Writing Excel Files

```csharp
// Export an object collection to an Excel file
var users = GetUsers();
excel.CollectionToExcel(users, "users.xlsx", "Users");

// Export a DataTable to an Excel file
var dataTable = GetDataTable();
excel.DataTableToExcel(dataTable, "data.xlsx");

// Export to a memory stream (for web downloads, etc.)
using var memoryStream = excel.CollectionToMemoryStream(products, "Products");
return File(
    memoryStream.ToArray(),
    "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet",
    "products.xlsx");
```

### Number and Date Formats

Exports assign formats by data type by default: `0` for integers, `General` for decimals, and `yyyy-MM-dd HH:mm:ss` for dates. Adjust them globally through `ExcelOptions.StyleOptions.DataStyle`, or override per column:

```csharp
public class Order
{
    [ExcelColumn(ColumnName = "Order No", Index = 0, Format = "@")]
    public long OrderNo { get; set; }

    [ExcelColumn(ColumnName = "Amount", Index = 1, Format = "¥#,##0.00")]
    public decimal Amount { get; set; }
}

// Explicit column definitions also support per-column formats
var columns = new[]
{
    new ExcelExportColumn<Order>("Amount", order => order.Amount, typeof(decimal))
    {
        NumberFormat = "¥#,##0.00"
    }
};
excel.CollectionToExcel(orders, columns, "orders.xlsx");
```

`Format = "@"` writes a text cell, which suits codes such as order numbers or phone numbers that should not participate in calculations.

### Advanced Features

```csharp
// Access native NPOI worksheets through IExcel<ISheet> callbacks
IExcel<ISheet> advanced = excel;
advanced.CollectionToExcel(
    orders,
    "sales_report.xlsx",
    action: (sheet, properties) =>
    {
        sheet.GetRow(0).Height = 24 * 20;
    },
    sheetsName: "Orders",
    title: "Sales Report",
    styleAction: sheet =>
    {
        sheet.SetColumnWidth(0, 20 * 256);
        sheet.CreateFreezePane(0, 2);
    });

// Multi-sheet export: each DataTable becomes a worksheet
excel.DataSetToExcel(dataSet, "company_data.xlsx");
```

## NPOI-specific Features

- `NpoiHelper.ConvertToXlsx` copies every `.xls` worksheet in its original order and under its original name, preserves the workbook date system, and replaces the destination only after success. Conversion and `CrossCloneSheet` preserve error cells such as `#DIV/0!` rather than exporting their numeric codes. This is a worksheet converter, not a lossless migration tool for workbook objects such as macros or charts.
- When a name is taken, `CrossCloneSheet` creates `_Copy`, `_Copy2`, etc., shortening the base name to fit the 31-character limit without overwriting earlier copies.
- Date-formatted numbers and cached numeric formula results are imported using the workbook's 1900/1904 date system.

### Reading Legacy Excel Formats

```csharp
// Read .xls files (exports always produce .xlsx)
var legacyData = excel.ExcelToList<LegacyData>("old_data.xls");
```

To convert an `.xls` file to `.xlsx`, use `NpoiHelper.ConvertToXlsx("old_data.xls", "new_data.xlsx")`.

## Dependencies

- NPOI (v2.7.3+)
- Linger.Excel.Contracts

## Related Packages

- [Linger.Excel.Contracts](../Linger.Excel.Contracts/) - Core interfaces and abstractions
- [Linger.Excel.ClosedXML](../Linger.Excel.ClosedXML/) - Alternative implementation using ClosedXML

## Target Frameworks

- .NET Framework 4.7.2+
- .NET Standard 2.0+
- .NET 8.0+
- .NET 9.0+
- .NET 10.0+
- .NET 11.0+
