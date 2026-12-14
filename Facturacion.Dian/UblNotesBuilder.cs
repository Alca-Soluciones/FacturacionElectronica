using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Facturacion.Domain.Models;

namespace Facturacion.Dian;

public class UblNotesBuilder
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    private static readonly XNamespace NsCredit = "urn:oasis:names:specification:ubl:schema:xsd:CreditNote-2";
    private static readonly XNamespace NsDebit = "urn:oasis:names:specification:ubl:schema:xsd:DebitNote-2";
    private static readonly XNamespace Cac = "urn:oasis:names:specification:ubl:schema:xsd:CommonAggregateComponents-2";
    private static readonly XNamespace Cbc = "urn:oasis:names:specification:ubl:schema:xsd:CommonBasicComponents-2";
    private static readonly XNamespace Ext = "urn:oasis:names:specification:ubl:schema:xsd:CommonExtensionComponents-2";
    private static readonly XNamespace Sts = "dian:gov:co:facturaelectronica:Structures-2-1";
    private static readonly XNamespace Xsi = "http://www.w3.org/2001/XMLSchema-instance";

    public (string XmlContent, string Cude, string QrUrl) BuildCreditNote(
        FacturaCanonica nota,
        NotaReferencia referencia,
        DianConfig config)
    {
        return BuildNote(nota, referencia, config, isCreditNote: true);
    }

    public (string XmlContent, string Cude, string QrUrl) BuildDebitNote(
        FacturaCanonica nota,
        NotaReferencia referencia,
        DianConfig config)
    {
        return BuildNote(nota, referencia, config, isCreditNote: false);
    }

    private static (string XmlContent, string Cude, string QrUrl) BuildNote(
        FacturaCanonica nota,
        NotaReferencia referencia,
        DianConfig config,
        bool isCreditNote)
    {
        var cude = DianCryptoHelper.CalcularCude(nota, config);
        var securityCode = DianCryptoHelper.CalcularSoftwareSecurityCode(config.SoftwareId, config.SoftwarePin, nota.NumeroCompleto);
        var qrUrl = DianCryptoHelper.GenerarUrlQr(cude, config.Ambiente);
        var horaDian = $"{nota.HoraEmision:HH:mm:ss}-05:00";

        var rootNs = isCreditNote ? NsCredit : NsDebit;
        var rootName = isCreditNote ? "CreditNote" : "DebitNote";
        var customizationId = isCreditNote ? "20" : "30";
        var profileId = isCreditNote
            ? "DIAN 2.1: Nota Crédito de Factura Electrónica de Venta"
            : "DIAN 2.1: Nota Débito de Factura Electrónica de Venta";

        var root = new XElement(rootNs + rootName,
            new XAttribute(XNamespace.Xmlns + "cac", Cac),
            new XAttribute(XNamespace.Xmlns + "cbc", Cbc),
            new XAttribute(XNamespace.Xmlns + "ext", Ext),
            new XAttribute(XNamespace.Xmlns + "sts", Sts),
            new XAttribute(XNamespace.Xmlns + "xsi", Xsi),

            BuildNoteExtensions(nota, config, securityCode, qrUrl),

            new XElement(Cbc + "UBLVersionID", "UBL 2.1"),
            new XElement(Cbc + "CustomizationID", customizationId),
            new XElement(Cbc + "ProfileID", profileId),
            new XElement(Cbc + "ProfileExecutionID", config.Ambiente),
            new XElement(Cbc + "ID", nota.NumeroCompleto),
            new XElement(Cbc + "UUID",
                new XAttribute("schemeID", config.Ambiente),
                new XAttribute("schemeName", "CUDE-SHA384"),
                cude),
            new XElement(Cbc + "IssueDate", nota.FechaEmision.ToString("yyyy-MM-dd", Inv)),
            new XElement(Cbc + "IssueTime", horaDian),
            isCreditNote ? new XElement(Cbc + "CreditNoteTypeCode", "91") : null,
            new XElement(Cbc + "DocumentCurrencyCode", nota.Moneda),
            new XElement(Cbc + "LineCountNumeric", nota.Lineas.Count),

            // Concepto y referencia a la factura original
            new XElement(Cac + "DiscrepancyResponse",
                new XElement(Cbc + "ReferenceID", referencia.NumeroFactura),
                new XElement(Cbc + "ResponseCode", referencia.CodigoConcepto),
                new XElement(Cbc + "Description", referencia.DescripcionConcepto)
            ),
            new XElement(Cac + "BillingReference",
                new XElement(Cac + "InvoiceDocumentReference",
                    new XElement(Cbc + "ID", referencia.NumeroFactura),
                    new XElement(Cbc + "UUID",
                        new XAttribute("schemeName", "CUFE-SHA384"),
                        referencia.CufeFactura),
                    new XElement(Cbc + "IssueDate", referencia.FechaFactura.ToString("yyyy-MM-dd", Inv))
                )
            ),

            BuildSupplier(nota.Emisor),
            BuildCustomer(nota.Cliente),
            BuildPaymentMeans(nota),
            BuildGlobalTaxTotals(nota),
            BuildMonetaryTotal(nota, isCreditNote),
            nota.Lineas.Select(l => BuildNoteLine(l, nota.Moneda, isCreditNote))
        );

        var doc = new XDocument(new XDeclaration("1.0", "UTF-8", "no"), root);
        var settings = new XmlWriterSettings
        {
            Encoding = new UTF8Encoding(false),
            Indent = true,
            OmitXmlDeclaration = false
        };

        using var ms = new MemoryStream();
        using (var writer = XmlWriter.Create(ms, settings))
        {
            doc.Save(writer);
        }

        return (Encoding.UTF8.GetString(ms.ToArray()), cude, qrUrl);
    }

    private static XElement BuildNoteExtensions(FacturaCanonica n, DianConfig config, string securityCode, string qrUrl)
    {
        return new XElement(Ext + "UBLExtensions",
            new XElement(Ext + "UBLExtension",
                new XElement(Ext + "ExtensionContent",
                    new XElement(Sts + "DianExtensions",
                        new XElement(Sts + "InvoiceSource",
                            new XElement(Cbc + "IdentificationCode",
                                new XAttribute("listAgencyID", "6"),
                                new XAttribute("listAgencyName", "United Nations Economic Commission for Europe"),
                                new XAttribute("listSchemeURI", "urn:oasis:names:specification:ubl:codelist:gc:CountryIdentificationCode-2.1"),
                                "CO")
                        ),
                        new XElement(Sts + "SoftwareProvider",
                            new XElement(Sts + "ProviderID",
                                new XAttribute("schemeAgencyID", "195"),
                                new XAttribute("schemeAgencyName", "CO, DIAN (Dirección de Impuestos y Aduanas Nacionales)"),
                                new XAttribute("schemeID", n.Emisor.DigitoVerificacion),
                                new XAttribute("schemeName", "31"),
                                n.Emisor.NumeroIdentificacion),
                            new XElement(Sts + "SoftwareID",
                                new XAttribute("schemeAgencyID", "195"),
                                new XAttribute("schemeAgencyName", "CO, DIAN (Dirección de Impuestos y Aduanas Nacionales)"),
                                config.SoftwareId)
                        ),
                        new XElement(Sts + "SoftwareSecurityCode",
                            new XAttribute("schemeAgencyID", "195"),
                            new XAttribute("schemeAgencyName", "CO, DIAN (Dirección de Impuestos y Aduanas Nacionales)"),
                            securityCode),
                        new XElement(Sts + "AuthorizationProvider",
                            new XElement(Sts + "AuthorizationProviderID",
                                new XAttribute("schemeAgencyID", "195"),
                                new XAttribute("schemeAgencyName", "CO, DIAN (Dirección de Impuestos y Aduanas Nacionales)"),
                                new XAttribute("schemeID", "4"),
                                new XAttribute("schemeName", "31"),
                                "800197268")
                        ),
                        new XElement(Sts + "QRCode", qrUrl)
                    )
                )
            ),
            new XElement(Ext + "UBLExtension",
                new XElement(Ext + "ExtensionContent")
            )
        );
    }

    private static XElement BuildSupplier(Tercero emisor)
    {
        var obligaciones = emisor.ObligacionesFiscales.Count > 0
            ? string.Join(";", emisor.ObligacionesFiscales)
            : "R-99-PN";

        return new XElement(Cac + "AccountingSupplierParty",
            new XElement(Cbc + "AdditionalAccountID", emisor.TipoPersona),
            new XElement(Cac + "Party",
                new XElement(Cac + "PartyName", new XElement(Cbc + "Name", emisor.NombreComercial)),
                new XElement(Cac + "PhysicalLocation", BuildAddress(Cac + "Address", emisor.Direccion)),
                new XElement(Cac + "PartyTaxScheme",
                    new XElement(Cbc + "RegistrationName", emisor.RazonSocial),
                    new XElement(Cbc + "CompanyID",
                        new XAttribute("schemeAgencyID", "195"),
                        new XAttribute("schemeAgencyName", "CO, DIAN (Dirección de Impuestos y Aduanas Nacionales)"),
                        new XAttribute("schemeID", emisor.DigitoVerificacion),
                        new XAttribute("schemeName", emisor.TipoIdentificacion),
                        emisor.NumeroIdentificacion),
                    new XElement(Cbc + "TaxLevelCode",
                        new XAttribute("listName", emisor.TipoRegimen == "48" ? "48" : "49"),
                        obligaciones),
                    BuildAddress(Cac + "RegistrationAddress", emisor.Direccion),
                    new XElement(Cac + "TaxScheme",
                        new XElement(Cbc + "ID", emisor.CodigoTributo),
                        new XElement(Cbc + "Name", emisor.NombreTributo))
                ),
                new XElement(Cac + "PartyLegalEntity",
                    new XElement(Cbc + "RegistrationName", emisor.RazonSocial),
                    new XElement(Cbc + "CompanyID",
                        new XAttribute("schemeAgencyID", "195"),
                        new XAttribute("schemeAgencyName", "CO, DIAN (Dirección de Impuestos y Aduanas Nacionales)"),
                        new XAttribute("schemeID", emisor.DigitoVerificacion),
                        new XAttribute("schemeName", emisor.TipoIdentificacion),
                        emisor.NumeroIdentificacion)
                ),
                new XElement(Cac + "Contact", new XElement(Cbc + "ElectronicMail", emisor.Email))
            )
        );
    }

    private static XElement BuildCustomer(Tercero cliente)
    {
        var obligaciones = cliente.ObligacionesFiscales.Count > 0
            ? string.Join(";", cliente.ObligacionesFiscales)
            : "R-99-PN";

        var companyIdAttrs = new List<XAttribute>
        {
            new("schemeAgencyID", "195"),
            new("schemeAgencyName", "CO, DIAN (Dirección de Impuestos y Aduanas Nacionales)"),
            new("schemeName", cliente.TipoIdentificacion)
        };
        if (!string.IsNullOrWhiteSpace(cliente.DigitoVerificacion))
            companyIdAttrs.Add(new XAttribute("schemeID", cliente.DigitoVerificacion));

        return new XElement(Cac + "AccountingCustomerParty",
            new XElement(Cbc + "AdditionalAccountID", cliente.TipoPersona),
            new XElement(Cac + "Party",
                new XElement(Cac + "PartyIdentification",
                    new XElement(Cbc + "ID", new XAttribute("schemeName", cliente.TipoIdentificacion), cliente.NumeroIdentificacion)),
                new XElement(Cac + "PartyName", new XElement(Cbc + "Name", cliente.NombreComercial)),
                new XElement(Cac + "PhysicalLocation", BuildAddress(Cac + "Address", cliente.Direccion)),
                new XElement(Cac + "PartyTaxScheme",
                    new XElement(Cbc + "RegistrationName", cliente.RazonSocial),
                    new XElement(Cbc + "CompanyID", companyIdAttrs, cliente.NumeroIdentificacion),
                    new XElement(Cbc + "TaxLevelCode",
                        new XAttribute("listName", cliente.TipoRegimen == "48" ? "48" : "49"),
                        obligaciones),
                    BuildAddress(Cac + "RegistrationAddress", cliente.Direccion),
                    new XElement(Cac + "TaxScheme",
                        new XElement(Cbc + "ID", cliente.CodigoTributo),
                        new XElement(Cbc + "Name", cliente.NombreTributo))
                ),
                new XElement(Cac + "PartyLegalEntity",
                    new XElement(Cbc + "RegistrationName", cliente.RazonSocial),
                    new XElement(Cbc + "CompanyID", companyIdAttrs, cliente.NumeroIdentificacion)
                ),
                new XElement(Cac + "Contact", new XElement(Cbc + "ElectronicMail", cliente.Email))
            )
        );
    }

    private static XElement BuildAddress(XName elementName, Direccion d)
    {
        var depto = DaneCatalog.ResolverDepartamento(d.CodigoDepartamento, d.NombreDepartamento);

        return new XElement(elementName,
            new XElement(Cbc + "ID", d.CodigoMunicipio),
            new XElement(Cbc + "CityName", d.NombreCiudad),
            string.IsNullOrWhiteSpace(d.CodigoPostal) ? null : new XElement(Cbc + "PostalZone", d.CodigoPostal),
            string.IsNullOrWhiteSpace(depto) ? null : new XElement(Cbc + "CountrySubentity", depto),
            new XElement(Cbc + "CountrySubentityCode", d.CodigoDepartamento),
            new XElement(Cac + "AddressLine", new XElement(Cbc + "Line", d.DireccionTexto)),
            new XElement(Cac + "Country",
                new XElement(Cbc + "IdentificationCode", d.CodigoPais),
                new XElement(Cbc + "Name", new XAttribute("languageID", "es"), d.NombrePais))
        );
    }

    private static IEnumerable<XElement> BuildPaymentMeans(FacturaCanonica n)
    {
        yield return new XElement(Cac + "PaymentMeans",
            new XElement(Cbc + "ID", n.FormaDePago),
            new XElement(Cbc + "PaymentMeansCode", n.MediosDePago.FirstOrDefault()?.CodigoMedioPago ?? "10"),
            new XElement(Cbc + "PaymentDueDate", n.FechaVencimiento.ToString("yyyy-MM-dd", Inv))
        );
    }

    private static IEnumerable<XElement> BuildGlobalTaxTotals(FacturaCanonica n)
    {
        var grupos = n.Lineas
            .SelectMany(l => l.Impuestos)
            .GroupBy(i => new { i.CodigoTributo, i.Nombre });

        foreach (var grupo in grupos)
        {
            yield return new XElement(Cac + "TaxTotal",
                Amount(Cbc + "TaxAmount", grupo.Sum(x => x.Valor), n.Moneda),
                grupo.GroupBy(x => x.Porcentaje).Select(sub =>
                    new XElement(Cac + "TaxSubtotal",
                        Amount(Cbc + "TaxableAmount", sub.Sum(x => x.BaseImponible), n.Moneda),
                        Amount(Cbc + "TaxAmount", sub.Sum(x => x.Valor), n.Moneda),
                        new XElement(Cac + "TaxCategory",
                            new XElement(Cbc + "Percent", sub.Key.ToString("0.00", Inv)),
                            new XElement(Cac + "TaxScheme",
                                new XElement(Cbc + "ID", grupo.Key.CodigoTributo),
                                new XElement(Cbc + "Name", grupo.Key.Nombre))
                        )
                    )
                )
            );
        }
    }

    private static XElement BuildMonetaryTotal(FacturaCanonica n, bool isCreditNote)
    {
        var tagName = isCreditNote ? "LegalMonetaryTotal" : "RequestedMonetaryTotal";

        return new XElement(Cac + tagName,
            Amount(Cbc + "LineExtensionAmount", n.Totales.LineExtensionAmount, n.Moneda),
            Amount(Cbc + "TaxExclusiveAmount", n.Totales.TaxExclusiveAmount, n.Moneda),
            Amount(Cbc + "TaxInclusiveAmount", n.Totales.TaxInclusiveAmount, n.Moneda),
            Amount(Cbc + "PayableAmount", n.Totales.PayableAmount, n.Moneda)
        );
    }

    private static XElement BuildNoteLine(LineaFactura l, string moneda, bool isCreditNote)
    {
        var lineTag = isCreditNote ? "CreditNoteLine" : "DebitNoteLine";
        var qtyTag = isCreditNote ? "CreditedQuantity" : "DebitedQuantity";

        return new XElement(Cac + lineTag,
            new XElement(Cbc + "ID", l.NumeroLinea),
            new XElement(Cbc + qtyTag,
                new XAttribute("unitCode", l.UnidadMedida),
                l.Cantidad.ToString("0.00", Inv)),
            Amount(Cbc + "LineExtensionAmount", l.SubTotalLinea, moneda),
            l.Impuestos.Select(imp =>
                new XElement(Cac + "TaxTotal",
                    Amount(Cbc + "TaxAmount", imp.Valor, moneda),
                    new XElement(Cac + "TaxSubtotal",
                        Amount(Cbc + "TaxableAmount", imp.BaseImponible, moneda),
                        Amount(Cbc + "TaxAmount", imp.Valor, moneda),
                        new XElement(Cac + "TaxCategory",
                            new XElement(Cbc + "Percent", imp.Porcentaje.ToString("0.00", Inv)),
                            new XElement(Cac + "TaxScheme",
                                new XElement(Cbc + "ID", imp.CodigoTributo),
                                new XElement(Cbc + "Name", imp.Nombre))
                        )
                    )
                )
            ),
            new XElement(Cac + "Item",
                new XElement(Cbc + "Description", l.Descripcion),
                new XElement(Cac + "StandardItemIdentification",
                    new XElement(Cbc + "ID", new XAttribute("schemeID", l.CodigoEstandar), l.CodigoArticulo))
            ),
            new XElement(Cac + "Price",
                Amount(Cbc + "PriceAmount", l.PrecioUnitario, moneda),
                new XElement(Cbc + "BaseQuantity", new XAttribute("unitCode", l.UnidadMedida), "1.00")
            )
        );
    }

    private static XElement Amount(XName name, decimal value, string currency)
        => new(name, new XAttribute("currencyID", currency), value.ToString("0.00", Inv));
}