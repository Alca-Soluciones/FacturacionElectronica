Gap in the ecosystem: Electronic invoicing with Colombia’s tax authority (DIAN) is legally mandatory for businesses, yet the ecosystem is dominated by expensive, closed-source SaaS platforms and rigid third-party providers (Proveedores Tecnológicos). Developers and small-to-midsize businesses—particularly in hospitality and retail—lack a modern, open-source, developer-friendly engine to connect directly to DIAN without vendor lock-in.

What the project delivers: FacturacionElectronica is an open-source, multi-tenant electronic invoicing engine built in C# and .NET 8. It transforms external XML data into UBL 2.1 compliant documents and handles the most complex, error-prone parts of Colombian tax compliance out of the box:

CUFE generation using SHA-384 hashing.

XAdES-BES digital signature management, allowing each tenant to securely manage their own digital certificates and configuration.

Direct SOAP transmission and response handling with DIAN web services.

Who depends on it & roadmap: The project is built for local businesses, independent developers, and software integrators who need custom billing pipelines without paying per-invoice intermediaries. It is currently in active development [optional: add your commit count, active clients, or pilot deployments here] and serves as the foundational billing engine for a broader upcoming open-source PMS (Property Management System) and POS suite.
