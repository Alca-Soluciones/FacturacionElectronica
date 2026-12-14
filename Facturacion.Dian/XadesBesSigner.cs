using System.Numerics;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Security.Cryptography.Xml;
using System.Text;
using System.Xml;

namespace Facturacion.Dian;

public class XadesBesSigner
{
    private const string XadesNs = "http://uri.etsi.org/01903/v1.3.2#";
    private const string DsNs = "http://www.w3.org/2000/09/xmldsig#";
    private const string ExtNs = "urn:oasis:names:specification:ubl:schema:xsd:CommonExtensionComponents-2";

    // Política de firma oficial DIAN v2
    private const string DianPolicyUrl = "https://facturaelectronica.dian.gov.co/politicadefirma/v2/politicadefirmav2.pdf";
    private const string DianPolicyHashBase64 = "dMoMvtcG5aIzgYo0tIsSQeVJBDnUnfSOfBpxXrmor0Y=";

    public string SignXml(string ublXmlContent, string certificatePath, string certificatePassword)
    {
        using var cert = X509CertificateLoader.LoadPkcs12FromFile(
            certificatePath,
            certificatePassword,
            X509KeyStorageFlags.Exportable | X509KeyStorageFlags.EphemeralKeySet);

        using var rsaKey = cert.GetRSAPrivateKey()
            ?? throw new InvalidOperationException("El certificado no contiene una clave privada RSA válida.");

        var doc = new XmlDocument { PreserveWhitespace = true };
        doc.LoadXml(ublXmlContent);

        var signatureId = $"xmldsig-{Guid.NewGuid()}";
        var keyInfoId = $"{signatureId}-keyinfo";
        var signedPropsId = $"{signatureId}-signedprops";
        var sigValueId = $"{signatureId}-sigvalue";

        // 1. Construir el bloque XAdES QualifyingProperties / SignedProperties
        var qualifyingProps = BuildQualifyingProperties(doc, cert, signatureId, signedPropsId);

        // 2. Configurar SignedXml personalizado para resolver referencias internas (KeyInfo y SignedProperties)
        var signedXml = new DianSignedXml(doc)
        {
            SigningKey = rsaKey
        };

        signedXml.Signature.Id = signatureId;
        signedXml.SignedInfo.CanonicalizationMethod = SignedXml.XmlDsigC14NTransformUrl;
        signedXml.SignedInfo.SignatureMethod = SignedXml.XmlDsigRSASHA256Url;

        // KeyInfo con el certificado público
        var keyInfo = new KeyInfo { Id = keyInfoId };
        keyInfo.AddClause(new KeyInfoX509Data(cert));
        signedXml.KeyInfo = keyInfo;

        // Agregar QualifyingProperties como <ds:Object>
        var dataObject = new DataObject { Data = qualifyingProps.SelectNodes(".")! };
        signedXml.AddObject(dataObject);

        // Referencia 1: Documento completo (Enveloped)
        var docRef = new Reference("")
        {
            Id = $"{signatureId}-ref0",
            DigestMethod = SignedXml.XmlDsigSHA256Url
        };
        docRef.AddTransform(new XmlDsigEnvelopedSignatureTransform());
        signedXml.AddReference(docRef);

        // Referencia 2: KeyInfo
        var keyInfoRef = new Reference($"#{keyInfoId}")
        {
            DigestMethod = SignedXml.XmlDsigSHA256Url
        };
        signedXml.AddReference(keyInfoRef);

        // Referencia 3: SignedProperties (XAdES-BES)
        var signedPropsRef = new Reference($"#{signedPropsId}")
        {
            Type = "http://uri.etsi.org/01903#SignedProperties",
            DigestMethod = SignedXml.XmlDsigSHA256Url
        };
        signedPropsRef.AddTransform(new XmlDsigC14NTransform());
        signedXml.AddReference(signedPropsRef);

        // 3. Calcular la firma criptográfica
        signedXml.ComputeSignature();

        var signatureElement = signedXml.GetXml();

        // Asignar Id al nodo <SignatureValue> (requerido por validadores XAdES)
        var sigValueNode = signatureElement.GetElementsByTagName("SignatureValue", DsNs)[0] as XmlElement;
        sigValueNode?.SetAttribute("Id", sigValueId);

        // 4. Insertar la firma en el segundo <ext:ExtensionContent />
        var nsmgr = new XmlNamespaceManager(doc.NameTable);
        nsmgr.AddNamespace("ext", ExtNs);

        var extensionContents = doc.SelectNodes("//ext:UBLExtensions/ext:UBLExtension/ext:ExtensionContent", nsmgr);
        if (extensionContents is null || extensionContents.Count < 2)
        {
            throw new InvalidOperationException("El XML UBL no contiene el segundo bloque <ext:ExtensionContent> para la firma.");
        }

        var signatureTarget = extensionContents[1]!;
        signatureTarget.AppendChild(doc.ImportNode(signatureElement, true));

        // 5. Retornar XML en UTF-8 sin BOM conservando espacios exactos
        using var ms = new MemoryStream();
        using (var writer = new XmlTextWriter(ms, new UTF8Encoding(encoderShouldEmitUTF8Identifier: false)))
        {
            doc.Save(writer);
        }

        return Encoding.UTF8.GetString(ms.ToArray());
    }

    private static XmlElement BuildQualifyingProperties(
        XmlDocument doc,
        X509Certificate2 cert,
        string signatureId,
        string signedPropsId)
    {
        var certHashBase64 = Convert.ToBase64String(SHA256.HashData(cert.RawData));
        var serialDecimal = new BigInteger(cert.GetSerialNumber(), isUnsigned: true, isBigEndian: false).ToString();

        // Hora de firma en zona horaria de Colombia (UTC-5)
        var colombiaTime = DateTimeOffset.UtcNow.ToOffset(TimeSpan.FromHours(-5));
        var signingTime = colombiaTime.ToString("yyyy-MM-ddTHH:mm:ss.fffzzz");

        var qp = doc.CreateElement("xades", "QualifyingProperties", XadesNs);
        qp.SetAttribute("Target", $"#{signatureId}");

        var sp = doc.CreateElement("xades", "SignedProperties", XadesNs);
        sp.SetAttribute("Id", signedPropsId);
        qp.AppendChild(sp);

        var ssp = doc.CreateElement("xades", "SignedSignatureProperties", XadesNs);
        sp.AppendChild(ssp);

        // SigningTime
        var st = doc.CreateElement("xades", "SigningTime", XadesNs);
        st.InnerText = signingTime;
        ssp.AppendChild(st);

        // SigningCertificate
        var sc = doc.CreateElement("xades", "SigningCertificate", XadesNs);
        var certEl = doc.CreateElement("xades", "Cert", XadesNs);

        var certDigest = doc.CreateElement("xades", "CertDigest", XadesNs);
        var digestMethod = doc.CreateElement("ds", "DigestMethod", DsNs);
        digestMethod.SetAttribute("Algorithm", SignedXml.XmlDsigSHA256Url);
        var digestValue = doc.CreateElement("ds", "DigestValue", DsNs);
        digestValue.InnerText = certHashBase64;
        certDigest.AppendChild(digestMethod);
        certDigest.AppendChild(digestValue);

        var issuerSerial = doc.CreateElement("xades", "IssuerSerial", XadesNs);
        var issuerName = doc.CreateElement("ds", "X509IssuerName", DsNs);
        issuerName.InnerText = cert.Issuer;
        var serialNumber = doc.CreateElement("ds", "X509SerialNumber", DsNs);
        serialNumber.InnerText = serialDecimal;
        issuerSerial.AppendChild(issuerName);
        issuerSerial.AppendChild(serialNumber);

        certEl.AppendChild(certDigest);
        certEl.AppendChild(issuerSerial);
        sc.AppendChild(certEl);
        ssp.AppendChild(sc);

        // SignaturePolicyIdentifier (Política DIAN v2)
        var spi = doc.CreateElement("xades", "SignaturePolicyIdentifier", XadesNs);
        var spId = doc.CreateElement("xades", "SignaturePolicyId", XadesNs);

        var sigPolId = doc.CreateElement("xades", "SigPolicyId", XadesNs);
        var identifier = doc.CreateElement("xades", "Identifier", XadesNs);
        identifier.InnerText = DianPolicyUrl;
        var description = doc.CreateElement("xades", "Description", XadesNs);
        description.InnerText = "Política de firma para facturas electrónicas de la República de Colombia.";
        sigPolId.AppendChild(identifier);
        sigPolId.AppendChild(description);

        var sigPolHash = doc.CreateElement("xades", "SigPolicyHash", XadesNs);
        var polDigestMethod = doc.CreateElement("ds", "DigestMethod", DsNs);
        polDigestMethod.SetAttribute("Algorithm", SignedXml.XmlDsigSHA256Url);
        var polDigestValue = doc.CreateElement("ds", "DigestValue", DsNs);
        polDigestValue.InnerText = DianPolicyHashBase64;
        sigPolHash.AppendChild(polDigestMethod);
        sigPolHash.AppendChild(polDigestValue);

        spId.AppendChild(sigPolId);
        spId.AppendChild(sigPolHash);
        spi.AppendChild(spId);
        ssp.AppendChild(spi);

        // SignerRole
        var signerRole = doc.CreateElement("xades", "SignerRole", XadesNs);
        var claimedRoles = doc.CreateElement("xades", "ClaimedRoles", XadesNs);
        var claimedRole = doc.CreateElement("xades", "ClaimedRole", XadesNs);
        claimedRole.InnerText = "supplier";
        claimedRoles.AppendChild(claimedRole);
        signerRole.AppendChild(claimedRoles);
        ssp.AppendChild(signerRole);

        return qp;
    }
}

/// <summary>
/// Extiende SignedXml para resolver atributos Id dentro de KeyInfo y xades:SignedProperties.
/// </summary>
internal sealed class DianSignedXml(XmlDocument document) : SignedXml(document)
{
    public override XmlElement? GetIdElement(XmlDocument? document, string idValue)
    {
        var element = base.GetIdElement(document, idValue);
        if (element is not null) return element;

        if (KeyInfo is not null && string.Equals(KeyInfo.Id, idValue, StringComparison.Ordinal))
        {
            return KeyInfo.GetXml();
        }

        foreach (DataObject dataObject in m_signature.ObjectList)
        {
            if (dataObject.Data is null) continue;
            foreach (XmlNode node in dataObject.Data)
            {
                if (node is not XmlElement el) continue;
                var found = el.SelectSingleNode($"//*[@Id='{idValue}']") as XmlElement;
                if (found is not null) return found;
            }
        }

        return null;
    }
}