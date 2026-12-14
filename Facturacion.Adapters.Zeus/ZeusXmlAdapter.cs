using System.Globalization;
using System.Xml.Linq;
using Facturacion.Domain.Models;

namespace Facturacion.Adapters.Zeus;

public class ZeusXmlAdapter
{
    private static readonly CultureInfo Invariant = CultureInfo.InvariantCulture;

    public FacturaCanonica ParseFromFile(string filePath)
    {
        var doc = XDocument.Load(filePath);
        return Parse(doc);
    }

    public FacturaCanonica ParseFromString(string xmlContent)
    {
        var doc = XDocument.Parse(xmlContent);
        return Parse(doc);
    }

    private FacturaCanonica Parse(XDocument doc)
    {
        var root = doc.Root ?? throw new InvalidOperationException("El XML no contiene un nodo raíz <Factura>.");

        var cabecera = root.Element("Cabecera")
            ?? throw new InvalidOperationException("Falta el nodo <Cabecera>.");

        var numeroCompleto = Attr(cabecera, "Numero");
        var prefijo = Attr(cabecera, "Prefijo");
        var consecutivo = !string.IsNullOrEmpty(prefijo) && numeroCompleto.StartsWith(prefijo)
            ? numeroCompleto[prefijo.Length..]
            : numeroCompleto;

        var factura = new FacturaCanonica
        {
            NumeroCompleto = numeroCompleto,
            Prefijo = prefijo,
            Consecutivo = consecutivo,
            FechaEmision = ParseDate(Attr(cabecera, "FechaEmision")),
            HoraEmision = ParseTime(Attr(cabecera, "HoraEmision")),
            FechaVencimiento = ParseDate(Attr(cabecera, "Vencimiento")),
            Moneda = Attr(cabecera, "MonedaFactura", "COP"),
            TipoDocumentoDian = MapTipoFactura(Attr(cabecera, "TipoFactura")),
            TipoOperacion = Attr(cabecera, "TipoOperacion", "10"),
            FormaDePago = Attr(cabecera, "FormaDePago", "1"),
            Ambiente = Attr(cabecera, "Ambiente", "2"),
            Observaciones = Attr(cabecera, "Observaciones"),
            Resolucion = ParseResolucion(root.Element("NumeracionDIAN")),
            Emisor = ParseTercero(root.Element("Emisor"), "ObligacionesEmisor", "TributoEmisor"),
            Cliente = ParseTercero(root.Element("Cliente"), "ObligacionesCliente", "TributoCliente"),
            MediosDePago = ParseMediosDePago(root.Elements("MediosDePago")),
            Lineas = ParseLineas(root.Elements("Linea")),
            Totales = ParseTotales(root.Element("Totales")),
            DatosRepresentacionGrafica = ParseDatosAdicionalesExtension(root.Element("Extensiones"))
        };

        return factura;
    }

    private static ResolucionInfo ParseResolucion(XElement? el)
    {
        if (el is null) return new ResolucionInfo();

        return new ResolucionInfo
        {
            NumeroResolucion = Attr(el, "NumeroResolucion"),
            FechaInicio = ParseDate(Attr(el, "FechaInicio")),
            FechaFin = ParseDate(Attr(el, "FechaFin")),
            Prefijo = Attr(el, "PrefijoNumeracion"),
            ConsecutivoInicial = ParseLong(Attr(el, "ConsecutivoInicial")),
            ConsecutivoFinal = ParseLong(Attr(el, "ConsecutivoFinal"))
        };
    }

    private static Tercero ParseTercero(XElement? el, string obligacionesNodeName, string tributoNodeName)
    {
        if (el is null) return new Tercero();

        var dirEl = el.Element("Direccion") ?? el.Element("DireccionFiscal");
        var tributoEl = el.Element(tributoNodeName);
        var contactoEl = el.Element("Contacto");

        var obligaciones = el.Element(obligacionesNodeName)?
            .Elements("CodigoObligacion")
            .Select(x => x.Value.Trim())
            .Where(x => !string.IsNullOrEmpty(x))
            .ToList() ?? [];

        return new Tercero
        {
            TipoPersona = Attr(el, "TipoPersona", "1"),
            TipoRegimen = Attr(el, "TipoRegimen"),
            TipoIdentificacion = Attr(el, "TipoIdentificacion", "31"),
            NumeroIdentificacion = Attr(el, "NumeroIdentificacion"),
            DigitoVerificacion = Attr(el, "DV"),
            RazonSocial = Attr(el, "RazonSocial"),
            NombreComercial = Attr(el, "NombreComercial", Attr(el, "RazonSocial")),
            Email = Attr(contactoEl, "Email"),
            CodigoTributo = Attr(tributoEl, "CodigoTributo", "01"),
            NombreTributo = Attr(tributoEl, "NombreTributo", "IVA"),
            ObligacionesFiscales = obligaciones,
            Direccion = new Direccion
            {
                CodigoMunicipio = Attr(dirEl, "CodigoMunicipio"),
                NombreCiudad = Attr(dirEl, "NombreCiudad"),
                CodigoDepartamento = Attr(dirEl, "CodigoDepartamento"),
                NombreDepartamento = Attr(dirEl, "NombreDepartamento"),
                CodigoPostal = Attr(dirEl, "CodigoPostal"),
                DireccionTexto = Attr(dirEl, "Direccion"),
                CodigoPais = Attr(dirEl, "CodigoPais", "CO"),
                NombrePais = Attr(dirEl, "NombrePais", "Colombia")
            }
        };
    }

    private static List<MedioPago> ParseMediosDePago(IEnumerable<XElement> elements)
    {
        return elements.Select(el => new MedioPago
        {
            FormaDePago = Attr(el, "FormaDePago", "1"),
            CodigoMedioPago = Attr(el, "CodigoMedioPago", "10"),
            FechaVencimiento = ParseDate(Attr(el, "Vencimiento")),
            Valor = ParseDecimal(Attr(el, "Valor"))
        }).ToList();
    }

    private static List<LineaFactura> ParseLineas(IEnumerable<XElement> elements)
    {
        var lineas = new List<LineaFactura>();

        foreach (var el in elements)
        {
            var detalle = el.Element("Detalle");
            if (detalle is null) continue;

            var cantidad = ParseDecimal(Attr(detalle, "Cantidad", "1"));
            var subTotal = ParseDecimal(Attr(detalle, "SubTotalLinea"));
            var precioXml = ParseDecimal(Attr(detalle, "PrecioUnitario"));
            var descuento = ParseDecimal(Attr(detalle, "ValorDescuento"));

            // Corrección de la trampa aritmética de Zeus:
            // Si Cantidad * PrecioUnitario no cuadra con el SubTotalLinea, buscamos ValorUnitario en DatosAdicionales
            var precioUnitarioReal = precioXml;
            if (cantidad > 0 && Math.Abs((cantidad * precioXml) - (subTotal + descuento)) > 0.05m)
            {
                var valorUnitarioAdicional = el.Element("DatosAdicionales")?
                    .Elements("CampoAdicional")
                    .FirstOrDefault(c => Attr(c, "Nombre").Equals("ValorUnitario", StringComparison.OrdinalIgnoreCase))
                    ?.Attribute("Valor")?.Value;

                precioUnitarioReal = !string.IsNullOrWhiteSpace(valorUnitarioAdicional)
                    ? ParseDecimal(valorUnitarioAdicional)
                    : Math.Round((subTotal + descuento) / cantidad, 2, MidpointRounding.AwayFromZero);
            }

            var codEstandarEl = el.Element("CodificacionesEstandar")?.Element("CodificacionEstandar");

            var impuestos = new List<ImpuestoLinea>();
            var impuestosEl = el.Element("Impuestos");
            if (impuestosEl is not null)
            {
                foreach (var imp in impuestosEl.Elements("Impuesto"))
                {
                    var sub = imp.Element("Subtotal");
                    var valorImp = ParseDecimal(Attr(imp, "Valor"));
                    var baseImp = ParseDecimal(Attr(sub, "ValorBase"));
                    var porcentaje = ParseDecimal(Attr(sub, "Porcentaje"));

                    // Incluimos impuestos que tengan valor > 0 o base > 0 (evita nodos vacíos innecesarios en UBL)
                    if (valorImp > 0 || baseImp > 0)
                    {
                        impuestos.Add(new ImpuestoLinea
                        {
                            CodigoTributo = Attr(imp, "Tipo", "01"),
                            Nombre = Attr(imp, "Nombre", "IVA"),
                            Valor = valorImp,
                            BaseImponible = baseImp,
                            Porcentaje = porcentaje
                        });
                    }
                }
            }

            lineas.Add(new LineaFactura
            {
                NumeroLinea = (int)ParseLong(Attr(detalle, "NumeroLinea", "1")),
                CodigoArticulo = Attr(codEstandarEl, "CodigoArticulo"),
                CodigoEstandar = Attr(codEstandarEl, "CodigoEstandar", "999"),
                Descripcion = Attr(detalle, "Descripcion"),
                Cantidad = cantidad,
                UnidadMedida = Attr(detalle, "UnidadMedida", "94"),
                PrecioUnitario = precioUnitarioReal,
                SubTotalLinea = subTotal,
                ValorDescuento = descuento,
                Impuestos = impuestos
            });
        }

        return lineas;
    }

    private static TotalesFactura ParseTotales(XElement? el)
    {
        if (el is null) return new TotalesFactura();

        return new TotalesFactura
        {
            LineExtensionAmount = ParseDecimal(Attr(el, "Bruto")),
            TaxExclusiveAmount = ParseDecimal(Attr(el, "BaseImponible")),
            TaxInclusiveAmount = ParseDecimal(Attr(el, "BrutoMasImpuestos")),
            TotalImpuestos = ParseDecimal(Attr(el, "Impuestos")),
            TotalDescuentos = ParseDecimal(Attr(el, "Descuentos")),
            TotalCargos = ParseDecimal(Attr(el, "Cargos")),
            PayableAmount = ParseDecimal(Attr(el, "General"))
        };
    }

    private static Dictionary<string, string> ParseDatosAdicionalesExtension(XElement? extensionesEl)
    {
        var dict = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        var datosEl = extensionesEl?.Element("DatosAdicionales");
        if (datosEl is null) return dict;

        // Nota: En <Extensiones> el nodo usa minúscula: <campoAdicional nombre="..." valor="..." />
        foreach (var campo in datosEl.Elements("campoAdicional"))
        {
            var nombre = Attr(campo, "nombre");
            var valor = Attr(campo, "valor");
            if (!string.IsNullOrWhiteSpace(nombre) && !dict.ContainsKey(nombre))
            {
                dict[nombre] = valor;
            }
        }

        return dict;
    }

    private static string MapTipoFactura(string tipoZeus) => tipoZeus.ToUpperInvariant() switch
    {
        "FA" => "01", // Factura Electrónica de Venta
        "NC" => "91", // Nota Crédito
        "ND" => "92", // Nota Débito
        _ => "01"
    };

    private static string Attr(XElement? el, string name, string defaultValue = "")
        => el?.Attribute(name)?.Value?.Trim() ?? defaultValue;

    private static decimal ParseDecimal(string value)
        => decimal.TryParse(value, NumberStyles.Any, Invariant, out var result) ? result : 0m;

    private static long ParseLong(string value)
        => long.TryParse(value, NumberStyles.Any, Invariant, out var result) ? result : 0L;

    private static DateOnly ParseDate(string value)
        => DateOnly.TryParse(value, Invariant, DateTimeStyles.None, out var result) ? result : DateOnly.MinValue;

    private static TimeOnly ParseTime(string value)
        => TimeOnly.TryParse(value, Invariant, DateTimeStyles.None, out var result) ? result : TimeOnly.MinValue;
}