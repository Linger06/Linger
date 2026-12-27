# Linger.Excel.ClosedXML

> Breaking changes and 2.0 migration notes are documented in the [Linger migration guide](../Linger/MIGRATION.md).

## Overview

Linger.Excel.ClosedXML implements the Excel interfaces defined in `Linger.Excel.Contracts` using [ClosedXML](https://github.com/ClosedXML/ClosedXML), providing high-performance .xlsx read and write support.

## Features

- Read and write .xlsx files with a simple, intuitive API
- Import and export DataTables, object collections, and DataSets
- Explicit column export and template generation with AOT-friendly paths
- Type-based default cell formats with global and per-column overrides
- Access native ClosedXML objects through `IExcel<IXLWorksheet>` callbacks
- Multi-worksheet import/export and comprehensive error handling

## Installation

```shell
dotnet add package Linger.Excel.ClosedXML
```

## Usage

### Basic Setup

```csharp
// Create an instance directly
var excel = new ClosedXmlExcel(new ExcelOptions
{
    AutoFitColumns = true,
    StyleOptions = new ExcelStyleOptions
    {
        DataStyle = new DataStyle { DateFormat = "yyyy-MM-dd" }
    }
});

// Register in a DI container
services.AddSingleton<IExcelService>(excel);
services.AddSingleton<IExcel<IXLWorksheet>>(excel);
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
// Access native ClosedXML worksheets through IExcel<IXLWorksheet> callbacks
IExcel<IXLWorksheet> advanced = excel;
advanced.CollectionToExcel(
    orders,
    "sales_report.xlsx",
    action: (worksheet, properties) =>
    {
        worksheet.Row(1).Height = 24;
    },
    sheetsName: "Orders",
    title: "Sales Report",
    styleAction: worksheet =>
    {
        worksheet.Column(1).Width = 20;
        worksheet.SheetView.FreezeRows(2);
    });

// Multi-sheet export: each DataTable becomes a worksheet
excel.DataSetToExcel(dataSet, "company_data.xlsx");
```

## Dependencies

- ClosedXML (v0.105.0+)
- Linger.Excel.Contracts

## Related Packages

- [Linger.Excel.Contracts](../Linger.Excel.Contracts/) - Core interfaces and abstractions
- [Linger.Excel.Npoi](../Linger.Excel.Npoi/) - Alternative implementation using NPOI

## Target Frameworks

- .NET Framework 4.7.2+
- .NET Standard 2.0+
- .NET 8.0+
- .NET 9.0+
- .NET 10.0+
- .NET 11.0+
