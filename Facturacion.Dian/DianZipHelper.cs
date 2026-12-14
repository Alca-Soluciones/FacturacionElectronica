using System.IO.Compression;
using System.Text;

namespace Facturacion.Dian;

public static class DianZipHelper
{
    /// <summary>
    /// Empaqueta el XML firmado en un ZIP en memoria usando la nomenclatura oficial de la DIAN.
    /// </summary>
    public static (string ZipFileName, string XmlFileName, string ContentBase64, byte[] ZipBytes) CreateInvoiceZip(
        string signedXmlContent,
        string nitEmisor,
        string consecutivoNumerico,
        DateOnly fechaEmision,
        string tipoDocumentoPrefijo = "fv") // fv = Factura, nc = Nota Crédito, nd = Nota Débito
    {
        var nitPadded = nitEmisor.Trim().PadLeft(10, '0');
        var codigoPt = "000"; // 000 = Software Propio
        var anio = fechaEmision.ToString("yy");
        var consecutivoHex = long.TryParse(consecutivoNumerico, out var num)
            ? num.ToString("x8")
            : "00000001";

        var baseName = $"{nitPadded}{codigoPt}{anio}{consecutivoHex}";
        var xmlFileName = $"{tipoDocumentoPrefijo}{baseName}.xml";
        var zipFileName = $"z{baseName}.zip";

        using var ms = new MemoryStream();
        using (var archive = new ZipArchive(ms, ZipArchiveMode.Create, leaveOpen: true))
        {
            var entry = archive.CreateEntry(xmlFileName, CompressionLevel.Optimal);
            using var entryStream = entry.Open();
            var xmlBytes = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false).GetBytes(signedXmlContent);
            entryStream.Write(xmlBytes, 0, xmlBytes.Length);
        }

        var zipBytes = ms.ToArray();
        return (zipFileName, xmlFileName, Convert.ToBase64String(zipBytes), zipBytes);
    }
}