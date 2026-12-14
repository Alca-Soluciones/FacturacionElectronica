namespace Facturacion.Dian;

public static class DaneCatalog
{
    private static readonly Dictionary<string, string> Departamentos = new(StringComparer.OrdinalIgnoreCase)
    {
        ["05"] = "ANTIOQUIA",
        ["08"] = "ATLANTICO",
        ["11"] = "BOGOTA, D.C.",
        ["13"] = "BOLIVAR",
        ["15"] = "BOYACA",
        ["17"] = "CALDAS",
        ["18"] = "CAQUETA",
        ["19"] = "CAUCA",
        ["20"] = "CESAR",
        ["23"] = "CORDOBA",
        ["25"] = "CUNDINAMARCA",
        ["27"] = "CHOCO",
        ["41"] = "HUILA",
        ["44"] = "LA GUAJIRA",
        ["47"] = "MAGDALENA",
        ["50"] = "META",
        ["52"] = "NARIÑO",
        ["54"] = "NORTE DE SANTANDER",
        ["63"] = "QUINDIO",
        ["66"] = "RISARALDA",
        ["68"] = "SANTANDER",
        ["70"] = "SUCRE",
        ["73"] = "TOLIMA",
        ["76"] = "VALLE DEL CAUCA",
        ["81"] = "ARAUCA",
        ["85"] = "CASANARE",
        ["86"] = "PUTUMAYO",
        ["88"] = "ARCHIPIELAGO DE SAN ANDRES",
        ["91"] = "AMAZONAS",
        ["94"] = "GUAINIA",
        ["95"] = "GUAVIARE",
        ["97"] = "VAUPES",
        ["99"] = "VICHADA"
    };

    public static string ResolverDepartamento(string codigoDepartamento, string nombreActual)
    {
        if (!string.IsNullOrWhiteSpace(nombreActual))
            return nombreActual.Trim();

        var codigo = codigoDepartamento.Trim().PadLeft(2, '0');
        return Departamentos.TryGetValue(codigo, out var nombre) ? nombre : string.Empty;
    }
}