namespace Facturacion.Domain.Models;

public class NotaReferencia
{
    public string NumeroFactura { get; set; } = string.Empty; // Ej: SETP990000001
    public string CufeFactura { get; set; } = string.Empty;
    public DateOnly FechaFactura { get; set; }
    public string CodigoConcepto { get; set; } = "2";         // NC: 2 = Anulación | ND: 3 = Cambio de valor
    public string DescripcionConcepto { get; set; } = "Anulación de factura electrónica";
}