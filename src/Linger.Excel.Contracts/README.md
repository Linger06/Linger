# Linger Excel Framework

A unified, efficient, and extensible Excel operation framework that supports multiple Excel library implementations

> Upgrading from 1.x? See the [2.0 migration guide](https://github.com/Linger06/Linger/blob/v2.0.0/src/Linger/MIGRATION.md).

## 🚀 Features Overview

- **Unified Interface** - Multiple underlying implementations, developers don't need to worry about specific details
- **Automatic Type Mapping** - Seamless data conversion between Excel and objects
- **DataSet Support** - Import/export entire workbook as DataSet, supports multi-sheet operations
- **Dependency Injection Friendly** - Supports .NET Core/ASP.NET Core dependency injection
- **High-Performance Design** - Typed row mapping, direct export paths, and optional performance monitoring
- **Honest Execution Model** - Provider serialization is synchronous; stream imports remain cancellation-aware
- **Flexible Configuration** - Rich options configuration system
- **Extensibility** - Easy to customize and extend
- **Cross-Platform Compatible** - Supports .NET Framework 4.7.2+, .NET Standard 2.0+, .NET 8+, .NET 9+, .NET 10+

## 📦 Supported Excel Implementations

| Implementation | Package Name | Features |
|----------------|--------------|----------|
| **NPOI** | `Linger.Excel.Npoi` | No Office required, supports .xls and .xlsx |
| **ClosedXML** | `Linger.Excel.ClosedXML` | User-friendly API, good performance |

## 🏗️ Architecture Design

```
┌─────────────────┐
│  IExcelService  │ ◄──── Non-generic interface, provides basic Excel operations
└────────┬────────┘
         │
         │inherits
         ▼
┌─────────────────────┐
│ IExcel<TWorksheet>  │ ◄──── Generic interface, inherits IExcelService and provides advanced operations (with Action delegates)
└────────┬────────────┘
         │
         │implements
         ▼
┌─────────────────────────────┐
│AbstractExcelService<T1,T2>  │ ◄──── Abstract base class, implements the shared public API
└────────────┬────────────────┘
             │
             │inherits
             ▼
┌─────────────────────────────┐
│ExcelBase<TWorkbook,TWorksheet>│ ◄── Excel implementation base, contains provider-independent logic
└────────────┬────────────────┘
             │
             │inherits
             ▼
┌─────────────────────────────┐
│  Concrete Implementation    │ ◄──── Specific Excel library implementation
│ (NpoiExcel, ClosedXmlExcel) │
└─────────────────────────────┘
```

**Design Highlights:**
- **Interface Inheritance**: `IExcel<TWorksheet>` inherits from `IExcelService`, automatically gaining all basic methods
- **Method Overloading**: Export methods provide advanced customization via `Action<TWorksheet>` parameters without affecting basic usage
- **Clear Hierarchy**: Basic operations (IExcelService) → Advanced operations (IExcel) → Concrete implementations

## 🚀 Quick Start

### 1. Install Packages

```bash
# Install core interface package
dotnet add package Linger.Excel.Contracts

# Install your chosen implementation
dotnet add package Linger.Excel.Npoi
# or
dotnet add package Linger.Excel.ClosedXML
```

### 2. Register Services

```csharp
// In Startup.cs or Program.cs
// NPOI implementation
services.AddSingleton<IExcelService>(_ => new NpoiExcel(new ExcelOptions
{
    AutoFitColumns = true,
    StyleOptions = new ExcelStyleOptions
    {
        DataStyle = new DataStyle { DateFormat = "yyyy-MM-dd" }
    }
}));

// Or use ClosedXML implementation
services.AddSingleton<IExcelService>(_ => new ClosedXmlExcel(new ExcelOptions
{
    AutoFitColumns = true
}));
```

### 3. Use in Services

```csharp
public class ExcelReportService
{
    private readonly IExcelService _excelService;

    public ExcelReportService(IExcelService excelService)
    {
        _excelService = excelService;
    }

    public List<User> ImportUsers(string filePath)
    {
        return _excelService.ExcelToList<User>(filePath) ?? new List<User>();
    }

    public string ExportUsers(List<User> users, string filePath)
    {
        return _excelService.CollectionToExcel(users, filePath, "UserList");
    }
    
}
```

### 4. AOT-Friendly Imports

Use the import overloads accepting `ExcelRow` when you want to avoid reflection during object materialization:

```csharp
using Linger.Excel.Contracts;

var users = excelService.ExcelToList(
    filePath,
    row => new User
    {
        Id = row.Get<int>("Id"),
        Name = row.Get<string>("Name") ?? string.Empty
    });

var imported = excelService.ExcelToList(
    filePath,
    row => new ImportUser("excel")
    {
        Id = row.Get<int>("Id"),
        Name = row.Get<string>("Name")
    });
```

These overloads read and map worksheet rows directly without creating an intermediate `DataTable`. Column-name lookup is case-insensitive, and empty cells are returned as `null`.

### Import result and exception semantics

- Automatic object mapping leaves empty cells at the property initializer and ignores unmatched columns. A nonempty matched value that cannot be converted throws `InvalidCastException` with the worksheet, cell address, and target property. Use an explicit `ExcelRow` mapper for custom recovery.
- `DataTable` and `DataSet` exports skip `Deleted` rows without leaving gaps. Other rows retain their source order; callbacks receive the original data and row states are not changed by the exporter.
- Integral `double` cells outside the `Int64` range remain `double` on read. Migration: exported integers that would round as `double` (e.g. `9007199254740993`) are now decimal **text**, not numeric cells. Consumers that require a number must handle these cells explicitly. Numeric cells are retained when the provider can serialize them exactly (e.g. `9007199254741000`). ClosedXML also uses text if its 15-significant-digit writer would round an otherwise exact `double` (e.g. `9007199254740994`); NPOI keeps that value numeric. As before, exporting `UInt64` above `Int64.MaxValue` throws `OverflowException`.
- File-based imports return `null` when the path is blank or the file does not exist.
- Once a file exists, access, I/O, workbook-format, and provider parsing failures are not converted to `null`; they propagate to the caller.
- The bundled providers accept readable, non-seekable input streams by buffering them internally. The caller must keep the input stream open until the import completes.

For example, an HTTP response stream is commonly non-seekable. Keep the response and its stream alive for the entire import:

```csharp
using var response = await httpClient.GetAsync(
    excelUri,
    HttpCompletionOption.ResponseHeadersRead,
    cancellationToken);
response.EnsureSuccessStatusCode();

using Stream stream = await response.Content.ReadAsStreamAsync();
DataTable? table = excelService.StreamToDataTable(
    stream,
    sheetName: "Users",
    cancellationToken: cancellationToken);
```

### Stream Cancellation

All stream-import methods accept an optional `CancellationToken`. Cancellation is cooperative: it is checked before import, while a non-seekable stream is buffered, and during conversion loops. NPOI and ClosedXML parse workbooks synchronously, so a request received during their internal CPU-bound parsing phase is observed only after that phase reaches the next check point, where `OperationCanceledException` is thrown.

### 5. AOT-Friendly Exports

Use explicit columns when you want to avoid reflection during collection export and template generation:

```csharp
using Linger.Excel.Contracts;

var columns = new[]
{
    new ExcelExportColumn<User>("User Id", user => user.Id, typeof(int)),
    new ExcelExportColumn<User>("Name", user => user.Name, typeof(string)),
    new ExcelExportColumn<User>("Department", user => user.Department, typeof(string))
};

string exportPath = excelService.CollectionToExcel(users, columns, filePath, "Users");

using var template = excelService.CreateExcelTemplate(columns, "Users");
```

These overloads invoke the column selectors and write directly to the worksheet. They use no property reflection and create no intermediate `DataTable`. When the input is not already a list, only the object references are materialized so the exporter can determine the row count and formatting range.

### 6. Number and Date Formats

Exports assign a display format based on cell data type by default, and callers can override it globally or per column:

| Type | Default format | Notes |
| --- | --- | --- |
| Integer | `0` | No thousands separator, so codes and serial numbers keep their original display |
| Decimal / floating point | `General` | Excel General format: no trailing decimal point on integers, no floating-point noise, significant digits preserved |
| Date / time | `yyyy-MM-dd HH:mm:ss` | Both `DateTime` and `DateOnly` are written as dates |
| Text / boolean | None | Written as-is |

Format precedence is "column format → type default". A column format of `"@"` writes a text cell instead of a number, which suits order numbers, phone numbers, and similar codes.

```csharp
// Override type defaults globally
var excel = new ClosedXmlExcel(new ExcelOptions
{
    StyleOptions = new ExcelStyleOptions
    {
        DataStyle = new DataStyle
        {
            IntegerFormat = "#,##0",
            DecimalFormat = "#,##0.00",
            DateFormat = "yyyy-MM-dd"
        }
    }
});

// Reflection-based export: override formats with column attributes
public class Order
{
    [ExcelColumn(ColumnName = "Order No", Index = 0, Format = "@")]
    public long OrderNo { get; set; }

    [ExcelColumn(ColumnName = "Amount", Index = 1, Format = "¥#,##0.00")]
    public decimal Amount { get; set; }

    [ExcelColumn(ColumnName = "Ordered At", Index = 2, Format = "yyyy-MM-dd")]
    public DateTime OrderedAt { get; set; }
}

// Explicit column export: override formats with NumberFormat
var columns = new[]
{
    new ExcelExportColumn<Order>("Amount", order => order.Amount, typeof(decimal))
    {
        NumberFormat = "¥#,##0.00"
    }
};
```

`DataTable` exports carry no column metadata and use the type defaults; use the `IExcel<TWorksheet>` `styleAction` callback to adjust column styles when needed.

## 📝 Core Interfaces

### IExcelService - Basic Interface

Provides all fundamental Excel import/export functionality:

```csharp
public interface IExcelService
{
    #region Import Functions
    
    // Import single worksheet as DataTable
    DataTable? ExcelToDataTable(string filePath, string? sheetName = null, int headerRowIndex = 0, bool addEmptyRow = false);
    DataTable? StreamToDataTable(Stream stream, string? sheetName = null, int headerRowIndex = 0, bool addEmptyRow = false, CancellationToken cancellationToken = default);
    
    // Import single worksheet as object list
    List<T>? ExcelToList<T>(string filePath, string? sheetName = null, int headerRowIndex = 0, bool addEmptyRow = false) where T : class, new();
    List<T>? ExcelToList<T>(string filePath, Func<ExcelRow, T> map, string? sheetName = null, int headerRowIndex = 0, bool addEmptyRow = false);
    List<T>? StreamToList<T>(Stream stream, string? sheetName = null, int headerRowIndex = 0, bool addEmptyRow = false, CancellationToken cancellationToken = default) where T : class, new();
    List<T>? StreamToList<T>(Stream stream, Func<ExcelRow, T> map, string? sheetName = null, int headerRowIndex = 0, bool addEmptyRow = false, CancellationToken cancellationToken = default);
    
    // Import selected worksheets as a DataSet
    DataSet? ExcelToDataSet(string filePath, IEnumerable<string>? sheetNames = null, int headerRowIndex = 0, bool addEmptyRow = false);
    DataSet? ExcelToDataSet(string filePath, Func<string, int?> headerRowIndexSelector, IEnumerable<string>? sheetNames = null, bool addEmptyRow = false);
    DataSet? StreamToDataSet(Stream stream, IEnumerable<string>? sheetNames = null, int headerRowIndex = 0, bool addEmptyRow = false, CancellationToken cancellationToken = default);
    DataSet? StreamToDataSet(Stream stream, Func<string, int?> headerRowIndexSelector, IEnumerable<string>? sheetNames = null, bool addEmptyRow = false, CancellationToken cancellationToken = default);
    
    #endregion

    #region Export Functions
    
    // Export to Excel file
    string DataTableToExcel(DataTable dataTable, string fullFileName, string sheetsName = "Sheet1", string title = "");
    string DataSetToExcel(DataSet dataSet, string fullFileName, string defaultSheetName = "Sheet");
    string CollectionToExcel<T>(List<T> list, string fullFileName, string sheetsName = "Sheet1", string title = "") where T : class;
    string CollectionToExcel<T>(IEnumerable<T> items, IEnumerable<ExcelExportColumn<T>> columns, string fullFileName, string sheetsName = "Sheet1", string title = "");
    
    // Export to memory stream
    MemoryStream CollectionToMemoryStream<T>(List<T> list, string sheetsName = "Sheet1", string title = "") where T : class;
    MemoryStream CollectionToMemoryStream<T>(IEnumerable<T> items, IEnumerable<ExcelExportColumn<T>> columns, string sheetsName = "Sheet1", string title = "");
    MemoryStream DataTableToMemoryStream(DataTable dataTable, string sheetsName = "Sheet1", string title = "");
    
    // Create template
    MemoryStream CreateExcelTemplate<T>() where T : class, new();
    
    #endregion
}
```

### IExcel<TWorksheet> - Advanced Interface

Inherits from `IExcelService` and provides advanced customization with `Action<TWorksheet>` delegates:

```csharp
public interface IExcel<out TWorksheet> : IExcelService where TWorksheet : class
{
    string DataSetToExcel(DataSet dataSet, string fullFileName,
        Action<IWorksheetExportContext<TWorksheet>> worksheetAction,
        string defaultSheetName = "Sheet");

    string DataTableToExcel(DataTable dataTable, string fullFileName,
        Action<TWorksheet, DataColumnCollection, DataRowCollection>? action,
        string sheetsName = "Sheet1", string title = "",
        Action<TWorksheet>? styleAction = null);

    string CollectionToExcel<T>(List<T> list, string fullFileName,
        Action<TWorksheet, PropertyInfo[]>? action,
        string sheetsName = "Sheet1", string title = "",
        Action<TWorksheet>? styleAction = null) where T : class;

    MemoryStream CollectionToMemoryStream<T>(List<T> list, string sheetsName = "Sheet1", string title = "",
        Action<TWorksheet, PropertyInfo[]>? action = null,
        Action<TWorksheet>? styleAction = null) where T : class;

    MemoryStream DataTableToMemoryStream(DataTable dataTable, string sheetsName = "Sheet1", string title = "",
        Action<TWorksheet, DataColumnCollection, DataRowCollection>? action = null,
        Action<TWorksheet>? styleAction = null);
}
```

**Interface Usage Recommendations:**
- **Basic Scenarios**: Use `IExcelService` for most import/export needs
- **Advanced Customization**: Use `IExcel<TWorksheet>` when you need custom cell styles, merged cells, etc.
- **Dependency Injection**: Both interfaces can be injected; `IExcel<TWorksheet>` instances can be upcast to `IExcelService`

**Export Memory Behavior:**
- `DataTableToExcel`, `DataSetToExcel`, and `CollectionToExcel` write the completed workbook directly to a `FileStream`. They avoid the former extra full-size `MemoryStream` copy.
- `DataTableToMemoryStream` and `CollectionToMemoryStream` intentionally keep the complete generated file in memory. Use them only when the caller really needs an in-memory payload.
- ClosedXML and NPOI still construct their workbook object models in memory and serialize synchronously. Direct file output removes the additional output buffer; it does not make workbook generation streaming.
- File exports serialize to a temporary file in the destination directory and publish it atomically after closing it. Serialization failure neither truncates an existing file nor publishes an incomplete new file. The directory must permit file creation and renaming.

## 🎨 Advanced Features

### Import Entire Workbook as DataSet

`ExcelToDataSet` allows you to import an entire Excel workbook or specified worksheets as a `DataSet`, where each worksheet corresponds to a `DataTable`:

```csharp
// 1. Import all worksheets with uniform header row (row 0)
DataSet? allSheets = excelService.ExcelToDataSet("workbook.xlsx", headerRowIndex: 0);

// 2. Import only specified worksheets
var selectedSheets = new[] { "UserData", "OrderData", "ProductData" };
DataSet? specificSheets = excelService.ExcelToDataSet("workbook.xlsx", selectedSheets, headerRowIndex: 0);

// 3. Specify different header rows for each worksheet
DataSet? flexibleHeaders = excelService.ExcelToDataSet("workbook.xlsx", sheetName =>
{
    return sheetName switch
    {
        "UserData" => 0,      // Row 1 is header
        "Financial" => 2,     // Row 3 is header (skip first 2 rows)
        "RawData" => null,    // No header, all rows are data rows
        _ => 0                // Default: row 1 is header
    };
});

// 4. Import selected worksheets
DataSet? result = excelService.ExcelToDataSet(
    "large-workbook.xlsx",
    ["UserData", "OrderData"],
    headerRowIndex: 0);

// Access imported data
if (result is not null)
{
    foreach (DataTable table in result.Tables)
    {
        Console.WriteLine($"Worksheet: {table.TableName}, Rows: {table.Rows.Count}, Columns: {table.Columns.Count}");
    }
}
```

**Parameter Description:**
- `headerRowIndex`: Header row index (0-based). All worksheets use the same header row
- `sheetNames`: List of worksheet names to import. Pass `null` or an empty collection to import all worksheets
- `headerRowIndexSelector`: Returns the header row index for a worksheet name; returning `null` uses index 0
- `addEmptyRow`: Whether to include empty rows. Default is `false`

### Export DataSet as Multi-Sheet Excel

```csharp
DataSet dataSet = new DataSet();
dataSet.Tables.Add(CreateUserTable());
dataSet.Tables.Add(CreateOrderTable());
dataSet.Tables.Add(CreateProductTable());

// Export DataSet, each DataTable becomes a worksheet
string filePath = excelService.DataSetToExcel(dataSet, "multi-sheet-workbook.xlsx");
```

#### Customize Individual Worksheets

Use the contextual `DataSetToExcel` overload when a worksheet needs behavior that differs from the others. The callback exposes the provider-specific worksheet together with its source `DataTable`, zero-based table index, and final sheet name:

```csharp
IExcel<ISheet> excel = npoiExcel;

excel.DataSetToExcel(dataSet, "multi-sheet-workbook.xlsx", context =>
{
    if (context.SheetName == "Users")
    {
        context.Worksheet.CreateFreezePane(0, 1);
    }

    if (context.TableIndex == 2)
    {
        // Apply provider-specific behavior to the third DataTable's worksheet.
    }
});
```

The callback runs once in source table order after default worksheet formatting, including tables without columns. An exception from the callback stops the export and is propagated to the caller.

### Advanced Export - Custom Cell Operations

Use the advanced overload methods in `IExcel<TWorksheet>` interface to customize cell operations during export:

```csharp
// Inject IExcel<TWorksheet> instead of IExcelService
public class AdvancedExcelService
{
    private readonly IExcel<ISheet> _npoiExcel; // NPOI's worksheet type is ISheet

    public AdvancedExcelService(IExcel<ISheet> npoiExcel)
    {
        _npoiExcel = npoiExcel;
    }

    public string ExportWithCustomStyle(List<User> users, string filePath)
    {
        return _npoiExcel.CollectionToExcel(
            users,
            filePath,
            // Custom cell operations
            action: (sheet, properties) =>
            {
                // Access native ISheet object for advanced operations
                var row = sheet.GetRow(0);
                row.Height = 500; // Set header row height
                
                // Merge cells
                sheet.AddMergedRegion(new CellRangeAddress(0, 0, 0, properties.Length - 1));
            },
            sheetsName: "UserList",
            title: "User Data Report",
            // Custom style operations
            styleAction: (sheet) =>
            {
                // Set column widths
                sheet.SetColumnWidth(0, 3000);
                sheet.SetColumnWidth(1, 5000);
                
                // Freeze panes
                sheet.CreateFreezePane(0, 2);
            }
        );
    }
}
```

### Custom Excel Column Mapping

Use `ExcelColumnAttribute` to control how object properties map to Excel columns:

```csharp
public class User
{
    [ExcelColumn(ColumnName = "User ID", Index = 0)]
    public int Id { get; set; }

    [ExcelColumn(ColumnName = "Username", Index = 1)]
    public string Username { get; set; }

    [ExcelColumn(ColumnName = "Registration Date", Index = 2, Format = "yyyy-MM-dd")]
    public DateTime RegistrationDate { get; set; }

    [ExcelColumn(ColumnName = "Referral Code", Index = 3, Format = "@")]
    public long ReferralCode { get; set; }
}
```

- When any property has the attribute, only those properties are exported, ordered by `Index`. When no property has it, all readable properties are exported in declaration order.
- `ColumnName` defaults to the property name when omitted.
- `Format` sets the column-level number/date format; omit it to use the type default, or use `"@"` to export as text.

### Excel Style Customization

```csharp
// Use IExcel<TWorksheet> advanced overloads for style customization
public class StyledExcelService
{
    private readonly IExcel<ISheet> _npoiExcel;

    public StyledExcelService(IExcel<ISheet> npoiExcel)
    {
        _npoiExcel = npoiExcel;
    }

    public string ExportWithStyles(List<User> users, string filePath)
    {
        return _npoiExcel.CollectionToExcel(
            users,
            filePath,
            action: null,
            sheetsName: "UserData",
            title: "User Information",
            styleAction: (sheet) =>
            {
                // Create styles
                var workbook = sheet.Workbook;
                var headerStyle = workbook.CreateCellStyle();
                var headerFont = workbook.CreateFont();
                
                // Header style
                headerFont.IsBold = true;
                headerFont.FontHeightInPoints = 12;
                headerFont.Color = IndexedColors.White.Index;
                headerStyle.SetFont(headerFont);
                headerStyle.FillForegroundColor = IndexedColors.Blue.Index;
                headerStyle.FillPattern = FillPattern.SolidForeground;
                
                // Apply to header row
                var headerRow = sheet.GetRow(1); // Row 2 is data header
                for (int i = 0; i < headerRow.LastCellNum; i++)
                {
                    headerRow.GetCell(i)?.SetCellStyle(headerStyle);
                }
                
                // Auto-size columns
                for (int i = 0; i < headerRow.LastCellNum; i++)
                {
                    sheet.AutoSizeColumn(i);
                }
            }
        );
    }
}
```

`TitleStyle` and `HeaderStyle` background and font colors accept `RRGGBB` or `#RRGGBB`. Invalid color values throw `ArgumentException` before export; the bundled providers apply the configured title and header colors consistently.

### Large Data Processing

```csharp
// Direct file export avoids an additional full-size output buffer.
var largeDataList = GetLargeDataSet(); // Assume 100k records

string filePath = excelService.CollectionToExcel(
    largeDataList, 
    "huge_data.xlsx", 
    "DataExport"
);

Console.WriteLine($"Export completed: {filePath}");
```

Large exports are still bounded by the chosen provider's in-memory workbook model. Prefer direct file export over a memory-stream export when an in-memory payload is not required.

### Excel Template Filling

> Note: Template functionality implementation depends on the chosen Excel library. Please refer to the specific implementation library's documentation.

## 🧩 Extensibility

### Custom Excel Implementation

```csharp
public class MyCustomExcel : ExcelBase<MyWorkbook, MyWorksheet>
{
    public MyCustomExcel(ExcelOptions? options = null) : base(options) { }

    // Implement the remaining provider-specific abstract members.
    protected override void WriteWorkbook(MyWorkbook workbook, Stream destination)
    {
        // Call the provider's synchronous stream-writing API here.
    }
}

// Register custom implementation
services.AddSingleton<IExcelService, MyCustomExcel>();
services.AddSingleton<IExcel<MyWorksheet>, MyCustomExcel>();
```

Providers deriving from `ExcelBase<TWorkbook, TWorksheet>` must implement `WriteWorkbook(TWorkbook, Stream)`. Write directly to the supplied stream instead of creating a `MemoryStream`, so file exports retain the direct-write behavior.
