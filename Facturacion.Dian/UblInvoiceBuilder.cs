using System.Globalization;
using System.Text;
using System.Xml;
using System.Xml.Linq;
using Facturacion.Domain.Models;

namespace Facturacion.Dian;

public class UblInvoiceBuilder
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    // Namespaces oficiales UBL 2.1 DIAN Colombia
    private static readonly XNamespace Ns = "urn:oasis:names:specification:ubl:schema:xsd:Invoice-2";
    private static readonly XNamespace Cac = "urn:oasis:names:specification:ubl:schema:xsd:CommonAggregateComponents-2";
    private static readonly XNamespace Cbc = "urn:oasis:names:specification:ubl:schema:xsd:CommonBasicComponents-2";
    private static readonly XNamespace Ext = "urn:oasis:names:specification:ubl:schema:xsd:CommonExtensionComponents-2";
    private static readonly XNamespace Sts = "dian:gov:co:facturaelectronica:Structures-2-1";
    private static readonly XNamespace Xsi = "http://www.w3.org/2001/XMLSchema-instance";

    public (string XmlContent, string Cufe, string QrUrl) Build(FacturaCanonica factura, DianConfig config)
    {
        var cufe = DianCryptoHelper.CalcularCufe(factura, config);
        var securityCode = DianCryptoHelper.CalcularSoftwareSecurityCode(config.SoftwareId, config.SoftwarePin, factura.NumeroCompleto);
        var qrUrl = DianCryptoHelper.GenerarUrlQr(cufe, config.Ambiente);

        var horaDian = $"{factura.HoraEmision:HH:mm:ss}-05:00";

        var invoice = new XElement(Ns + "Invoice",
            new XAttribute(XNamespace.Xmlns + "cac", Cac),
            new XAttribute(XNamespace.Xmlns + "cbc", Cbc),
            new XAttribute(XNamespace.Xmlns + "ext", Ext),
            new XAttribute(XNamespace.Xmlns + "sts", Sts),
            new XAttribute(XNamespace.Xmlns + "xsi", Xsi),

            // 1. Extensiones DIAN + espacio reservado para Firma Digital (Fase 3)
            BuildExtensions(factura, config, securityCode, qrUrl),

            // 2. Cabecera oficial UBL 2.1
            new XElement(Cbc + "UBLVersionID", "UBL 2.1"),
            new XElement(Cbc + "CustomizationID", factura.TipoOperacion),
            new XElement(Cbc + "ProfileID", "DIAN 2.1: Factura Electrónica de Venta"),
            new XElement(Cbc + "ProfileExecutionID", config.Ambiente),
            new XElement(Cbc + "ID", factura.NumeroCompleto),
            new XElement(Cbc + "UUID",
                new XAttribute("schemeID", config.Ambiente),
                new XAttribute("schemeName", "CUFE-SHA384"),
                cufe),
            new XElement(Cbc + "IssueDate", factura.FechaEmision.ToString("yyyy-MM-dd", Inv)),
            new XElement(Cbc + "IssueTime", horaDian),
            new XElement(Cbc + "DueDate", factura.FechaVencimiento.ToString("yyyy-MM-dd", Inv)),
            new XElement(Cbc + "InvoiceTypeCode", factura.TipoDocumentoDian),
            string.IsNullOrWhiteSpace(factura.Observaciones) ? null : new XElement(Cbc + "Note", factura.Observaciones),
            new XElement(Cbc + "DocumentCurrencyCode", factura.Moneda),
            new XElement(Cbc + "LineCountNumeric", factura.Lineas.Count),

            // 3. Emisor y Cliente
            BuildSupplier(factura.Emisor),
            BuildCustomer(factura.Cliente),

            // 4. Medios de pago
            BuildPaymentMeans(factura),

            // 5. Impuestos globales (solo si existen impuestos gravados)
            BuildGlobalTaxTotals(factura),

            // 6. Totales monetarios
            BuildMonetaryTotal(factura),

            // 7. Líneas de detalle
            factura.Lineas.Select(l => BuildInvoiceLine(l, factura.Moneda))
        );

        var doc = new XDocument(new XDeclaration("1.0", "UTF-8", "no"), invoice);

        // Serializar en UTF-8 sin BOM (requisito estricto de la DIAN)
        var settings = new XmlWriterSettings
        {
            Encoding = new UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            Indent = true,
            OmitXmlDeclaration = false
        };

        using var ms = new MemoryStream();
        using (var writer = XmlWriter.Create(ms, settings))
        {
            doc.Save(writer);
        }

        return (Encoding.UTF8.GetString(ms.ToArray()), cufe, qrUrl);
    }

    private static XElement BuildExtensions(FacturaCanonica f, DianConfig config, string securityCode, string qrUrl)
    {
        return new XElement(Ext + "UBLExtensions",
            new XElement(Ext + "UBLExtension",
                new XElement(Ext + "ExtensionContent",
                    new XElement(Sts + "DianExtensions",
                        new XElement(Sts + "InvoiceControl",
                            new XElement(Sts + "InvoiceAuthorization", f.Resolucion.NumeroResolucion),
                            new XElement(Sts + "AuthorizationPeriod",
                                new XElement(Cbc + "StartDate", f.Resolucion.FechaInicio.ToString("yyyy-MM-dd", Inv)),
                                new XElement(Cbc + "EndDate", f.Resolucion.FechaFin.ToString("yyyy-MM-dd", Inv))
                            ),
                            new XElement(Sts + "AuthorizedInvoices",
                                new XElement(Sts + "Prefix", f.Resolucion.Prefijo),
                                new XElement(Sts + "From", f.Resolucion.ConsecutivoInicial),
                                new XElement(Sts + "To", f.Resolucion.ConsecutivoFinal)
                            )
                        ),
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
                                new XAttribute("schemeID", f.Emisor.DigitoVerificacion),
                                new XAttribute("schemeName", "31"),
                                f.Emisor.NumeroIdentificacion),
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
            // Segundo UBLExtension vacío: aquí se insertará la firma XAdES-BES en la Fase 3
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
                new XElement(Cac + "PartyName",
                    new XElement(Cbc + "Name", emisor.NombreComercial)),
                new XElement(Cac + "PhysicalLocation",
                    BuildAddress(Cac + "Address", emisor.Direccion)),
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
                new XElement(Cac + "Contact",
                    new XElement(Cbc + "ElectronicMail", emisor.Email))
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
        {
            companyIdAttrs.Add(new XAttribute("schemeID", cliente.DigitoVerificacion));
        }

        return new XElement(Cac + "AccountingCustomerParty",
            new XElement(Cbc + "AdditionalAccountID", cliente.TipoPersona),
            new XElement(Cac + "Party",
                new XElement(Cac + "PartyIdentification",
                    new XElement(Cbc + "ID",
                        new XAttribute("schemeName", cliente.TipoIdentificacion),
                        cliente.NumeroIdentificacion)),
                new XElement(Cac + "PartyName",
                    new XElement(Cbc + "Name", cliente.NombreComercial)),
                new XElement(Cac + "PhysicalLocation",
                    BuildAddress(Cac + "Address", cliente.Direccion)),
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
                new XElement(Cac + "Contact",
                    new XElement(Cbc + "ElectronicMail", cliente.Email))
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
            new XElement(Cac + "AddressLine",
                new XElement(Cbc + "Line", d.DireccionTexto)),
            new XElement(Cac + "Country",
                new XElement(Cbc + "IdentificationCode", d.CodigoPais),
                new XElement(Cbc + "Name", new XAttribute("languageID", "es"), d.NombrePais))
        );
    }

    private static IEnumerable<XElement> BuildPaymentMeans(FacturaCanonica factura)
    {
        if (factura.MediosDePago.Count == 0)
        {
            yield return new XElement(Cac + "PaymentMeans",
                new XElement(Cbc + "ID", factura.FormaDePago),
                new XElement(Cbc + "PaymentMeansCode", "10"),
                new XElement(Cbc + "PaymentDueDate", factura.FechaVencimiento.ToString("yyyy-MM-dd", Inv))
            );
            yield break;
        }

        foreach (var mp in factura.MediosDePago)
        {
            yield return new XElement(Cac + "PaymentMeans",
                new XElement(Cbc + "ID", mp.FormaDePago),
                new XElement(Cbc + "PaymentMeansCode", mp.CodigoMedioPago),
                new XElement(Cbc + "PaymentDueDate", mp.FechaVencimiento.ToString("yyyy-MM-dd", Inv))
            );
        }
    }

    private static IEnumerable<XElement> BuildGlobalTaxTotals(FacturaCanonica factura)
    {
        var gruposPorTributo = factura.Lineas
            .SelectMany(l => l.Impuestos)
            .GroupBy(i => new { i.CodigoTributo, i.Nombre });

        foreach (var grupo in gruposPorTributo)
        {
            var totalTributo = grupo.Sum(x => x.Valor);

            yield return new XElement(Cac + "TaxTotal",
                Amount(Cbc + "TaxAmount", totalTributo, factura.Moneda),
                grupo.GroupBy(x => x.Porcentaje).Select(sub =>
                    new XElement(Cac + "TaxSubtotal",
                        Amount(Cbc + "TaxableAmount", sub.Sum(x => x.BaseImponible), factura.Moneda),
                        Amount(Cbc + "TaxAmount", sub.Sum(x => x.Valor), factura.Moneda),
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

    private static XElement BuildMonetaryTotal(FacturaCanonica f)
    {
        return new XElement(Cac + "LegalMonetaryTotal",
            Amount(Cbc + "LineExtensionAmount", f.Totales.LineExtensionAmount, f.Moneda),
            Amount(Cbc + "TaxExclusiveAmount", f.Totales.TaxExclusiveAmount, f.Moneda),
            Amount(Cbc + "TaxInclusiveAmount", f.Totales.TaxInclusiveAmount, f.Moneda),
            Amount(Cbc + "PayableAmount", f.Totales.PayableAmount, f.Moneda)
        );
    }

    private static XElement BuildInvoiceLine(LineaFactura l, string moneda)
    {
        return new XElement(Cac + "InvoiceLine",
            new XElement(Cbc + "ID", l.NumeroLinea),
            new XElement(Cbc + "InvoicedQuantity",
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
                    new XElement(Cbc + "ID",
                        new XAttribute("schemeID", l.CodigoEstandar),
                        l.CodigoArticulo))
            ),
            new XElement(Cac + "Price",
                Amount(Cbc + "PriceAmount", l.PrecioUnitario, moneda),
                new XElement(Cbc + "BaseQuantity",
                    new XAttribute("unitCode", l.UnidadMedida),
                    "1.00")
            )
        );
    }

    private static XElement Amount(XName name, decimal value, string currency)
        => new(name, new XAttribute("currencyID", currency), value.ToString("0.00", Inv));
}