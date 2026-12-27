using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml;
using System.Xml.Linq;
using PromoDesk.Interfaces;

namespace PromoDesk.Wpf.Reports
{
    public static class ExcelExport
    {
        private static readonly XNamespace Sheet = "http://schemas.openxmlformats.org/spreadsheetml/2006/main";
        private static readonly CultureInfo Ru = CultureInfo.GetCultureInfo("ru-RU");
        private static readonly string[] Headers =
        {
            "Менеджер", "Продавец", "Товар", "Артикул", "Заказы", "Выкупы", "Отзывы",
            "Из них 5 звёзд", "Отмены", "Возвраты", "Выплаты, шт.", "Выплачено, ₽", "Плата за посты, ₽"
        };
        private static readonly int[] Widths = { 23, 23, 32, 18, 12, 12, 12, 14, 12, 13, 14, 20, 21 };

        public static void Save(string path, DateTime day, IEnumerable<DailyRow> rows)
        {
            if (rows == null) throw new ArgumentNullException(nameof(rows));
            if (string.IsNullOrWhiteSpace(path) ||
                !string.Equals(Path.GetExtension(path), ".xlsx", StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("Выберите файл с расширением .xlsx.", nameof(path));

            var data = rows.ToList();
            if (data.Count > 1048571 || data.Any(x => x == null))
                throw new ArgumentException("Проверьте количество и состав строк отчёта.", nameof(rows));

            string destination = Path.GetFullPath(path);
            string temp = Path.Combine(Path.GetDirectoryName(destination), Path.GetRandomFileName());
            bool created = false;
            try
            {
                using (var file = new FileStream(temp, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    created = true;
                    using (var archive = new ZipArchive(file, ZipArchiveMode.Create, true))
                    {
                        Write(archive, "[Content_Types].xml", XDocument.Parse(ContentTypes));
                        Write(archive, "_rels/.rels", XDocument.Parse(PackageLinks));
                        Write(archive, "xl/workbook.xml", XDocument.Parse(Workbook));
                        Write(archive, "xl/_rels/workbook.xml.rels", XDocument.Parse(WorkbookLinks));
                        Write(archive, "xl/styles.xml", XDocument.Parse(Styles));
                        Write(archive, "xl/worksheets/sheet1.xml", CreateSheet(day, data));
                    }
                    file.Flush(true);
                }
                if (File.Exists(destination))
                    File.Replace(temp, destination, null);
                else
                    File.Move(temp, destination);
                created = false;
            }
            finally
            {
                if (created)
                {
                    try { File.Delete(temp); }
                    catch (IOException) { }
                    catch (UnauthorizedAccessException) { }
                }
            }
        }

        private static void Write(ZipArchive archive, string name, XDocument document)
        {
            var entry = archive.CreateEntry(name, CompressionLevel.Optimal);
            using (var output = entry.Open())
            using (var writer = XmlWriter.Create(output, new XmlWriterSettings { Encoding = new UTF8Encoding(false) }))
                document.Save(writer);
        }

        private static XDocument CreateSheet(DateTime day, IList<DailyRow> data)
        {
            var columns = new XElement(Sheet + "cols");
            for (int i = 0; i < Widths.Length; i++)
                columns.Add(new XElement(Sheet + "col", new XAttribute("min", i + 1),
                    new XAttribute("max", i + 1), new XAttribute("width", Widths[i]), new XAttribute("customWidth", 1)));

            var body = new XElement(Sheet + "sheetData");
            body.Add(Row(1, 34, Text("A1", "Отчёт владельца за " + day.ToString("d MMMM yyyy г.", Ru) + " (МСК)", 1)));
            body.Add(Row(2, 25, Text("A2", "Каждое событие учитывается в день его регистрации. Плата за посты относится к дате публикации и не входит в сумму выплат покупателям.", 2)));
            body.Add(Row(3, 23, Text("A3", "Кампания", 3), Text("E3", "Действия покупателей", 3), Text("K3", "Расчёты", 3)));
            var header = Row(4, 34);
            for (int i = 0; i < Headers.Length; i++)
                header.Add(Text(Address(i, 4), Headers[i], 4));
            body.Add(header);

            var totals = new decimal[9];
            int n = 5;
            foreach (DailyRow item in data)
            {
                string[] names = { item.Manager, item.Seller, item.Product, item.Sku };
                decimal[] values = { item.Orders, item.Purchased, item.Reviews, item.Positive,
                    item.Cancelled, item.Returned, item.Payouts, item.Paid, item.Fee };
                int maxLines = 1;
                for (int i = 0; i < names.Length; i++)
                    maxLines = Math.Max(maxLines, 1 + (names[i] ?? "").Length / (Widths[i] - 3));
                var row = Row(n, Math.Min(400, 10 + 16 * maxLines));
                int style = n % 2 == 1 ? 5 : 8;
                for (int i = 0; i < names.Length; i++)
                    row.Add(Text(Address(i, n), names[i], style));
                for (int i = 0; i < values.Length; i++)
                {
                    totals[i] += values[i];
                    row.Add(Number(Address(i + 4, n), values[i], style + (i < 7 ? 1 : 2)));
                }
                body.Add(row);
                n++;
            }
            var footer = Row(n, 28, Text("A" + n, "Всего за день", 11));
            for (int i = 0; i < totals.Length; i++)
                footer.Add(Number(Address(i + 4, n), totals[i], i < 7 ? 12 : 13));
            body.Add(footer);

            var merges = new XElement(Sheet + "mergeCells");
            foreach (string range in new[] { "A1:M1", "A2:M2", "A3:D3", "E3:J3", "K3:M3", "A" + n + ":D" + n })
                merges.Add(new XElement(Sheet + "mergeCell", new XAttribute("ref", range)));

            return new XDocument(new XElement(Sheet + "worksheet",
                new XElement(Sheet + "sheetPr", new XElement(Sheet + "pageSetUpPr", new XAttribute("fitToPage", 1))),
                new XElement(Sheet + "dimension", new XAttribute("ref", "A1:M" + n)),
                new XElement(Sheet + "sheetViews", new XElement(Sheet + "sheetView",
                    new XAttribute("workbookViewId", 0), new XAttribute("showGridLines", 0), new XAttribute("zoomScale", 85),
                    new XElement(Sheet + "pane", new XAttribute("ySplit", 4), new XAttribute("topLeftCell", "A5"),
                        new XAttribute("activePane", "bottomLeft"), new XAttribute("state", "frozen")))),
                columns, body, merges,
                new XElement(Sheet + "pageMargins", new XAttribute("left", 0.25), new XAttribute("right", 0.25),
                    new XAttribute("top", 0.4), new XAttribute("bottom", 0.4), new XAttribute("header", 0.2), new XAttribute("footer", 0.2)),
                new XElement(Sheet + "pageSetup", new XAttribute("paperSize", 9), new XAttribute("orientation", "landscape"),
                    new XAttribute("fitToWidth", 1), new XAttribute("fitToHeight", 0))));
        }

        private static XElement Row(int number, int height, params XElement[] cells)
        {
            return new XElement(Sheet + "row", new XAttribute("r", number), new XAttribute("ht", height),
                new XAttribute("customHeight", 1), cells);
        }

        private static string Address(int column, int row)
        {
            return ((char)('A' + column)).ToString() + row.ToString(CultureInfo.InvariantCulture);
        }

        private static XElement Text(string address, string value, int style)
        {
            string text = Regex.Replace(XmlConvert.VerifyXmlChars(value ?? ""), "_(?=[xX][0-9a-fA-F]{4}_)", "_x005F_");
            return new XElement(Sheet + "c", new XAttribute("r", address), new XAttribute("s", style),
                new XAttribute("t", "inlineStr"), new XElement(Sheet + "is",
                    new XElement(Sheet + "t", new XAttribute(XNamespace.Xml + "space", "preserve"), text)));
        }

        private static XElement Number(string address, decimal value, int style)
        {
            return new XElement(Sheet + "c", new XAttribute("r", address), new XAttribute("s", style),
                new XElement(Sheet + "v", value.ToString(CultureInfo.InvariantCulture)));
        }

        private const string ContentTypes = @"
<Types xmlns='http://schemas.openxmlformats.org/package/2006/content-types'>
  <Default Extension='rels' ContentType='application/vnd.openxmlformats-package.relationships+xml'/>
  <Default Extension='xml' ContentType='application/xml'/>
  <Override PartName='/xl/workbook.xml' ContentType='application/vnd.openxmlformats-officedocument.spreadsheetml.sheet.main+xml'/>
  <Override PartName='/xl/worksheets/sheet1.xml' ContentType='application/vnd.openxmlformats-officedocument.spreadsheetml.worksheet+xml'/>
  <Override PartName='/xl/styles.xml' ContentType='application/vnd.openxmlformats-officedocument.spreadsheetml.styles+xml'/>
</Types>";
        private const string PackageLinks = @"
<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'>
  <Relationship Id='rId1' Type='http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument' Target='xl/workbook.xml'/>
</Relationships>";
        private const string Workbook = @"
<workbook xmlns='http://schemas.openxmlformats.org/spreadsheetml/2006/main' xmlns:r='http://schemas.openxmlformats.org/officeDocument/2006/relationships'>
  <sheets><sheet name='За день' sheetId='1' r:id='rId1'/></sheets>
  <definedNames><definedName name='_xlnm.Print_Titles' localSheetId='0'>'За день'!$1:$4</definedName></definedNames>
</workbook>";
        private const string WorkbookLinks = @"
<Relationships xmlns='http://schemas.openxmlformats.org/package/2006/relationships'>
  <Relationship Id='rId1' Type='http://schemas.openxmlformats.org/officeDocument/2006/relationships/worksheet' Target='worksheets/sheet1.xml'/>
  <Relationship Id='rId2' Type='http://schemas.openxmlformats.org/officeDocument/2006/relationships/styles' Target='styles.xml'/>
</Relationships>";
        private const string Styles = @"
<styleSheet xmlns='http://schemas.openxmlformats.org/spreadsheetml/2006/main'>
  <numFmts count='1'><numFmt numFmtId='164' formatCode='#,##0.00&quot; ₽&quot;'/></numFmts>
  <fonts count='4'>
    <font><sz val='11'/><color rgb='FF173348'/><name val='Calibri'/></font>
    <font><b/><sz val='16'/><color rgb='FFFFFFFF'/><name val='Calibri'/></font>
    <font><b/><sz val='11'/><color rgb='FFFFFFFF'/><name val='Calibri'/></font>
    <font><b/><sz val='11'/><color rgb='FF094B4A'/><name val='Calibri'/></font>
  </fonts>
  <fills count='6'>
    <fill><patternFill patternType='none'/></fill>
    <fill><patternFill patternType='gray125'/></fill>
    <fill><patternFill patternType='solid'><fgColor rgb='FF173348'/></patternFill></fill>
    <fill><patternFill patternType='solid'><fgColor rgb='FF0A6764'/></patternFill></fill>
    <fill><patternFill patternType='solid'><fgColor rgb='FFF0F5F8'/></patternFill></fill>
    <fill><patternFill patternType='solid'><fgColor rgb='FFD7EEEA'/></patternFill></fill>
  </fills>
  <borders count='1'><border><left/><right/><top/><bottom/><diagonal/></border></borders>
  <cellStyleXfs count='1'><xf numFmtId='0' fontId='0' fillId='0' borderId='0'/></cellStyleXfs>
  <cellXfs count='14'>
    <xf numFmtId='0' fontId='0' fillId='0' borderId='0' xfId='0'/>
    <xf fontId='1' fillId='2' xfId='0' applyFont='1' applyFill='1' applyAlignment='1'><alignment vertical='center' horizontal='left' indent='1'/></xf>
    <xf fontId='0' fillId='4' xfId='0' applyFill='1' applyAlignment='1'><alignment vertical='center' horizontal='left' indent='1' wrapText='1'/></xf>
    <xf fontId='2' fillId='3' xfId='0' applyFont='1' applyFill='1' applyAlignment='1'><alignment vertical='center' horizontal='center'/></xf>
    <xf fontId='3' fillId='5' xfId='0' applyFont='1' applyFill='1' applyAlignment='1'><alignment vertical='center' horizontal='center' wrapText='1'/></xf>
    <xf fontId='0' fillId='0' xfId='0' applyAlignment='1'><alignment vertical='center' horizontal='left' wrapText='1'/></xf>
    <xf numFmtId='3' fontId='0' fillId='0' xfId='0' applyNumberFormat='1' applyAlignment='1'><alignment vertical='center' horizontal='right'/></xf>
    <xf numFmtId='164' fontId='0' fillId='0' xfId='0' applyNumberFormat='1' applyAlignment='1'><alignment vertical='center' horizontal='right'/></xf>
    <xf fontId='0' fillId='4' xfId='0' applyFill='1' applyAlignment='1'><alignment vertical='center' horizontal='left' wrapText='1'/></xf>
    <xf numFmtId='3' fontId='0' fillId='4' xfId='0' applyFill='1' applyNumberFormat='1' applyAlignment='1'><alignment vertical='center' horizontal='right'/></xf>
    <xf numFmtId='164' fontId='0' fillId='4' xfId='0' applyFill='1' applyNumberFormat='1' applyAlignment='1'><alignment vertical='center' horizontal='right'/></xf>
    <xf fontId='3' fillId='5' xfId='0' applyFont='1' applyFill='1' applyAlignment='1'><alignment vertical='center' horizontal='left' indent='1'/></xf>
    <xf numFmtId='3' fontId='3' fillId='5' xfId='0' applyFont='1' applyFill='1' applyNumberFormat='1' applyAlignment='1'><alignment vertical='center' horizontal='right'/></xf>
    <xf numFmtId='164' fontId='3' fillId='5' xfId='0' applyFont='1' applyFill='1' applyNumberFormat='1' applyAlignment='1'><alignment vertical='center' horizontal='right'/></xf>
  </cellXfs>
  <cellStyles count='1'><cellStyle name='Normal' xfId='0' builtinId='0'/></cellStyles>
</styleSheet>";
    }
}
