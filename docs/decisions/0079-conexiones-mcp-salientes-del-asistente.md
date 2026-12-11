# ADR 0079 · Conexiones MCP salientes del Asistente de Inicio (`MCP-Cliente`)

**Estado:** aceptada el 2026-12-08 por el usuario (`KAN-476`). Se programa después del servidor MCP entrante (`KAN-341`, [ADR 0074](0074-ia-integral-reportes-y-mcp.md)) y una vez aprobados sus tableros en el lienzo.

## Contexto

- Con `KAN-335` y `KAN-341`, cada organización expone sus capacidades internas al Asistente y a clientes MCP externos, pero las organizaciones también necesitan consultar desde el Asistente de Inicio herramientas de lectura alojadas en servidores MCP externos propios o de terceros.
- Conectar un servidor externo desde la Api introduce cuatro riesgos en el multitenant: SSRF hacia la red interna de Azure Container Apps (Redis, PostgreSQL, IMDS), agotamiento del pool `App = 10` si una llamada remota lenta corre dentro de una transacción abierta, mutación silenciosa de definiciones de herramientas (*rug pull*) y exfiltración en el mismo turno de datos sensibles leídos de herramientas internas ([ADR 0064](0064-reglas-de-toda-la-ia.md)).

## Decisión

- **Módulo y gobierno:** las conexiones viven bajo el módulo quitable `mcp-client` (apagado por defecto en `TenantFeatures`, [ADR 0069](0069-modulos-y-suscripciones.md)). Las administra la organización con el permiso `mcp.manage`, y también Plataforma a pedido con motivo, `ITenantScope.Enter` y `SecurityEvent`.
- **Alcance por organización o empresa:** cada conexión (`ITenantOwned`, `FORCE RLS`, `prevent_tenant_change`) puede habilitarse para toda la organización o atarse a una empresa puntual (`CompanyId`), exigiendo en el turno que quien consulta tenga acceso efectivo a esa empresa ([ADR 0034](README.md)). El secreto o encabezado de autenticación se guarda cifrado con un protector propio del módulo y nadie lo vuelve a ver.
- **Transporte seguro y fuera del pool de PostgreSQL:** solo `https://` hacia hosts públicos validados con `ExternalHttpClientExtensions` (`KAN-458`) y `SocketsHttpHandler.ConnectCallback` que resuelve DNS y bloquea rangos privados, loopback, link-local, metadata cloud y dominios de la plataforma, sin redirecciones ni credenciales internas. Toda invocación remota corre **fuera** de `CapabilityReadOnlyScope` y de cualquier transacción de `ApplicationDbContext` (`RequireNoTransaction`).
- **Herramientas de lectura selladas y aislamiento del turno:** al probar o sincronizar la conexión, el administrador aprueba las herramientas de lectura y el servidor sella su `SchemaSha256`; si el servidor remoto cambia el esquema sin re-aprobación, la invocación se rechaza. En un turno que habilita herramientas MCP externas no se exponen herramientas internas marcadas con `ReadsSensitiveInternalData` (`ADR 0064`).

## Consecuencias

- **Back:** módulo `Modules/McpClient/` (`Domain`, `Application`, `Infrastructure`, `Api`), permiso `mcp.manage` en catálogo y resources es/en, migración con `FORCE RLS`, cliente Streamable HTTP sin estado con guardia anti-SSRF y tests de aislamiento y pool `App = 10`.
- **Front y Lienzo:** «Multitenant · Diseño» dibuja los tableros de conexiones MCP en Configuración de la organización y en la ficha de la organización en Plataforma antes de programar el front.
