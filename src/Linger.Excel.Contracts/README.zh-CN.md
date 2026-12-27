# Linger Excel Framework

一个统一、高效、可扩展的Excel操作框架，支持多种Excel库实现

> 从 1.x 升级？请参阅 [2.0 迁移指南](https://github.com/Linger06/Linger/blob/v2.0.0/src/Linger/MIGRATION.zh-CN.md)。

## 🚀 特性概览

- **统一接口** - 多种底层实现，开发者无需关心具体细节
- **自动类型映射** - 无缝转换Excel与对象之间的数据
- **DataSet支持** - 导入/导出整个工作簿为DataSet，支持多工作表操作
- **依赖注入友好** - 支持.NET Core/ASP.NET Core依赖注入
- **高性能设计** - 强类型行映射、直接导出路径以及可选性能监控
- **真实执行模型** - 提供方序列化为同步执行；流导入保持支持协作式取消
- **灵活配置** - 丰富的选项配置系统
- **可扩展性** - 易于自定义和扩展
- **跨平台兼容** - 支持.NET Framework 4.7.2+、.NET Standard 2.0+、.NET 8+、.NET 9+、.NET 10+

## 📦 支持的Excel实现

| 实现库 | 包名 | 特点 |
|-------|------|-----|
| **NPOI** | `Linger.Excel.Npoi` | 无需Office，支持.xls和.xlsx |
| **ClosedXML** | `Linger.Excel.ClosedXML` | 友好易用的API，性能良好 |

## 🏗️ 架构设计

```
┌─────────────────┐
│  IExcelService  │ ◄──── 非泛型接口，提供基础Excel操作
└────────┬────────┘
         │
         │继承
         ▼
┌─────────────────────┐
│ IExcel<TWorksheet>  │ ◄──── 泛型接口，继承IExcelService并提供高级操作(带Action委托自定义)
└────────┬────────────┘
         │
         │实现
         ▼
┌─────────────────────────────┐
│AbstractExcelService<T1,T2>  │ ◄──── 抽象基类，实现共享公开 API
└────────────┬────────────────┘
             │
             │继承
             ▼
┌─────────────────────────────┐
│ExcelBase<TWorkbook,TWorksheet>│ ◄── Excel 实现基类，承载提供方无关逻辑
└────────────┬────────────────┘
             │
             │继承
             ▼
┌─────────────────────────────┐
│     具体实现类               │ ◄──── 具体Excel库实现
│ (NpoiExcel、ClosedXmlExcel) │
└─────────────────────────────┘
```

**设计亮点:**
- **接口继承**: `IExcel<TWorksheet>` 继承自 `IExcelService`,自动拥有所有基础方法
- **方法重载**: Export 方法通过增加 `Action<TWorksheet>` 参数实现高级自定义,不影响基础方法使用
- **层次清晰**: 基础操作(IExcelService) → 高级操作(IExcel) → 具体实现

## 🚀 快速入门

### 1. 安装包

```bash
# 安装核心接口包
dotnet add package Linger.Excel.Contracts

# 安装你选择的实现
dotnet add package Linger.Excel.Npoi
# 或者
dotnet add package Linger.Excel.ClosedXML
```

### 2. 注册服务

```csharp
// 在 Startup.cs 或 Program.cs 中注册实现
// NPOI 实现
services.AddSingleton<IExcelService>(_ => new NpoiExcel(new ExcelOptions
{
    AutoFitColumns = true,
    StyleOptions = new ExcelStyleOptions
    {
        DataStyle = new DataStyle { DateFormat = "yyyy-MM-dd" }
    }
}));

// 或者使用 ClosedXML 实现
services.AddSingleton<IExcelService>(_ => new ClosedXmlExcel(new ExcelOptions
{
    AutoFitColumns = true
}));
```

### 3. 在服务中使用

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
        return _excelService.CollectionToExcel(users, filePath, "用户列表");
    }
    
}
```

### 4. AOT 友好导入

当你希望在对象物化阶段避免反射时，可以使用接收 `ExcelRow` 的导入重载：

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

这些重载会直接读取并映射工作表行，不会创建中间 `DataTable`。列名访问不区分大小写，空单元格会作为 `null` 返回。

### 导入返回值与异常语义

- 自动映射对象时，空单元格保留属性初始值，未匹配的列仍忽略。已匹配的非空值若无法转换，将抛出 `InvalidCastException`，指出工作表、单元格和目标属性；需要容错时可使用自定义 `ExcelRow` 映射。
- `DataTable` 和 `DataSet` 导出跳过 `Deleted` 行，其余行按源表顺序连续写入；不会修改源表，回调仍收到原数据。
- 读取数值时，超出 `Int64` 范围的整值 `double` 保留为 `double`。迁移注意：导出时会被 `double` 舍入的整数（如 `9007199254740993`）现在写为十进制**文本**。依赖数值列的调用方需要显式处理这种单元格。提供方能无损写出的值（如 `9007199254741000`）仍为数值。对于 `double` 可精确表示、但 ClosedXML 以 15 位有效数字写出时会舍入的值（如 `9007199254740994`），ClosedXML 写文本，NPOI 仍写数值。大于 `Int64.MaxValue` 的 `UInt64` 仍抛出 `OverflowException`。
- 基于文件的导入在路径为空或文件不存在时返回 `null`。
- 文件存在后，访问权限、I/O、工作簿格式和提供方解析错误不会转换为 `null`，而是继续向调用方传播。
- 内置提供方会在内部缓冲可读但不可寻址的输入流。调用方必须在导入完成前保持输入流处于打开状态。

例如，HTTP 响应流通常不可寻址。应在整个导入过程完成前保持响应和流处于打开状态：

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

### 流取消

所有流导入方法都接受可选的 `CancellationToken`。取消采用协作式检查：在导入开始前、非可寻址流的缓冲读取期间以及转换循环中观察令牌。NPOI 和 ClosedXML 会同步解析工作簿，因此在其内部 CPU 解析阶段收到的取消请求，需要等到该阶段完成并到达下一个检查点后才会抛出 `OperationCanceledException`。

### 5. AOT 友好导出

当你希望在集合导出和模板生成阶段避免反射时，可以使用显式列定义：

```csharp
using Linger.Excel.Contracts;

var columns = new[]
{
    new ExcelExportColumn<User>("用户编号", user => user.Id, typeof(int)),
    new ExcelExportColumn<User>("姓名", user => user.Name, typeof(string)),
    new ExcelExportColumn<User>("部门", user => user.Department, typeof(string))
};

string exportPath = excelService.CollectionToExcel(users, columns, filePath, "Users");

using var template = excelService.CreateExcelTemplate(columns, "Users");
```

这些重载会直接调用列选择器并写入工作表，不使用属性反射，也不会创建中间 `DataTable`。输入不是列表时只会物化对象引用，以便提供准确的行数和工作表格式范围。

### 6. 数字与日期格式

导出时默认按单元格数据类型分配显示格式，调用方可以全局或按列覆盖：

| 类型 | 默认格式 | 说明 |
| --- | --- | --- |
| 整数 | `0` | 不添加千分位，避免编码、序号被改写显示 |
| 小数 / 浮点 | `General` | Excel 常规格式：整数不显示末尾小数点，小数保留有效精度且不显示浮点噪声 |
| 日期 | `yyyy-MM-dd HH:mm:ss` | `DateTime` 与 `DateOnly` 均按日期写入 |
| 文本 / 布尔 | 无 | 按原值写入 |

格式优先级为“列级格式 → 类型默认格式”。列级格式为 `"@"` 时不按数字写入，而是转为文本单元格，适合订单号、手机号等编码列。

```csharp
// 全局调整类型默认格式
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

// 反射导出：通过列特性覆盖格式
public class Order
{
    [ExcelColumn(ColumnName = "订单号", Index = 0, Format = "@")]
    public long OrderNo { get; set; }

    [ExcelColumn(ColumnName = "金额", Index = 1, Format = "¥#,##0.00")]
    public decimal Amount { get; set; }

    [ExcelColumn(ColumnName = "下单日期", Index = 2, Format = "yyyy-MM-dd")]
    public DateTime OrderedAt { get; set; }
}

// 显式列导出：通过 NumberFormat 覆盖格式
var columns = new[]
{
    new ExcelExportColumn<Order>("金额", order => order.Amount, typeof(decimal))
    {
        NumberFormat = "¥#,##0.00"
    }
};
```

`DataTable` 导出没有列元数据，使用类型默认格式；需要按列调整时使用 `IExcel<TWorksheet>` 的 `styleAction` 回调设置对应列样式。

## 📝 核心接口

### IExcelService - 基础接口

提供所有基础的 Excel 导入/导出功能:

```csharp
public interface IExcelService
{
    #region 导入功能
    
    // 导入单个工作表为 DataTable
    DataTable? ExcelToDataTable(string filePath, string? sheetName = null, int headerRowIndex = 0, bool addEmptyRow = false);
    DataTable? StreamToDataTable(Stream stream, string? sheetName = null, int headerRowIndex = 0, bool addEmptyRow = false, CancellationToken cancellationToken = default);
    
    // 导入单个工作表为对象列表
    List<T>? ExcelToList<T>(string filePath, string? sheetName = null, int headerRowIndex = 0, bool addEmptyRow = false) where T : class, new();
    List<T>? ExcelToList<T>(string filePath, Func<ExcelRow, T> map, string? sheetName = null, int headerRowIndex = 0, bool addEmptyRow = false);
    List<T>? StreamToList<T>(Stream stream, string? sheetName = null, int headerRowIndex = 0, bool addEmptyRow = false, CancellationToken cancellationToken = default) where T : class, new();
    List<T>? StreamToList<T>(Stream stream, Func<ExcelRow, T> map, string? sheetName = null, int headerRowIndex = 0, bool addEmptyRow = false, CancellationToken cancellationToken = default);
    
    // 将选定工作表导入为 DataSet
    DataSet? ExcelToDataSet(string filePath, IEnumerable<string>? sheetNames = null, int headerRowIndex = 0, bool addEmptyRow = false);
    DataSet? ExcelToDataSet(string filePath, Func<string, int?> headerRowIndexSelector, IEnumerable<string>? sheetNames = null, bool addEmptyRow = false);
    DataSet? StreamToDataSet(Stream stream, IEnumerable<string>? sheetNames = null, int headerRowIndex = 0, bool addEmptyRow = false, CancellationToken cancellationToken = default);
    DataSet? StreamToDataSet(Stream stream, Func<string, int?> headerRowIndexSelector, IEnumerable<string>? sheetNames = null, bool addEmptyRow = false, CancellationToken cancellationToken = default);
    
    #endregion

    #region 导出功能
    
    // 导出为 Excel 文件
    string DataTableToExcel(DataTable dataTable, string fullFileName, string sheetsName = "Sheet1", string title = "");
    string DataSetToExcel(DataSet dataSet, string fullFileName, string defaultSheetName = "Sheet");
    string CollectionToExcel<T>(List<T> list, string fullFileName, string sheetsName = "Sheet1", string title = "") where T : class;
    string CollectionToExcel<T>(IEnumerable<T> items, IEnumerable<ExcelExportColumn<T>> columns, string fullFileName, string sheetsName = "Sheet1", string title = "");
    
    // 导出为内存流
    MemoryStream CollectionToMemoryStream<T>(List<T> list, string sheetsName = "Sheet1", string title = "") where T : class;
    MemoryStream CollectionToMemoryStream<T>(IEnumerable<T> items, IEnumerable<ExcelExportColumn<T>> columns, string sheetsName = "Sheet1", string title = "");
    MemoryStream DataTableToMemoryStream(DataTable dataTable, string sheetsName = "Sheet1", string title = "");
    
    // 创建模板
    MemoryStream CreateExcelTemplate<T>() where T : class, new();
    
    #endregion
}
```

### IExcel<TWorksheet> - 高级接口

继承自 `IExcelService`,在其基础上提供带 `Action<TWorksheet>` 委托的高级自定义功能:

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

**接口使用建议:**
- **基础场景**: 使用 `IExcelService` 即可满足大部分导入导出需求
- **高级定制**: 需要自定义单元格样式、合并单元格等操作时,使用 `IExcel<TWorksheet>`
- **依赖注入**: 两个接口都可注入,`IExcel<TWorksheet>` 实例可向上转型为 `IExcelService`

**导出内存行为：**
- `DataTableToExcel`、`DataSetToExcel` 和 `CollectionToExcel` 会将完成的工作簿直接写入 `FileStream`，不再产生原先那份完整的额外 `MemoryStream` 副本。
- `DataTableToMemoryStream` 和 `CollectionToMemoryStream` 会有意将完整生成文件保留在内存中，仅应在调用方确实需要内存载荷时使用。
- ClosedXML 和 NPOI 仍会在内存中构建工作簿对象模型并同步序列化。直接写入文件仅消除了额外输出缓冲，并不意味着工作簿生成已变为流式。
- 文件导出先写入目标目录的临时文件，关闭后再原子发布。序列化失败不会截断已有文件，也不会发布不完整的新文件。目标目录需要创建和重命名文件的权限。

## 🎨 高级功能

### 导入整个工作簿为DataSet

`ExcelToDataSet` 允许您将整个 Excel 工作簿或指定的工作表导入为 `DataSet`,每个工作表对应一个 `DataTable`:

```csharp
// 1. 导入所有工作表,统一使用第0行作为表头
DataSet? allSheets = excelService.ExcelToDataSet("workbook.xlsx", headerRowIndex: 0);

// 2. 只导入指定的工作表
var selectedSheets = new[] { "用户数据", "订单数据", "产品数据" };
DataSet? specificSheets = excelService.ExcelToDataSet("workbook.xlsx", selectedSheets, headerRowIndex: 0);

// 3. 为每个工作表指定不同的表头行
DataSet? flexibleHeaders = excelService.ExcelToDataSet("workbook.xlsx", sheetName =>
{
    return sheetName switch
    {
        "用户数据" => 0,      // 第1行是表头
        "财务报表" => 2,      // 第3行是表头(跳过前2行)
        "原始数据" => null,   // 没有表头,将所有行作为数据行
        _ => 0               // 默认第1行是表头
    };
});

// 4. 导入指定工作表
DataSet? result = excelService.ExcelToDataSet(
    "large-workbook.xlsx",
    ["用户数据", "订单数据"],
    headerRowIndex: 0);

// 访问导入的数据
if (result is not null)
{
    foreach (DataTable table in result.Tables)
    {
        Console.WriteLine($"工作表: {table.TableName}, 行数: {table.Rows.Count}, 列数: {table.Columns.Count}");
    }
}
```

**参数说明:**
- `headerRowIndex`: 表头行索引(0-based)。所有工作表使用相同的表头行
- `sheetNames`: 要导入的工作表名称列表。传入 `null` 或空集合将导入所有工作表
- `headerRowIndexSelector`: 按工作表名称返回表头行索引；返回 `null` 时使用索引 0
- `addEmptyRow`: 是否包含空行。默认 `false`

### 导出DataSet为多工作表Excel

```csharp
DataSet dataSet = new DataSet();
dataSet.Tables.Add(CreateUserTable());
dataSet.Tables.Add(CreateOrderTable());
dataSet.Tables.Add(CreateProductTable());

// 导出DataSet,每个DataTable成为一个工作表
string filePath = excelService.DataSetToExcel(dataSet, "multi-sheet-workbook.xlsx");
```

#### 按工作表定制导出行为

当不同工作表需要不同处理时，使用带上下文的 `DataSetToExcel` 重载。回调可取得提供方工作表对象、源 `DataTable`、从零开始的表索引和最终工作表名称：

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
        // 对第三个 DataTable 对应的工作表应用提供方特定行为。
    }
});
```

回调按源 `DataTable` 顺序执行一次，默认格式化完成后调用，零列空表也会执行。回调抛出的异常会中止导出并向调用方传播。

### 高级导出 - 自定义单元格操作

使用 `IExcel<TWorksheet>` 接口的高级重载方法,可以在导出时自定义单元格操作:

```csharp
// 注入 IExcel<TWorksheet> 而不是 IExcelService
public class AdvancedExcelService
{
    private readonly IExcel<ISheet> _npoiExcel; // NPOI 的工作表类型是 ISheet

    public AdvancedExcelService(IExcel<ISheet> npoiExcel)
    {
        _npoiExcel = npoiExcel;
    }

    public string ExportWithCustomStyle(List<User> users, string filePath)
    {
        return _npoiExcel.CollectionToExcel(
            users,
            filePath,
            // 自定义单元格操作
            action: (sheet, properties) =>
            {
                // 访问原生 ISheet 对象,进行高级操作
                var row = sheet.GetRow(0);
                row.Height = 500; // 设置表头行高
                
                // 合并单元格
                sheet.AddMergedRegion(new CellRangeAddress(0, 0, 0, properties.Length - 1));
            },
            sheetsName: "用户列表",
            title: "用户数据报表",
            // 自定义样式操作
            styleAction: (sheet) =>
            {
                // 设置列宽
                sheet.SetColumnWidth(0, 3000);
                sheet.SetColumnWidth(1, 5000);
                
                // 冻结窗格
                sheet.CreateFreezePane(0, 2);
            }
        );
    }
}
```

### 自定义Excel列映射

使用 `ExcelColumnAttribute` 控制对象属性到 Excel 列的映射：

```csharp
public class User
{
    [ExcelColumn(ColumnName = "用户ID", Index = 0)]
    public int Id { get; set; }

    [ExcelColumn(ColumnName = "用户名", Index = 1)]
    public string Username { get; set; }

    [ExcelColumn(ColumnName = "注册日期", Index = 2, Format = "yyyy年MM月dd日")]
    public DateTime RegistrationDate { get; set; }

    [ExcelColumn(ColumnName = "推荐码", Index = 3, Format = "@")]
    public long ReferralCode { get; set; }
}
```

- 存在标注了特性的属性时，仅导出这些属性，并按 `Index` 排序；没有任何特性标注时按属性声明顺序导出全部可读属性。
- `ColumnName` 省略时使用属性名。
- `Format` 为列级数字/日期格式；省略时使用类型默认格式，`"@"` 表示按文本写入。

### Excel样式自定义

```csharp
// 使用 IExcel<TWorksheet> 的高级重载进行样式自定义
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
            sheetsName: "用户数据",
            title: "用户信息表",
            styleAction: (sheet) =>
            {
                // 创建样式
                var workbook = sheet.Workbook;
                var headerStyle = workbook.CreateCellStyle();
                var headerFont = workbook.CreateFont();
                
                // 表头样式
                headerFont.IsBold = true;
                headerFont.FontHeightInPoints = 12;
                headerFont.Color = IndexedColors.White.Index;
                headerStyle.SetFont(headerFont);
                headerStyle.FillForegroundColor = IndexedColors.Blue.Index;
                headerStyle.FillPattern = FillPattern.SolidForeground;
                
                // 应用到表头行
                var headerRow = sheet.GetRow(1); // 第2行是数据表头
                for (int i = 0; i < headerRow.LastCellNum; i++)
                {
                    headerRow.GetCell(i)?.SetCellStyle(headerStyle);
                }
                
                // 自动调整列宽
                for (int i = 0; i < headerRow.LastCellNum; i++)
                {
                    sheet.AutoSizeColumn(i);
                }
            }
        );
    }
}
```

`TitleStyle` 和 `HeaderStyle` 的背景色与字体颜色支持 `RRGGBB` 或 `#RRGGBB`。无效颜色会在导出前抛出 `ArgumentException`；内置提供方会一致地应用配置的标题和表头颜色。

### 大数据处理

```csharp
// 直接导出文件可避免额外的一整份输出缓冲。
var largeDataList = GetLargeDataSet(); // 假设有10万条数据

string filePath = excelService.CollectionToExcel(
    largeDataList, 
    "huge_data.xlsx", 
    "数据导出"
);

Console.WriteLine($"导出完成: {filePath}");
```

大数据导出仍受所选提供方的内存工作簿模型限制；如果不需要内存中的文件载荷，应优先直接导出到文件。

### Excel模板填充

> 注意: 模板功能的具体实现取决于所选的 Excel 库实现。请参考具体实现库的文档。

### 扩展性

### 自定义Excel实现

```csharp
public class MyCustomExcel : ExcelBase<MyWorkbook, MyWorksheet>
{
    public MyCustomExcel(ExcelOptions? options = null) : base(options) { }

    // 实现其余提供方特定抽象成员。
    protected override void WriteWorkbook(MyWorkbook workbook, Stream destination)
    {
        // 在此调用提供方的同步流写入 API。
    }
}

// 注册自定义实现
services.AddSingleton<IExcelService, MyCustomExcel>();
services.AddSingleton<IExcel<MyWorksheet>, MyCustomExcel>();
```

继承 `ExcelBase<TWorkbook, TWorksheet>` 的提供方必须实现 `WriteWorkbook(TWorkbook, Stream)`。请直接写入传入的流，而不要创建 `MemoryStream`，以保留文件导出的直写行为。
