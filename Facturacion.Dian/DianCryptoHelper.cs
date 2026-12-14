using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Facturacion.Domain.Models;

namespace Facturacion.Dian;

public static class DianCryptoHelper
{
    private static readonly CultureInfo Inv = CultureInfo.InvariantCulture;

    public static string CalcularCufe(FacturaCanonica factura, DianConfig config)
    {
        var numFac = factura.NumeroCompleto;
        var fecFac = factura.FechaEmision.ToString("yyyy-MM-dd", Inv);
        var horFac = $"{factura.HoraEmision:HH:mm:ss}-05:00";
        var valFac = factura.Totales.LineExtensionAmount.ToString("0.00", Inv);

        // Sumar los 3 impuestos obligatorios en la fórmula del CUFE (01=IVA, 04=INC, 03=ICA)
        var valImp1 = SumarImpuesto(factura, "01").ToString("0.00", Inv);
        var valImp2 = SumarImpuesto(factura, "04").ToString("0.00", Inv);
        var valImp3 = SumarImpuesto(factura, "03").ToString("0.00", Inv);

        var valTot = factura.Totales.PayableAmount.ToString("0.00", Inv);
        var nitFe = factura.Emisor.NumeroIdentificacion;
        var numAdq = factura.Cliente.NumeroIdentificacion;
        var clTec = config.ClaveTecnica;
        var tipoAmbiente = config.Ambiente;

        // Cadena exacta exigida por el Anexo Técnico 1.9
        var cadenaCufe =
            $"{numFac}{fecFac}{horFac}{valFac}" +
            $"01{valImp1}04{valImp2}03{valImp3}" +
            $"{valTot}{nitFe}{numAdq}{clTec}{tipoAmbiente}";

        return ComputeSha384Hex(cadenaCufe);
    }

    public static string CalcularSoftwareSecurityCode(string softwareId, string pin, string numeroFactura)
    {
        return ComputeSha384Hex($"{softwareId}{pin}{numeroFactura}");
    }

    public static string GenerarUrlQr(string cufe, string ambiente)
    {
        var baseUrl = ambiente == "1"
            ? "https://catalogo-vpfe.dian.gov.co/document/searchqr?documentkey="
            : "https://catalogo-vpfe-hab.dian.gov.co/document/searchqr?documentkey=";

        return $"{baseUrl}{cufe}";
    }

    private static decimal SumarImpuesto(FacturaCanonica factura, string codigoTributo)
    {
        return factura.Lineas
            .SelectMany(l => l.Impuestos)
            .Where(i => i.CodigoTributo == codigoTributo)
            .Sum(i => i.Valor);
    }

    private static string ComputeSha384Hex(string input)
    {
        var bytes = SHA384.HashData(Encoding.UTF8.GetBytes(input));
        return Convert.ToHexString(bytes).ToLowerInvariant();
    }

public static string CalcularCude(FacturaCanonica nota, DianConfig config)
    {
        var numDoc = nota.NumeroCompleto;
        var fecDoc = nota.FechaEmision.ToString("yyyy-MM-dd", Inv);
        var horDoc = $"{nota.HoraEmision:HH:mm:ss}-05:00";
        var valDoc = nota.Totales.LineExtensionAmount.ToString("0.00", Inv);

        var valImp1 = SumarImpuesto(nota, "01").ToString("0.00", Inv);
        var valImp2 = SumarImpuesto(nota, "04").ToString("0.00", Inv);
        var valImp3 = SumarImpuesto(nota, "03").ToString("0.00", Inv);

        var valTot = nota.Totales.PayableAmount.ToString("0.00", Inv);
        var nitFe = nota.Emisor.NumeroIdentificacion;
        var numAdq = nota.Cliente.NumeroIdentificacion;
        var pin = config.SoftwarePin;
        var tipoAmbiente = config.Ambiente;

        var cadenaCude =
            $"{numDoc}{fecDoc}{horDoc}{valDoc}" +
            $"01{valImp1}04{valImp2}03{valImp3}" +
            $"{valTot}{nitFe}{numAdq}{pin}{tipoAmbiente}";

        return ComputeSha384Hex(cadenaCude);
    }
}