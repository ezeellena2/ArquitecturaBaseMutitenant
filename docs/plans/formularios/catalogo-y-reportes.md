# Etapa catálogo de capacidades y reportes (spec, KAN-335)

**Estado:** cerrado · código listo el 2026-12-06 y verificada el 2026-12-07 ([hoja de ruta](../2026-09-27-plan-de-desarrollo.md)); la corrida con la IA real queda a mano para la prueba integral del bloque, en la [sección del backlog](../../backlog.md#para-después-de-la-etapa-catalogo-y-reportes). Ticket [KAN-335](https://ezequielellena0003.atlassian.net/browse/KAN-335) (épico KAN-4), [ADR 0074](../../decisions/0074-ia-integral-reportes-y-mcp.md), pilar 2, con su enmienda del 2026-12-05 (catálogo único por área); es la base de la [etapa MCP](../2026-12-05-etapa-mcp-integraciones.md) (KAN-341). Lo que vale hoy está en [Reportes](../../features/reportes.md) y en el [Asistente](../../features/asistente.md#lecturas-y-reportes-kan-335); su plan se retiró al cerrar y queda en la historia de git.

## Qué cambia y por qué

Hoy las pantallas y el Asistente ya comparten las consultas: cada `*Tool` de `Modules/Assistant/Tools/` llama al mismo `I<X>Service` que su controller. Pero cada lectura del Asistente está escrita a mano, y el ADR 0074, tal como estaba, sumaba por área un envoltorio más para el MCP y otro para los reportes. Con cada módulo nuevo, eso son tres envoltorios del mismo servicio.

Esta etapa deja **un catálogo de capacidades por área**, declarado una vez en `Application`:

- **lecturas** (`IReadCapabilitySource`);
- **reportes** (`IReportDatasetSource`);
- **acciones** (`IAssistantActionSource`, como está).

Cada canal es un **adaptador genérico**, escrito una vez para todas las áreas: el Asistente en esta etapa, el MCP en la siguiente y la descarga `.xlsx`/`.csv`. La autorización de cada capacidad pasa por **un solo puerto de quien llama** (`ICapabilityCaller`) y por **un solo invocador** (`CapabilityInvoker`), así ningún canal reescribe permisos ni RLS. El usuario aprobó el diseño el 2026-12-05. Lo acordó con la sesión de KAN-341, que consume el catálogo sin envoltorios propios.

**Regla del usuario para el MCP (2026-12-05):** «No pueden "escribir" sin antes verificar». Ninguna escritura sale del catálogo sin pasar antes por la resolución y la validación de su `ActionSource` con los permisos de ese momento. Esta etapa no escribe; la regla queda en la ADR y la cumple la etapa MCP.

## Decisiones de producto

- **D1 · Primer corte:** el motor con cuatro reportes: miembros (`members@1`), auditoría (`audit_entries@1`), chats de WhatsApp (`whatsapp_chats@1`) y catálogos (`form_catalogs@1`). El de respuestas de formularios (`form_submissions@1`) lo suma el bloque ia de la E15 (B13) sobre este motor. Lo aceptó el usuario el 2026-12-05.
- **D2 · La tarjeta:** muestra la tabla con las primeras 20 filas reales, «N filas en total» y los botones «Descargar Excel» y «Descargar CSV». Los números salen de la base, no del texto del modelo.
- **D3 · Accesos:** solo Empresa en esta etapa. Plataforma suma sus datasets en otra.
- **D4 · Tope de la descarga:** 10.000 filas, como el Excel de la E15. Se genera al momento; si pasa el tope, avisa con `Assistant.Report.TooManyRows` y pide filtrar más.
- **D5 · Permiso para descargar:** el mismo que para ver el dataset, como en las pantallas.

D2–D5 las decidió el usuario el 2026-12-05, todas con la opción recomendada.

## Decisiones técnicas

1. **Carpeta del núcleo:** `Application/Interfaces/Integrations/Capabilities/`. Los modelos van en `Application/Models/Capabilities/`. `IAssistantActionSource` no se mueve.
2. **Dos sufijos nuevos** en la tabla cerrada de [capas-y-flujo](../../rules/capas-y-flujo.md): `ReadSource` (declara las lecturas de un área y las ejecuta con su `I<X>Service`) y `DatasetSource` (declara los datasets de reporte de un área y su consulta base).
3. **Las 19 lecturas se mudan todas en esta etapa**, no de a poco: dos mecanismos para lo mismo son la duplicación que esta etapa saca. Cada clave queda igual (`org_users`, `my_account`…), porque se guarda en los turnos y el front la traduce (ADR 0060). Las `*Tool` y `AssistantTool` se borran al final de B2.
4. **El alcance de solo lectura** (`IAssistantReadOnlyScope`, hoy en `Modules/Assistant`) sube al núcleo como `ICapabilityReadOnlyScope`, con el mismo contrato, y suma `SET LOCAL statement_timeout = '5s'` dentro de su transacción `READ ONLY`. El MCP lo usa igual.
5. **El dataset no ve EF desde `Application`:** la definición (dimensiones, métricas, permiso, módulo) es un dato de `Application`; la consulta base (`IQueryable<TRow>` con `AsNoTracking()`, sobre el filtro EF y `FORCE RLS` de siempre) vive en `Infrastructure`, junto a los readers del área. Un único `SemanticReportExecutor` arma filtro, agrupación, métricas, orden y tope sobre esa consulta base, con árboles de expresión y nunca con SQL en texto (ADR 0053).
6. **Fechas:** un filtro o una agrupación por día, semana o mes usa la zona efectiva de la organización (`GetDayRangeUtc` y la misma conversión del tablero de la E15). **Dinero:** un `sum`, `avg`, `min` o `max` sobre un `Money` exige agrupar o filtrar por su moneda. Ningún dataset del primer corte tiene montos; la regla va con su test igual, para la E15 y ARCA.
7. **El turno ve pocas filas; la descarga, todas:** 50 filas agregadas como mucho al modelo (`AssistantTechnicalLimits.ReportRows`), y la descarga con el tope de D4.
8. **El reporte del mensaje se guarda** en `tenant."AssistantReports"`, privada, con RLS forzado, `ITenantOwned` y borrado en cascada con su mensaje, como `AssistantProposals`. Guarda el dataset con su versión, la consulta estructurada (`ReportQuery` en JSON) y los `SubjectUserIds`; **nunca filas ni nombres**. La tarjeta y la descarga vuelven a ejecutarla con los permisos de ese momento.
9. **Planilla:** la descarga reusa `TabularSpreadsheet` (`Infrastructure/Spreadsheets/`) y el formato de P12: CSV con `;` y BOM, XLSX con la cultura de la cuenta y `DisplayFormatter`, y nombre `<dataset>-<fecha>.xlsx`. No hay una planilla nueva.
10. **Cuota:** la descarga usa el perfil existente `AssistantConversation`, sin sumar perfiles a los doce.

## Contrato

### Núcleo (`Application/Interfaces/Integrations/Capabilities/`)

```csharp
public interface ICapabilityCaller            // quién llama: la persona del chat (esta etapa) o la credencial (MCP)
{
    Access? Access { get; }
    Task<bool> CanInvokeAsync(Access? access, IReadOnlyList<string> permissions, string? module, Guid? companyId, CancellationToken ct);
}

public interface IReadCapabilitySource        // sufijo ReadSource, una por área
{
    IReadOnlyList<ReadCapability> Capabilities { get; }
    Task<Result<CapabilityData>> ExecuteAsync(ReadCapability capability, CapabilityArguments arguments, CancellationToken ct);
}

public sealed record ReadCapability(string Key, int Version, Access? Access, IReadOnlyList<string> Permissions,
    string? Module, IReadOnlyList<CapabilityParameter> Parameters, Func<bool>? Requires = null);

public interface IReportDatasetSource         // sufijo DatasetSource, una por área; implementación en Infrastructure
{
    IReadOnlyList<ReportDatasetDefinition> Datasets { get; }
}

public interface IReportExecutor              // SemanticReportExecutor, en Infrastructure
{
    Task<Result<ReportResult>> RunAsync(ReportQuery query, ReportRun run, CancellationToken ct);
}

public interface ICapabilityReadOnlyScope     // el IAssistantReadOnlyScope de hoy, en el núcleo
{
    Task<TResult> RunAsync<TService, TResult>(Func<TService, CancellationToken, Task<TResult>> work, CancellationToken ct) where TService : notnull;
    bool IsStatementTimeout(Exception exception);
}
```

- `CapabilityParameter` y `CapabilityArguments` son `AssistantToolParameter` y `AssistantToolArguments`, mudados sin cambios, con `NamedId` (KAN-101).
- **`CapabilityInvoker`** (núcleo, `Application/Services/Capabilities/`) es lo que hoy hace `AssistantTool.ExecuteAsync`:
  1. un pedido mal armado autoriza antes la empresa que nombra;
  2. valida el esquema;
  3. autoriza con `ICapabilityCaller`;
  4. ejecuta en `ICapabilityReadOnlyScope`;
  5. vuelve a autorizar.

  La distinción de KAN-101 (lo que el modelo puede corregir vuelve como `{code, outcome: "rejected"}`, y la autorización, el módulo y `Tenancy.Company.NotFound` cortan) queda en el invocador, igual para los dos canales.
- **`ReportDatasetDefinition`:**
  - `Key` y `Version` (`members@1`), `Access`, `Permissions`, `Module?` y `CompanyDimension?` (la dimensión que da la empresa para `HasCompanyPermission`);
  - `Dimensions`: `[{key, type: text|enum|date|uuid|bool|currency, filterOps, groupable, sortable}]`;
  - `Metrics`: `[{key, kind: count|count_distinct|sum|avg|min|max, of?, money?}]`;
  - `SubjectDimension?`: la que proyecta personas, para los `SubjectUserIds`.
- **`ReportQuery`:** `{dataset, version, filters: [{dimension, op, value|values|from,to}], groupBy: [{dimension, bucket?: day|week|month}], metrics: [{key}], sort: [{key, desc}]}`. Operadores de lista cerrada: `eq`, `neq`, `in`, `between`, `gt`, `gte`, `lt`, `lte` y `contains` (normalizado sin acentos). Como mucho, 8 filtros, 3 agrupaciones, 5 métricas y 3 órdenes. Lo valida `ReportQueryValidator` (FluentValidation) contra la definición.
- **`ReportResult`:** `{columns: [{key, type, labelKey}], rows: [[valor]], totalRows, truncated, subjectUserIds}`.

### Herramienta del Asistente (no es HTTP)

- **`report`** `{dataset, query}` corre por `CapabilityInvoker` con un `ReadCapability` por dataset. El catálogo de datasets permitidos va precargado al final del pedido, como `assistant_actions`: `{datasets: [{key, name, dimensions, metrics}]}`, solo los que quien pregunta puede usar.
- **Devuelve** `AssistantReportToolData`: `{outcome: "accepted", reportId, columns, rows (≤ 50), totalRows, truncated}` o `{outcome: "rejected", code, errors?: [{path, code}]}`.
- **Un reporte por turno.** Un segundo vuelve con `Assistant.Report.OnePerTurn`.
- **`message.report`** (en el historial y en el evento `done` del SSE): `{id, dataset, version}`.

### Rutas (`BusinessAssistantController`, `api/organization/assistant`)

| Ruta | Requisito | Respuesta |
|---|---|---|
| `GET reports/{reportId}` | `[Access(Business)]` + `assistant.use` + el permiso vivo del dataset | `{id, dataset, version, title, columns, rows (≤ D2), totalRows, unavailable?: "dataset"\|"module"\|"permission"\|"subject"}` |
| `POST reports/{reportId}/export` `{format: "xlsx"\|"csv"}` | el mismo requisito, `[RateLimit(AssistantConversation)]` | el archivo (`200`, `application/vnd.openxmlformats-officedocument.spreadsheetml.sheet` o `text/csv`) |

- **Errores:**
  - un reporte de otra persona o de otra organización da 404 `Assistant.Report.NotFound`;
  - si el dataset ya no está, la persona perdió el permiso o el módulo está apagado: 409 `Assistant.Report.Unavailable` con su `reason`;
  - pasar el tope de D4 da 409 `Assistant.Report.TooManyRows` con `maxRows`;
  - 429 y 503 como el resto del Asistente.
- **Errores del motor** (`Reports.Query.*`): `Reports.Query.UnknownDataset`, `Reports.Query.UnknownDimension`, `Reports.Query.OperatorNotAllowed`, `Reports.Query.InvalidValue`, `Reports.Query.MixedCurrencies`, `Reports.Query.TooComplex` y `Reports.Query.Timeout` (el `statement_timeout`). Todos vuelven al modelo como rechazo, salvo `Timeout`, que corta el turno con un error que la persona entiende.
- **Textos:** el nombre y las columnas de cada dataset van en `Reports.resx` y `Reports.en.resx` del área (los de un módulo, en los del módulo, y se van con él, como KAN-218). Las claves son `Report.<dataset>@<v>.Name` y `.Column.<key>`.

### Los cuatro datasets (D1)

| Dataset | Área, carpeta | Permiso | Dimensiones | Métricas |
|---|---|---|---|---|
| `members@1` | Tenancy, núcleo | `users.read` | estado, ingreso (fecha), rol, empresa, persona (sujeto) | `count` |
| `audit_entries@1` | Auditoría, núcleo | `audit.read` | acción, tipo de entidad, quién (sujeto), tipo de actor, fecha | `count`, `count_distinct` de quién |
| `whatsapp_chats@1` | WhatsApp, módulo `whatsapp` | `whatsapp.customers` y `whatsapp.internal` | bandeja, equipo, responsable (sujeto), esperando respuesta, inicio (fecha), último mensaje (fecha) | `count` |
| `form_catalogs@1` | Formularios, módulo `forms` | `formcatalogs.read` | estado, origen, creado (fecha) | `count`, `sum` de opciones |

Los permisos son los que confirmó K0, en «Cambios al contrato».

## Acciones del asistente

No hay: la etapa no suma pantallas que creen, editen o eliminen. Las acciones de hoy no cambian.

## Cómo se cierra

Código listo el 2026-12-06, con el conductor ([conducir una etapa](../../guides/conducir-una-etapa.md)). Verificada el 2026-12-07: contrato, E2E real, galería contra el tablero F0 (18 pantallas) y recorrido a 1440 y a 390 en verde, con los arreglos de la verificación (`24f2495f`; en el front `6bf1d549`, `152c7aff`, `9208a378` y `47d4efde`). La revisión sumó a su lista de control el aislamiento (RLS, `ITenantScope` y la caché) en el motor y en `AssistantReports`, que ningún dato de otra organización se filtre por una agrupación o un `count_distinct`, que el `statement_timeout` no quede activo fuera de la transacción, que los sujetos dados de baja no vuelvan en una descarga y que el modelo nunca reciba más de 50 filas.

| Qué | Resultado |
| --- | --- |
| Build del back | 0 errores y 0 advertencias |
| Tests del back | 5880 de 5885: fallan 5 de integración del Asistente, también corridos solos (15 de 20), así que no es la carga de la PC; Arquitectura, Domain y Application pasan enteros |
| Front | build y lint sin errores (10 advertencias de oxlint en archivos que la etapa no tocó); 4889 de 4892: fallan 2 de reglas sobre `AssistantReportCard.tsx`, y el tercero venció por la carga y pasó solo |
| Contrato | `contracts:check` con 303 ejemplos |
| Detectores | `realinear-docs` y `estado-docs` en 0 con este cierre; `conformidad` dio los seis `Reports.Query.*`, que ya nombra «Cambios al contrato» (B3) |
| Revisión | 11 revisores y los tests enteros, 33 hallazgos (1 repetido): en el back, 11 arreglados y 5 descartados de 24, en 10 commits (`52ff7f41` a `b43d8c67`); en el front, 8 arreglados y 1 descartado de 9 (`68eea984`) |
| Última revisión | 0 arreglados y 4 al backlog |

Los 5 tests de integración del Asistente y los 2 de reglas de la tarjeta que fallan los toma la verificación. Lo que quedó para después está en el [backlog](../../backlog.md#para-después-de-la-etapa-catalogo-y-reportes).

### Lo que deja

- **Usa de las anteriores:**
  - KAN-101: el rechazo que vuelve al modelo;
  - la 0068: el alcance de solo lectura, las propuestas como modelo de guardado y el catálogo precargado;
  - la E15: `TabularSpreadsheet`, el Excel y la agrupación por fecha del tablero;
  - E11 y E12: las lecturas de WhatsApp y de catálogos.
- **Deja para las siguientes:**
  - **etapa MCP (KAN-341, su K0):** `ICapabilityCaller`, `CapabilityInvoker`, `IReadCapabilitySource` con las 19 lecturas, `IReportDatasetSource` con los cuatro datasets, `IReportExecutor` (con `ReportRun`, que pide `Named` para los nombres y `WholeOnly` para la descarga, que es todo o nada) y `ICapabilityReadOnlyScope` (con `IsStatementTimeout`). El MCP suma su `ICapabilityCaller` de la credencial y su `IMcpActionWriter` en Api, que verifica con `ResolveAsync` y `ValidateAsync` de la fuente antes de escribir;
  - **bloque ia de la E15 (B13):** `form_submissions@1` como un `DatasetSource` más, con la receta de `docs/features/reportes.md`;
  - **KAN-334 y cada etapa desde la E16:** sus lecturas y datasets en el mismo catálogo, sin código de Asistente ni de MCP.
  - **la verificación:** los 5 tests de integración del Asistente y los 2 de reglas de `AssistantReportCard.tsx` que fallaron en los tests enteros, y los cuatro puntos de la última revisión que van al backlog.

## Cambios al contrato

- **K0 (2026-12-05):** los seis puntos existen en `main` como dice la lista (KAN-101 `cc72e6d1` es ancestro de `HEAD`; las 19 `*Tool`: 9 de organización, 3 personales, 6 de Plataforma y `help_article`, con las claves, permisos y servicios de hoy). Difieren dos permisos de los datasets, ya corregidos en la tabla de los datasets:
  - `form_catalogs@1` pide `formcatalogs.read` (`Permissions.Forms.CatalogsRead`); `forms.catalogs.read` no existe.
  - `whatsapp_chats@1`: `whatsapp.chats.read` no existe; las bandejas se leen con `whatsapp.customers` (Clientes) y `whatsapp.internal` (Internos). Como el dataset cruza las dos bandejas y `AssistantAccessPolicy` exige todos los permisos de la lista, pide los dos: quien ve una sola bandeja no ve el dataset, y nunca cuenta chats de la bandeja que no puede abrir.
  - Los módulos son `whatsapp` (`WhatsAppFeature.Key`) y `forms`; `members@1` y `audit_entries@1` usan `users.read` y `audit.read`, sin cambios.
- **B5 (2026-12-06):** `ReportTexts.Name(definition, culture)` y `ReportTexts.Column(definition, key, culture)` piden la cultura (ya no hay versión sin ella: el turno corre fuera del pedido). `ReportDatasetDefinition.ToCapability()` da la `ReadCapability` con que `CapabilityInvoker` autoriza un dataset (sin parámetros) y `ReportQueryPolicy.All` lista los registrados: el MCP los usa igual. La herramienta del Asistente es `report` `{dataset: "members@1", query: {filters, groupBy, metrics, sort}}`, con la lista precargada `report_datasets` `{datasets: [{dataset, name, dimensions, metrics}]}`; un segundo reporte del turno es `Assistant.Report.OnePerTurn`. El reporte guardado es `tenant."AssistantReports"` (`Dataset`, `DatasetVersion`, `Query` jsonb, `SubjectUserIds`).

- **K1 (2026-12-05):**
  - `IReportDatasetSource` ya no tiene `Texts`: el `ResourceManager` va en `ReportDatasetDefinition.Texts` (por defecto `Reports`; los módulos ponen `WhatsAppTexts` o `FormsTexts`, claves `Report.<dataset>@<v>.*`, sin un `Reports.resx` aparte del módulo).
  - Claves de columnas: `members@1` {status, joined_at, role, company, person, count}; `audit_entries@1` {action, entity_type, actor, actor_kind, occurred_at, count, actors}; `whatsapp_chats@1` {inbox, team, assignee, awaiting_reply, started_at, last_message_at, count}; `form_catalogs@1` {status, source, created_at, count, options}.
  - `GET reports/{reportId}` devuelve `AssistantReportResponse` {id, dataset, version, title?, columns[{key,type,label}], rows, totalRows, unavailable?}; `POST reports/{reportId}/export` recibe {format: xlsx|csv}, sin Idempotency-Key y con `RateLimit` `AssistantConversation`.
  - Errores nuevos en `AssistantErrors`, en es y en: `Assistant.Report.NotFound` (404), `Assistant.Report.Unavailable` (409, con `reason`) y `Assistant.Report.TooManyRows` (409, con `maxRows`).
  - `AssistantMessageResponse` suma `Report` {id, dataset, version} (`AssistantMessageReportResponse`); `AssistantTechnicalLimits` suma `ReportRows` = 50 y `ReportExportRows` = 10.000.
- **B1 (2026-12-06):**
  - `CapabilityArguments` tiene los lectores de `AssistantToolArguments` (`Page`, `PageSize`, `Number` —antes `Integer`, por CA1720—, `Text`, `Id`, `EnumValue`, `Instant`, `NamedId`, `IsValid`); el esquema sale de `CapabilitySchema.Of(parameters)` y los topes de `CapabilityLimits` (`PageRows` = 20, `SmallPageRows` = 10, `StatementTimeout` = 5 s).
  - `CapabilityInvoker` (`Application/Services/Capabilities`): `IsAvailableAsync(ReadCapability, ct)` e `InvokeAsync(ReadCapability, JsonElement, ct)` → `Result<CapabilityData>`; errores `Capabilities.Capability.NotAvailable` (Validation, `Domain/Capabilities/CapabilityErrors`), `Tenancy.Company.NotFound` y `Reports.Query.Timeout` (`Domain/Capabilities/ReportQueryErrors`).
  - `IAssistantReadOnlyScope` y `AssistantReadOnlyScope` pasan a ser `ICapabilityReadOnlyScope` y `CapabilityReadOnlyScope` (`Infrastructure/Capabilities`); el MCP lo consume tal cual. `AssistantToolData` hereda de `CapabilityData`.
- **B2 (2026-12-06):**
  - `CapabilityValue<T>(T Value) : CapabilityData` (`Application/Models/Capabilities`, con `CapabilityValue.Of(value)`): lo que devuelve un `ReadSource` del núcleo, el modelo de la pantalla sin recortar (por ejemplo `PagedResult<OrganizationUserResponse>` para `org_users`); el MCP lo serializa tal cual. `CapabilityParameter` suma `Page` y `PageSize` estáticos.
  - Fuentes de lectura, todas versión 1: `OrganizationUserReadSource` (org_users, org_find_person, org_invitations, org_pending), `RoleReadSource` (org_roles, org_role_members), `CompanyReadSource` (org_companies, org_company_members), `OrganizationAuditReadSource` (org_audit), `ProfileReadSource` (my_account, my_organizations), `PlatformOrganizationReadSource` (platform_organizations, platform_find_organization), `PlatformAccountReadSource`, `PlatformRecoveryReadSource` y `PlatformSecurityReadSource`; en el módulo del Asistente, `HelpArticleReadSource`, `AssistantInteractionReadSource` (my_interactions) y `AssistantUsageReadSource` (platform_assistant_usage).
  - `my_account` devuelve `CapabilityValue<AccountLoginOverview>` (`Models/Profile`), con `DisplayName` y los métodos de ingreso enmascarados (`Type`, `MaskedValue`, `IsVerified`, `IsAvailable`).
  - `IAssistantTool` ya no existe: `AssistantToolCatalog.Find` y `ListAsync` devuelven `AssistantCapabilityTool`, y `AssistantToolCatalog.All` las lista todas.
- **B3 (2026-12-06):**
  - `Reports.Query.*` en `ReportQueryErrors` (`Domain/Capabilities`), con texto en `Errors.resx` y `.en.resx`: `UnknownDataset`, `UnknownDimension`, `OperatorNotAllowed`, `InvalidValue`, `MixedCurrencies` y `TooComplex` (constantes `*Code`).
  - `ReportQueryPolicy` (`Application/Services/Capabilities`, pública y scoped): `Find(dataset, version)` y `Check(ReportQuery)` → `Result<ReportDatasetDefinition>`; el rechazo es un `ValidationError` cuyo `Errors` lleva por campo (`filters.0`, `groupBy.1`, `metrics.0`, `sort.0` o `query`) los códigos `Reports.Query.*`.
  - `ReportQueryLimits` suma `MaxFilterValues` = 50 y `MaxValueLength` = 200; `ReportQueryCheck(Query, Dataset)` es el modelo del validador; `ReportFilterValue.Read`/`Fits` leen el valor según el tipo de la dimensión (las fechas, días civiles `yyyy-MM-dd` en la zona de la organización).
  - La consulta base de cada dataset es `ReportDatasetQuery<TRow>` (`Infrastructure/Reports`, interna: `DatasetId`, `Query()` con `AsNoTracking` y `Fields`), registrada como `IReportDatasetQuery` scoped; `IReportExecutor` → `SemanticReportExecutor` está en `Infrastructure/DependencyInjection.cs`.
- **B4 (2026-12-06):**
  - `DatasetSource` internos: `MemberDatasetSource` y `AuditEntryDatasetSource` (`Infrastructure/Persistence/Readers`), `WhatsAppChatDatasetSource` (`Infrastructure/Modules/WhatsApp/Persistence`) y `FormCatalogDatasetSource` (`Infrastructure/Modules/Forms/Persistence/Readers`), registrados con `services.AddReportDataset<T>()` (`Infrastructure/Reports/ReportsRegistration.cs`) como `IReportDatasetSource` e `IReportDatasetQuery`.
  - Métricas: en `members@1`, `count` es `count_distinct` de miembros (`Of: "member"`, que no es dimensión); en `audit_entries@1`, `count` y `actors`; en `form_catalogs@1`, `count` y `options` (`sum`).
  - Sujetos: `members@1` → `person`; `audit_entries@1` → `actor` (solo personas; el operador de Plataforma queda `null`); `whatsapp_chats@1` → `assignee`; `form_catalogs@1` no tiene. `CompanyDimension` solo en `members@1` (`company`).
  - `ReportDimension` suma `Choice(key, type)` (eq/neq/in), `YesNo(key)` (eq) e `Instant(key)` (eq/between/gt/gte/lt/lte); todas agrupan y ordenan. `WhatsAppTexts.ResourceManager` y `FormsTexts.ResourceManager` pasan a `public`.
- **B5, además (2026-12-06):**
  - La respuesta de `report` es `AssistantReportToolData` {outcome, reportId, columns: [{key, type, label}], rows, totalRows, truncated} o {outcome: rejected, code, errors: [{path, code}]}; cada dataset de `report_datasets` lleva `dimensions: [{key, label, type, operators, groupable, sortable}]` y `metrics: [{key, label, kind}]`.
  - Texto `Tool.report` en `Assistant.resx` y `.en.resx` («Armar un reporte» / «Build a report») para `ToolStatus`.
  - Las rutas `reports/{reportId}` y su `export` ya no responden 501 (`openapi.json` regenerado). La tabla `tenant."AssistantReports"` lleva `Id`, `TenantId`, `ConversationId`, `MessageId`, `OwnerUserId`, `Dataset`, `DatasetVersion`, `Query` jsonb, `SubjectUserIds` uuid[] y `CreatedAtUtc`, una por mensaje y borrada en cascada con él.
  - `VersionWireFormatter.FormatIsoDate(DateOnly)`, para el nombre del archivo descargado.
- **Revisión (2026-12-06):**
  - `IReportExecutor.RunAsync(ReportQuery, ReportRun, CancellationToken)` reemplaza a `RunAsync(ReportQuery, int maxRows, CancellationToken)`. `ReportRun(MaxRows, WholeOnly = false, Named = false)` está en `Application/Models/Capabilities/ReportResult.cs`, y lo usa también la etapa MCP (KAN-341).
  - `ICapabilityReadOnlyScope` suma `bool IsStatementTimeout(Exception)`.
  - `GET reports/{id}`: `title` pasa a ser el nombre del dataset más las columnas por las que agrupa, y en las columnas uuid agrupadas las filas traen el nombre (texto o `null`) en vez del id. La forma del JSON es la misma.
  - La planilla de la descarga escribe los enums con su texto (por ejemplo «Activo» en vez de «Active») y los uuid con sus nombres.
