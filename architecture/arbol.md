---
title: "Mapa de carpetas"
icon: "folder-tree"
description: "Qué hay en cada carpeta y qué archivo sirve de modelo para copiar."
---

El árbol ubica responsabilidades. Solo enumera archivos que sirven como modelo para copiar; agregar un archivo a una carpeta existente no requiere actualizarlo. Las carpetas de historia, contratos y diseño se muestran sin desglosar sus contenidos.

## Raíz

```text
├── .agents/  skills y workflows de los agentes
│   ├── skills/  una carpeta por skill, con su SKILL.md
│   └── workflows/  el conductor de etapas (etapa.js) y su verificación (verificar-etapa.js)
├── .codex/  el MCP de Meta para Codex (config.toml); el de Claude va en .mcp.json, en la raíz
├── .config/  herramientas locales de .NET
├── .github/
│   ├── bot/  el bot de desarrollo (ADR 0073): bot.mjs, la entrada de los workflows, y config.mjs
│   │   ├── lib/  Jira, GitHub, git, los agentes, los sobres y los pasos
│   │   ├── prompts/  el pedido de cada agente
│   │   └── tests/  dobles de Jira, GitHub y los agentes, y git real en carpetas temporales
│   └── workflows/
├── docs/
│   ├── architecture/
│   ├── contracts/
│   ├── decisions/
│   ├── despliegue/  configurar, levantar y desplegar; cada clave, en configuracion.json
│   ├── features/  reglas funcionales por área
│   ├── guides/  recetas paso a paso
│   ├── manual/  cómo usa una persona cada proceso del producto (.mdx)
│   │   ├── asistente/
│   │   │   └── img/  capturas del manual
│   │   ├── formularios/
│   │   │   └── img/  capturas del manual
│   │   ├── identidad/
│   │   │   └── img/  capturas del manual
│   │   ├── organizacion/
│   │   │   └── img/  capturas del manual
│   │   ├── plataforma/
│   │   │   └── img/  capturas del manual
│   │   ├── pruebas/
│   │   └── whatsapp/
│   │       └── img/  capturas del manual
│   ├── operations/
│   ├── plans/
│   ├── reviews/  revisiones de arquitectura de un desarrollo terminado
│   └── rules/  fichas del arnés: README + una ficha por tema (guardado, fechas, números…); índice en rules/README.md
├── scripts/
│   ├── arneses/  arneses ejecutables: detectan (0 tokens), arreglan lo mecánico y llaman a un modelo barato (ADR 0037)
│   │   ├── _plantilla/  se copia para crear un arnés nuevo; el CLI ignora las carpetas con _
│   │   │   └── detectores/
│   │   ├── alinear-etapas/  controla que las etapas que faltan programar estén completas y alineadas; solo informa
│   │   │   └── detectores/
│   │   ├── comun/  piezas compartidas por todos los arneses
│   │   │   ├── fakes/  ejecutables falsos de claude y codex para los tests
│   │   │   └── motores/  misma interfaz para los dos motores
│   │   ├── conformidad/  dice qué sumaron los commits de una etapa que su spec no nombra; solo informa
│   │   │   └── detectores/
│   │   ├── coordinador/  dependencias, reservas y controles de tickets
│   │   │   ├── detectores/
│   │   │   └── fixtures/
│   │   ├── estado-docs/  dice qué documentos quedaron viejos, terminaron o están fuera de formato; solo informa
│   │   │   └── detectores/
│   │   ├── realinear-docs/  el primer arnés: alinea docs y punteros con el código
│   │   │   ├── detectores/  solo leen; nunca escriben ni llaman al modelo
│   │   │   └── fixtures/  mini repos falsos (back y front) con cada tipo de desvío
│   │   ├── reglas/  controles del cambio preparado
│   │   │   ├── detectores/
│   │   │   └── fixtures/
│   │   └── regresiones/  pruebas de regresión
│   │       ├── casos/
│   │       └── detectores/
│   ├── auditoria/
│   ├── carga/
│   │   ├── escenarios/
│   │   └── lib/
│   ├── cobertura/
│   ├── datos-de-referencia/  generación desde ISO 4217, ISO 3166, IANA y CLDR
│   │   └── sources/  snapshots versionados; solo --refresh los actualiza
│   ├── despliegue/
│   ├── docs-site/  convierte docs/ en la web de Mintlify; lo corre el CI y escribe la rama docs-site
│   ├── hooks/  hooks de git y la tarea que mantiene el main de la PC igual al de GitHub
│   ├── secretos/
│   └── tocado/  elige qué pruebas corresponden a cada cambio, en la PC y en el CI
├── src/
│   ├── ArquitecturaBaseMultitenant.Api/
│   │   ├── Authentication/
│   │   ├── Authorization/
│   │   ├── Contracts/  entrada HTTP: records sealed, props nullable, ToString() sin PII
│   │   │   ├── Account/
│   │   │   ├── Auth/
│   │   │   ├── Common/
│   │   │   ├── Conversations/  temas de conversación: cambio y listado
│   │   │   ├── Organization/
│   │   │   ├── Platform/
│   │   │   ├── PublicSite/
│   │   │   └── ReferenceData/
│   │   ├── Controllers/
│   │   │   ├── Account/
│   │   │   ├── Auth/
│   │   │   ├── Notifications/  apertura de avisos en vivo
│   │   │   ├── Organization/  [Access(Business)]; rutas sin prefijo de acceso: el acceso lo declara [Access]
│   │   │   │   └── RolesController.cs  controller de referencia
│   │   │   ├── Personal/  punteros; módulos B2C añadidos por cada producto
│   │   │   ├── Platform/  [Access(Platform)]
│   │   │   ├── PublicSite/
│   │   │   └── ReferenceData/
│   │   ├── ErrorHandling/
│   │   ├── Features/
│   │   ├── Files/  descarga HTTP de archivos privados
│   │   ├── Hosting/
│   │   ├── Idempotency/
│   │   ├── Json/
│   │   ├── Legal/
│   │   ├── Localization/
│   │   ├── Mcp/  el contrato de las escrituras que una herramienta MCP hace con el servicio de su ruta HTTP
│   │   ├── Modules/
│   │   │   ├── Assistant/
│   │   │   │   ├── Contracts/
│   │   │   │   └── Controllers/
│   │   │   ├── Forms/
│   │   │   │   ├── Contracts/
│   │   │   │   └── Controllers/
│   │   │   ├── Helpdesk/  Rutas y contratos de Soporte
│   │   │   ├── Integrations/  composición y rutas de Integraciones MCP
│   │   │   │   ├── Contracts/  peticiones y respuestas de administración
│   │   │   │   ├── Controllers/  configuración de organización y Plataforma
│   │   │   │   └── Mcp/  registro de herramientas de Integraciones
│   │   │   │       ├── Views/  revisar y confirmar una acción en una vista, en `/mcp/vistas`
│   │   │   │       └── Writers/  adaptadores de escritura de herramientas
│   │   │   └── WhatsApp/
│   │   │       ├── Contracts/  peticiones y consultas
│   │   │       ├── Controllers/
│   │   │       ├── Filters/
│   │   │       ├── Hosting/  orígenes de Meta en la CSP
│   │   │       └── RateLimiting/
│   │   ├── Notifications/  escritura de eventos SSE
│   │   ├── OpenApi/
│   │   ├── Properties/
│   │   ├── RateLimiting/
│   │   ├── RequestContext/
│   │   ├── Tenancy/
│   │   └── Uploads/  admisión multipart compartida
│   ├── ArquitecturaBaseMultitenant.AppHost/
│   │   └── Properties/
│   ├── ArquitecturaBaseMultitenant.Application/
│   │   ├── Common/
│   │   │   ├── Conversations/  políticas compartidas de los agentes de conversación y los casos
│   │   │   ├── Exceptions/
│   │   │   ├── Files/  plazo propio para cada operación del almacén
│   │   │   ├── Formatting/  presentación unificada del lado del back (backend.md §18)
│   │   │   ├── Logging/
│   │   │   ├── Messaging/  avisos con fecha: a qué hora y con qué espera salen
│   │   │   ├── Pagination/
│   │   │   ├── Quotas/  contador de cuotas por ventana de tiempo
│   │   │   ├── Tenancy/  la parte activa de un dato compartido, leída del contexto
│   │   │   ├── Text/
│   │   │   └── Validation/
│   │   ├── Configuration/
│   │   │   ├── Auth/
│   │   │   ├── Background/  pools de conexiones, colas de RabbitMQ y trabajos de Hangfire (ADR 0076)
│   │   │   ├── Invitations/
│   │   │   ├── Messaging/
│   │   │   └── Security/  cuotas de arranque, vidas de sesión e idempotencia
│   │   ├── Interfaces/
│   │   │   ├── Integrations/
│   │   │   │   ├── Caching/
│   │   │   │   ├── Capabilities/  el catálogo de capacidades y el motor de reportes (0074)
│   │   │   │   ├── Conversations/  puertos del agente de conversación, que aporta un módulo
│   │   │   │   ├── Dns/
│   │   │   │   ├── Engagement/
│   │   │   │   ├── Features/
│   │   │   │   ├── Files/
│   │   │   │   ├── Help/
│   │   │   │   ├── Idempotency/
│   │   │   │   ├── Identity/
│   │   │   │   ├── Legal/
│   │   │   │   ├── Localization/
│   │   │   │   ├── Messaging/
│   │   │   │   ├── Notifications/  puertos de avisos posteriores al commit
│   │   │   │   ├── Organization/  avisos de cambios de acceso de un miembro a otra área
│   │   │   │   ├── Phones/
│   │   │   │   ├── Platform/  avisos de la suspensión de una cuenta y de los cambios de acceso de un operador a otra área
│   │   │   │   ├── Request/
│   │   │   │   ├── Security/
│   │   │   │   ├── Speech/  puerto de transcripción de audios
│   │   │   │   ├── StructuredData/  contactos y formularios publicados, enviados y respondidos entre Formularios y un canal, sin conocerse
│   │   │   │   └── Time/
│   │   │   ├── Persistence/  implementados en Infrastructure/Persistence
│   │   │   ├── ReferenceData/  puertos de Application; Domain no los referencia
│   │   │   └── Services/  lo que inyectan los controllers
│   │   ├── Models/  *Request (entrada), *Response (salida), ReadModels/*Row (proyección)
│   │   │   ├── AssistantActions/  las acciones declaradas por cada área (0068)
│   │   │   ├── Auditing/
│   │   │   ├── Auth/
│   │   │   ├── Branding/  marca de cada organización y resumen en /api/me
│   │   │   ├── Capabilities/  capacidades, datasets y consultas de reporte (0074)
│   │   │   ├── Common/
│   │   │   ├── Companies/
│   │   │   ├── Conversations/  pedidos, filas y ajustes de los agentes de conversación
│   │   │   ├── Engagement/
│   │   │   ├── Execution/
│   │   │   ├── Features/
│   │   │   ├── Files/
│   │   │   ├── Help/
│   │   │   ├── Home/
│   │   │   ├── Idempotency/
│   │   │   ├── Identity/
│   │   │   ├── Invitations/
│   │   │   ├── Legal/
│   │   │   ├── Messaging/
│   │   │   ├── Notifications/
│   │   │   ├── OrganizationUsers/
│   │   │   ├── Platform/
│   │   │   ├── Profile/
│   │   │   ├── PublicSite/
│   │   │   ├── Quotas/  ventanas, propósitos y recuentos de las cuotas por ventana
│   │   │   ├── ReferenceData/
│   │   │   ├── Reports/
│   │   │   ├── Request/
│   │   │   ├── Retention/  los lotes de las purgas por fecha (0062)
│   │   │   ├── Roles/
│   │   │   ├── Settings/
│   │   │   ├── StructuredData/
│   │   │   ├── Tenancy/
│   │   │   └── Time/
│   │   ├── Modules/  módulos quitables: el núcleo no los referencia (test)
│   │   │   ├── Assistant/
│   │   │   │   ├── Actions/  el registro de las acciones, sus tres herramientas y la calificación (0068)
│   │   │   │   ├── Capabilities/  las lecturas propias del Asistente (ayuda, interacciones, uso)
│   │   │   │   ├── Configuration/
│   │   │   │   ├── Interfaces/
│   │   │   │   │   ├── Integrations/
│   │   │   │   │   ├── Persistence/
│   │   │   │   │   └── Services/
│   │   │   │   ├── Models/
│   │   │   │   ├── Resources/
│   │   │   │   ├── Services/
│   │   │   │   ├── Tools/  la herramienta de cada lectura del catálogo y las consultas rápidas
│   │   │   │   │   └── Business/  herramientas de redacción del acceso Empresa
│   │   │   │   └── Validation/
│   │   │   ├── Forms/
│   │   │   │   ├── Catalogs/  las fuentes definidas en el código, como Miembros
│   │   │   │   ├── Configuration/
│   │   │   │   ├── Interfaces/
│   │   │   │   │   ├── Integrations/
│   │   │   │   │   ├── Persistence/
│   │   │   │   │   └── Services/
│   │   │   │   ├── Models/
│   │   │   │   ├── Resources/
│   │   │   │   ├── Services/
│   │   │   │   └── Validation/
│   │   │   ├── Helpdesk/  Registro y modelos de Soporte
│   │   │   ├── Integrations/  servicios del módulo Integraciones
│   │   │   │   ├── Interfaces/
│   │   │   │   │   ├── Observability/
│   │   │   │   │   ├── Persistence/
│   │   │   │   │   └── Services/
│   │   │   │   ├── Models/
│   │   │   │   ├── Resources/
│   │   │   │   ├── Services/
│   │   │   │   └── Validation/
│   │   │   └── WhatsApp/  AddWhatsAppModule() registra todo lo de esta carpeta
│   │   │       ├── Actions/  el catálogo de acciones de una conversación de WhatsApp
│   │   │       ├── Configuration/  opciones de los topes diarios de WhatsApp
│   │   │       ├── Interfaces/
│   │   │       │   ├── Integrations/
│   │   │       │   ├── Persistence/
│   │   │       │   └── Services/
│   │   │       ├── Models/
│   │   │       ├── Resources/
│   │   │       ├── Services/
│   │   │       └── Validation/  validadores de los pedidos de atención
│   │   ├── Resources/  es (neutral) + en; claves en paridad
│   │   ├── Services/  servicios internal sealed partial; helpers sin IUnitOfWork
│   │   │   ├── Auditing/
│   │   │   ├── Auth/
│   │   │   ├── Branding/
│   │   │   ├── Capabilities/  el invocador único y la política de los reportes (0074)
│   │   │   ├── Companies/
│   │   │   ├── ConversationTopics/  temas de conversación y sus acciones
│   │   │   ├── Features/  los topes de los módulos (0069)
│   │   │   ├── Files/  escritura, apertura y limpieza de archivos guardados
│   │   │   ├── Home/
│   │   │   ├── Idempotency/  enlaces y recuperación de operaciones durables
│   │   │   ├── Identity/
│   │   │   ├── Invitations/
│   │   │   ├── Legal/
│   │   │   ├── Messaging/
│   │   │   ├── Notifications/  la campana
│   │   │   ├── OrganizationSettings/
│   │   │   ├── OrganizationUsers/
│   │   │   ├── Personal/
│   │   │   ├── Platform/
│   │   │   ├── Profile/
│   │   │   ├── PublicSite/
│   │   │   ├── ReferenceData/
│   │   │   └── Roles/  ← ÁREA DE REFERENCIA
│   │   │       └── RoleService.cs  servicio de referencia
│   │   └── Validation/  un *RequestValidator (internal sealed) por request que lo necesite
│   │       ├── Auditing/
│   │       ├── Auth/
│   │       ├── Branding/
│   │       ├── Capabilities/
│   │       ├── Companies/
│   │       ├── Identity/
│   │       ├── Invitations/
│   │       ├── Legal/
│   │       ├── OrganizationSettings/
│   │       ├── OrganizationUsers/
│   │       ├── Platform/
│   │       ├── Profile/
│   │       ├── PublicSite/
│   │       ├── Roles/
│   │       └── StructuredData/  validadores de los listados de datos estructurados
│   ├── ArquitecturaBaseMultitenant.Domain/
│   │   ├── Assistant/
│   │   ├── Auditing/
│   │   ├── Authentication/
│   │   ├── Authorization/
│   │   │   └── Role.cs  agregado de referencia
│   │   ├── Branding/  regla de colores, letras y errores de marca
│   │   ├── Capabilities/  los errores del catálogo y Reports.Query.* (0074)
│   │   ├── Common/
│   │   ├── Companies/
│   │   ├── Features/
│   │   ├── Files/  registros privados de Organización y Plataforma
│   │   ├── Forms/
│   │   ├── Helpdesk/  acceso a pedidos de Soporte
│   │   ├── Idempotency/  referencias durables de operaciones idempotentes
│   │   ├── Integrations/  credenciales, roles asignados y comentarios de integraciones
│   │   ├── Invitations/
│   │   ├── Legal/
│   │   ├── Messaging/
│   │   ├── Platform/
│   │   ├── PublicSite/
│   │   ├── ReferenceData/  entidades globales de platform, sin RLS
│   │   ├── Results/
│   │   ├── Settings/
│   │   ├── Tenancy/
│   │   ├── Users/  la identidad global (la entidad EF está en Infrastructure)
│   │   ├── ValueObjects/
│   │   │   └── TaxIdValidators/
│   │   └── WhatsApp/
│   ├── ArquitecturaBaseMultitenant.Infrastructure/
│   │   ├── BackgroundJobs/
│   │   ├── Caching/
│   │   ├── Capabilities/  el alcance de solo lectura de las capacidades, con statement_timeout
│   │   ├── Conversations/  agentes de conversación apagados (TryAdd) hasta que un módulo los reemplaza
│   │   ├── Features/
│   │   ├── Files/  almacenamiento privado local y journal de compensación
│   │   ├── Http/  registro común y manejo de fallas de proveedores externos
│   │   ├── Idempotency/
│   │   ├── Identity/
│   │   │   ├── Deletion/
│   │   │   └── OpenIddict/
│   │   ├── Messaging/
│   │   │   └── Email/
│   │   │       └── Templates/
│   │   ├── Modules/
│   │   │   ├── Assistant/
│   │   │   │   ├── Email/  los avisos del tope, con el armado común de avisos del núcleo
│   │   │   │   ├── Export/  exportación Markdown/PDF del chat
│   │   │   │   ├── Help/  lector y artículos bilingües aportados por el módulo
│   │   │   │   │   └── Articles/
│   │   │   │   │       ├── assistant/
│   │   │   │   │       ├── business/
│   │   │   │   │       ├── forms/
│   │   │   │   │       ├── identity/
│   │   │   │   │       ├── jobs/  ayuda de los paneles de Plataforma
│   │   │   │   │       ├── personal/
│   │   │   │   │       ├── platform/
│   │   │   │   │       └── whatsapp/
│   │   │   │   ├── Persistence/
│   │   │   │   │   ├── Configurations/
│   │   │   │   │   ├── Readers/
│   │   │   │   │   └── Repositories/
│   │   │   │   ├── ReferenceData/
│   │   │   │   ├── Retention/
│   │   │   │   └── Speech/  cliente de transcripción y su modelo sembrado
│   │   │   ├── Forms/
│   │   │   │   ├── Persistence/  catálogos, opciones y la barrera de archivos
│   │   │   │   │   ├── Configurations/
│   │   │   │   │   ├── Readers/
│   │   │   │   │   └── Repositories/
│   │   │   │   ├── ReferenceData/  catálogos de referencia del módulo, como las entidades del BCRA
│   │   │   │   └── Retention/  retención de los documentos de los formularios
│   │   │   ├── Helpdesk/  Persistencia de los pedidos y los topes de Soporte
│   │   │   ├── Integrations/  persistencia y composición del módulo Integraciones
│   │   │   │   ├── BackgroundJobs/  retención de comentarios
│   │   │   │   └── Persistence/
│   │   │   │       ├── Configurations/
│   │   │   │       ├── Readers/
│   │   │   │       └── Repositories/
│   │   │   └── WhatsApp/  módulo opcional instalado por composición; canal de Plataforma con número conectado, webhook con sus dos secretos
│   │   │       ├── Disabled/
│   │   │       ├── Email/  el correo «Chats esperando», con el armado común de avisos del núcleo
│   │   │       ├── Inbound/
│   │   │       ├── Persistence/
│   │   │       ├── ReferenceData/  tarifas oficiales de Meta por vigencia
│   │   │       ├── Retention/
│   │   │       └── Webhook/
│   │   ├── Notifications/  distribución de cambios entre réplicas
│   │   ├── Pdf/  generación común de PDF A4
│   │   │   └── Fonts/  fuente incrustada y licencia
│   │   ├── Persistence/
│   │   │   ├── AccessIndex/
│   │   │   ├── Configurations/  una IEntityTypeConfiguration<T> por entidad
│   │   │   │   ├── Identity/
│   │   │   │   ├── Platform/
│   │   │   │   │   └── ReferenceData/  una IEntityTypeConfiguration por tabla global, sin RLS
│   │   │   │   ├── PublicSite/
│   │   │   │   └── Tenant/  datos privados (RLS)
│   │   │   ├── Conventions/
│   │   │   ├── Extensions/
│   │   │   ├── Interceptors/
│   │   │   ├── Migrations/  una sola carpeta; RLS y grants dentro de cada migración
│   │   │   ├── Readers/  AsNoTracking + proyección a *Row/*Response
│   │   │   ├── Repositories/  internal sealed; escrituras de agregados
│   │   │   │   └── RoleRepository.cs  repositorio de referencia
│   │   │   ├── Rls/
│   │   │   └── Seed/
│   │   │       └── ReferenceData/  cinco JSON de salida versionados; no se editan a mano
│   │   ├── Phones/
│   │   ├── Queues/  RabbitMQ, la cola work y las dedicadas de los módulos, el outbox en la unidad de trabajo y el ejecutor de consumidores (ADR 0083)
│   │   ├── ReferenceData/
│   │   ├── Reports/  el motor de reportes: consulta base, agrupación y tope en SQL
│   │   ├── RequestContext/
│   │   ├── Scheduling/  Hangfire: trabajos recurrentes, su catálogo y el lock que evita superponerlos (ADR 0076)
│   │   ├── Security/
│   │   ├── Speech/  transcriptor apagado (TryAdd) hasta que un módulo lo reemplaza
│   │   ├── Spreadsheets/  lectura de planillas importadas
│   │   ├── StructuredData/  contactos sin canal instalado (TryAdd)
│   │   └── Time/
│   └── ArquitecturaBaseMultitenant.ServiceDefaults/
├── tests/
│   ├── ArquitecturaBaseMultitenant.Api.IntegrationTests/
│   │   ├── Api/
│   │   ├── Auth/
│   │   ├── Contracts/
│   │   ├── ErrorHandling/
│   │   ├── Features/
│   │   ├── Files/  pruebas del almacenamiento privado y compensaciones
│   │   ├── Hosting/
│   │   ├── Identity/
│   │   ├── Json/
│   │   ├── Legal/
│   │   ├── Localization/
│   │   ├── Messaging/
│   │   ├── Modules/
│   │   │   ├── Assistant/  tests de integración del módulo
│   │   │   │   └── Evaluation/  evaluaciones con IA de documentos y del canal de WhatsApp
│   │   │   ├── Forms/
│   │   │   ├── Helpdesk/  Disponibilidad y accesos de Soporte
│   │   │   ├── Integrations/  permisos, HTTP y aislamiento del módulo Integraciones
│   │   │   ├── TechnicalContribution/
│   │   │   │   └── Persistence/
│   │   │   └── WhatsApp/  tests de integración del módulo
│   │   │       └── TestFeatures/
│   │   ├── Notifications/  avisos en vivo entre réplicas
│   │   ├── Organization/
│   │   ├── Persistence/
│   │   ├── Platform/
│   │   ├── PublicSite/
│   │   ├── ReferenceData/
│   │   ├── Resilience/
│   │   ├── Security/
│   │   ├── Spreadsheets/  lectura de planillas tabulares
│   │   ├── Support/
│   │   ├── Tenancy/  los tests de multitenancy.md §13
│   │   ├── TestFeatures/  solo para tests, nunca en src/
│   │   │   ├── Access/  probe de ruta exclusiva Business, sólo para tests
│   │   │   ├── AssistantActions/  escenarios de la batería genérica de las acciones del asistente (ADR 0068)
│   │   │   ├── AssistantBrowser/  controles privados del recorrido real aislado
│   │   │   ├── AssistantQualification/  casos, modelo simulado y tope de la calificación de acciones (ADR 0068 §12)
│   │   │   ├── ChannelQuestions/
│   │   │   │   └── jobs/  preguntas con y sin permiso
│   │   │   ├── AssistantTurns/
│   │   │   ├── Auditing/
│   │   │   ├── Capabilities/  fuente de prueba de un área inventada para IA-04 (lectura, pantalla y textos sin tocar el motor)
│   │   │   ├── Carga/
│   │   │   ├── Features/
│   │   │   ├── Idempotency/
│   │   │   ├── Isolation/
│   │   │   ├── Recorrido/
│   │   │   ├── Tracing/
│   │   │   └── WhatsAppBrowser/
│   │   └── Time/
│   ├── ArquitecturaBaseMultitenant.Application.UnitTests/
│   │   ├── BackgroundJobs/  la compuerta del drenaje del outbox (DrainGate)
│   │   ├── Caching/  la memoria por pedido de la caché compartida
│   │   ├── Capabilities/  la validación de las consultas de reporte y el registro del núcleo
│   │   ├── Common/
│   │   ├── Features/  si un módulo está prendido en una organización (TenantFeatureRow)
│   │   ├── Formatting/  Versiones para URLs y validadores HTTP
│   │   ├── Identity/
│   │   ├── Messaging/
│   │   ├── Modules/
│   │   │   ├── Assistant/
│   │   │   ├── Forms/
│   │   │   ├── Helpdesk/  validación de pedidos de Soporte
│   │   │   └── WhatsApp/
│   │   ├── Persistence/
│   │   ├── ReferenceData/
│   │   ├── Resources/
│   │   ├── Services/
│   │   │   ├── Auditing/
│   │   │   ├── Auth/
│   │   │   ├── Companies/
│   │   │   ├── Features/
│   │   │   ├── Files/
│   │   │   ├── Home/
│   │   │   ├── Identity/
│   │   │   ├── Invitations/
│   │   │   ├── Legal/
│   │   │   ├── Messaging/  los topes de correo (0063)
│   │   │   ├── Notifications/  la campana
│   │   │   ├── OrganizationUsers/
│   │   │   ├── Platform/
│   │   │   ├── Profile/
│   │   │   ├── PublicSite/
│   │   │   └── Roles/
│   │   ├── StructuredData/
│   │   └── TestDoubles/  cada fake nace con la interfaz que implementa
│   ├── ArquitecturaBaseMultitenant.ArchitectureTests/
│   │   ├── CapabilityCoverage/  rutas y canales por área
│   │   ├── Modules/
│   │   │   ├── Assistant/
│   │   │   ├── Forms/
│   │   │   ├── Helpdesk/  Controles de arquitectura de Soporte
│   │   │   ├── Integrations/  guardas del transporte y registro MCP
│   │   │   └── WhatsApp/
│   │   └── Support/
│   └── ArquitecturaBaseMultitenant.Domain.UnitTests/
│       ├── Assistant/
│       ├── Auditing/
│       ├── Authentication/
│       ├── Authorization/
│       ├── Branding/
│       ├── Common/
│       ├── Features/
│       ├── Forms/
│       ├── Helpdesk/  permisos y períodos en Soporte
│       ├── Idempotency/  reglas de referencias idempotentes
│       ├── Integrations/  vigencia y rotación de credenciales
│       ├── Invitations/
│       ├── Legal/
│       ├── Messaging/
│       ├── Platform/
│       ├── PublicSite/
│       ├── ReferenceData/
│       ├── Results/
│       ├── Settings/
│       ├── Tenancy/
│       ├── Users/
│       ├── ValueObjects/
│       └── WhatsApp/
└── tools/  solo el soporte del E2E real, nunca para operar (ADR 0017, enmienda)
    └── ArquitecturaBaseMultitenant.RealE2ESetup/  prepara la cuenta, el espacio personal y la empresa del E2E real en su base aislada
```

## Mapa de carpetas → punteros

Cada raíz de capa, área, módulo, proyecto y shared/ lleva AGENTS.md (hasta tres líneas: responsabilidad, ficha, modelo) y CLAUDE.md (`@AGENTS.md`). Las subcarpetas api/, pages/, components/ y tabs/ de una feature del front heredan su puntero.

| Carpeta | Qué va | Fichas | Copiá de | Puntero |
|---|---|---|---|---|
| `.github/bot/` | el orquestador del bot de desarrollo: lee Jira, prepara la rama y llama a cada agente. | [docs/rules/tests.md](/rules/tests) | `.github/bot/lib/steps.mjs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/.github/bot/AGENTS.md) |
| `scripts/arneses/` | arneses ejecutables: detectan, arreglan lo mecánico y llaman a un modelo barato. | [docs/rules/tests.md](/rules/tests) | `scripts/arneses/_plantilla/` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/scripts/arneses/AGENTS.md) |
| `scripts/datos-de-referencia/` | fuentes editables, snapshots/lock fijados y generador de los cinco JSON. | [docs/rules/datos-de-referencia.md](/rules/datos-de-referencia) | `scripts/datos-de-referencia/generar.mjs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/scripts/datos-de-referencia/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Api/` | Composición de la API HTTP, endpoints y adaptadores de la petición. | [docs/rules/capas-y-flujo.md](/rules/capas-y-flujo) | `src/ArquitecturaBaseMultitenant.Api/Authentication/OpenIdPrincipalFactory.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Api/Authorization/` | Autorización de rutas y permisos HTTP. | [docs/features/roles.md](/features/roles) | `src/ArquitecturaBaseMultitenant.Api/Authorization/HasPermissionAttribute.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/Authorization/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Api/Contracts/` | Contratos de petición y respuesta HTTP. | [docs/rules/api-http.md](/rules/api-http) | `src/ArquitecturaBaseMultitenant.Api/Contracts/Organization/RolesHttpRequests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/Contracts/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Api/Contracts/Account/` | Contratos de petición y respuesta HTTP de cuenta. | [docs/features/identidad.md](/features/identidad) | `src/ArquitecturaBaseMultitenant.Api/Contracts/Account/AcceptLegalHttpRequest.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/Contracts/Account/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Api/Contracts/Auth/` | Contratos de petición y respuesta HTTP de ingreso. | [docs/features/identidad.md](/features/identidad) | `src/ArquitecturaBaseMultitenant.Api/Contracts/Auth/AcceptInvitationHttpRequest.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/Contracts/Auth/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Api/Contracts/Common/` | Contratos de petición y respuesta HTTP de uso común. | [docs/rules/capas-y-flujo.md](/rules/capas-y-flujo) | `src/ArquitecturaBaseMultitenant.Api/Contracts/Common/PhoneInputHttpRequest.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/Contracts/Common/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Api/Contracts/Organization/` | Contratos de petición y respuesta HTTP de organización. | [docs/features/organizaciones.md](/features/organizaciones) | `src/ArquitecturaBaseMultitenant.Api/Contracts/Organization/CompaniesHttpRequests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/Contracts/Organization/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Api/Contracts/Platform/` | Contratos de petición y respuesta HTTP de Plataforma. | [docs/features/plataforma.md](/features/plataforma) | `src/ArquitecturaBaseMultitenant.Api/Contracts/Platform/PlatformAccountHttpRequests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/Contracts/Platform/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Api/Contracts/PublicSite/` | Contratos de petición y respuesta HTTP de sitio público. | [docs/features/sitio-publico.md](/features/sitio-publico) | `src/ArquitecturaBaseMultitenant.Api/Contracts/PublicSite/DirectoryQuery.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/Contracts/PublicSite/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Api/Contracts/ReferenceData/` | Contratos de petición y respuesta HTTP de datos de referencia. | [docs/rules/datos-de-referencia.md](/rules/datos-de-referencia) | `src/ArquitecturaBaseMultitenant.Api/Contracts/ReferenceData/ReferenceDataHttpResponse.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/Contracts/ReferenceData/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Api/Controllers/` | Controllers HTTP. | [docs/rules/api-http.md](/rules/api-http) | `src/ArquitecturaBaseMultitenant.Api/Controllers/Organization/RolesController.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/Controllers/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Api/Controllers/Account/` | Controllers HTTP de cuenta. | [docs/features/identidad.md](/features/identidad) | `src/ArquitecturaBaseMultitenant.Api/Controllers/Account/AccountDeletionController.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/Controllers/Account/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Api/Controllers/Auth/` | Controllers HTTP de ingreso. | [docs/features/identidad.md](/features/identidad) | `src/ArquitecturaBaseMultitenant.Api/Controllers/Auth/AccountDeletionCancelController.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/Controllers/Auth/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Api/Controllers/Organization/` | Controllers HTTP de organización. | [docs/features/organizaciones.md](/features/organizaciones) | `src/ArquitecturaBaseMultitenant.Api/Controllers/Organization/CompaniesController.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/Controllers/Organization/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Api/Controllers/Personal/` | Controllers HTTP de acceso personal. | [docs/features/personal.md](/features/personal) | `src/ArquitecturaBaseMultitenant.Application/Services/Roles/RoleService.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/Controllers/Personal/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Api/Controllers/Platform/` | Controllers HTTP de Plataforma. | [docs/features/plataforma.md](/features/plataforma) | `src/ArquitecturaBaseMultitenant.Api/Controllers/Platform/PlatformAccountsController.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/Controllers/Platform/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Api/Controllers/PublicSite/` | Controllers HTTP de sitio público. | [docs/features/sitio-publico.md](/features/sitio-publico) | `src/ArquitecturaBaseMultitenant.Api/Controllers/PublicSite/DirectoryController.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/Controllers/PublicSite/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Api/Controllers/ReferenceData/` | Controllers HTTP de datos de referencia. | [docs/rules/datos-de-referencia.md](/rules/datos-de-referencia) | `src/ArquitecturaBaseMultitenant.Api/Controllers/ReferenceData/ReferenceDataController.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/Controllers/ReferenceData/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Api/Features/` | Adaptadores HTTP de Features. | [docs/rules/modulos-habilitados.md](/rules/modulos-habilitados) | `src/ArquitecturaBaseMultitenant.Api/Features/FeatureGateMiddleware.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/Features/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Api/Files/` | Entrega HTTP de archivos guardados y generados. | [docs/rules/archivos.md](/rules/archivos), [docs/rules/api-http.md](/rules/api-http) | `src/ArquitecturaBaseMultitenant.Api/Files/StoredFileResults.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/Files/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Api/Idempotency/` | Adaptadores HTTP de idempotencia. | [docs/rules/idempotencia.md](/rules/idempotencia) | `src/ArquitecturaBaseMultitenant.Api/Idempotency/IdempotencyFilter.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/Idempotency/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Api/Json/` | Adaptadores HTTP de Json. | [docs/rules/textos-libres.md](/rules/textos-libres) | `src/ArquitecturaBaseMultitenant.Api/Json/NormalizedStringJsonConverter.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/Json/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Api/Legal/` | Adaptadores HTTP de documentos legales. | [docs/rules/datos-personales.md](/rules/datos-personales) | `src/ArquitecturaBaseMultitenant.Api/Legal/LegalAcceptanceMiddleware.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/Legal/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Api/Modules/Assistant/` | Rutas del Asistente. | [Asistente](/features/asistente) | `src/ArquitecturaBaseMultitenant.Api/Modules/Assistant/Controllers/BusinessAssistantController.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/Modules/Assistant/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Api/Modules/Forms/` | Rutas de Formularios. | [Formularios](/features/formularios) | `src/ArquitecturaBaseMultitenant.Api/Modules/Forms/Controllers/BusinessFormCatalogsController.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/Modules/Forms/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Api/Modules/Helpdesk/` | Rutas y contratos de Soporte. | [Soporte](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/soporte/spec.md) | `src/ArquitecturaBaseMultitenant.Api/Modules/Helpdesk/Controllers/BusinessHelpdeskController.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/Modules/Helpdesk/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Api/Modules/Integrations/` | Administración HTTP y servidor MCP. | [Integraciones MCP](/features/mcp) | `src/ArquitecturaBaseMultitenant.Api/Modules/Integrations/Controllers/BusinessIntegrationsController.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/Modules/Integrations/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Api/Modules/WhatsApp/` | Composición del módulo de WhatsApp en la capa. | [docs/features/whatsapp.md](/features/whatsapp) | `src/ArquitecturaBaseMultitenant.Api/Modules/WhatsApp/Contracts/WhatsAppWebhookHttpRequest.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/Modules/WhatsApp/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Api/RateLimiting/` | Adaptadores HTTP de las cuotas compartidas: perfil por ruta, rechazo propio y middleware. | [docs/rules/cuotas.md](/rules/cuotas) | `src/ArquitecturaBaseMultitenant.Api/RateLimiting/RateLimitAttribute.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/RateLimiting/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Api/Tenancy/` | Resolución de organización y subdominio para la petición. | [docs/features/organizaciones.md](/features/organizaciones) | `src/ArquitecturaBaseMultitenant.Api/Tenancy/PublicSiteResolutionMiddleware.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/Tenancy/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Api/Uploads/` | Admisión HTTP compartida para subidas multipart. | [docs/rules/archivos.md](/rules/archivos) | `src/ArquitecturaBaseMultitenant.Api/Uploads/UploadSlotAttribute.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/Uploads/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.AppHost/` | Composición y arranque del entorno Aspire. | [docs/rules/capas-y-flujo.md](/rules/capas-y-flujo) | `src/ArquitecturaBaseMultitenant.AppHost/AppHost.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.AppHost/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/` | Casos de uso, modelos y puertos de la aplicación. | [docs/rules/capas-y-flujo.md](/rules/capas-y-flujo) | `src/ArquitecturaBaseMultitenant.Application/Common/Exceptions/ConcurrencyConflictException.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Common/Conversations/` | Políticas compartidas entre el motor de conversación y los canales de atención. | [Capas y flujo](/rules/capas-y-flujo) | `src/ArquitecturaBaseMultitenant.Application/Common/Conversations/ConversationCasePolicy.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Common/Conversations/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Common/Exceptions/` | Excepciones técnicas: la base las traduce y el servicio las convierte en `Result`. | [docs/rules/result-y-errores.md](/rules/result-y-errores) | `src/ArquitecturaBaseMultitenant.Application/Common/Exceptions/UniqueConstraintViolationException.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Common/Exceptions/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Common/Files/` | Plazo propio para cada operación del almacén: un archivo colgado no frena a los que siguen. | [docs/rules/archivos.md](/rules/archivos) | `src/ArquitecturaBaseMultitenant.Application/Common/Files/FileStoreExtensions.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Common/Files/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Common/Formatting/` | Formato visible de montos, fechas y culturas (`DisplayFormatter`). | [docs/rules/numeros-y-moneda.md](/rules/numeros-y-moneda) | `src/ArquitecturaBaseMultitenant.Application/Common/Formatting/CultureProfiles.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Common/Formatting/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Common/Logging/` | `OperationLog` y los logs de excepción. | [docs/rules/logs.md](/rules/logs) | `src/ArquitecturaBaseMultitenant.Application/Common/Logging/OperationLog.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Common/Logging/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Configuration/` | Opciones de configuración. | [docs/rules/capas-y-flujo.md](/rules/capas-y-flujo) | `src/ArquitecturaBaseMultitenant.Application/Configuration/Auth/BrowserSessionKeys.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Configuration/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Configuration/Auth/` | Opciones de configuración de ingreso. | [docs/features/identidad.md](/features/identidad) | `src/ArquitecturaBaseMultitenant.Application/Configuration/Auth/LoginCodeOptions.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Configuration/Auth/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Configuration/Invitations/` | Opciones de configuración de invitaciones. | [docs/features/organizaciones.md](/features/organizaciones) | `src/ArquitecturaBaseMultitenant.Application/Configuration/Invitations/InvitationOptions.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Configuration/Invitations/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Configuration/Messaging/` | Opciones de configuración de Messaging. | [docs/rules/capas-y-flujo.md](/rules/capas-y-flujo) | `src/ArquitecturaBaseMultitenant.Application/Configuration/Messaging/OutboxOptions.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Configuration/Messaging/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Configuration/Security/` | Opciones de configuración de seguridad: cuotas de arranque, vidas de sesión e idempotencia. | [docs/rules/cuotas.md](/rules/cuotas) | `src/ArquitecturaBaseMultitenant.Application/Configuration/Security/RateLimitOptions.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Configuration/Security/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Interfaces/Integrations/` | Puertos de integraciones externas. | [docs/rules/capas-y-flujo.md](/rules/capas-y-flujo) | `src/ArquitecturaBaseMultitenant.Application/Interfaces/Integrations/Caching/IAccessStatusCache.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Interfaces/Integrations/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Interfaces/Integrations/Capabilities/` | Puertos del catálogo de capacidades y del motor de reportes. | [ADR 0074](/decisions/0074-ia-integral-reportes-y-mcp) | `src/ArquitecturaBaseMultitenant.Application/Interfaces/Integrations/Capabilities/ICapabilityCaller.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Interfaces/Integrations/Capabilities/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Interfaces/Integrations/Phones/` | Puertos de integraciones externas para teléfonos. | [docs/rules/telefonos.md](/rules/telefonos) | `src/ArquitecturaBaseMultitenant.Application/Interfaces/Integrations/Phones/IPhoneNumberDisplayFormatter.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Interfaces/Integrations/Phones/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Interfaces/Persistence/` | Puertos de persistencia. | [docs/rules/persistencia-ef.md](/rules/persistencia-ef) | `src/ArquitecturaBaseMultitenant.Application/Interfaces/Persistence/IRoleRepository.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Interfaces/Persistence/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Interfaces/ReferenceData/` | Puertos de la aplicación para datos de referencia. | [docs/rules/datos-de-referencia.md](/rules/datos-de-referencia) | `src/ArquitecturaBaseMultitenant.Application/Interfaces/ReferenceData/ICurrencyCatalog.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Interfaces/ReferenceData/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Interfaces/Services/` | Puertos de servicios. | [docs/rules/capas-y-flujo.md](/rules/capas-y-flujo) | `src/ArquitecturaBaseMultitenant.Application/Interfaces/Services/IRoleService.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Interfaces/Services/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Models/` | Modelos de entrada y salida. | [docs/rules/numeros-y-moneda.md](/rules/numeros-y-moneda) | `src/ArquitecturaBaseMultitenant.Application/Models/Auditing/OrganizationAuditModels.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Models/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Models/AssistantActions/` | Modelos de las acciones declaradas por cada área. | [docs/guides/agregar-una-accion-al-asistente.md](/guides/agregar-una-accion-al-asistente) | `src/ArquitecturaBaseMultitenant.Application/Models/AssistantActions/AssistantActionDefinition.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Models/AssistantActions/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Models/Auditing/` | Modelos de entrada y salida de auditoría. | [docs/rules/capas-y-flujo.md](/rules/capas-y-flujo) | `src/ArquitecturaBaseMultitenant.Application/Models/Auditing/OrganizationAuditModels.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Models/Auditing/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Models/Auth/` | Modelos de entrada y salida de ingreso. | [docs/features/identidad.md](/features/identidad) | `src/ArquitecturaBaseMultitenant.Application/Models/Auth/AccessSelectionRequest.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Models/Auth/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Models/Branding/` | Modelos de entrada y salida de la marca de cada organización. | [docs/rules/capas-y-flujo.md](/rules/capas-y-flujo) | `src/ArquitecturaBaseMultitenant.Application/Models/Branding/OrganizationBrandModels.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Models/Branding/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Models/Capabilities/` | Modelos del catálogo de capacidades y de los reportes. | [ADR 0074](/decisions/0074-ia-integral-reportes-y-mcp) | `src/ArquitecturaBaseMultitenant.Application/Models/Capabilities/ReportDatasetDefinition.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Models/Capabilities/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Models/Common/` | Modelos de entrada y salida de uso común. | [docs/rules/capas-y-flujo.md](/rules/capas-y-flujo) | `src/ArquitecturaBaseMultitenant.Application/Models/Common/PhoneInputRequest.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Models/Common/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Models/Companies/` | Modelos de entrada y salida de empresas. | [docs/features/organizaciones.md](/features/organizaciones) | `src/ArquitecturaBaseMultitenant.Application/Models/Companies/CompanyMemberModels.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Models/Companies/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Models/Engagement/` | Modelos de entrada y salida de Engagement. | [docs/rules/capas-y-flujo.md](/rules/capas-y-flujo) | `src/ArquitecturaBaseMultitenant.Application/Models/Engagement/ConsumerInteractionResponse.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Models/Engagement/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Models/Execution/` | Modelos de entrada y salida de contexto de ejecución. | [docs/rules/capas-y-flujo.md](/rules/capas-y-flujo) | `src/ArquitecturaBaseMultitenant.Application/Models/Request/ExecutionActor.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Models/Execution/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Models/Features/` | Modelos de entrada y salida de Features. | [docs/rules/capas-y-flujo.md](/rules/capas-y-flujo) | `src/ArquitecturaBaseMultitenant.Application/Models/Features/TenantFeatureRow.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Models/Features/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Models/Files/` | Modelos de entrada y salida de Files. | [docs/rules/capas-y-flujo.md](/rules/capas-y-flujo) | `src/ArquitecturaBaseMultitenant.Application/Models/Files/FileObject.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Models/Files/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Models/Help/` | Modelos de entrada y salida de Help. | [docs/rules/capas-y-flujo.md](/rules/capas-y-flujo) | `src/ArquitecturaBaseMultitenant.Application/Models/Help/HelpArticleModels.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Models/Help/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Models/Home/` | Modelos de entrada y salida de Home. | [docs/features/inicio.md](/features/inicio) | `src/ArquitecturaBaseMultitenant.Application/Models/Home/HomeModels.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Models/Home/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Models/Idempotency/` | Modelos de entrada y salida de idempotencia. | [docs/rules/capas-y-flujo.md](/rules/capas-y-flujo) | `src/ArquitecturaBaseMultitenant.Application/Models/Idempotency/IdempotentReference.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Models/Idempotency/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Models/Identity/` | Modelos de entrada y salida de identidad. | [docs/features/identidad.md](/features/identidad) | `src/ArquitecturaBaseMultitenant.Application/Models/Identity/AccountLoginMethodsResponse.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Models/Identity/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Models/Invitations/` | Modelos de entrada y salida de invitaciones. | [docs/features/organizaciones.md](/features/organizaciones) | `src/ArquitecturaBaseMultitenant.Application/Models/Invitations/AcceptInvitationRequest.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Models/Invitations/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Models/Legal/` | Modelos de entrada y salida de documentos legales. | [docs/rules/capas-y-flujo.md](/rules/capas-y-flujo) | `src/ArquitecturaBaseMultitenant.Application/Models/Legal/AcceptLegalRequest.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Models/Legal/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Models/Messaging/` | Modelos de entrada y salida de Messaging. | [docs/rules/capas-y-flujo.md](/rules/capas-y-flujo) | `src/ArquitecturaBaseMultitenant.Application/Models/Messaging/EmailMessage.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Models/Messaging/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Models/Notifications/` | Modelos de entrada y salida de notificaciones. | [docs/rules/capas-y-flujo.md](/rules/capas-y-flujo) | `src/ArquitecturaBaseMultitenant.Application/Models/Notifications/AccountNotice.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Models/Notifications/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Models/OpenRouter/` | Identidad, titular y límites para usar OpenRouter. | [docs/rules/multitenancy.md](/rules/multitenancy) | `src/ArquitecturaBaseMultitenant.Application/Models/OpenRouter/OpenRouterUsageModels.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Models/OpenRouter/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Models/OrganizationUsers/` | Modelos de entrada y salida de Organization Users. | [docs/features/organizaciones.md](/features/organizaciones) | `src/ArquitecturaBaseMultitenant.Application/Models/OrganizationUsers/OrganizationUserModels.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Models/OrganizationUsers/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Models/Platform/` | Modelos de entrada y salida de Plataforma. | [docs/features/plataforma.md](/features/plataforma) | `src/ArquitecturaBaseMultitenant.Application/Models/Platform/PlatformAccountModels.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Models/Platform/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Models/Profile/` | Modelos de entrada y salida de Profile. | [docs/rules/capas-y-flujo.md](/rules/capas-y-flujo) | `src/ArquitecturaBaseMultitenant.Application/Models/Profile/EffectivePermissions.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Models/Profile/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Models/PublicSite/` | Modelos de entrada y salida de sitio público. | [docs/features/sitio-publico.md](/features/sitio-publico) | `src/ArquitecturaBaseMultitenant.Application/Models/PublicSite/DirectoryEntryRow.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Models/PublicSite/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Models/ReferenceData/` | Modelos de entrada y salida de datos de referencia. | [docs/rules/datos-de-referencia.md](/rules/datos-de-referencia) | `src/ArquitecturaBaseMultitenant.Application/Models/ReferenceData/ReferenceDataResponse.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Models/ReferenceData/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Models/Reports/` | Modelos de entrada y salida de informes. | [docs/rules/capas-y-flujo.md](/rules/capas-y-flujo) | `src/ArquitecturaBaseMultitenant.Application/Models/Roles/RoleRow.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Models/Reports/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Models/Request/` | Modelos de entrada y salida de contexto de petición. | [docs/rules/capas-y-flujo.md](/rules/capas-y-flujo) | `src/ArquitecturaBaseMultitenant.Application/Models/Request/ExecutionActor.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Models/Request/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Models/Roles/` | Modelos de entrada y salida de roles. | [docs/features/roles.md](/features/roles) | `src/ArquitecturaBaseMultitenant.Application/Models/Roles/CreateRoleRequest.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Models/Roles/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Models/Settings/` | Modelos de entrada y salida de Settings. | [docs/rules/capas-y-flujo.md](/rules/capas-y-flujo) | `src/ArquitecturaBaseMultitenant.Application/Models/Settings/OrganizationSettingsModels.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Models/Settings/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Models/Tenancy/` | Modelos de entrada y salida de Tenancy. | [docs/features/organizaciones.md](/features/organizaciones) | `src/ArquitecturaBaseMultitenant.Application/Models/Tenancy/ActiveTenantAdminEmail.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Models/Tenancy/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Models/Time/` | Modelos de entrada y salida de tiempo. | [docs/rules/capas-y-flujo.md](/rules/capas-y-flujo) | `src/ArquitecturaBaseMultitenant.Application/Models/Time/DayRangeUtc.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Models/Time/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Modules/Assistant/` | Casos de uso del Asistente. | [Asistente](/features/asistente) | `src/ArquitecturaBaseMultitenant.Application/Modules/Assistant/Services/AssistantConversationService.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Modules/Assistant/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Modules/Assistant/Actions/` | El registro de las acciones, sus tres herramientas y la calificación. | [ADR 0068](/decisions/0068-acciones-del-asistente) | `src/ArquitecturaBaseMultitenant.Application/Modules/Assistant/Actions/AssistantActionCatalog.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Modules/Assistant/Actions/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Modules/Forms/` | Casos de uso de Formularios. | [Formularios](/features/formularios) | `src/ArquitecturaBaseMultitenant.Application/Modules/Assistant/AssistantModule.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Modules/Forms/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Modules/Helpdesk/` | Registro y modelos de Soporte. | [Soporte](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/soporte/spec.md) | `src/ArquitecturaBaseMultitenant.Application/Modules/Helpdesk/HelpdeskModule.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Modules/Helpdesk/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Modules/Integrations/` | Credenciales, autorización, avisos y comentarios. | [Integraciones MCP](/features/mcp) | `src/ArquitecturaBaseMultitenant.Application/Modules/Integrations/Services/IntegrationCredentialService.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Modules/Integrations/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Modules/WhatsApp/` | Composición del módulo de WhatsApp en la capa. | [docs/features/whatsapp.md](/features/whatsapp) | `src/ArquitecturaBaseMultitenant.Application/Modules/WhatsApp/Interfaces/Integrations/IWhatsAppAvailability.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Modules/WhatsApp/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Modules/WhatsApp/Actions/` | Registro y validación de las acciones del menú de cada turno. | [Motor de WhatsApp](/decisions/0070-motor-que-contesta-whatsapp) | `src/ArquitecturaBaseMultitenant.Application/Modules/WhatsApp/Actions/ConversationActionCatalog.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Modules/WhatsApp/Actions/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Resources/` | Resources de textos visibles en español e inglés. | [docs/rules/textos-y-traducciones.md](/rules/textos-y-traducciones) | `src/ArquitecturaBaseMultitenant.Application/Resources/Errors.resx` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Resources/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Services/` | Servicios de aplicación y sus helpers. | [docs/rules/guardado.md](/rules/guardado) | `src/ArquitecturaBaseMultitenant.Application/Services/Roles/RoleService.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Services/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Services/Auditing/` | Servicios de aplicación y sus helpers de auditoría. | [docs/rules/capas-y-flujo.md](/rules/capas-y-flujo) | `src/ArquitecturaBaseMultitenant.Application/Services/Auditing/AuditingRegistration.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Services/Auditing/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Services/Auth/` | Servicios de aplicación y sus helpers de ingreso. | [docs/features/identidad.md](/features/identidad) | `src/ArquitecturaBaseMultitenant.Application/Services/Auth/AccessSwitchPolicy.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Services/Auth/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Services/Capabilities/` | El invocador único de las capacidades del catálogo. | [ADR 0074](/decisions/0074-ia-integral-reportes-y-mcp) | `src/ArquitecturaBaseMultitenant.Application/Services/Capabilities/CapabilityInvoker.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Services/Capabilities/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Services/Companies/` | Servicios de aplicación y sus helpers de empresas. | [docs/features/organizaciones.md](/features/organizaciones) | `src/ArquitecturaBaseMultitenant.Application/Services/Companies/CompaniesRegistration.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Services/Companies/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Services/Features/` | Helpers del núcleo de Features: los topes de los módulos. | [docs/rules/modulos-habilitados.md](/rules/modulos-habilitados) | `src/ArquitecturaBaseMultitenant.Application/Services/Features/ModuleLimitResolver.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Services/Features/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Services/Files/` | Registro del archivo verificado dentro de la transacción del dueño. | [docs/rules/archivos.md](/rules/archivos) | `src/ArquitecturaBaseMultitenant.Application/Services/Files/StoredFileWriter.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Services/Files/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Services/Home/` | Servicios de aplicación y sus helpers de Home. | [docs/features/inicio.md](/features/inicio) | `src/ArquitecturaBaseMultitenant.Application/Services/Home/HomeRegistration.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Services/Home/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Services/Identity/` | Servicios de aplicación y sus helpers de identidad. | [docs/features/identidad.md](/features/identidad) | `src/ArquitecturaBaseMultitenant.Application/Services/Identity/AccountGoogleService.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Services/Identity/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Services/Invitations/` | Servicios de aplicación y sus helpers de invitaciones. | [docs/features/organizaciones.md](/features/organizaciones) | `src/ArquitecturaBaseMultitenant.Application/Services/Invitations/InvitationAcceptanceGuard.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Services/Invitations/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Services/Legal/` | Servicios de aplicación y sus helpers de documentos legales. | [docs/rules/capas-y-flujo.md](/rules/capas-y-flujo) | `src/ArquitecturaBaseMultitenant.Application/Services/Legal/AccountDeletionCancelIssuer.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Services/Legal/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Services/Messaging/` | Servicios de aplicación y sus helpers de Messaging. | [docs/rules/capas-y-flujo.md](/rules/capas-y-flujo) | `src/ArquitecturaBaseMultitenant.Application/Services/Messaging/MessagingRegistration.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Services/Messaging/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Services/Notifications/` | Servicios de aplicación y sus helpers de la campana. | [docs/features/identidad.md](/features/identidad) | `src/ArquitecturaBaseMultitenant.Application/Services/Notifications/NotificationsRegistration.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Services/Notifications/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Services/OpenRouter/` | Selección y revalidación del titular de OpenRouter. | [docs/rules/permisos.md](/rules/permisos) | `src/ArquitecturaBaseMultitenant.Application/Services/OpenRouter/OpenRouterUsagePolicy.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Services/OpenRouter/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Services/Branding/` | Servicios de aplicación y sus helpers de Marca. | [docs/features/marca.md](/features/marca) | `src/ArquitecturaBaseMultitenant.Application/Services/Branding/OrganizationBrandService.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Services/Branding/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Services/OrganizationSettings/` | Servicios de aplicación y sus helpers de Organization Settings. | [docs/features/organizaciones.md](/features/organizaciones) | `src/ArquitecturaBaseMultitenant.Application/Services/OrganizationSettings/LoginMethodDomainLinker.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Services/OrganizationSettings/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Services/OrganizationUsers/` | Servicios de aplicación y sus helpers de Organization Users. | [docs/features/organizaciones.md](/features/organizaciones) | `src/ArquitecturaBaseMultitenant.Application/Services/OrganizationUsers/CompanyInvitationPolicy.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Services/OrganizationUsers/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Services/Personal/` | Servicios de aplicación y sus helpers de acceso personal. | [docs/features/personal.md](/features/personal) | `src/ArquitecturaBaseMultitenant.Application/Services/Roles/RoleService.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Services/Personal/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Services/Platform/` | Servicios de aplicación y sus helpers de Plataforma. | [docs/features/plataforma.md](/features/plataforma) | `src/ArquitecturaBaseMultitenant.Application/Services/Platform/PlatformAccountDeletionService.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Services/Platform/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Services/Profile/` | Servicios de aplicación y sus helpers de Profile. | [docs/rules/capas-y-flujo.md](/rules/capas-y-flujo) | `src/ArquitecturaBaseMultitenant.Application/Services/Profile/ProfileEffectivePermissionsBuilder.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Services/Profile/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Services/PublicSite/` | Servicios de aplicación y sus helpers de sitio público. | [docs/features/sitio-publico.md](/features/sitio-publico) | `src/ArquitecturaBaseMultitenant.Application/Services/PublicSite/DirectoryService.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Services/PublicSite/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Services/ReferenceData/` | Servicios de aplicación y sus helpers de datos de referencia. | [docs/rules/datos-de-referencia.md](/rules/datos-de-referencia) | `src/ArquitecturaBaseMultitenant.Application/Services/ReferenceData/ReferenceDataService.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Services/ReferenceData/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Services/Roles/` | Servicios de aplicación y sus helpers de roles. | [docs/features/roles.md](/features/roles) | `src/ArquitecturaBaseMultitenant.Application/Services/Roles/PermissionService.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Services/Roles/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Validation/` | Validadores de entrada. | [docs/rules/validacion.md](/rules/validacion) | `src/ArquitecturaBaseMultitenant.Application/Validation/Roles/CreateRoleRequestValidator.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Validation/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Validation/Auditing/` | Validadores de entrada de auditoría. | [docs/rules/capas-y-flujo.md](/rules/capas-y-flujo) | `src/ArquitecturaBaseMultitenant.Application/Validation/Auditing/ListOrganizationAuditRequestValidator.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Validation/Auditing/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Validation/Auth/` | Validadores de entrada de ingreso. | [docs/features/identidad.md](/features/identidad) | `src/ArquitecturaBaseMultitenant.Application/Validation/Auth/AccountRecoveryRequestValidators.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Validation/Auth/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Validation/Companies/` | Validadores de entrada de empresas. | [docs/features/organizaciones.md](/features/organizaciones) | `src/ArquitecturaBaseMultitenant.Application/Validation/Companies/CompanyMemberValidators.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Validation/Companies/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Validation/Identity/` | Validadores de entrada de identidad. | [docs/features/identidad.md](/features/identidad) | `src/ArquitecturaBaseMultitenant.Application/Validation/Identity/AddLoginEmailRequestValidator.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Validation/Identity/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Validation/Invitations/` | Validadores de entrada de invitaciones. | [docs/features/organizaciones.md](/features/organizaciones) | `src/ArquitecturaBaseMultitenant.Application/Validation/Invitations/AcceptInvitationRequestValidator.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Validation/Invitations/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Validation/Legal/` | Validadores de entrada de documentos legales. | [docs/rules/capas-y-flujo.md](/rules/capas-y-flujo) | `src/ArquitecturaBaseMultitenant.Application/Validation/Legal/AcceptLegalRequestValidator.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Validation/Legal/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Validation/Branding/` | Validadores de entrada de Marca. | [docs/features/marca.md](/features/marca) | `src/ArquitecturaBaseMultitenant.Application/Validation/Branding/UpdateOrganizationBrandRequestValidator.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Validation/Branding/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Validation/OrganizationSettings/` | Validadores de entrada de Organization Settings. | [docs/features/organizaciones.md](/features/organizaciones) | `src/ArquitecturaBaseMultitenant.Application/Validation/OrganizationSettings/RegisterOrganizationDomainRequestValidator.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Validation/OrganizationSettings/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Validation/OrganizationUsers/` | Validadores de entrada de Organization Users. | [docs/features/organizaciones.md](/features/organizaciones) | `src/ArquitecturaBaseMultitenant.Application/Validation/OrganizationUsers/OrganizationUserValidators.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Validation/OrganizationUsers/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Validation/Platform/` | Validadores de entrada de Plataforma. | [docs/features/plataforma.md](/features/plataforma) | `src/ArquitecturaBaseMultitenant.Application/Validation/Platform/ListPlatformAuditRequestValidator.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Validation/Platform/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Validation/Profile/` | Validadores de entrada de Profile. | [docs/rules/capas-y-flujo.md](/rules/capas-y-flujo) | `src/ArquitecturaBaseMultitenant.Application/Validation/Profile/UpdateMeRequestValidator.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Validation/Profile/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Validation/PublicSite/` | Validadores de entrada de sitio público. | [docs/features/sitio-publico.md](/features/sitio-publico) | `src/ArquitecturaBaseMultitenant.Application/Validation/PublicSite/ListDirectoryRequestValidator.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Validation/PublicSite/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Application/Validation/Roles/` | Validadores de entrada de roles. | [docs/features/roles.md](/features/roles) | `src/ArquitecturaBaseMultitenant.Application/Validation/Roles/CreateRoleRequestValidator.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Validation/Roles/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Domain/` | Entidades, valores y errores de dominio. | [docs/rules/capas-y-flujo.md](/rules/capas-y-flujo) | `src/ArquitecturaBaseMultitenant.Domain/Assistant/AssistantAttachment.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Domain/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Domain/Assistant/` | Entidades, valores y errores de asistente. | [docs/features/asistente.md](/features/asistente) | `src/ArquitecturaBaseMultitenant.Domain/Assistant/AssistantAttachment.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Domain/Assistant/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Domain/Auditing/` | Entidades, valores y errores de auditoría. | [docs/rules/modulos.md](/rules/modulos) | `src/ArquitecturaBaseMultitenant.Domain/Auditing/AuditAction.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Domain/Auditing/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Domain/Authentication/` | Entidades, valores y errores de Authentication. | [docs/rules/modulos.md](/rules/modulos) | `src/ArquitecturaBaseMultitenant.Domain/Authentication/AccountErrors.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Domain/Authentication/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Domain/Authorization/` | Autorización de rutas y permisos HTTP. | [docs/features/roles.md](/features/roles) | `src/ArquitecturaBaseMultitenant.Domain/Authorization/Permissions.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Domain/Authorization/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Domain/Branding/` | Reglas, colores, letras y errores de la marca de cada organización. | [docs/rules/result-y-errores.md](/rules/result-y-errores) | `src/ArquitecturaBaseMultitenant.Domain/Branding/BrandErrors.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Domain/Branding/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Domain/Capabilities/` | Errores del catálogo de capacidades y del motor de reportes. | [ADR 0074](/decisions/0074-ia-integral-reportes-y-mcp) | `src/ArquitecturaBaseMultitenant.Domain/Capabilities/CapabilityErrors.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Domain/Capabilities/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Domain/Common/` | Entidades, valores y errores de uso común. | [docs/rules/multitenancy.md](/rules/multitenancy) | `src/ArquitecturaBaseMultitenant.Domain/Common/Entity.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Domain/Common/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Domain/Companies/` | Entidades, valores y errores de empresas. | [docs/features/organizaciones.md](/features/organizaciones) | `src/ArquitecturaBaseMultitenant.Domain/Tenancy/Company.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Domain/Companies/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Domain/Features/` | Entidades, valores y errores de Features. | [docs/rules/modulos-habilitados.md](/rules/modulos-habilitados) | `src/ArquitecturaBaseMultitenant.Domain/Features/Features.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Domain/Features/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Domain/Files/` | Archivos privados de organización y de Plataforma. | [docs/rules/archivos.md](/rules/archivos) | `src/ArquitecturaBaseMultitenant.Domain/Files/StoredFile.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Domain/Files/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Domain/Forms/` | Entidades, valores y errores de los catálogos de Formularios. | [Formularios](/features/formularios) | `src/ArquitecturaBaseMultitenant.Domain/Forms/FormCatalogErrors.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Domain/Forms/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Domain/Helpdesk/` | Reglas de acceso a los pedidos de Soporte. | [docs/rules/modulos.md](/rules/modulos) | `src/ArquitecturaBaseMultitenant.Domain/Helpdesk/HelpdeskAccessPolicy.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Domain/Helpdesk/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Domain/Invitations/` | Entidades, valores y errores de invitaciones. | [docs/features/organizaciones.md](/features/organizaciones) | `src/ArquitecturaBaseMultitenant.Domain/Invitations/Invitation.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Domain/Invitations/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Domain/Legal/` | Entidades, valores y errores de documentos legales. | [docs/rules/modulos.md](/rules/modulos) | `src/ArquitecturaBaseMultitenant.Domain/Legal/AccountDeletionCancelTicket.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Domain/Legal/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Domain/Messaging/` | Entidades, valores y errores de Messaging. | [docs/rules/modulos.md](/rules/modulos) | `src/ArquitecturaBaseMultitenant.Domain/Messaging/OutboxChannel.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Domain/Messaging/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Domain/Platform/` | Entidades, valores y errores de Plataforma. | [docs/features/plataforma.md](/features/plataforma) | `src/ArquitecturaBaseMultitenant.Domain/Platform/AccountRecoveryErrors.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Domain/Platform/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Domain/PublicSite/` | Entidades, valores y errores de sitio público. | [docs/features/sitio-publico.md](/features/sitio-publico) | `src/ArquitecturaBaseMultitenant.Domain/PublicSite/PublicPage.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Domain/PublicSite/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Domain/ReferenceData/` | Entidades, valores y errores de datos de referencia. | [docs/rules/datos-de-referencia.md](/rules/datos-de-referencia) | `src/ArquitecturaBaseMultitenant.Domain/ReferenceData/Currency.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Domain/ReferenceData/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Domain/Results/` | Entidades, valores y errores de Results. | [docs/rules/modulos.md](/rules/modulos) | `src/ArquitecturaBaseMultitenant.Domain/Results/ContractErrors.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Domain/Results/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Domain/Settings/` | Entidades, valores y errores de Settings. | [docs/rules/modulos.md](/rules/modulos) | `src/ArquitecturaBaseMultitenant.Domain/Settings/BusinessSignupMode.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Domain/Settings/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Domain/Tenancy/` | Resolución de organización y subdominio para la petición. | [docs/features/organizaciones.md](/features/organizaciones) | `src/ArquitecturaBaseMultitenant.Domain/Tenancy/AccessErrors.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Domain/Tenancy/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Domain/Users/` | Entidades, valores y errores de Users. | [docs/rules/modulos.md](/rules/modulos) | `src/ArquitecturaBaseMultitenant.Domain/Users/Access.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Domain/Users/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Domain/ValueObjects/` | Entidades, valores y errores de Value Objects. | [docs/rules/numeros-y-moneda.md](/rules/numeros-y-moneda) | `src/ArquitecturaBaseMultitenant.Domain/ValueObjects/Money.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Domain/ValueObjects/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Domain/ValueObjects/TaxIdValidators/` | Entidades, valores y errores de Tax Id Validators. | [docs/rules/identificacion-fiscal.md](/rules/identificacion-fiscal) | `src/ArquitecturaBaseMultitenant.Domain/ValueObjects/TaxIdValidators/ArgentineCuitValidator.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Domain/ValueObjects/TaxIdValidators/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Domain/WhatsApp/` | Entidades, valores y errores de WhatsApp. | [docs/features/whatsapp.md](/features/whatsapp) | `src/ArquitecturaBaseMultitenant.Domain/WhatsApp/WhatsAppCodeErrors.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Domain/WhatsApp/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Infrastructure/` | Adaptadores técnicos y persistencia. | [docs/rules/capas-y-flujo.md](/rules/capas-y-flujo) | `src/ArquitecturaBaseMultitenant.Infrastructure/Queues/DispatchReceiver.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Infrastructure/BackgroundJobs/` | Adaptadores técnicos de Background Jobs. | [docs/rules/multitenancy.md](/rules/multitenancy) | `src/ArquitecturaBaseMultitenant.Infrastructure/BackgroundJobs/TenantJobRunner.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/BackgroundJobs/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Caching/` | Adaptadores técnicos de Redis: la caché compartida y el contador de cuotas. | [docs/rules/cache.md](/rules/cache) | `src/ArquitecturaBaseMultitenant.Infrastructure/Caching/TenantStatusCache.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Caching/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Conversations/` | Adaptadores apagados de los puertos neutrales de conversación. | [Módulos](/rules/modulos) | `src/ArquitecturaBaseMultitenant.Infrastructure/Conversations/DisabledConversationAgent.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Conversations/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Features/` | Adaptadores técnicos de Features. | [docs/rules/modulos-habilitados.md](/rules/modulos-habilitados) | `src/ArquitecturaBaseMultitenant.Infrastructure/Features/TenantFeatureFilter.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Features/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Files/` | Almacenamiento privado local, inspección de contenido, miniaturas y diario de compensación. | [docs/rules/archivos.md](/rules/archivos), [docs/rules/capas-y-flujo.md](/rules/capas-y-flujo) | `src/ArquitecturaBaseMultitenant.Infrastructure/Files/FileIntake.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Files/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Idempotency/` | Adaptadores técnicos de idempotencia. | [docs/rules/idempotencia.md](/rules/idempotencia) | `src/ArquitecturaBaseMultitenant.Infrastructure/Idempotency/IdempotencyStore.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Idempotency/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Identity/` | Adaptadores técnicos de identidad. | [docs/features/identidad.md](/features/identidad) | `src/ArquitecturaBaseMultitenant.Infrastructure/Identity/ApplicationUser.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Identity/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Identity/Deletion/` | Adaptadores técnicos de identidad / Deletion. | [docs/rules/datos-personales.md](/rules/datos-personales) | `src/ArquitecturaBaseMultitenant.Infrastructure/Identity/Deletion/LegalAcceptanceDeletionParticipant.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Identity/Deletion/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Messaging/` | Adaptadores técnicos de Messaging. | [docs/rules/guardado.md](/rules/guardado) | `src/ArquitecturaBaseMultitenant.Infrastructure/Messaging/Outbox.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Messaging/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Messaging/Email/Templates/` | Adaptadores técnicos de Messaging / correo / Templates. | [docs/rules/textos-y-traducciones.md](/rules/textos-y-traducciones) | `src/ArquitecturaBaseMultitenant.Infrastructure/Messaging/Email/Templates/LoginCode.html` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Messaging/Email/Templates/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Modules/` | Módulos opcionales y su composición en la capa. | [docs/rules/capas-y-flujo.md](/rules/capas-y-flujo) | `src/ArquitecturaBaseMultitenant.Infrastructure/Modules/Assistant/AnthropicChatClientFactory.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Modules/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Modules/Assistant/` | Adaptadores técnicos de módulos / asistente. | [docs/features/asistente.md](/features/asistente) | `src/ArquitecturaBaseMultitenant.Infrastructure/Modules/Assistant/AnthropicChatClientFactory.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Modules/Assistant/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Modules/Assistant/Email/` | Renderizado de los avisos del tope del asistente (tablero Mensajes), sobre el armado común de avisos del núcleo. | [docs/rules/textos-y-traducciones.md](/rules/textos-y-traducciones) | `src/ArquitecturaBaseMultitenant.Infrastructure/Modules/Assistant/Email/AssistantBudgetEmailRenderer.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Modules/Assistant/Email/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Modules/Assistant/Export/` | Exportación Markdown/PDF de chats del asistente. | [docs/rules/capas-y-flujo.md](/rules/capas-y-flujo) | `src/ArquitecturaBaseMultitenant.Infrastructure/Modules/Assistant/Export/AssistantExportRenderer.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Modules/Assistant/Export/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Modules/Assistant/Help/Articles/jobs/` | Ayuda bilingüe sobre horarios y pendientes, solo para operadores con permiso. | [docs/features/plataforma-trabajos.md](/features/plataforma-trabajos) | `src/ArquitecturaBaseMultitenant.Infrastructure/Modules/Assistant/Help/Articles/jobs/jobs.es.md` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Modules/Assistant/Help/Articles/jobs/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Modules/Assistant/Help/` | Lector y artículos bilingües de ayuda del asistente. | [docs/features/asistente.md](/features/asistente) | `src/ArquitecturaBaseMultitenant.Infrastructure/Modules/Assistant/Help/RepositoryHelpArticleReader.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Modules/Assistant/Help/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Modules/Forms/` | Adaptadores técnicos de módulos / formularios. | [Formularios](/features/formularios) | `src/ArquitecturaBaseMultitenant.Infrastructure/Modules/Assistant/AssistantModule.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Modules/Forms/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Modules/Helpdesk/` | Persistencia de Soporte. | [Soporte](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/soporte/spec.md) | `src/ArquitecturaBaseMultitenant.Infrastructure/Modules/Helpdesk/HelpdeskModule.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Modules/Helpdesk/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Modules/WhatsApp/` | Adaptadores técnicos de módulos / WhatsApp. | [docs/features/whatsapp.md](/features/whatsapp) | `src/ArquitecturaBaseMultitenant.Infrastructure/Modules/WhatsApp/Disabled/DisabledWhatsAppAvailability.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Modules/WhatsApp/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Pdf/` | Generación de PDF A4 con fuente incrustada. | [docs/rules/archivos.md](/rules/archivos), [docs/rules/capas-y-flujo.md](/rules/capas-y-flujo) | `src/ArquitecturaBaseMultitenant.Infrastructure/Pdf/PdfRenderer.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Pdf/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/` | Adaptadores técnicos de persistencia. | [docs/rules/persistencia-ef.md](/rules/persistencia-ef) | `src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/TenantContext.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Configurations/Identity/` | Configuraciones EF del esquema identidad. | [docs/features/identidad.md](/features/identidad) | `src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Configurations/Identity/AccountDeletionCancelTicketConfiguration.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Configurations/Identity/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Configurations/Platform/` | Configuraciones EF del esquema Plataforma. | [docs/features/plataforma.md](/features/plataforma) | `src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Configurations/Platform/AccountRecoveryNoticeConfiguration.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Configurations/Platform/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Configurations/Platform/ReferenceData/` | Configuraciones EF del esquema datos de referencia. | [docs/rules/datos-de-referencia.md](/rules/datos-de-referencia) | `src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Configurations/Platform/ReferenceData/CurrencyConfiguration.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Configurations/Platform/ReferenceData/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Configurations/PublicSite/` | Configuraciones EF del esquema sitio público. | [docs/features/sitio-publico.md](/features/sitio-publico) | `src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Configurations/PublicSite/PublicPageConfiguration.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Configurations/PublicSite/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Configurations/Tenant/` | Configuraciones EF del esquema Tenant. | [docs/rules/persistencia-ef.md](/rules/persistencia-ef) | `src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Configurations/Tenant/AuditEntryConfiguration.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Configurations/Tenant/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Migrations/` | Migraciones EF y snapshot del modelo de persistencia. | [docs/rules/persistencia-ef.md](/rules/persistencia-ef) | `src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Migrations/20260928234948_InitialSchema.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Migrations/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Readers/` | Lectores EF. | [docs/rules/datos-de-referencia.md](/rules/datos-de-referencia) | `src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Readers/ReferenceDataReader.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Readers/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Repositories/` | Repositorios EF. | [docs/rules/guardado.md](/rules/guardado) | `src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Repositories/RoleRepository.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Repositories/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Seed/ReferenceData/` | Adaptadores técnicos de persistencia / Seed / datos de referencia. | [docs/rules/datos-de-referencia.md](/rules/datos-de-referencia) | `src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Seed/ReferenceData/currencies.json` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Seed/ReferenceData/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Phones/` | Adaptadores técnicos de teléfonos. | [docs/rules/telefonos.md](/rules/telefonos) | `src/ArquitecturaBaseMultitenant.Infrastructure/Phones/LibPhoneNumberDisplayFormatter.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Phones/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Infrastructure/ReferenceData/` | Adaptadores técnicos de datos de referencia. | [docs/rules/datos-de-referencia.md](/rules/datos-de-referencia) | `src/ArquitecturaBaseMultitenant.Infrastructure/ReferenceData/JsonReferenceDataCatalog.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/ReferenceData/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Infrastructure/RequestContext/` | Adaptadores técnicos de Request Context. | [docs/rules/capas-y-flujo.md](/rules/capas-y-flujo) | `src/ArquitecturaBaseMultitenant.Infrastructure/RequestContext/ExecutionActorContext.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/RequestContext/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Security/` | Adaptadores técnicos de seguridad. | [docs/rules/capas-y-flujo.md](/rules/capas-y-flujo) | `src/ArquitecturaBaseMultitenant.Infrastructure/Security/InvitationTokenProtector.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Security/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Speech/` | Adaptador apagado del puerto neutral de transcripción. | [Módulos](/rules/modulos) | `src/ArquitecturaBaseMultitenant.Infrastructure/Speech/DisabledSpeechTranscriber.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Speech/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Infrastructure/StructuredData/` | Adaptadores técnicos de datos estructurados: implementaciones apagadas sin módulo instalado. | [docs/rules/modulos.md](/rules/modulos) | `src/ArquitecturaBaseMultitenant.Infrastructure/StructuredData/DisabledStructuredContactSource.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/StructuredData/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Time/` | Adaptadores técnicos de tiempo. | [docs/rules/capas-y-flujo.md](/rules/capas-y-flujo) | `src/ArquitecturaBaseMultitenant.Infrastructure/Time/TimeZoneService.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Time/AGENTS.md) |
| `src/ArquitecturaBaseMultitenant.ServiceDefaults/` | Configuración común de observabilidad, resiliencia y salud. | [docs/rules/capas-y-flujo.md](/rules/capas-y-flujo) | `src/ArquitecturaBaseMultitenant.ServiceDefaults/Extensions.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.ServiceDefaults/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/` | Proyecto de pruebas de integración. | [docs/rules/capas-y-flujo.md](/rules/capas-y-flujo) | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Organization/RolesTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Account/` | Pruebas de integración de la cuenta. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Account/DataExportTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Account/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Api/` | Pruebas de integración: Api. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Api/IdempotencyModeContractTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Api/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Auth/` | Pruebas de integración: ingreso. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Auth/AccountGoogleProtocolTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Auth/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Contracts/` | Pruebas de integración: Contracts. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Contracts/Etapa8ContractTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Contracts/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/ErrorHandling/` | Pruebas de integración: Error Handling. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/ErrorHandling/CursorErrorMappingTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/ErrorHandling/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Features/` | Pruebas de integración: Features. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Features/FeatureAvailabilityPolicyTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Features/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Files/` | Pruebas del almacenamiento privado y sus compensaciones. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Files/LocalFileStoreTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Files/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Hosting/` | Pruebas de integración: Hosting. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Hosting/HealthCheckTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Hosting/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Identity/` | Pruebas de integración: identidad. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Identity/AccountMethodsHttpTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Identity/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Json/` | Pruebas de integración: Json. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Json/DateOnlyTimeOnlyTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Json/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Legal/` | Pruebas de integración: documentos legales. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Legal/AccountDeletionLoginTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Legal/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Localization/` | Pruebas de integración: Localization. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Localization/LocalizationTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Localization/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Messaging/` | Pruebas de integración: Messaging. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Messaging/AccountNoticeTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Messaging/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/` | Pruebas de integración: módulos. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Assistant/AssistantAuthorizationTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Assistant/` | Pruebas de integración: módulos / asistente. | [docs/features/asistente.md](/features/asistente) | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Assistant/AssistantTestData.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Assistant/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Forms/` | Pruebas de integración: módulos / formularios. | [Formularios](/features/formularios) | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Forms/ExplicitRouteInventoryTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Forms/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Helpdesk/` | Disponibilidad y accesos de Soporte. | [Soporte](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/soporte/spec.md) | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Helpdesk/HelpdeskAvailabilityTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Helpdesk/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/TechnicalContribution/` | Pruebas de integración: módulos / Technical Contribution. | [docs/rules/capas-y-flujo.md](/rules/capas-y-flujo) | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/TechnicalContribution/Persistence/TechnicalContribution.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/TechnicalContribution/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/WhatsApp/` | Pruebas de integración: módulos / WhatsApp. | [docs/features/whatsapp.md](/features/whatsapp) | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/WhatsApp/TestControllerApplicationPart.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/WhatsApp/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Organization/` | Pruebas de integración: organización. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Organization/CompaniesTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Organization/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Persistence/` | Pruebas de integración: persistencia. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Persistence/AccountRecoveryNoticeMigrationTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Persistence/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Platform/` | Pruebas de integración: Plataforma. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Platform/PlatformAccountAdministrationTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Platform/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/PublicSite/` | Pruebas de integración: sitio público. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/PublicSite/DirectoryTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/PublicSite/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/ReferenceData/` | Pruebas de integración: datos de referencia. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/ReferenceData/ReferenceDataApiTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/ReferenceData/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Security/` | Pruebas de integración: seguridad. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Security/LoginCodeSecurityTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Security/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Support/` | Pruebas de integración: Support. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Support/AccountJourney.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Support/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Tenancy/` | Pruebas de integración: Tenancy. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Tenancy/AccessStatusCacheTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Tenancy/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/` | Pruebas de integración: Test Features. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/Access/BusinessOnlyController.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/ChannelQuestions/` | Preguntas de cierre de cada área, con y sin permiso. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/ChannelQuestions/jobs/AssistantToolsExecutionTests.Jobs.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/ChannelQuestions/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/ChannelQuestions/companies/` | Selección explícita de empresa y pausa del turno. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/ChannelQuestions/companies/CompanyQuestionTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/ChannelQuestions/companies/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/ChannelQuestions/helpdesk/` | Consultas de Soporte, permisos y revocación antes de entregar. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/ChannelQuestions/helpdesk/AssistantToolsExecutionTests.Helpdesk.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/ChannelQuestions/helpdesk/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/ChannelQuestions/identity/` | Preguntas personales y exclusión de credenciales de organización. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/ChannelQuestions/identity/AssistantDynamicAuthorizationTests.Personal.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/ChannelQuestions/identity/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/ChannelQuestions/jobs/` | Contexto de Trabajos, lecturas y revocación antes de entregar. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/ChannelQuestions/jobs/AssistantContextTests.Jobs.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/ChannelQuestions/jobs/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/ChannelQuestions/platform/` | Consultas de Plataforma con y sin el permiso individual del operador. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/ChannelQuestions/platform/AssistantDynamicAuthorizationTests.Platform.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/ChannelQuestions/platform/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/ChannelQuestions/users/` | Consultas de usuarios, roles, invitaciones y auditoría en la aplicación y en MCP. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/ChannelQuestions/users/AssistantDynamicAuthorizationTests.Organization.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/ChannelQuestions/users/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/AssistantBrowser/` | Fixture privada del recorrido del asistente en Testing aislado. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/AssistantBrowser/AssistantFileBridge.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/AssistantBrowser/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/AssistantQualification/` | Casos y motor de la calificación de las acciones del Asistente. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/AssistantQualification/QualificationPrompts.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/AssistantQualification/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/Capabilities/` | Fuente de prueba de un área inventada para verificar registro de capacidades y pantallas sin tocar el motor (IA-04). | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/Capabilities/TestAreaCapabilitySource.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/Capabilities/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Time/` | Pruebas de integración: tiempo. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Time/TimeZoneServiceTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Time/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Application.UnitTests/` | Proyecto de pruebas de unidad. | [docs/rules/capas-y-flujo.md](/rules/capas-y-flujo) | `tests/ArquitecturaBaseMultitenant.Application.UnitTests/ModuleServiceControlProbe.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Application.UnitTests/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Application.UnitTests/BackgroundJobs/` | Pruebas de unidad: trabajos de fondo. | [docs/rules/trabajos-de-fondo.md](/rules/trabajos-de-fondo) | `tests/ArquitecturaBaseMultitenant.Application.UnitTests/BackgroundJobs/DrainGateTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Application.UnitTests/BackgroundJobs/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Application.UnitTests/Common/` | Pruebas de unidad: uso común. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Application.UnitTests/Common/CultureProfilesTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Application.UnitTests/Common/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Application.UnitTests/Formatting/` | Pruebas de unidad: Formatting. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Application.UnitTests/Formatting/VersionWireFormatterTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Application.UnitTests/Formatting/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Application.UnitTests/Identity/` | Pruebas de unidad: identidad. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Application.UnitTests/Identity/AccountDeletionPolicyTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Application.UnitTests/Identity/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Application.UnitTests/Legal/` | Pruebas del procesamiento de pedidos de datos. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Application.UnitTests/Legal/DataExportProcessingTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Application.UnitTests/Legal/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Application.UnitTests/Messaging/` | Pruebas de unidad: Messaging. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Application.UnitTests/Messaging/ChannelContractsTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Application.UnitTests/Messaging/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Application.UnitTests/Modules/` | Pruebas de unidad: módulos. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Application.UnitTests/Modules/Assistant/AssistantContractValidationTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Application.UnitTests/Modules/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Application.UnitTests/Modules/Assistant/` | Pruebas de unidad: módulos / asistente. | [docs/features/asistente.md](/features/asistente) | `tests/ArquitecturaBaseMultitenant.Application.UnitTests/Modules/Assistant/AssistantContractValidationTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Application.UnitTests/Modules/Assistant/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Application.UnitTests/Modules/Forms/` | Pruebas de unidad: módulos / formularios. | [Formularios](/features/formularios) | `tests/ArquitecturaBaseMultitenant.Application.UnitTests/Modules/Forms/UpdateFormCatalogRequestValidatorTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Application.UnitTests/Modules/Forms/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Application.UnitTests/Modules/Helpdesk/` | Validación de pedidos de Soporte. | [Soporte](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/soporte/spec.md) | `tests/ArquitecturaBaseMultitenant.Application.UnitTests/Modules/Helpdesk/CreateHelpdeskRequestValidatorTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Application.UnitTests/Modules/Helpdesk/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Application.UnitTests/Modules/Integrations/` | Pruebas unitarias de Integraciones. | [Integraciones MCP](/features/mcp) | `tests/ArquitecturaBaseMultitenant.Application.UnitTests/Modules/Integrations/ScheduledJobOutcomeTests.Integrations.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Application.UnitTests/Modules/Integrations/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Application.UnitTests/Modules/WhatsApp/` | Pruebas de unidad: módulos / WhatsApp. | [docs/features/whatsapp.md](/features/whatsapp) | `tests/ArquitecturaBaseMultitenant.Application.UnitTests/Modules/WhatsApp/DependencyInjectionTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Application.UnitTests/Modules/WhatsApp/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Application.UnitTests/Persistence/` | Pruebas de unidad: persistencia. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Application.UnitTests/Persistence/FakeUnitOfWorkTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Application.UnitTests/Persistence/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Application.UnitTests/ReferenceData/` | Pruebas de unidad: datos de referencia. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Application.UnitTests/ReferenceData/ReferenceDataCatalogTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Application.UnitTests/ReferenceData/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Application.UnitTests/Resources/` | Pruebas de unidad: Resources. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Application.UnitTests/Resources/ErrorTextsTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Application.UnitTests/Resources/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Application.UnitTests/Services/` | Pruebas de unidad: Services. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Application.UnitTests/Services/Auth/AccessSwitchPolicyTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Application.UnitTests/Services/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Application.UnitTests/StructuredData/` | Pruebas de unidad: puertos neutrales de datos estructurados y sus versiones apagadas. | [docs/rules/modulos.md](/rules/modulos) | `tests/ArquitecturaBaseMultitenant.Application.UnitTests/StructuredData/DisabledStructuredDataPortsTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Application.UnitTests/StructuredData/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Application.UnitTests/TestDoubles/` | Pruebas de unidad: Test Doubles. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Application.UnitTests/TestDoubles/FakeTenantContext.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Application.UnitTests/TestDoubles/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.ArchitectureTests/` | Proyecto de pruebas de arquitectura. | [docs/rules/capas-y-flujo.md](/rules/capas-y-flujo) | `tests/ArquitecturaBaseMultitenant.ArchitectureTests/ApplicationNamespaceShape.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.ArchitectureTests/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.ArchitectureTests/Modules/` | Pruebas de arquitectura: módulos. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.ArchitectureTests/Modules/Assistant/ApplicationServicesTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.ArchitectureTests/Modules/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.ArchitectureTests/CapabilityCoverage/` | Rutas y exclusiones de canal que comprueba CapabilityDeclarationTests. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.ArchitectureTests/CapabilityCoverage/jobs.tsv` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.ArchitectureTests/CapabilityCoverage/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.ArchitectureTests/Modules/Assistant/` | Pruebas de arquitectura: módulos / asistente. | [docs/features/asistente.md](/features/asistente) | `tests/ArquitecturaBaseMultitenant.ArchitectureTests/Modules/Assistant/ApplicationServicesTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.ArchitectureTests/Modules/Assistant/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.ArchitectureTests/Modules/Forms/` | Pruebas de arquitectura: módulos / formularios. | [Formularios](/features/formularios) | `tests/ArquitecturaBaseMultitenant.ArchitectureTests/Modules/Forms/ModuleControllersTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.ArchitectureTests/Modules/Forms/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.ArchitectureTests/Modules/Helpdesk/` | Controles de arquitectura de Soporte. | [Soporte](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/soporte/spec.md) | `tests/ArquitecturaBaseMultitenant.ArchitectureTests/Modules/Helpdesk/HelpdeskModuleTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.ArchitectureTests/Modules/Helpdesk/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.ArchitectureTests/Modules/WhatsApp/` | Pruebas de arquitectura: módulos / WhatsApp. | [docs/features/whatsapp.md](/features/whatsapp) | `tests/ArquitecturaBaseMultitenant.ArchitectureTests/Modules/WhatsApp/AccessDeclarationTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.ArchitectureTests/Modules/WhatsApp/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.ArchitectureTests/Support/` | Pruebas de arquitectura: Support. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.ArchitectureTests/Support/CallSites.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.ArchitectureTests/Support/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/` | Proyecto de pruebas de unidad. | [docs/rules/capas-y-flujo.md](/rules/capas-y-flujo) | `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Authorization/RoleAssignmentTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Domain.UnitTests/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Assistant/` | Pruebas de unidad: asistente. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Assistant/AssistantSnapshotRetentionTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Assistant/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Auditing/` | Pruebas de unidad: auditoría. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Auditing/AuditEntryTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Auditing/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Authentication/` | Pruebas de unidad: Authentication. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Authentication/LoginAuditTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Authentication/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Authorization/` | Pruebas de unidad: roles y permisos. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Authorization/RoleAssignmentTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Authorization/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Common/` | Pruebas de unidad: uso común. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Common/EntityAndValueObjectTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Common/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Features/` | Pruebas de unidad: Features. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Features/TenantFeatureTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Features/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Forms/` | Pruebas de unidad: catálogos de Formularios. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Forms/FormCatalogItemTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Forms/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Helpdesk/` | Pruebas de acceso a pedidos de Soporte. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Helpdesk/HelpdeskAccessPolicyTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Helpdesk/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Invitations/` | Pruebas de unidad: invitaciones. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Invitations/InvitationTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Invitations/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Legal/` | Pruebas de unidad: documentos legales. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Legal/AccountDeletionCancelTicketTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Legal/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Messaging/` | Pruebas de unidad: Messaging. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Messaging/OutboxMessageTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Messaging/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Platform/` | Pruebas de unidad: Plataforma. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Platform/AccountRecoveryRequestTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Platform/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/PublicSite/` | Pruebas de unidad: sitio público. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/PublicSite/PublicPageTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Domain.UnitTests/PublicSite/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/ReferenceData/` | Pruebas de unidad: datos de referencia. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/ReferenceData/ReferenceEntitiesTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Domain.UnitTests/ReferenceData/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Results/` | Pruebas de unidad: Results. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Results/ResultTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Results/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Settings/` | Pruebas de unidad: Settings. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Settings/PlatformSettingsTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Settings/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Tenancy/` | Pruebas de unidad: Tenancy. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Tenancy/CompanyTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Tenancy/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Users/` | Pruebas de unidad: Users. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Users/AccountLifecycleTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Users/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/ValueObjects/` | Pruebas de unidad: Value Objects. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/ValueObjects/CultureCodeTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Domain.UnitTests/ValueObjects/AGENTS.md) |
| `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/WhatsApp/` | Pruebas de unidad: WhatsApp. | [docs/rules/tests.md](/rules/tests) | `tests/ArquitecturaBaseMultitenant.Domain.UnitTests/WhatsApp/WhatsAppMessageTests.cs` | [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.Domain.UnitTests/WhatsApp/AGENTS.md) |
