---
title: "Reportes"
icon: "chart-column"
description: "Cómo un pedido en palabras termina en una consulta segura."
---

<Tip>¿Querés usar o probar esta función? [Ver el manual](/manual/asistente/reportes) · [Recorridos de QA](/manual/pruebas/index)</Tip>

Los totales que alguien le pide al Asistente, armados con los datos que declara cada área. El sistema corre la consulta con los permisos de quien pide, y el chat muestra la tabla y la descarga. Cómo se usa: [Pedir un reporte](/manual/asistente/reportes). La decisión es la [ADR 0074](/decisions/0074-ia-integral-reportes-y-mcp), con su enmienda del índice de decisiones.

## El recorrido de un reporte

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["La persona pide un total"] --> B["El Asistente arma la consulta, sin escribir SQL"]
  B --> C["Se comprueban los permisos y se corre, solo para leer"]
  C --> D["El chat muestra la tabla"]
  D --> E["Al descargarla corre de nuevo, con los permisos de ese momento"]
```

**Por ejemplo:** «¿Cuántos miembros entraron por mes?» usa el dataset `members@1` y agrupa por mes en la zona de la organización. Pide `users.read`. A la IA le llegan los totales, nunca los nombres.

Las reglas de capas, del catálogo y de los datos están en [Capas y flujo](/rules/capas-y-flujo), [Aislar organizaciones](/rules/multitenancy), [Fechas y horas](/rules/fechas-y-zonas) y [Montos y números](/rules/numeros-y-moneda).

## Conducta

- **Un dataset es un dato:** `ReportDatasetDefinition` (`Application/Models/Capabilities/`) dice su clave con versión (`members@1`), el acceso, los permisos (los mismos de la pantalla que lista esos datos), el módulo que lo prende, sus dimensiones (`ReportDimension.Choice`, `YesNo` o `Instant`), sus métricas (`count`, `count_distinct`, `sum`, `avg`, `min`, `max`), la dimensión de empresa y la de personas. Cambiar una dimensión o una métrica es una versión nueva: el reporte guardado lleva la suya.
- **La consulta** es `ReportQuery` `{filters, groupBy, metrics, sort}`, nunca SQL. La valida `ReportQueryPolicy` contra la definición, con los topes de `ReportQueryLimits` (cuántos filtros, agrupaciones, métricas, órdenes y valores de un `in`, y el largo de los textos). Los operadores son una lista cerrada (`ReportFilterOperator`): `eq`, `neq`, `in`, `between`, `gt`, `gte`, `lt`, `lte` y `contains`, que no distingue acentos ni mayúsculas. Un rechazo es un `ValidationError` con un `Reports.Query.*` por campo, que vuelve al modelo como dato.
- **El motor** (`SemanticReportExecutor`, en Infrastructure) arma el filtro, la agrupación, las métricas, el orden y el tope con árboles de expresión sobre la consulta base del dataset: un `IQueryable` sin seguimiento sobre el filtro EF y el RLS de siempre. Corre dentro de `ICapabilityReadOnlyScope`, en una transacción `READ ONLY` con `statement_timeout` de 5 s (`Reports.Query.Timeout`).
- Las lecturas del canal de WhatsApp usan `IChannelCapabilityReadOnlyScope` en un alcance propio para la organización activa validada. Conservan `READ ONLY`, RLS y el mismo plazo de consulta. Los reportes del chat del Inicio y de integraciones mantienen la autorización del actor que los llama.
- **Campos por recurso:** el catálogo puede anunciar patrones cerrados de claves. Dentro del alcance autorizado, el dataset resuelve únicamente los campos pedidos y el motor los valida contra su tipo y operadores. Los filtros multivaluados se aplican a la fila base. Solo una agrupación multivaluada expande las pertenencias, por lo que el total general cuenta cada respuesta una vez.
- **Fechas:** los instantes se filtran y agrupan por día, semana o mes en la zona efectiva de la organización o, en Plataforma, en la del perfil del operador (`ReportTimeZoneResolver`, el mismo para la tarjeta y la planilla). Una fecha civil conserva su día de calendario. **Dinero:** un `sum`, `avg`, `min` o `max` sobre un monto exige agrupar o filtrar por su moneda (`Reports.Query.MixedCurrencies`).
- **Autorización:** `CapabilityInvoker` autoriza cada dataset con `definition.ToCapability()`, antes y después de ejecutar, igual para el Asistente, la descarga y el MCP. Un dataset con dimensión de empresa mide los permisos en cada empresa, con una sola lectura compartida dentro de la consulta.
- **El turno ve pocas filas:** al modelo van como mucho 50 filas agregadas (`AssistantTechnicalLimits.ReportRows`). La herramienta `report` y la lista precargada `report_datasets` están en la ficha del [Asistente](/features/asistente#lecturas-y-reportes).
- **El reporte del mensaje** se guarda en `tenant."AssistantReports"` o, el de un operador, en `platform."PlatformAssistantReports"`: dataset, versión, la consulta en JSON y los `SubjectUserIds`, **nunca filas ni nombres**. Uno por mensaje, borrado en cascada con él. `GET reports/{reportId}` (las primeras 20 filas y el total, `AssistantTechnicalLimits.QuickRows`) y `POST reports/{reportId}/export` (`xlsx` o `csv`, con la cuota `AssistantConversation`) están en Empresa y en Plataforma (`AssistantProposalControllerBase`) y lo vuelven a correr con los permisos de ese momento; si ya no se puede, responde `Assistant.Report.Unavailable` con su motivo.
- **Lo que ve una persona:** la tarjeta y la planilla muestran cada uuid agrupado con el nombre de lo que identifica (el equipo, el rol de sistema traducido, la empresa o la persona; vacío si ya no existe). Una persona sin nombre se ve por su correo a medias («ju***@acme.com»), así dos personas sin nombre no quedan como filas iguales. Cada `DatasetSource` pone los nombres con su `NamesAsync`. La planilla escribe cada enum con su texto (`Report.<dataset>@<v>.Value.<columna>.<valor>`); la tarjeta lo manda tal cual y lo traduce el front.
- **Lo que ve el modelo:** los ids, nunca los nombres.
- **La descarga** reusa `TabularSpreadsheet` y el formato de planillas de [estándares](/architecture/estandares) (P12): CSV con `;` y BOM, XLSX con la cultura de la cuenta, nombre `<dataset>-<fecha>.xlsx` y hasta 10.000 filas (`AssistantTechnicalLimits.ReportExportRows`); más es `Assistant.Report.TooManyRows`, que pide filtrar, y el motor no lee las filas que pasarían el tope. Cuando el dataset declara un permiso de exportación propio, la tarjeta consulta su disponibilidad y el invocador lo exige antes y después de leer.
- **Las personas de la corrida de ahora:** la tarjeta y la descarga revisan las bajas de los `SubjectUserIds` guardados antes de correr, y después las de las personas que proyecta la corrida (las que el turno no vio, más allá de sus 50 filas o nuevas); si alguna pidió la baja, el reporte queda «ya no disponible» con el motivo `subject`.

## Catálogo de capacidades

En [Qué podés pedirme](/features/asistente#qué-podés-pedirme), cada dataset habilitado aparece como reporte, con un ejemplo de pregunta y los canales disponibles. Consultar el catálogo no ejecuta el reporte. Al pedirlo, se vuelven a comprobar los permisos y el alcance de empresa.

Cada área declara una vez, en Application, lo que un canal puede usar ([ADR 0074](/decisions/0074-ia-integral-reportes-y-mcp), enmienda del 2026-12-05):

| Pieza | Qué declara | Sufijo |
|---|---|---|
| `IReadCapabilitySource` | las lecturas (`ReadCapability`: clave, versión, acceso, permisos, módulo, parámetros, canales, rutas y pantalla; `AnyOfPermissions` si alcanza con uno de varios), que ejecuta con el mismo `I<X>Service` que su controller | `ReadSource` |
| `IReportDatasetSource` | los datasets (`ReportDatasetDefinition`), con su consulta base en Infrastructure | `DatasetSource` |
| `IAssistantActionSource` | las acciones que se crean, editan o eliminan ([ADR 0068](/decisions/0068-acciones-del-asistente)) | `ActionSource` |

- **Un solo camino:** `CapabilityInvoker` (`Application/Services/Capabilities/`) autoriza antes la empresa de un pedido mal armado, valida el esquema, autoriza con `ICapabilityCaller`, ejecuta en `ICapabilityReadOnlyScope` y vuelve a autorizar. Un error de validación o de algo que no existe vuelve al canal como rechazo; perder el acceso, el permiso o el módulo es `Capabilities.Capability.NotAvailable`, y una empresa fuera del alcance, `Tenancy.Company.NotFound`.
- **Quién llama:** `ICapabilityCaller` es el único puerto de autorización. El Asistente pone la persona del chat (`AssistantCapabilityCaller`) y el MCP la credencial (`IntegrationCapabilityCaller`); sin ningún canal instalado vale `NoCapabilityCaller`, que no deja invocar nada.
- **Los canales** son adaptadores genéricos, escritos una vez para todas las áreas: el turno del Asistente, la descarga y el [MCP](/features/mcp). Ninguno reescribe permisos, módulos ni RLS.

## Errores

| Código | Cuándo |
|---|---|
| `Capabilities.Capability.NotAvailable` | quien llama perdió el acceso, el permiso o el módulo de la capacidad; el Asistente lo muestra como dataset desconocido y la tarjeta como «ya no disponible» |
| `Reports.Query.UnknownDataset` | el dataset o su versión no existe, o no está disponible para quien pregunta |
| `Reports.Query.UnknownDimension` | un filtro, una agrupación, una métrica o un orden nombra una clave que el dataset no tiene |
| `Reports.Query.OperatorNotAllowed` | el operador no está permitido para esa dimensión |
| `Reports.Query.InvalidValue` | un valor de filtro no es del tipo de la dimensión o la consulta está mal armada |
| `Reports.Query.MixedCurrencies` | un `sum`, `avg`, `min` o `max` sobre montos sin agrupar ni filtrar por la moneda |
| `Reports.Query.TooComplex` | la consulta pasa los topes de `ReportQueryLimits` |
| `Reports.Query.Timeout` | la consulta pasó el `statement_timeout` de 5 s: corta el turno con ese código, y la tarjeta y la descarga responden 503; se pide filtrar más |
| `Assistant.Report.NotFound` (404) | el reporte no existe o es de otra persona u organización: «Este reporte no existe.» |
| `Assistant.Report.Unavailable` (409) | la descarga de un reporte cuyo dataset ya no está, sin el permiso, con el módulo apagado o con una persona dada de baja, con `reason`: «Este reporte ya no está disponible.» |
| `Assistant.Report.TooManyRows` (409) | la descarga pasa las 10.000 filas, con `maxRows`: «El reporte tiene demasiadas filas para descargarlo. Filtralo un poco más.» |
| `Assistant.Report.OnePerTurn` | un segundo reporte en el mismo turno; vuelve al modelo como dato, nunca como respuesta HTTP |

## Los datasets

| Dataset | Área | Permisos | Columnas |
|---|---|---|---|
| `members@1` | Miembros (núcleo) | `users.read` | `status`, `joined_at`, `role`, `company`, `person`, `count` |
| `audit_entries@1` | Auditoría (núcleo) | `audit.read` | `action`, `entity_type`, `actor`, `actor_kind`, `occurred_at`, `count`, `actors` |
| `organizations@1` | Plataforma (núcleo) | `platform.tenants.read` | `status`, `source`, `created_at`, `count`. Sin nombres ni Dueños, y sin contar los espacios personales |
| `whatsapp_chats@1` | WhatsApp | `whatsapp.customers` y `whatsapp.internal` | `inbox`, `team`, `assignee`, `awaiting_reply`, `started_at`, `last_message_at`, `count` |
| `form_catalogs@1` | Formularios | `formcatalogs.read` | `status`, `source`, `created_at`, `count`, `options` |
| `form_submissions@2` | Respuestas vigentes por estado | Mismos permisos de la versión 1 | Agrega la dimensión `state` para filtrar y agrupar sin contar revisiones sustituidas |
| `form_submissions@1` | Respuestas de Formularios | `formrecords.read` y `formrecords.export` para descargar | `form`, `received`, `company`, `respondent`, `isCustomer`, `count`, `respondents`, `items` y campos sellados del formulario seleccionado |

`form_submissions@1` lee los campos sellados de cada respuesta con el lector compartido de la planilla de [Formularios](/features/formularios) (`FormRecordQueryFilters`).

## Cómo sumar un dataset (la receta para cada etapa)

1. **La definición:** un `ReportDatasetDefinition` estático en la `DatasetSource` del área, con su clave, versión 1, acceso, los permisos de la pantalla que lista esos datos, el módulo (`null` en el núcleo), sus dimensiones y sus métricas. Dice además por qué canales sale (`Exposure`), qué rutas muestran lo mismo (`Routes`) y en qué pantalla se ve (`Screen`), como [una lectura](/guides/agregar-una-herramienta-al-asistente). Si proyecta personas, `SubjectDimension`; si es por empresa, `CompanyDimension`. Si mide dinero, la métrica lleva `Money:` con su dimensión de moneda.
2. **La consulta base:** la clase `<Entidad>DatasetSource`, `internal`, en Infrastructure junto a los readers del área (`Persistence/Readers/` o `Modules/<Módulo>/Persistence/`). Hereda de `ReportDatasetQuery<Row>` e implementa `IReportDatasetSource`: `Query()` con `AsNoTracking()` y una fila por cosa contada, y `Fields` con la expresión de cada dimensión y de cada valor medido. Nunca SQL en texto: ni `FromSql*` ni `SqlQuery*` ni un comando de ADO.NET. Copiá de [AuditEntryDatasetSource.cs](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Readers/AuditEntryDatasetSource.cs).
3. **El registro:** `services.AddReportDataset<X>()` en el registro de Infrastructure del área o del módulo, que lo deja como fuente y como consulta base del motor.
4. **Los textos** se declaran en español e inglés. Usá `Report.<dataset>@<versión>.Name` y `.Column.<clave>` para el reporte, y `.Area`, `.Example` y `.CatalogDescription` para agruparlo, mostrar la pregunta y explicar el resultado en el catálogo. En el núcleo van en `Reports.resx` y `.en.resx`. Un módulo usa sus recursos (`WhatsAppTexts`, `FormsTexts`) y los nombra en `Texts`.
5. **El test:** uno de integración por dataset que corre consultas reales con dos organizaciones y comprueba que no se cruzan, como `ReportDatasetTests` o `FormCatalogDatasetTests`; los de un módulo van en su carpeta, fuera de la guía de retiro del núcleo.

No hace falta una pantalla ni una herramienta nueva: el Asistente, la descarga y el MCP lo leen del catálogo.

## Carpetas

| Carpeta | Responsabilidad |
|---|---|
| `src/ArquitecturaBaseMultitenant.Application/Interfaces/Integrations/Capabilities` | puertos: `IReportDatasetSource`, `IReportExecutor`, `ICapabilityReadOnlyScope` |
| `src/ArquitecturaBaseMultitenant.Application/Models/Capabilities` | la definición, la consulta y el resultado |
| `src/ArquitecturaBaseMultitenant.Application/Services/Capabilities` | `ReportQueryPolicy` y `CapabilityInvoker` |
| `src/ArquitecturaBaseMultitenant.Infrastructure/Reports` | el motor y la base de las consultas |
| `src/ArquitecturaBaseMultitenant.Application/Modules/Assistant` | la herramienta `report`, el reporte guardado y la descarga |

## Lo verifica

- Application: `ReportQueryValidatorTests`.
- API (Docker/Testcontainers): `ReportDatasetTests`, `SemanticReportIsolationTests`, `FormCatalogDatasetTests`, `WhatsAppChatDatasetTests` y `AssistantReportTests`.
- Arquitectura: `CapabilityArchitectureTests` (el sufijo y el registro de cada fuente, que ninguna use el módulo del Asistente y que ningún dataset arme SQL en texto).

---

*Revisado el 02/01/2027.*
