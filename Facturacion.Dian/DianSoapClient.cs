using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;
using System.Text;
using System.Xml;
using System.Xml.Linq;

namespace Facturacion.Dian;

public class DianResponse
{
    public bool HttpSuccess { get; set; }
    public int HttpStatusCode { get; set; }
    public bool IsValid { get; set; }
    public string StatusCode { get; set; } = string.Empty;
    public string StatusDescription { get; set; } = string.Empty;
    public string StatusMessage { get; set; } = string.Empty;
    public string ZipKey { get; set; } = string.Empty;
    public string XmlDocumentKey { get; set; } = string.Empty;
    public string ApplicationResponseBase64 { get; set; } = string.Empty;
    public List<string> Errors { get; set; } = [];
    public string RawSoapResponse { get; set; } = string.Empty;
}

public class DianSoapClient
{
    private const string UrlHabilitacion = "https://vpfe-hab.dian.gov.co/WcfDianCustomerServices.svc";
    private const string UrlProduccion = "https://vpfe.dian.gov.co/WcfDianCustomerServices.svc";

    private const string SoapNs = "http://www.w3.org/2003/05/soap-envelope";
    private const string WcfNs = "http://wcf.dian.colombia";
    private const string WsaNs = "http://www.w3.org/2005/08/addressing";
    private const string WsseNs = "http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-wssecurity-secext-1.0.xsd";
    private const string WsuNs = "http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-wssecurity-utility-1.0.xsd";
    private const string X509ValueType = "http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-x509-token-profile-1.0#X509v3";
    private const string Base64Encoding = "http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-soap-message-security-1.0#Base64Binary";

    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromSeconds(60) };

    public string BuildSendTestSetAsyncEnvelope(
        string zipFileName,
        string contentBase64,
        string testSetId,
        string certPath,
        string certPassword)
    {
        var body =
            $"<wcf:SendTestSetAsync>" +
            $"<wcf:fileName>{zipFileName}</wcf:fileName>" +
            $"<wcf:contentFile>{contentBase64}</wcf:contentFile>" +
            $"<wcf:testSetId>{testSetId}</wcf:testSetId>" +
            $"</wcf:SendTestSetAsync>";

        return BuildSignedSoapEnvelope(
            UrlHabilitacion,
            "http://wcf.dian.colombia/IWcfDianCustomerServices/SendTestSetAsync",
            body,
            certPath,
            certPassword);
    }

    public string BuildSendBillSyncEnvelope(
        string zipFileName,
        string contentBase64,
        string ambiente,
        string certPath,
        string certPassword)
    {
        var endpoint = ambiente == "1" ? UrlProduccion : UrlHabilitacion;
        var body =
            $"<wcf:SendBillSync>" +
            $"<wcf:fileName>{zipFileName}</wcf:fileName>" +
            $"<wcf:contentFile>{contentBase64}</wcf:contentFile>" +
            $"</wcf:SendBillSync>";

        return BuildSignedSoapEnvelope(
            endpoint,
            "http://wcf.dian.colombia/IWcfDianCustomerServices/SendBillSync",
            body,
            certPath,
            certPassword);
    }

    public string BuildGetStatusZipEnvelope(
        string trackId,
        string ambiente,
        string certPath,
        string certPassword)
    {
        var endpoint = ambiente == "1" ? UrlProduccion : UrlHabilitacion;
        var body =
            $"<wcf:GetStatusZip>" +
            $"<wcf:trackId>{trackId}</wcf:trackId>" +
            $"</wcf:GetStatusZip>";

        return BuildSignedSoapEnvelope(
            endpoint,
            "http://wcf.dian.colombia/IWcfDianCustomerServices/GetStatusZip",
            body,
            certPath,
            certPassword);
    }

    public async Task<DianResponse> SendSoapAsync(string signedSoapEnvelope, string action, string ambiente)
    {
        var endpoint = ambiente == "1" ? UrlProduccion : UrlHabilitacion;

        using var request = new HttpRequestMessage(HttpMethod.Post, endpoint);
        request.Content = new StringContent(signedSoapEnvelope, new UTF8Encoding(false), "application/soap+xml");
        request.Content.Headers.ContentType!.Parameters.Add(new System.Net.Http.Headers.NameValueHeaderValue("action", $"\"{action}\""));

        using var response = await Http.SendAsync(request);
        var rawResponse = await response.Content.ReadAsStringAsync();

        return ParseDianResponse(rawResponse, response.IsSuccessStatusCode, (int)response.StatusCode);
    }

    private static string BuildSignedSoapEnvelope(
        string endpointUrl,
        string soapAction,
        string bodyInnerXml,
        string certPath,
        string certPassword)
    {
        using var cert = X509CertificateLoader.LoadPkcs12FromFile(
            certPath,
            certPassword,
            X509KeyStorageFlags.Exportable | X509KeyStorageFlags.EphemeralKeySet);

        using var rsaKey = cert.GetRSAPrivateKey()
            ?? throw new InvalidOperationException("El certificado no contiene clave privada RSA.");

        var certBase64 = Convert.ToBase64String(cert.RawData);
        var created = DateTime.UtcNow.ToString("yyyy-MM-ddTHH:mm:ss.fffZ");
        var expires = DateTime.UtcNow.AddMinutes(5).ToString("yyyy-MM-ddTHH:mm:ss.fffZ");

        var tsId = $"TS-{Guid.NewGuid():N}";
        var certId = $"X509-{Guid.NewGuid():N}";
        var toId = $"ID-{Guid.NewGuid():N}";

        var xmlTemplate =
            $@"<soap:Envelope xmlns:soap=""{SoapNs}"" xmlns:wcf=""{WcfNs}"" xmlns:wsa=""{WsaNs}"" xmlns:wsse=""{WsseNs}"" xmlns:wsu=""{WsuNs}"">
  <soap:Header>
    <wsse:Security soap:mustUnderstand=""true"">
      <wsu:Timestamp wsu:Id=""{tsId}"">
        <wsu:Created>{created}</wsu:Created>
        <wsu:Expires>{expires}</wsu:Expires>
      </wsu:Timestamp>
      <wsse:BinarySecurityToken EncodingType=""{Base64Encoding}"" ValueType=""{X509ValueType}"" wsu:Id=""{certId}"">{certBase64}</wsse:BinarySecurityToken>
    </wsse:Security>
    <wsa:Action>{soapAction}</wsa:Action>
    <wsa:To wsu:Id=""{toId}"">{endpointUrl}</wsa:To>
  </soap:Header>
  <soap:Body>
    {bodyInnerXml}
  </soap:Body>
</soap:Envelope>";

        var doc = new XmlDocument { PreserveWhitespace = true };
        doc.LoadXml(xmlTemplate);

        // Firmar el nodo <wsa:To> con Exclusive C14N + RSA-SHA256
        var signedXml = new WsuSignedXml(doc) { SigningKey = rsaKey };
        signedXml.SignedInfo.CanonicalizationMethod = SignedXml.XmlDsigExcC14NTransformUrl;
        signedXml.SignedInfo.SignatureMethod = SignedXml.XmlDsigRSASHA256Url;

        var reference = new Reference($"#{toId}")
        {
            DigestMethod = SignedXml.XmlDsigSHA256Url
        };
        reference.AddTransform(new XmlDsigExcC14NTransform());
        signedXml.AddReference(reference);

        // KeyInfo apuntando al BinarySecurityToken
        var secTokenRef = doc.CreateElement("wsse", "SecurityTokenReference", WsseNs);
        var tokenRef = doc.CreateElement("wsse", "Reference", WsseNs);
        tokenRef.SetAttribute("URI", $"#{certId}");
        tokenRef.SetAttribute("ValueType", X509ValueType);
        secTokenRef.AppendChild(tokenRef);

        var keyInfo = new KeyInfo();
        keyInfo.AddClause(new KeyInfoNode(secTokenRef));
        signedXml.KeyInfo = keyInfo;

        signedXml.ComputeSignature();
        var signatureEl = signedXml.GetXml();

        var nsmgr = new XmlNamespaceManager(doc.NameTable);
        nsmgr.AddNamespace("wsse", WsseNs);
        var securityNode = doc.SelectSingleNode("//wsse:Security", nsmgr)!;
        securityNode.AppendChild(doc.ImportNode(signatureEl, true));

        return doc.OuterXml;
    }

    private static DianResponse ParseDianResponse(string rawXml, bool httpSuccess, int statusCode)
    {
        var result = new DianResponse
        {
            HttpSuccess = httpSuccess,
            HttpStatusCode = statusCode,
            RawSoapResponse = rawXml
        };

        try
        {
            var xdoc = XDocument.Parse(rawXml);
            string Find(string localName) =>
                xdoc.Descendants().FirstOrDefault(e => e.Name.LocalName == localName)?.Value?.Trim() ?? string.Empty;

            result.IsValid = bool.TryParse(Find("IsValid"), out var valid) && valid;
            result.StatusCode = Find("StatusCode");
            result.StatusDescription = Find("StatusDescription");
            result.StatusMessage = Find("StatusMessage");
            result.ZipKey = Find("ZipKey");
            result.XmlDocumentKey = Find("XmlDocumentKey");
            result.ApplicationResponseBase64 = Find("XmlBase64Bytes");

            var errorNodes = xdoc.Descendants()
                .Where(e => e.Name.LocalName == "ErrorMessage")
                .SelectMany(e => e.Elements())
                .Select(e => e.Value.Trim())
                .Where(v => !string.IsNullOrEmpty(v));

            result.Errors.AddRange(errorNodes);
        }
        catch (Exception ex)
        {
            result.Errors.Add($"No se pudo parsear la respuesta XML de la DIAN: {ex.Message}");
        }

        return result;
    }
}

internal sealed class WsuSignedXml(XmlDocument document) : SignedXml(document)
{
    public override XmlElement? GetIdElement(XmlDocument? doc, string idValue)
    {
        var el = base.GetIdElement(doc, idValue);
        if (el is not null || doc is null) return el;

        var nsmgr = new XmlNamespaceManager(doc.NameTable);
        nsmgr.AddNamespace("wsu", "http://docs.oasis-open.org/wss/2004/01/oasis-200401-wss-wssecurity-utility-1.0.xsd");
        return doc.SelectSingleNode($"//*[@wsu:Id='{idValue}']", nsmgr) as XmlElement;
    }
}