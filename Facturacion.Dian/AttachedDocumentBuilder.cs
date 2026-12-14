using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Facturacion.Domain.Models;

namespace Facturacion.Dian;

public class AttachedDocumentBuilder
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
    private static readonly XNamespace Ns = "urn:oasis:names:specification:ubl:schema:xsd:AttachedDocument-2";
    private static readonly XNamespace Cac = "urn:oasis:names:specification:ubl:schema:xsd:CommonAggregateComponents-2";
    private static readonly XNamespace Cbc = "urn:oasis:names:specification:ubl:schema:xsd:CommonBasicComponents-2";

    public string Build(
        FacturaCanonica factura,
        string signedInvoiceXml,
        string applicationResponseXml,
        string cufe,
        string ambiente)
    {
        var nowCol = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(-5));

        var attached = new XElement(Ns + "AttachedDocument",
            new XAttribute(XNamespace.Xmlns + "cac", Cac),
            new XAttribute(XNamespace.Xmlns + "cbc", Cbc),
            new XElement(Cbc + "UBLVersionID", "UBL 2.1"),
            new XElement(Cbc + "CustomizationID", "Documentos adjuntos"),
            new XElement(Cbc + "ProfileID", "Factura Electrónica de Venta"),
            new XElement(Cbc + "ProfileExecutionID", ambiente),
            new XElement(Cbc + "ID", factura.NumeroCompleto),
            new XElement(Cbc + "IssueDate", nowCol.ToString("yyyy-MM-dd", Inv)),
            new XElement(Cbc + "IssueTime", nowCol.ToString("HH:mm:ss", Inv) + "-05:00"),
            new XElement(Cbc + "DocumentType", "Contenedor de Factura Electrónica"),
            new XElement(Cbc + "ParentDocumentID", factura.NumeroCompleto),

            // Emisor
            new XElement(Cac + "SenderParty",
                new XElement(Cac + "PartyTaxScheme",
                    new XElement(Cbc + "RegistrationName", factura.Emisor.RazonSocial),
                    new XElement(Cbc + "CompanyID",
                        new XAttribute("schemeAgencyID", "195"),
                        new XAttribute("schemeID", factura.Emisor.DigitoVerificacion),
                        new XAttribute("schemeName", factura.Emisor.TipoIdentificacion),
                        factura.Emisor.NumeroIdentificacion),
                    new XElement(Cbc + "TaxLevelCode",
                        new XAttribute("listName", factura.Emisor.TipoRegimen == "48" ? "48" : "49"),
                        string.Join(";", factura.Emisor.ObligacionesFiscales)),
                    new XElement(Cac + "TaxScheme",
                        new XElement(Cbc + "ID", factura.Emisor.CodigoTributo),
                        new XElement(Cbc + "Name", factura.Emisor.NombreTributo))
                )
            ),

            // Cliente
            new XElement(Cac + "ReceiverParty",
                new XElement(Cac + "PartyTaxScheme",
                    new XElement(Cbc + "RegistrationName", factura.Cliente.RazonSocial),
                    new XElement(Cbc + "CompanyID",
                        new XAttribute("schemeAgencyID", "195"),
                        new XAttribute("schemeName", factura.Cliente.TipoIdentificacion),
                        factura.Cliente.NumeroIdentificacion),
                    new XElement(Cbc + "TaxLevelCode",
                        new XAttribute("listName", factura.Cliente.TipoRegimen == "48" ? "48" : "49"),
                        string.Join(";", factura.Cliente.ObligacionesFiscales)),
                    new XElement(Cac + "TaxScheme",
                        new XElement(Cbc + "ID", factura.Cliente.CodigoTributo),
                        new XElement(Cbc + "Name", factura.Cliente.NombreTributo))
                )
            ),

            // Adjunto 1: Factura XML firmada (en CDATA)
            new XElement(Cac + "Attachment",
                new XElement(Cac + "ExternalReference",
                    new XElement(Cbc + "MimeCode", "text/xml"),
                    new XElement(Cbc + "EncodingCode", "UTF-8"),
                    new XElement(Cbc + "Description", new XCData(signedInvoiceXml))
                )
            ),

            // Adjunto 2: ApplicationResponse de la DIAN (en CDATA)
            new XElement(Cac + "ParentDocumentLineReference",
                new XElement(Cbc + "LineID", "1"),
                new XElement(Cac + "DocumentReference",
                    new XElement(Cbc + "ID", factura.NumeroCompleto),
                    new XElement(Cbc + "UUID", new XAttribute("schemeName", "CUFE-SHA384"), cufe),
                    new XElement(Cbc + "IssueDate", factura.FechaEmision.ToString("yyyy-MM-dd", Inv)),
                    new XElement(Cbc + "DocumentType", "ApplicationResponse"),
                    new XElement(Cac + "Attachment",
                        new XElement(Cac + "ExternalReference",
                            new XElement(Cbc + "MimeCode", "text/xml"),
                            new XElement(Cbc + "EncodingCode", "UTF-8"),
                            new XElement(Cbc + "Description", new XCData(applicationResponseXml))
                        )
                    ),
                    new XElement(Cac + "ResultOfVerification",
                        new XElement(Cbc + "ValidatorID", "Unidad Especial Dirección de Impuestos y Aduanas Nacionales"),
                        new XElement(Cbc + "ValidationResultCode", "02"),
                        new XElement(Cbc + "ValidationDate", nowCol.ToString("yyyy-MM-dd", Inv)),
                        new XElement(Cbc + "ValidationTime", nowCol.ToString("HH:mm:ss", Inv) + "-05:00")
                    )
                )
            )
        );

        var doc = new XDocument(new XDeclaration("1.0", "UTF-8", "no"), attached);
        var settings = new XmlWriterSettings
        {
            Encoding = new UTF8Encoding(false),
            Indent = true
        };

        using var ms = new MemoryStream();
        using (var writer = XmlWriter.Create(ms, settings))
        {
            doc.Save(writer);
        }

        return Encoding.UTF8.GetString(ms.ToArray());
    }
}