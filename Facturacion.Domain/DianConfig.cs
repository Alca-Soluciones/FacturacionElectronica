namespace Facturacion.Domain.Models;

public class DianConfig
{
    public string SoftwareId { get; set; } = string.Empty;
    public string SoftwarePin { get; set; } = string.Empty;
    public string ClaveTecnica { get; set; } = string.Empty;
    public string TestSetId { get; set; } = string.Empty; // Solo para Habilitación
    public string Ambiente { get; set; } = "2";           // "1" = Producción, "2" = Habilitación
}