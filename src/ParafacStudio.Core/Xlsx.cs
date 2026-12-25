using System.Globalization;
using System.IO.Compression;
using System.Security;
using System.Text;

namespace ParafacStudio.Core;

/// <summary>Writes plain Excel workbooks without any outside library. Cells that look like numbers are stored as numbers.</summary>
public static class Xlsx
{
    public static void Write(string file, List<(string Name, List<string[]> Rows)> sheets)
    {
        if (File.Exists(file)) File.Delete(file); using var zip = ZipFile.Open(file, ZipArchiveMode.Create);
        void Put(string name, string xml) { using var w = new StreamWriter(zip.CreateEntry(name).Open(), new UTF8Encoding(false)); w.Write("<?xml version=\"1.0\" encoding=\"UTF-8\" standalone=\"yes\"?>" + xml); }
        const string main = "http://schemas.openxmlformats.org/spreadsheetml/2006/main", rel = "http://schemas.openxmlformats.org/officeDocument/2006/relationships", pack = "http://schemas.openxmlformats.org/package/2006/relationships", type = "application/vnd.openxmlformats-officedocument.spreadsheetml.";
        Put("[Content_Types].xml", $"<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\"><Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/><Default Extension=\"xml\" ContentType=\"application/xml\"/><Override PartName=\"/xl/workbook.xml\" ContentType=\"{type}sheet.main+xml\"/><Override PartName=\"/xl/styles.xml\" ContentType=\"{type}styles+xml\"/>{string.Concat(sheets.Select((_, i) => $"<Override PartName=\"/xl/worksheets/sheet{i + 1}.xml\" ContentType=\"{type}worksheet+xml\"/>"))}</Types>");
        Put("_rels/.rels", $"<Relationships xmlns=\"{pack}\"><Relationship Id=\"rId1\" Type=\"{rel}/officeDocument\" Target=\"xl/workbook.xml\"/></Relationships>");
        Put("xl/workbook.xml", $"<workbook xmlns=\"{main}\" xmlns:r=\"{rel}\"><sheets>{string.Concat(sheets.Select((s, i) => $"<sheet name=\"{SecurityElement.Escape(s.Name.Length > 31 ? s.Name[..31] : s.Name)}\" sheetId=\"{i + 1}\" r:id=\"rId{i + 1}\"/>"))}</sheets></workbook>");
        Put("xl/_rels/workbook.xml.rels", $"<Relationships xmlns=\"{pack}\">{string.Concat(sheets.Select((_, i) => $"<Relationship Id=\"rId{i + 1}\" Type=\"{rel}/worksheet\" Target=\"worksheets/sheet{i + 1}.xml\"/>"))}<Relationship Id=\"rId{sheets.Count + 1}\" Type=\"{rel}/styles\" Target=\"styles.xml\"/></Relationships>");
        Put("xl/styles.xml", $"<styleSheet xmlns=\"{main}\"><fonts count=\"2\"><font><sz val=\"11\"/><name val=\"Calibri\"/></font><font><b/><sz val=\"11\"/><name val=\"Calibri\"/></font></fonts><fills count=\"2\"><fill><patternFill patternType=\"none\"/></fill><fill><patternFill patternType=\"gray125\"/></fill></fills><borders count=\"1\"><border><left/><right/><top/><bottom/><diagonal/></border></borders><cellStyleXfs count=\"1\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\"/></cellStyleXfs><cellXfs count=\"2\"><xf numFmtId=\"0\" fontId=\"0\" fillId=\"0\" borderId=\"0\" xfId=\"0\"/><xf numFmtId=\"0\" fontId=\"1\" fillId=\"0\" borderId=\"0\" xfId=\"0\" applyFont=\"1\"/></cellXfs><cellStyles count=\"1\"><cellStyle name=\"Normal\" xfId=\"0\" builtinId=\"0\"/></cellStyles></styleSheet>");
        for (int i = 0; i < sheets.Count; i++)
        {
            var b = new StringBuilder($"<worksheet xmlns=\"{main}\"><sheetViews><sheetView workbookViewId=\"0\"><pane ySplit=\"1\" topLeftCell=\"A2\" activePane=\"bottomLeft\" state=\"frozen\"/></sheetView></sheetViews><sheetFormatPr defaultRowHeight=\"15\"/><cols><col min=\"1\" max=\"1\" width=\"24\" customWidth=\"1\"/><col min=\"2\" max=\"60\" width=\"14\" customWidth=\"1\"/></cols><sheetData>");
            var rows = sheets[i].Rows;
            for (int r = 0; r < rows.Count; r++)
            {
                b.Append("<row>");
                foreach (var (at, c) in rows[r].Index())
                    if (c == "") b.Append("<c/>");
                    else if (r > 0 && double.TryParse(c, NumberStyles.Float, CultureInfo.InvariantCulture, out double v) && double.IsFinite(v) && (at > 0 || v.ToString("R", CultureInfo.InvariantCulture) == c)) b.Append("<c><v>").Append(v.ToString("R", CultureInfo.InvariantCulture)).Append("</v></c>");
                    else b.Append(r == 0 ? "<c s=\"1\" t=\"inlineStr\"><is><t>" : "<c t=\"inlineStr\"><is><t>").Append(SecurityElement.Escape(string.Concat(c.Where(q => q >= ' ')))).Append("</t></is></c>");
                b.Append("</row>");
            }
            Put($"xl/worksheets/sheet{i + 1}.xml", b.Append("</sheetData></worksheet>").ToString());
        }
    }
}
