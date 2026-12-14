using System.Text;
using Facturacion.Adapters.Zeus;
using Facturacion.Dian;
using Facturacion.Domain.Models;

var samplesDir = @"C:\Proyectos\FacturacionElectronica\samples";
var xmlPath = Path.Combine(samplesDir, "FOLIO_026815_FACT_34953_XmlPeticion_INSERT.xml");
var certPath = Path.Combine(samplesDir, "cert_prueba.pfx");
var certPassword = "Prueba1234";

// Cambia a true cuando pongas tu certificado oficial acreditado y credenciales reales de Habilitación DIAN
var enviarADian = false;

var config = new DianConfig
{
    SoftwareId = "00000000-0000-0000-0000-000000000000",
    SoftwarePin = "12345",
    ClaveTecnica = "fc8eac422eba16e22ffd8c6f94b3f40a6e38162c",
    TestSetId = "00000000-0000-0000-0000-000000000000",
    Ambiente = "2" // Habilitación
};

var adapter = new ZeusXmlAdapter();
var factura = adapter.ParseFromFile(xmlPath);

var invoiceBuilder = new UblInvoiceBuilder();
var notesBuilder = new UblNotesBuilder();
var signer = new XadesBesSigner();
var soapClient = new DianSoapClient();

// --- 1. FACTURA ELECTRÓNICA (01) ---
var (ublFactura, cufe, qrUrl) = invoiceBuilder.Build(factura, config);
var facturaFirmada = signer.SignXml(ublFactura, certPath, certPassword);
var zipFactura = DianZipHelper.CreateInvoiceZip(
    facturaFirmada, factura.Emisor.NumeroIdentificacion, factura.Consecutivo, factura.FechaEmision, "fv");

File.WriteAllText(Path.Combine(samplesDir, $"UBL_{factura.NumeroCompleto}_FIRMADO.xml"), facturaFirmada);
Console.WriteLine($"[FACTURA 01] {factura.NumeroCompleto} | CUFE: {cufe[..16]}... | ZIP: {zipFactura.ZipFileName}");

if (enviarADian)
{
    await EnviarYConsultarAsync(soapClient, zipFactura.ZipFileName, zipFactura.ContentBase64, config, certPath, certPassword);
}

// --- 2. NOTA CRÉDITO (91) REFERENCIANDO LA FACTURA ---
var notaCredito = adapter.ParseFromFile(xmlPath);
notaCredito.Prefijo = "NC";
notaCredito.Consecutivo = "1";
notaCredito.NumeroCompleto = "NC1";

var refNc = new NotaReferencia
{
    NumeroFactura = factura.NumeroCompleto,
    CufeFactura = cufe,
    FechaFactura = factura.FechaEmision,
    CodigoConcepto = "2",
    DescripcionConcepto = "Anulación de factura electrónica"
};

var (ublNc, cudeNc, _) = notesBuilder.BuildCreditNote(notaCredito, refNc, config);
var ncFirmada = signer.SignXml(ublNc, certPath, certPassword);
var zipNc = DianZipHelper.CreateInvoiceZip(
    ncFirmada, notaCredito.Emisor.NumeroIdentificacion, notaCredito.Consecutivo, notaCredito.FechaEmision, "nc");

File.WriteAllText(Path.Combine(samplesDir, "UBL_NC1_FIRMADO.xml"), ncFirmada);
Console.WriteLine($"[NOTA CR 91] {notaCredito.NumeroCompleto} | CUDE: {cudeNc[..16]}... | ZIP: {zipNc.ZipFileName}");

if (enviarADian)
{
    await EnviarYConsultarAsync(soapClient, zipNc.ZipFileName, zipNc.ContentBase64, config, certPath, certPassword);
}

// --- 3. NOTA DÉBITO (92) REFERENCIANDO LA FACTURA ---
var notaDebito = adapter.ParseFromFile(xmlPath);
notaDebito.Prefijo = "ND";
notaDebito.Consecutivo = "1";
notaDebito.NumeroCompleto = "ND1";

var refNd = new NotaReferencia
{
    NumeroFactura = factura.NumeroCompleto,
    CufeFactura = cufe,
    FechaFactura = factura.FechaEmision,
    CodigoConcepto = "3",
    DescripcionConcepto = "Cambio del valor"
};

var (ublNd, cudeNd, _) = notesBuilder.BuildDebitNote(notaDebito, refNd, config);
var ndFirmada = signer.SignXml(ublNd, certPath, certPassword);
var zipNd = DianZipHelper.CreateInvoiceZip(
    ndFirmada, notaDebito.Emisor.NumeroIdentificacion, notaDebito.Consecutivo, notaDebito.FechaEmision, "nd");

File.WriteAllText(Path.Combine(samplesDir, "UBL_ND1_FIRMADO.xml"), ndFirmada);
Console.WriteLine($"[NOTA DB 92] {notaDebito.NumeroCompleto} | CUDE: {cudeNd[..16]}... | ZIP: {zipNd.ZipFileName}");

if (enviarADian)
{
    await EnviarYConsultarAsync(soapClient, zipNd.ZipFileName, zipNd.ContentBase64, config, certPath, certPassword);
}

Console.WriteLine("\n=== MOTOR LISTO PARA SET DE PRUEBAS DIAN ===");

static async Task EnviarYConsultarAsync(
    DianSoapClient client,
    string zipName,
    string zipBase64,
    DianConfig config,
    string certPath,
    string certPassword)
{
    Console.WriteLine($"  -> Enviando {zipName} a DIAN Habilitación...");
    var sendEnvelope = client.BuildSendTestSetAsyncEnvelope(zipName, zipBase64, config.TestSetId, certPath, certPassword);
    var sendResp = await client.SendSoapAsync(
        sendEnvelope,
        "http://wcf.dian.colombia/IWcfDianCustomerServices/SendTestSetAsync",
        config.Ambiente);

    Console.WriteLine($"     HTTP: {sendResp.HttpStatusCode} | ZipKey: {sendResp.ZipKey}");
    if (string.IsNullOrWhiteSpace(sendResp.ZipKey))
    {
        Console.WriteLine($"     Respuesta cruda: {sendResp.RawSoapResponse}");
        return;
    }

    // Esperar 3 segundos para que la DIAN procese el lote asíncrono
    await Task.Delay(3000);

    var statusEnvelope = client.BuildGetStatusZipEnvelope(sendResp.ZipKey, config.Ambiente, certPath, certPassword);
    var statusResp = await client.SendSoapAsync(
        statusEnvelope,
        "http://wcf.dian.colombia/IWcfDianCustomerServices/GetStatusZip",
        config.Ambiente);

    Console.WriteLine($"     IsValid: {statusResp.IsValid} | Code: {statusResp.StatusCode} | {statusResp.StatusDescription}");
    foreach (var err in statusResp.Errors)
        Console.WriteLine($"     [REGLA DIAN] {err}");
}