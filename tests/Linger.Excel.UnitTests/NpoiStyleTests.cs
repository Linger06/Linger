using System.Data;
using Linger.Excel.Contracts;
using Linger.Excel.Npoi;
using Moq;
using NPOI.SS.UserModel;
using NPOI.XSSF.UserModel;
using SixLabors.Fonts;
using Xunit;

namespace Linger.Excel.Tests;

public class NpoiStyleTests : ExcelServiceTestBase, IDisposable
{
    public NpoiStyleTests()
    {
        CleanupTestDir();
    }

    public void Dispose()
    {
        CleanupTestDir();
        GC.SuppressFinalize(this);
    }

    protected override IExcelService GetExcelService()
    {
        return new NpoiExcel(Options);
    }

    private sealed class FormattingExcel : NpoiExcel
    {
        internal void Format(ISheet sheet, int columns = 1)
        {
            ApplyWorksheetFormatting(sheet, 1, columns);
        }
    }

    [Fact]
    public void ApplyWorksheetFormatting_MissingFontTable_UsesMinimumWidth()
    {
        var sheet = new Mock<ISheet>();
        sheet.Setup(s => s.AutoSizeColumn(0)).Throws(new MissingFontTableException("Missing table", "loca"));

        new FormattingExcel().Format(sheet.Object, 2);

        sheet.Verify(s => s.SetColumnWidth(0, 12 * 256), Times.Once);
        sheet.Verify(s => s.AutoSizeColumn(1), Times.Once);
    }

    [Fact]
    public void ApplyWorksheetFormatting_MissingFontTable_PreservesWiderColumn()
    {
        var sheet = new Mock<ISheet>();
        sheet.Setup(s => s.AutoSizeColumn(0)).Throws(new MissingFontTableException("Missing table", "loca"));
        sheet.Setup(s => s.GetColumnWidth(0)).Returns(24 * 256);

        new FormattingExcel().Format(sheet.Object);

        sheet.Verify(s => s.SetColumnWidth(0, It.IsAny<double>()), Times.Never);
    }

    [Fact]
    public void ApplyWorksheetFormatting_UnrelatedError_Propagates()
    {
        var sheet = new Mock<ISheet>();
        sheet.Setup(s => s.AutoSizeColumn(0)).Throws(new IOException());

        Assert.Throws<IOException>(() => new FormattingExcel().Format(sheet.Object));
    }

    [Fact]
    public void DataTableToMemoryStream_AppliesConfiguredRgbTitleAndHeaderColors()
    {
        var options = new ExcelOptions
        {
            StyleOptions = new ExcelStyleOptions
            {
                TitleStyle = new TitleStyle
                {
                    BackgroundColor = "#4472C4",
                    FontColor = "#F2F2F2"
                },
                HeaderStyle = new HeaderStyle
                {
                    BackgroundColor = "#70AD47",
                    FontColor = "#FFFFFF"
                }
            }
        };
        var dataTable = new DataTable();
        dataTable.Columns.Add("Value", typeof(string));
        dataTable.Rows.Add("Data");
        var service = new NpoiExcel(options);

        using var stream = service.DataTableToMemoryStream(dataTable, title: "Report");
        using var workbook = new XSSFWorkbook(stream);
        var worksheet = workbook.GetSheetAt(0);

        AssertCellColors(workbook, worksheet.GetRow(0).GetCell(0), [0x44, 0x72, 0xC4], [0xF2, 0xF2, 0xF2]);
        AssertCellColors(workbook, worksheet.GetRow(1).GetCell(0), [0x70, 0xAD, 0x47], [0xFF, 0xFF, 0xFF]);
    }

    private static void AssertCellColors(XSSFWorkbook workbook, ICell cell, byte[] expectedFillColor, byte[] expectedFontColor)
    {
        var style = Assert.IsType<XSSFCellStyle>(cell.CellStyle);
        var fillColor = Assert.IsType<XSSFColor>(style.FillForegroundXSSFColor);
        var font = Assert.IsType<XSSFFont>(workbook.GetFontAt(style.FontIndex));
        var fontColor = Assert.IsType<XSSFColor>(font.GetXSSFColor());

        Assert.Equal(CreateArgbHex(expectedFillColor), fillColor.ARGBHex);
        Assert.Equal(CreateArgbHex(expectedFontColor), fontColor.ARGBHex);
    }

    private static string CreateArgbHex(byte[] rgb)
    {
        return $"FF{rgb[0]:X2}{rgb[1]:X2}{rgb[2]:X2}";
    }
}
