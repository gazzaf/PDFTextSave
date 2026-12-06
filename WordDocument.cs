using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml;

internal static class WordDocument
{
    private const string Word = "http://schemas.openxmlformats.org/wordprocessingml/2006/main";
    private const string ContentTypes = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>" +
        "<Types xmlns=\"http://schemas.openxmlformats.org/package/2006/content-types\">" +
        "<Default Extension=\"rels\" ContentType=\"application/vnd.openxmlformats-package.relationships+xml\"/>" +
        "<Override PartName=\"/word/document.xml\" ContentType=\"application/vnd.openxmlformats-officedocument.wordprocessingml.document.main+xml\"/>" +
        "</Types>";
    private const string Relationships = "<?xml version=\"1.0\" encoding=\"UTF-8\"?>" +
        "<Relationships xmlns=\"http://schemas.openxmlformats.org/package/2006/relationships\">" +
        "<Relationship Id=\"rId1\" Type=\"http://schemas.openxmlformats.org/officeDocument/2006/relationships/officeDocument\" Target=\"word/document.xml\"/>" +
        "</Relationships>";

    public static void Save(string path, IList<Page> pages, bool joinSentenceLines)
    {
        ExportFile.Write(path, ".docx", file =>
        {
            using (var archive = new ZipArchive(file, ZipArchiveMode.Create))
            {
                WritePart(archive, "[Content_Types].xml", ContentTypes);
                WritePart(archive, "_rels/.rels", Relationships);
                using (var entry = archive.CreateEntry("word/document.xml").Open())
                using (var xml = XmlWriter.Create(entry))
                {
                    xml.WriteStartDocument();
                    xml.WriteStartElement("w", "document", Word);
                    xml.WriteStartElement("w", "body", Word);
                    for (int index = 0; index < pages.Count; index++)
                    {
                        var paragraphs = pages[index].GetText(joinSentenceLines).Replace("\r\n", "\n").Replace('\r', '\n')
                            .Split(new[] { "\n\n" }, StringSplitOptions.None);
                        for (int item = 0; item < paragraphs.Length; item++)
                            WriteParagraph(xml, paragraphs[item], index > 0 && item == 0);
                    }
                    xml.WriteStartElement("w", "sectPr", Word);
                    xml.WriteStartElement("w", "pgSz", Word);
                    xml.WriteAttributeString("w", "w", Word, "11906");
                    xml.WriteAttributeString("w", "h", Word, "16838");
                    xml.WriteEndElement();
                    xml.WriteStartElement("w", "pgMar", Word);
                    foreach (var side in new[] { "top", "right", "bottom", "left" })
                        xml.WriteAttributeString("w", side, Word, "936");
                    xml.WriteAttributeString("w", "header", Word, "432");
                    xml.WriteAttributeString("w", "footer", Word, "432");
                    xml.WriteAttributeString("w", "gutter", Word, "0");
                    xml.WriteEndElement();
                    xml.WriteEndElement();
                    xml.WriteEndDocument();
                }
            }
        });
    }

    private static void WritePart(ZipArchive archive, string name, string content)
    {
        using (var writer = new StreamWriter(archive.CreateEntry(name).Open()))
            writer.Write(content);
    }

    private static void WriteParagraph(XmlWriter xml, string paragraph, bool pageBreak)
    {
        xml.WriteStartElement("w", "p", Word);
        xml.WriteStartElement("w", "pPr", Word);
        if (pageBreak) xml.WriteElementString("w", "pageBreakBefore", Word, "");
        xml.WriteStartElement("w", "spacing", Word);
        xml.WriteAttributeString("w", "after", Word, "120");
        xml.WriteAttributeString("w", "line", Word, "240");
        xml.WriteAttributeString("w", "lineRule", Word, "auto");
        xml.WriteEndElement();
        xml.WriteEndElement();
        xml.WriteStartElement("w", "r", Word);
        xml.WriteStartElement("w", "rPr", Word);
        xml.WriteStartElement("w", "sz", Word);
        xml.WriteAttributeString("w", "val", Word, "21");
        xml.WriteEndElement();
        xml.WriteEndElement();
        var lines = paragraph.Split('\n');
        for (int line = 0; line < lines.Length; line++)
        {
            if (line > 0) xml.WriteElementString("w", "br", Word, "");
            var safeText = new string(lines[line].Where(character =>
                XmlConvert.IsXmlChar(character) || char.IsSurrogate(character)).ToArray());
            xml.WriteStartElement("w", "t", Word);
            xml.WriteAttributeString("xml", "space", "http://www.w3.org/XML/1998/namespace", "preserve");
            xml.WriteString(safeText);
            xml.WriteEndElement();
        }
        xml.WriteEndElement();
        xml.WriteEndElement();
    }
}
