using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Xml.Linq;
using Multility.Core.Images;
using PdfSharp.Pdf;
using PdfSharp.Pdf.IO;

namespace Multility.Core.Security;

/// <summary>Remove autor, câmera, GPS, datas e programas de imagens, PDFs e documentos do Office.</summary>
public static class MetadataStripper
{
    public static readonly string[] OfficeExtensions = [".docx", ".xlsx", ".pptx", ".docm", ".xlsm", ".pptm"];

    public static bool IsOffice(string path) => OfficeExtensions.Contains(Path.GetExtension(path), StringComparer.OrdinalIgnoreCase);

    public static void Strip(string input, string output)
    {
        var kind = FileKinds.Detect(input);
        if (kind == FileKind.Image) ImageOps.StripMetadata(input, output);
        else if (kind == FileKind.Pdf) StripPdf(input, output);
        else if (IsOffice(input)) StripOffice(input, output);
        else throw new ConversionException("Este tipo de arquivo não é suportado. Use imagens, PDF ou Word/Excel/PowerPoint.");
    }

    private static void StripPdf(string input, string output)
    {
        Pdf.PdfFonts.EnsureConfigured();
        PdfDocument doc;
        try { doc = PdfReader.Open(input, PdfDocumentOpenMode.Modify); }
        catch (PdfReaderException ex) when (ex.Message.Contains("password", StringComparison.OrdinalIgnoreCase))
        {
            throw new ConversionException("Este PDF tem senha. Desbloqueie antes de remover os metadados.");
        }

        using (doc)
        {
            foreach (var key in doc.Info.Elements.Keys.ToList()) doc.Info.Elements.Remove(key);
            doc.Internals.Catalog.Elements.Remove("/Metadata");
            doc.Internals.Catalog.Elements.Remove("/PieceInfo");
            foreach (var page in doc.Pages)
            {
                page.Elements.Remove("/Metadata");
                page.Elements.Remove("/PieceInfo");
            }
            var temp = output + ".tmp";
            try
            {
                doc.Save(temp);
                File.Move(temp, output, overwrite: true);
            }
            finally
            {
                TryDelete(temp);
            }
        }
    }

    private static void TryDelete(string path)
    {
        try { if (File.Exists(path)) File.Delete(path); }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    private static readonly XNamespace Cp = "http://schemas.openxmlformats.org/package/2006/metadata/core-properties";
    private static readonly XNamespace Dc = "http://purl.org/dc/elements/1.1/";
    private static readonly XNamespace DcTerms = "http://purl.org/dc/terms/";
    private static readonly XNamespace Ep = "http://schemas.openxmlformats.org/officeDocument/2006/extended-properties";

    private static readonly XNamespace Rel = "http://schemas.openxmlformats.org/package/2006/relationships";
    private static readonly XNamespace Ct = "http://schemas.openxmlformats.org/package/2006/content-types";

    private static void StripOffice(string input, string output)
    {
        // Office com senha não é ZIP: é um contêiner OLE criptografado (começa com D0 CF 11 E0).
        if (StartsWithOle(input))
            throw new ConversionException("Este documento está protegido por senha (ou é do formato antigo). Tire a senha no Office e tente de novo.");

        var temp = output + ".tmp";
        try
        {
            File.Copy(input, temp, overwrite: true);
            File.SetAttributes(temp, FileAttributes.Normal); // cópia de um original somente leitura também viria somente leitura
            using (var zip = ZipFile.Open(temp, ZipArchiveMode.Update))
            {
                Rewrite(zip, "docProps/core.xml", doc =>
                {
                    var root = doc.Root!;
                    foreach (var name in new[] { Dc + "creator", Cp + "lastModifiedBy", Dc + "title", Dc + "subject", Dc + "description",
                                 Cp + "keywords", Cp + "category", Cp + "contentStatus", Cp + "lastPrinted", Cp + "revision",
                                 Cp + "version", DcTerms + "created", DcTerms + "modified", Dc + "identifier" })
                        root.Element(name)?.Remove();
                });
                Rewrite(zip, "docProps/app.xml", doc =>
                {
                    var root = doc.Root!;
                    foreach (var name in new[] { "Company", "Manager", "Template", "HyperlinkBase", "TotalTime", "Application", "AppVersion" })
                        root.Element(Ep + name)?.Remove();
                });
                // Propriedades personalizadas (às vezes com nomes de pessoas ou caminhos de rede). Tira também a referência a
                // elas, senão o Word/Excel acusa "conteúdo ilegível" ao abrir.
                if (zip.GetEntry("docProps/custom.xml") is { } custom)
                {
                    custom.Delete();
                    Rewrite(zip, "_rels/.rels", doc =>
                        doc.Root!.Elements(Rel + "Relationship")
                            .Where(r => ((string?)r.Attribute("Target"))?.TrimStart('/').Equals("docProps/custom.xml", StringComparison.OrdinalIgnoreCase) == true)
                            .Remove());
                    Rewrite(zip, "[Content_Types].xml", doc =>
                        doc.Root!.Elements(Ct + "Override")
                            .Where(o => string.Equals((string?)o.Attribute("PartName"), "/docProps/custom.xml", StringComparison.OrdinalIgnoreCase))
                            .Remove());
                }
            }
            File.Move(temp, output, overwrite: true);
        }
        catch (Exception ex) when (ex is InvalidDataException or System.Xml.XmlException)
        {
            throw new ConversionException("O arquivo do Office está corrompido (ou não é um documento do Office de verdade).");
        }
        finally
        {
            TryDelete(temp);
        }
    }

    private static bool StartsWithOle(string path)
    {
        Span<byte> head = stackalloc byte[4];
        using var f = File.OpenRead(path);
        return f.Read(head) == 4 && head[0] == 0xD0 && head[1] == 0xCF && head[2] == 0x11 && head[3] == 0xE0;
    }

    private static void Rewrite(ZipArchive zip, string entryName, Action<XDocument> edit)
    {
        var entry = zip.GetEntry(entryName);
        if (entry is null) return;
        XDocument doc;
        using (var s = entry.Open()) doc = XDocument.Load(s);
        edit(doc);
        entry.Delete();
        var fresh = zip.CreateEntry(entryName, CompressionLevel.Optimal);
        using var w = fresh.Open();
        doc.Save(w);
    }
}
