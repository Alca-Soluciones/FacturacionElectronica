using System.Globalization;
using Facturacion.Domain.Models;
using QRCoder;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;

namespace Facturacion.Dian;

public class FacturaPdfGenerator
{
    private static readonly CultureInfo CoCulture = new("es-CO");

    // Paleta corporativa sobria (Azul marino profundo + acento cian)
    private const string PrimaryColor = "#0B1F3A";
    private const string AccentColor = "#00A8E8";
    private const string LightBg = "#F4F7FA";
    private const string BorderColor = "#D9E2EC";

    public byte[] GeneratePdf(FacturaCanonica factura, string cufe, string qrUrl)
    {
        QuestPDF.Settings.License = LicenseType.Community;

        var qrBytes = GenerateQrPng(qrUrl);
        var extra = factura.DatosRepresentacionGrafica;

        var document = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.Letter);
                page.Margin(1.4f, Unit.Centimetre);
                page.DefaultTextStyle(x => x.FontSize(8.5f).FontFamily("Lato").FontColor("#1F2933"));
                // --- ENCABEZADO ---
                page.Header().Column(col =>
                {
                    col.Item().Row(row =>
                    {
                        // Datos del Emisor
                        row.RelativeItem(3).Column(emisor =>
                        {
                            emisor.Item().Text(factura.Emisor.NombreComercial).FontSize(14).Bold().FontColor(PrimaryColor);
                            emisor.Item().Text(factura.Emisor.RazonSocial).FontSize(9.5f).SemiBold();
                            emisor.Item().Text($"NIT: {factura.Emisor.NumeroIdentificacion}-{factura.Emisor.DigitoVerificacion}");
                            emisor.Item().Text($"{factura.Emisor.Direccion.DireccionTexto} - {factura.Emisor.Direccion.NombreCiudad}, {factura.Emisor.Direccion.NombreDepartamento}");
                            emisor.Item().Text($"Email: {factura.Emisor.Email}");
                            if (extra.TryGetValue("ContactoHotel", out var contacto) && !string.IsNullOrWhiteSpace(contacto))
                                emisor.Item().Text(contacto).FontSize(8);
                        });

                        // Recuadro Factura
                        row.RelativeItem(2).Border(1).BorderColor(PrimaryColor).Background(LightBg).Padding(8).Column(box =>
                        {
                            box.Item().AlignCenter().Text("FACTURA ELECTRÓNICA DE VENTA").FontSize(8).Bold().FontColor(PrimaryColor);
                            box.Item().AlignCenter().Text(factura.NumeroCompleto).FontSize(14).Bold().FontColor(PrimaryColor);
                            box.Item().PaddingTop(4).LineHorizontal(0.5f).LineColor(BorderColor);
                            box.Item().PaddingTop(4).Text($"Emisión: {factura.FechaEmision:yyyy-MM-dd} {factura.HoraEmision:HH:mm:ss}").FontSize(8);
                            box.Item().Text($"Vencimiento: {factura.FechaVencimiento:yyyy-MM-dd}").FontSize(8);
                            box.Item().Text($"Moneda: {factura.Moneda}").FontSize(8);
                        });

                        // Código QR DIAN
                        row.ConstantItem(82).PaddingLeft(8).AlignRight().AlignMiddle().Image(qrBytes);
                    });

                    col.Item().PaddingTop(8).LineHorizontal(2).LineColor(AccentColor);
                });

                // --- CONTENIDO PRINCIPAL ---
                page.Content().PaddingVertical(10).Column(col =>
                {
                    col.Spacing(10);

                    // Bloque Cliente + Datos Hoteleros
                    col.Item().Row(row =>
                    {
                        row.RelativeItem(3).Border(0.75f).BorderColor(BorderColor).Padding(8).Column(cli =>
                        {
                            cli.Item().Text("ADQUIRIENTE / CLIENTE").FontSize(8).Bold().FontColor(PrimaryColor);
                            cli.Item().Text(factura.Cliente.RazonSocial).SemiBold();
                            cli.Item().Text($"Documento: {factura.Cliente.NumeroIdentificacion}");
                            cli.Item().Text($"Dirección: {factura.Cliente.Direccion.DireccionTexto} - {factura.Cliente.Direccion.NombreCiudad}");
                            cli.Item().Text($"Correo: {factura.Cliente.Email}");
                        });

                        if (extra.TryGetValue("Folio", out var folio) && !string.IsNullOrWhiteSpace(folio))
                        {
                            row.ConstantItem(8);
                            row.RelativeItem(2).Border(0.75f).BorderColor(BorderColor).Background(LightBg).Padding(8).Column(hotel =>
                            {
                                hotel.Item().Text("DETALLE DE ESTADÍA").FontSize(8).Bold().FontColor(PrimaryColor);
                                hotel.Item().Text($"Folio: {folio}");
                                hotel.Item().Text($"Llegada: {extra.GetValueOrDefault("Llegada")} | Salida: {extra.GetValueOrDefault("Salida")}");
                                hotel.Item().Text($"Noches: {extra.GetValueOrDefault("Noches")} | {extra.GetValueOrDefault("NumeroPersonas")}");
                                if (extra.TryGetValue("Compañia", out var comp) && !string.IsNullOrWhiteSpace(comp))
                                    hotel.Item().Text($"Compañía: {comp}").FontSize(7.5f);
                            });
                        }
                    });

                    // Tabla de Ítems
                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(columns =>
                        {
                            columns.ConstantColumn(28);    // #
                            columns.ConstantColumn(55);    // Código
                            columns.RelativeColumn(4);     // Descripción
                            columns.ConstantColumn(45);    // Cant
                            columns.RelativeColumn(1.6f);  // Valor Unitario
                            columns.RelativeColumn(1.6f);  // Subtotal
                        });

                        table.Header(header =>
                        {
                            static IContainer HeaderCell(IContainer c) =>
                                c.Background(PrimaryColor).Padding(5);

                            header.Cell().Element(HeaderCell).Text("#").Bold().FontColor(Colors.White);
                            header.Cell().Element(HeaderCell).Text("Código").Bold().FontColor(Colors.White);
                            header.Cell().Element(HeaderCell).Text("Descripción").Bold().FontColor(Colors.White);
                            header.Cell().Element(HeaderCell).AlignRight().Text("Cant.").Bold().FontColor(Colors.White);
                            header.Cell().Element(HeaderCell).AlignRight().Text("V. Unitario").Bold().FontColor(Colors.White);
                            header.Cell().Element(HeaderCell).AlignRight().Text("Subtotal").Bold().FontColor(Colors.White);
                        });

                        foreach (var linea in factura.Lineas)
                        {
                            static IContainer BodyCell(IContainer c) =>
                                c.BorderBottom(0.5f).BorderColor(BorderColor).Padding(5);

                            table.Cell().Element(BodyCell).Text(linea.NumeroLinea.ToString());
                            table.Cell().Element(BodyCell).Text(linea.CodigoArticulo);
                            table.Cell().Element(BodyCell).Text(linea.Descripcion);
                            table.Cell().Element(BodyCell).AlignRight().Text(linea.Cantidad.ToString("N2", CoCulture));
                            table.Cell().Element(BodyCell).AlignRight().Text(linea.PrecioUnitario.ToString("N2", CoCulture));
                            table.Cell().Element(BodyCell).AlignRight().Text(linea.SubTotalLinea.ToString("N2", CoCulture));
                        }
                    });

                    // Medios de Pago + Totales
                    col.Item().Row(row =>
                    {
                        row.RelativeItem(3).Column(left =>
                        {
                            if (extra.TryGetValue("ValorEnLetras", out var letras) && !string.IsNullOrWhiteSpace(letras))
                            {
                                left.Item().Text("SON:").FontSize(7.5f).Bold().FontColor(PrimaryColor);
                                left.Item().Text(letras).FontSize(8).Italic();
                            }

                            left.Item().PaddingTop(6).Text("MEDIOS DE PAGO").FontSize(7.5f).Bold().FontColor(PrimaryColor);
                            foreach (var mp in factura.MediosDePago)
                            {
                                left.Item().Text($"• Código DIAN {mp.CodigoMedioPago}: {mp.Valor.ToString("C2", CoCulture)}").FontSize(8);
                            }

                            if (extra.TryGetValue("Consignacion", out var consig) && !string.IsNullOrWhiteSpace(consig))
                            {
                                left.Item().PaddingTop(6).Text(consig).FontSize(7.5f).FontColor("#486581");
                            }
                        });

                        row.ConstantItem(12);

                        row.RelativeItem(2).Border(0.75f).BorderColor(BorderColor).Padding(8).Column(tot =>
                        {
                            void TotalRow(string label, decimal val, bool highlight = false)
                            {
                                tot.Item().Row(r =>
                                {
                                    var t1 = r.RelativeItem().Text(label);
                                    var t2 = r.RelativeItem().AlignRight().Text(val.ToString("C2", CoCulture));
                                    if (highlight)
                                    {
                                        t1.Bold().FontSize(10).FontColor(PrimaryColor);
                                        t2.Bold().FontSize(10).FontColor(PrimaryColor);
                                    }
                                });
                            }

                            TotalRow("Subtotal Bruto:", factura.Totales.LineExtensionAmount);
                            TotalRow("Base Imponible:", factura.Totales.TaxExclusiveAmount);
                            TotalRow("Impuestos:", factura.Totales.TotalImpuestos);
                            TotalRow("Descuentos:", factura.Totales.TotalDescuentos);
                            tot.Item().PaddingVertical(4).LineHorizontal(1).LineColor(PrimaryColor);
                            TotalRow("TOTAL A PAGAR:", factura.Totales.PayableAmount, highlight: true);
                        });
                    });

                    // Resolución y Textos Legales
                    col.Item().Border(0.5f).BorderColor(BorderColor).Background(LightBg).Padding(6).Column(legal =>
                    {
                        legal.Item().Text($"Resolución DIAN No. {factura.Resolucion.NumeroResolucion} | Vigencia: {factura.Resolucion.FechaInicio:yyyy-MM-dd} a {factura.Resolucion.FechaFin:yyyy-MM-dd} | Rango autorizado: {factura.Resolucion.Prefijo}{factura.Resolucion.ConsecutivoInicial} - {factura.Resolucion.Prefijo}{factura.Resolucion.ConsecutivoFinal}")
                            .FontSize(7.5f).SemiBold();

                        if (extra.TryGetValue("Ley", out var ley) && !string.IsNullOrWhiteSpace(ley))
                            legal.Item().PaddingTop(2).Text(ley).FontSize(7).FontColor("#486581");
                    });
                });

                // --- PIE DE PÁGINA (CUFE) ---
                page.Footer().Column(foot =>
                {
                    foot.Item().LineHorizontal(0.5f).LineColor(BorderColor);
                    foot.Item().PaddingTop(4).Text($"CUFE: {cufe}").FontSize(7).FontColor("#334E68");
                    foot.Item().Text("Representación Gráfica de Factura Electrónica de Venta generada mediante Software Propio.")
                        .FontSize(7).FontColor("#627D98");
                });
            });
        });

        return document.GeneratePdf();
    }

    private static byte[] GenerateQrPng(string qrUrl)
    {
        using var qrGenerator = new QRCodeGenerator();
        using var qrData = qrGenerator.CreateQrCode(qrUrl, QRCodeGenerator.ECCLevel.Q);
        using var qrCode = new PngByteQRCode(qrData);
        return qrCode.GetGraphic(20);
    }
}