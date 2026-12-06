# Reportes

**Revisado:** 2026-12-06

Reportes armados por el Asistente sobre datasets declarados por cada área (KAN-335, [ADR 0074](../decisions/0074-ia-integral-reportes-y-mcp.md), pilar 2, con su enmienda del 2026-12-05). Una persona pide «cuántos miembros entraron por mes» y el Asistente arma una consulta estructurada; el motor la corre sobre la base, con los permisos de ese momento, y el mensaje muestra la tabla y la descarga. Las reglas de capas, del catálogo y de los datos están en [capas-y-flujo](../rules/capas-y-flujo.md), [multitenancy](../rules/multitenancy.md), [fechas-y-zonas](../rules/fechas-y-zonas.md) y [numeros-y-moneda](../rules/numeros-y-moneda.md).

## Conducta

- **Un dataset es un dato:** `ReportDatasetDefinition` (`Application/Models/Capabilities/`) dice su clave con versión (`members@1`), el acceso, los permisos (los mismos de la pantalla que lista esos datos), el módulo que lo prende, sus dimensiones (`ReportDimension.Choice`, `YesNo` o `Instant`), sus métricas (`count`, `count_distinct`, `sum`, `avg`, `min`, `max`), la dimensión de empresa y la de personas. Cambiar una dimensión o una métrica es una versión nueva: el reporte guardado lleva la suya.
- **La consulta** es `ReportQuery` `{filters, groupBy, metrics, sort}`, nunca SQL. La valida `ReportQueryPolicy` contra la definición, con los topes de `ReportQueryLimits`; un rechazo es un `ValidationError` con un `Reports.Query.*` por campo, que vuelve al modelo como dato.
- **El motor** (`SemanticReportExecutor`, en Infrastructure) arma el filtro, la agrupación, las métricas, el orden y el tope con árboles de expresión sobre la consulta base del dataset: un `IQueryable` sin seguimiento sobre el filtro EF y el RLS de siempre. Corre dentro de `ICapabilityReadOnlyScope`, en una transacción `READ ONLY` con `statement_timeout` de 5 s (`Reports.Query.Timeout`).
- **Fechas:** un filtro o una agrupación por día, semana o mes usa la zona efectiva de la organización. **Dinero:** un `sum`, `avg`, `min` o `max` sobre un monto exige agrupar o filtrar por su moneda (`Reports.Query.MixedCurrencies`).
- **Autorización:** `CapabilityInvoker` autoriza cada dataset con `definition.ToCapability()`, antes y después de ejecutar, igual para el Asistente, la descarga y el MCP. Un dataset con dimensión de empresa mide los permisos en cada empresa.
- **El turno ve pocas filas:** al modelo van como mucho 50 filas agregadas (`AssistantTechnicalLimits.ReportRows`). La herramienta `report` y la lista precargada `report_datasets` están en la ficha del [Asistente](asistente.md#lecturas-y-reportes-kan-335).
- **El reporte del mensaje** se guarda en `tenant."AssistantReports"`: dataset, versión, la consulta en JSON y los `SubjectUserIds`, **nunca filas ni nombres**. Uno por mensaje, borrado en cascada con él. `GET reports/{reportId}` y `POST reports/{reportId}/export` (`xlsx` o `csv`) lo vuelven a correr con los permisos de ese momento; si ya no se puede, responde `Assistant.Report.Unavailable` con su motivo.
- **La descarga** reusa `TabularSpreadsheet` y el formato de P12 ([estándares](../architecture/estandares.md)): CSV con `;` y BOM, XLSX con la cultura de la cuenta, nombre `<dataset>-<fecha>.xlsx` y hasta 10.000 filas (`AssistantTechnicalLimits.ReportExportRows`); más es `Assistant.Report.TooManyRows`, que pide filtrar.

## Los datasets

| Dataset | Área | Permisos | Columnas |
|---|---|---|---|
| `members@1` | Miembros (núcleo) | `users.read` | `status`, `joined_at`, `role`, `company`, `person`, `count` |
| `audit_entries@1` | Auditoría (núcleo) | `audit.read` | `action`, `entity_type`, `actor`, `actor_kind`, `occurred_at`, `count`, `actors` |
| `whatsapp_chats@1` | WhatsApp | `whatsapp.customers` y `whatsapp.internal` | `inbox`, `team`, `assignee`, `awaiting_reply`, `started_at`, `last_message_at`, `count` |
| `form_catalogs@1` | Formularios | `formcatalogs.read` | `status`, `source`, `created_at`, `count`, `options` |

## Cómo sumar un dataset (la receta para cada etapa)

1. **La definición:** un `ReportDatasetDefinition` estático en la `DatasetSource` del área, con su clave, versión 1, acceso, los permisos de la pantalla que lista esos datos, el módulo (`null` en el núcleo), sus dimensiones y sus métricas. Si proyecta personas, `SubjectDimension`; si es por empresa, `CompanyDimension`. Si mide dinero, la métrica lleva `Money:` con su dimensión de moneda.
2. **La consulta base:** la clase `<Entidad>DatasetSource`, `internal`, en Infrastructure junto a los readers del área (`Persistence/Readers/` o `Modules/<Módulo>/Persistence/`). Hereda de `ReportDatasetQuery<Row>` e implementa `IReportDatasetSource`: `Query()` con `AsNoTracking()` y una fila por cosa contada, y `Fields` con la expresión de cada dimensión y de cada valor medido. Nunca SQL en texto: ni `FromSql*` ni `SqlQuery*` ni un comando de ADO.NET. Copiá de [AuditEntryDatasetSource.cs](../../src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Readers/AuditEntryDatasetSource.cs).
3. **El registro:** `services.AddReportDataset<X>()` en el registro de Infrastructure del área o del módulo, que lo deja como fuente y como consulta base del motor.
4. **Los textos:** `Report.<dataset>@<versión>.Name` y `.Column.<clave>` en es y en, en `Reports.resx` si es del núcleo; un módulo los pone en sus recursos (`WhatsAppTexts`, `FormsTexts`) y los nombra en `Texts`, así se van con él.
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
