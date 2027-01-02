---
title: "ADR 0074 · Un solo núcleo y tres canales: cobertura total de ABMs, reportes semánticos y servidor MCP"
sidebarTitle: "Un núcleo, tres canales"
icon: "clock"
---

<Info>
**Estado:** enmendada · **Programada:** parcial · **Aceptada:** 2026-12-03
</Info>

## Contexto

- El producto apunta a que el chat principal ([Asistente](/features/asistente), [ADR 0048](/decisions/0048-asistente)) no sea un accesorio lateral, sino un canal de primera clase capaz de operar todos los ABMs del sistema (crear, editar, dar de baja, reactivar y eliminar), responder preguntas sobre la operación real de la organización, armar reportes a pedido y convivir con sistemas externos conectados por MCP o integraciones máquina a máquina.
- Hoy existen 19 herramientas puntuales de lectura (`IAssistantTool`) y solo 3 fuentes de acciones (`OrganizationUserActionSource`, `RoleActionSource` y `FormCatalogActionSource` sobre opciones). Todavía faltan las fuentes de acción de áreas ya cerradas (Empresas, Página pública, Configuración y dominios, WhatsApp Contactos/Equipos/Plantillas/Difusiones y cabecera/campos de Catálogos), no existe un motor de consultas analíticas ni reportes dinámicos, y no hay servidor MCP ni credenciales de integración por organización.
- Si estas capacidades se dejan para el final del proyecto en lugar de construirse a la par de cada etapa (`E14` en adelante), integrarlas después obliga a reabrir todas las áreas cerradas y tienta a duplicar validaciones, filtros de organización o reglas de permisos fuera de `Application`.
- Además, el usuario pidió explícitamente que ninguna decisión arquitectónica quede suelta sin referencias: debe quedar enlazada en el arnés vivo ([`AGENTS.md`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/AGENTS.md), [índice de decisiones](/decisions/index), [hoja de ruta](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/plan-de-desarrollo.md), [`agregar-un-area.md`](/guides/agregar-un-area) y [`/plan-etapa`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/.agents/skills/plan-etapa/SKILL.md)), respaldada por una skill guardián ([`/arquitectura-ia`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/.agents/skills/arquitectura-ia/SKILL.md)), un test de arquitectura y tickets concretos en Jira.

## Decisión

### 1. Principio rector: un solo núcleo en `Application`, tres canales delgados sin duplicar código

Toda regla de negocio, validación (`IRequestValidator`), autorización viva (`IPermissionService`), aislamiento por organización (`ITenantOwned`, `IPublishedByBusiness`, `IConsumerBusinessShared` + PostgreSQL `FORCE RLS`), concurrencia optimista (`IVersioned` / `xmin`), idempotencia (`[Idempotent]` / `Idempotency-Key`), auditoría (`AuditTrailInterceptor` / `SecurityEvent`) y guardado (`IUnitOfWork.ExecuteInTransactionAsync`) vive **una sola vez en `Domain` y `Application`**, respetando estrictamente Clean Architecture, SOLID y cero duplicación (`DuplicateCodeTests` en 0).

Los **tres canales de entrada** actúan como adaptadores delgados (*Ports & Adapters*) sobre los mismos `I<X>Service` y lectores del núcleo:

1. **Canal Web SPA (`Api/Controllers`):** rutas HTTP para personas autenticadas con OIDC (`client_id = web`).
2. **Canal Asistente conversacional interno (`Modules/Assistant`):** responde preguntas y arma reportes leyendo en modo `READ ONLY`, y prepara altas, ediciones, bajas reversibles, reactivaciones y borrados mediante `IAssistantActionSource` ([ADR 0068](/decisions/0068-acciones-del-asistente)), para que la persona confirme en la pantalla de siempre y guarde la ruta HTTP de siempre.
3. **Canal MCP e Integraciones externas M2M (`Modules/Integrations` / borde MCP en `Api`):** expone herramientas y recursos MCP (`tools/list`, `tools/call`, `resources/list`, `resources/read`) y llamadas máquina a máquina autenticadas por organización, invocando los mismos `I<X>Service`, validadores, cuotas y auditoría sin reescribir lógica.

### 2. Pilar 1 · Cobertura 100 % de ABMs en el Asistente (`IAssistantActionSource`)

1. **Paridad obligatoria por etapa:** toda pantalla del acceso Empresa (y, cuando corresponda, Personal o Plataforma) que cree, edite, dé de baja, reactive, elimine o importe datos debe declarar sus acciones en un `<Área>ActionSource` del núcleo (`Application/Interfaces/Integrations/Assistant/IAssistantActionSource`), siguiendo la receta de [agregar una acción](/guides/agregar-una-accion-al-asistente) y la [ADR 0068](/decisions/0068-acciones-del-asistente), sin escribir código de IA por formulario.
2. **Reglas de seguridad invariables en los ABMs asistidos:**
   - el alcance de preparación corre siempre en solo lectura (`IReadOnlyScope`), sin abrir `IUnitOfWork` ni mutar estado;
   - la organización sale únicamente del claim firmado `tenant_id` y todas las lecturas de prellenado corren bajo `FORCE RLS` (un recurso o `companyId` de otra organización responde 404, jamás 403 ni filtra nombres);
   - antes de mostrar o preparar una acción se verifica el permiso vivo de la ruta (`IPermissionService.HasPermissionAsync` / `HasCompanyPermissionAsync`) y, en usuarios/roles/operadores, la regla «nadie da lo que no tiene» ([ADR 0061](/decisions/0061-nadie-da-lo-que-no-tiene));
   - la confirmación final la ejecuta siempre la persona en la pantalla real, enviando `version` (`xmin`) e `Idempotency-Key` a la ruta estándar.
3. **Nivelación de áreas previas (E5–E13):** se completan en su tanda dedicada las fuentes faltantes de las etapas ya cerradas: Empresas (`OrganizationCompanyActionSource`), Página pública (`PublicSiteActionSource`), Organización y dominios (`OrganizationSettingsActionSource`), WhatsApp (`WhatsAppContactActionSource`, `WhatsAppTeamActionSource`, `WhatsAppTemplateActionSource`, `WhatsAppBroadcastActionSource`) y Catálogos (crear/editar/dar de baja catálogo y administrar campos en `FormCatalogActionSource`).

### 3. Pilar 2 · Motor semántico de consultas y reportes a pedido (`IReportDatasetSource`, sin SQL libre)

1. **Cero SQL generado por IA o por el usuario ([ADR 0053](/decisions/tema-datos-y-persistencia)):** el modelo nunca escribe SQL ni expresiones dinámicas en texto. En su lugar, arma una consulta estructurada sobre un catálogo cerrado de fuentes semánticas declaradas por cada área o módulo.
2. **Patrón *Semantic Dataset + Specification + Query Builder*:**
   - El núcleo define el puerto neutral `IReportDatasetSource` en `Application/Interfaces/Integrations/Reporting/` (sin referencias a SDKs de IA ni a EF Core).
   - Cada área o módulo registra sus datasets (`members@1`, `audit_entries@1`, `whatsapp_conversations@1`, `catalogs@1`, `form_submissions@1` desde E15, comprobantes en ARCA, etc.) declarando:
     - `DatasetKey` con versión, `Access` y permiso vivo requerido (`HasPermissionAsync` / `HasCompanyPermissionAsync`);
     - **dimensiones permitidas** para filtrar, agrupar y ordenar (fechas convertidas en la zona efectiva de la organización con `GetDayRangeUtc`, empresa, estado, catálogo, formulario, equipo, responsable), con operadores tipados de lista cerrada (`eq`, `neq`, `in`, `between`, `gt`, `gte`, `lt`, `lte`, `contains` normalizado sin acentos);
     - **métricas permitidas** (`count`, `count_distinct`, `sum`, `avg`, `min`, `max`), exigiendo en todo monto `Money` agrupar o filtrar explícitamente por `Currency` (ISO 4217) para no sumar monedas distintas.
3. **Ejecución blindada en `Infrastructure`:**
   - Un único ejecutor (`SemanticReportExecutor`) valida el pedido con FluentValidation contra el esquema del dataset y construye la consulta parametrizada en EF Core con `AsNoTracking()`.
   - Corre dentro de una transacción explícita `SET TRANSACTION READ ONLY` con `SET LOCAL statement_timeout = '5s'`, `FORCE RLS` activo para el `tenant_id` del token firmado y un tope estricto de filas devueltas al turno del modelo (por ejemplo 50 filas agregadas o muestras paginadas), evitando desbordar tokens ([ADR 0051](/decisions/0051-precision-tecnica-de-costos-ia), [ADR 0064](/decisions/0064-reglas-de-toda-la-ia)) o bloquear a otras organizaciones.
4. **Privacidad histórica y exportación a Excel / CSV:**
   - Si un dataset proyecta datos ligados a cuentas de personas, entrega sus `SubjectUserIds` al hilo del asistente para preservar la regla de privacidad ante bajas de cuentas ([Asistente](/features/asistente#privacidad-del-contexto-histórico)).
   - Cuando la persona necesita el listado o cruce completo, el turno devuelve la vista resumida en el hilo más el enlace autenticado de exportación (`.xlsx` / `.csv` formateado con ClosedXML y `DisplayFormatter` en la cultura y zona de la cuenta, alineado con el estándar P12 de [estándares transversales](/architecture/estandares)).

### 4. Pilar 3 · Servidor MCP e Integraciones externas por Organización (`IMcpCapabilitySource` + credenciales M2M)

1. **Credenciales de integración por Organización (precisa el alcance M2M frente a la [ADR 0013](/decisions/tema-organizaciones-aislamiento-y-accesos)):**
   - Las personas en el navegador mantienen el único cliente OIDC `web`.
   - Para conectar sistemas externos (agentes MCP por Streamable HTTP / JSON-RPC sobre HTTPS, ERPs, BI, bases externas o webhooks salientes/entrantes), cada Organización puede administrar **credenciales de integración** (`tenant.IntegrationCredentials`, `ITenantOwned` con filtro EF y `FORCE RLS`).
   - El secreto se genera con entropía criptográfica, se muestra una sola vez al crearlo o rotarlo, y se persiste únicamente su hash (`SHA-256` / HMAC) más el prefijo identificable y los últimos 4 caracteres. Nunca viaja en logs, caché ni respuestas posteriores.
2. **Aislamiento, menor privilegio y delegación ([ADR 0061](/decisions/0061-nadie-da-lo-que-no-tiene)):**
   - Cada credencial está fijada en base de datos a una única `Organización` (`TenantId` inmutable por trigger `prevent_tenant_change`), a un subconjunto explícito de `Permissions` y, cuando aplica, a una lista cerrada de empresas (`CompanyIds`). El cliente MCP externo **jamás** elige ni sobreescribe `tenant_id` por encabezado, query ni parámetro.
   - Crear, editar permisos, rotar o dar de baja una credencial exige permiso dedicado (`integrations.manage`), aplica `ADR 0061` (quien la administra solo puede otorgar permisos que él mismo tiene en esa organización/empresa, devolviendo 403 `PermissionsNotHeld` en caso contrario) y escribe `SecurityEvent` en la misma transacción.
   - Si el módulo de un recurso está apagado para la organización (`TenantFeatures`), la herramienta o recurso MCP responde 404 y ni siquiera se lista como disponible para esa credencial.
3. **Reutilización total del núcleo y defensas operativas:**
   - Un registro declarativo (`IMcpCapabilitySource`) publica como herramientas y recursos MCP las mismas capacidades del sistema:
     - **Lecturas y reportes:** delegan directo en las herramientas de lectura y en `IReportDatasetSource` (bajo `READ ONLY` + `FORCE RLS`).
     - **Escrituras M2M:** delegan directo en `I<X>Service` de `Application`, abriendo un `IExecutionActorScope` que identifica al actor técnico (`IntegrationCredentialId` + `TenantId`) para que `AuditTrailInterceptor` deje trazado en `AuditEntries` qué integración realizó cada alta, edición o baja. Exigen `Idempotency-Key` en toda creación/envío, `version` (`xmin`) en ediciones/bajas y pasan por un perfil de cuota propio en `RateLimitMiddleware` (`429 Security.RateLimit.Exceeded` + `Retry-After`).
   - Convivencia entre versiones ([ADR 0060](/decisions/0060-dos-versiones-conviven)): los esquemas de herramientas MCP llevan versión explícita, agregan campos opcionales antes de retirar viejos y mantienen compatibilidad hacia atrás mientras conviven dos despliegues.

### 5. Mecanismo anti-olvido en cuatro capas

Para garantizar que esta decisión se aplique etapa tras etapa sin depender de recordarlo de memoria:

1. **Arnés vivo y planificación:** queda enlazada en [`AGENTS.md`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/AGENTS.md), [índice de decisiones](/decisions/index), [estándares transversales](/architecture/estandares), [hoja de ruta](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/plan-de-desarrollo.md), [`agregar-un-area.md`](/guides/agregar-un-area) y [`/plan-etapa`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/.agents/skills/plan-etapa/SKILL.md).
2. **Skill guardián [`/arquitectura-ia`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/.agents/skills/arquitectura-ia/SKILL.md):** cualquier sesión puede correrla en modo solo lectura antes de planificar o cerrar una etapa para auditar qué controladores/áreas tienen `ActionSource`, datasets de reporte, exposición MCP y ficha actualizada en `docs/features/`.
3. **Test de arquitectura `CapabilityCoverageTests` (en la entrega del bloque MCP):** recorre por reflexión los controllers `[Access(Access.Business)]` y falla el build si aparece un área o ABM nuevo que no esté registrado en el inventario de capacidades (`ActionSource` / `IMcpCapabilitySource`) ni en la lista cerrada y justificada de exclusiones técnicas.
4. **Seguimiento en Jira (`KAN`):** cada bloque transversal tiene su ticket propio ya creado en Jira: `KAN-334` (nivelación de ABMs E5–E13 en `IAssistantActionSource`), `KAN-335` (motor semántico de consultas y reportes a pedido con exportación `.xlsx`/`.csv`) y `KAN-341` (servidor MCP, credenciales de integración por organización y guardia `CapabilityCoverageTests`).

## Alternativas descartadas

- **Dejar que el LLM genere SQL `SELECT` directo contra PostgreSQL (aunque sea con un rol de solo lectura):** descartado. Rompe la [ADR 0053](/decisions/tema-datos-y-persistencia), acopla el modelo a nombres físicos de tablas/columnas en migración ([ADR 0060](/decisions/0060-dos-versiones-conviven)), complica probar sujetos de privacidad en el historial y abre superficie innecesaria de inyección semántica o consultas cartesianas pesadas.
- **Permitir que el Asistente conversacional escriba directo en la base sin pasar por la pantalla de confirmación:** descartado para el canal humano. Mantiene plena vigencia la [ADR 0068](/decisions/0068-acciones-del-asistente): cuando interactúa una persona en el chat, la IA prepara y la persona revisa y confirma en la pantalla de siempre. La ejecución directa queda reservada exclusivamente al canal M2M/MCP autenticado con credencial de integración y permisos explícitos.
- **Construir un microservicio o API paralela con sus propios queries y validaciones para MCP:** descartado. Duplicaría reglas de negocio, validadores y permisos, violando Clean Architecture, DRY (`DuplicateCodeTests`) y el modelo de una sola `IUnitOfWork`.
- **Integrar IA, reportes y MCP recién al terminar todas las etapas funcionales:** descartado por pedido expreso del usuario. Hacerlo al final multiplica el retrabajo y deja huecos de permisos o contratos entre etapas.

## Consecuencias

- Desde la Etapa 14, cada plan de etapa contempla desde el día uno sus acciones `IAssistantActionSource`, sus aportes de lectura/reporte (`IReportDatasetSource` una vez habilitado el motor) y su exposición en el catálogo MCP.
- Los sistemas externos (otros agentes, ERPs, tableros BI o automatizaciones de clientes) podrán conectarse a una organización por MCP sin pedir acceso de usuario humano ni exponer datos de otras organizaciones, con cuotas, idempotencia y rastro completo en auditoría.
- Toda pantalla o tabla nueva de Configuración de credenciales MCP deberá dibujarse primero en el lienzo antes de programar su interfaz en el front, respetando la regla habitual del diseño visual.

## Verificación

- `HarnessTests` y los arneses `estado-docs` y `realinear-docs` verifican que esta decisión esté enlazada y sin referencias rotas.
- La batería genérica de acciones (`AssistantActionCatalogTests` y tests de cada `<Área>ActionSource`) verifica permisos, aislamiento 404 y prellenado de solo lectura en cada ABM.
- Los tests de integración del motor de reportes verificarán transacción `READ ONLY`, `statement_timeout`, `FORCE RLS` cruzado entre organizaciones (404 / 0 filas ajenas), prohibición de mezclar monedas en `Money` y registro de `SubjectUserIds`.
- Los tests de integración y seguridad de MCP más `CapabilityCoverageTests` verificarán hash de credenciales, `ADR 0061` al delegar permisos, `FORCE RLS`, cuotas 429, `Idempotency-Key`, auditoría por credencial y cobertura completa de controllers de negocio ([ADR 0059](/decisions/0059-revision-de-arquitectura)).

## Enmiendas

**2026-12-05.** Cada área declara una sola vez su catálogo de capacidades en `Application/Interfaces/Integrations/Capabilities/`: sus lecturas (`IReadCapabilitySource`, sufijo `ReadSource`), sus reportes (`IReportDatasetSource`, sufijo `DatasetSource`) y sus acciones (`IAssistantActionSource`). El Asistente, el MCP y la descarga son adaptadores genéricos de ese catálogo, y se descarta el `IMcpCapabilitySource` por área. La autorización de cada capacidad pasa por un solo `ICapabilityCaller` y un solo `CapabilityInvoker`. Ninguna escritura por MCP sale sin pasar antes por la resolución y la validación de su `ActionSource` con los permisos de ese momento.

**Las credenciales de integración** tienen roles propios de la organización, en lugar de una lista suelta de permisos y empresas. No dependen de quien las creó, y en la auditoría figuran como «Integración» seguido de su nombre. Nunca reciben el rol Dueño, e `integrations.manage` nunca les es efectivo. Plataforma también las crea, rota y da de baja, con motivo y `SecurityEvent`. Siempre vencen, a 30, 90, 180 o 365 días, y son el módulo aparte `integrations`, apagado por defecto. El detalle está en la [ficha del MCP](/features/mcp) y en la [ficha de Reportes](/features/reportes).

**2026-12-26. Los operadores de Plataforma también preguntan por WhatsApp y desde su propio programa, solo para consultar.** Lo decidió el dueño del producto. Falta programarlo: es la entrega E5 de la [base común de IA](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/inteligencia-artificial/etapas/ia-base-comun/spec-parte-operadores.md).

- **Lo permite cada operador desde la app,** con su segundo factor recién puesto, por 30 días. Ni el teléfono ni una credencial piden ese factor: por eso se pide al permitirlo y vence. Lo cortan él mismo o quien administra operadores, y se corta solo cuando se le cierran las sesiones.
- **Solo consultas, con sus permisos de ese momento.** Lo de Plataforma nace cerrado fuera de la web, y se abre consulta por consulta si no nombra a nadie. Un cambio se sigue confirmando en la app con el segundo factor ([0068](/decisions/0068-acciones-del-asistente)).
- **Por WhatsApp,** únicamente en el número de Plataforma. **Por MCP,** con una credencial propia del operador, distinta de las de integración de una organización.

**2026-12-28. Los operadores de Plataforma también hacen cambios desde el Asistente y desde su propio programa.** Lo decidió el dueño del producto. Amplía la decisión del 26/12, que era solo para consultar. Falta programarlo.

- **Con su propio usuario y sus permisos individuales,** nunca con una clave compartida. Por fuera de la aplicación necesita la conexión por persona de [P5](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/inteligencia-artificial/etapas/ia-p5-mcp/spec.md). En nuestro Asistente, el operador ya ingresó con sus dos factores.
- **Cada cambio lo confirma la persona** en la [vista de la acción](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/inteligencia-artificial/etapas/ia-pantallas-mcp/spec.md). El comprobante vincula al operador autenticado con la acción, el tipo de destino (organización o cuenta), su identificador exacto y el contenido mostrado. Si cambia cualquiera de ellos, se invalida la confirmación y hay que revisar y confirmar de nuevo. Al aplicar cada cambio se revalidan el permiso individual y la prueba reciente del segundo factor que exige la web. El ingreso inicial no alcanza.
- **Siguen solo en la web:** dar o quitar el acceso de operador, reiniciar el segundo factor de otra cuenta, y crear o rotar un secreto.
- **WhatsApp queda para el final.**

**2027-01-02. Las acciones por MCP se revisan en una vista nuestra, en una dirección aparte.** Falta verificar la confirmación con un programa real.

- **Una sola vista para todas las acciones,** armada con la misma declaración que usa el Asistente. Un área no programa pantalla para esto.
- **Dos direcciones y no una detección.** El programa puede no avisar en cada pedido que muestra vistas, y el servidor no guarda sesión. `/mcp` conserva su catálogo para las integraciones técnicas.
- **Confirmar se prende por credencial,** cuando se comprobó que su programa reserva a la vista la llamada y la respuesta. Ocultar la herramienta a la IA no alcanza como garantía, y el comprobante tampoco: con el borrador se puede pedir. Vale para el secreto con que se comprobó, así que rotarlo exige verificar de nuevo.
- **Sin tablas ni estado entre llamadas.** Lo revisado viaja sellado, con un propósito para el borrador y otro para el comprobante.
