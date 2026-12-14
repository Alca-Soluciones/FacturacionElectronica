namespace Facturacion.Domain.Models;

public class FacturaCanonica
{
    // Identificación y cabecera
    public string NumeroCompleto { get; set; } = string.Empty; // Ej: FE34953
    public string Prefijo { get; set; } = string.Empty;        // Ej: FE
    public string Consecutivo { get; set; } = string.Empty;    // Ej: 34953
    public DateOnly FechaEmision { get; set; }
    public TimeOnly HoraEmision { get; set; }
    public DateOnly FechaVencimiento { get; set; }
    public string Moneda { get; set; } = "COP";
    public string TipoDocumentoDian { get; set; } = "01";      // 01 = Factura de Venta
    public string TipoOperacion { get; set; } = "10";          // 10 = Estándar
    public string FormaDePago { get; set; } = "1";             // 1 = Contado, 2 = Crédito
    public string Ambiente { get; set; } = "2";                // 1 = Producción, 2 = Habilitación
    public string Observaciones { get; set; } = string.Empty;

    // Bloques principales
    public ResolucionInfo Resolucion { get; set; } = new();
    public Tercero Emisor { get; set; } = new();
    public Tercero Cliente { get; set; } = new();
    public List<MedioPago> MediosDePago { get; set; } = [];
    public List<LineaFactura> Lineas { get; set; } = [];
    public TotalesFactura Totales { get; set; } = new();

    // Datos extra para el PDF (Folio, Noches, Llegada, Salida, ValorEnLetras, etc.)
    public Dictionary<string, string> DatosRepresentacionGrafica { get; set; } = new(StringComparer.OrdinalIgnoreCase);
}

public class ResolucionInfo
{
    public string NumeroResolucion { get; set; } = string.Empty;
    public DateOnly FechaInicio { get; set; }
    public DateOnly FechaFin { get; set; }
    public string Prefijo { get; set; } = string.Empty;
    public long ConsecutivoInicial { get; set; }
    public long ConsecutivoFinal { get; set; }
}

public class Tercero
{
    public string TipoPersona { get; set; } = "1";             // 1 = Jurídica, 2 = Natural
    public string TipoIdentificacion { get; set; } = "31";     // 31 = NIT, 13 = CC, etc.
    public string NumeroIdentificacion { get; set; } = string.Empty;
    public string DigitoVerificacion { get; set; } = string.Empty;
    public string RazonSocial { get; set; } = string.Empty;
    public string NombreComercial { get; set; } = string.Empty;
    public string TipoRegimen { get; set; } = string.Empty;    // 48 = Resp. IVA, 49 = No Resp.
    public string Email { get; set; } = string.Empty;
    public string CodigoTributo { get; set; } = "01";
    public string NombreTributo { get; set; } = "IVA";
    public List<string> ObligacionesFiscales { get; set; } = [];
    public Direccion Direccion { get; set; } = new();
}

public class Direccion
{
    public string CodigoMunicipio { get; set; } = string.Empty;
    public string NombreCiudad { get; set; } = string.Empty;
    public string CodigoDepartamento { get; set; } = string.Empty;
    public string NombreDepartamento { get; set; } = string.Empty;
    public string CodigoPostal { get; set; } = string.Empty;
    public string DireccionTexto { get; set; } = string.Empty;
    public string CodigoPais { get; set; } = "CO";
    public string NombrePais { get; set; } = "Colombia";
}

public class MedioPago
{
    public string FormaDePago { get; set; } = "1";
    public string CodigoMedioPago { get; set; } = "10";        // 48 = TC, ZZZ = Acuerdo mutuo
    public DateOnly FechaVencimiento { get; set; }
    public decimal Valor { get; set; }
}

public class LineaFactura
{
    public int NumeroLinea { get; set; }
    public string CodigoArticulo { get; set; } = string.Empty;
    public string CodigoEstandar { get; set; } = "999";        // 999 = Estándar de adopción del contribuyente
    public string Descripcion { get; set; } = string.Empty;
    public decimal Cantidad { get; set; }
    public string UnidadMedida { get; set; } = "94";           // 94 = Unidad
    public decimal PrecioUnitario { get; set; }                // Valor unitario real (corregido)
    public decimal SubTotalLinea { get; set; }                 // Cantidad * PrecioUnitario - Descuentos
    public decimal ValorDescuento { get; set; }
    public List<ImpuestoLinea> Impuestos { get; set; } = [];
}

public class ImpuestoLinea
{
    public string CodigoTributo { get; set; } = "01";          // 01 = IVA, 04 = INC
    public string Nombre { get; set; } = "IVA";
    public decimal BaseImponible { get; set; }
    public decimal Porcentaje { get; set; }
    public decimal Valor { get; set; }
}

public class TotalesFactura
{
    public decimal LineExtensionAmount { get; set; }           // Bruto (suma de subtotales de línea)
    public decimal TaxExclusiveAmount { get; set; }            // Base imponible total
    public decimal TaxInclusiveAmount { get; set; }            // Bruto + Impuestos
    public decimal TotalImpuestos { get; set; }
    public decimal TotalDescuentos { get; set; }
    public decimal TotalCargos { get; set; }
    public decimal PayableAmount { get; set; }                 // Total general a pagar
}