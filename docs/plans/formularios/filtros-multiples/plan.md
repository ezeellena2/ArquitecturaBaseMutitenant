# Formularios · filtros con varias opciones · plan

_Fecha de origen · 2026-12-28_

**Estado:** pendiente · KAN-881. [Spec](spec.md) y [orden del traspaso](../../traspasos/23/plan.md). Propuesta pendiente de elección individual y confirmación visual (344 y 347).

## Forma de trabajo

K0 y contrato primero. Back y front en paralelo después del contrato. Prueba que falla, cambio mínimo y build por tarea. [Conductor](../../../guides/conducir-una-etapa.md) para revisión, correcciones, revisión final y cierre. Verificación en un segundo hito. Sin duplicar tickets, integración ni puerta.

## Contrato

### K0 · Pendiente.

KAN-879 y estado de 751 y 778, contratos de selección y validador de opciones. POST ya admite vectores salvo form en Documentos. No importar el máximo 50 de origen.
### K1 · Pendiente.

Fijar en OpenAPI los [cuerpos, errores y permisos](spec.md#contrato-), compatibilidad de lectores y prueba de contrato en los dos repos. Revisión adversarial de permisos y versiones.
- **Texto para Contrato.** Tomá KAN-881 con la spec y reglas actuales. Comprobá K0 en el código, cerrá K1 con DTO, validación y fixtures compatibles. Registrá diferencias en Cambios al contrato antes de habilitar escritores.

## Back

### B1 · Pendiente · revisión adversarial.

DTO aditivo, validación, búsqueda y facetas en FormDocumentHttpContracts.cs, FormDocumentSearchRequestValidator.cs, FormDocumentReader.cs. Referencia FormRecordFiltersValidator.cs. Primero probar POST antiguo, mixto y 101 valores.
### B2 · Pendiente · revisión adversarial.

Ampliar el esquema y el mapeo de state en FormRecordReadSource.cs. Para Documentos registrar la lectura de metadatos autorizados del listado, con FormDocumentReader.cs y exclusión del contenido. Revisar FormSubmissionDatasetSource.cs sin abrir un dataset de adjuntos. Referencias FormRecordReadSource.cs y ReportDatasetQuery.cs. Primero probar paridad de identificadores, SQL, revocación y versión anterior.

**Texto para Back.** Usá el contrato de KAN-881 y sus fixtures. Seguí las tareas B en orden, aplicá RLS y control de permisos en cada entrega y coordiná capacidades con IA. Probar cardinalidad, opciones inaccesibles y volumen con datos de dos organizaciones.

## Front

### F1 · Pendiente · revisión adversarial de acceso.

Reutilizar selección múltiple, chips y retorno. RecordFacetControl.tsx, recordFilters.ts, DocumentsPage.tsx, documentFilters.ts. Picker, RecordsFilterBar.tsx y FilterChip.tsx. Dos cambios rápidos, vacío y retiro.

**Texto para Front.** Implementá F1 de KAN-881 solo tras la elección individual, la confirmación visual, K1 y la asignación del coordinador. Reutilizá las parejas confirmadas y las piezas de la spec, probá revocación con pantalla abierta y controlá es/en, tsc y lint. Dejá pruebas y manual junto al cambio.

## IA, reportes y MCP

B2 y F1 cotejan [la matriz](spec.md#acciones-del-asistente-) con el inventario de E1b, identidad por canal y pruebas de cobertura. Reusar lectura y filtro semántico, sin nuevas acciones de escritura. No perder restricciones si el cliente no soporta una dimensión.

## Revisión y cierre

| Caso | Tareas responsables |
|---|---|
| [FM-01](spec.md#aceptación-de-contrato) | K1, B1, F1 |
| [FM-02](spec.md#aceptación-de-contrato) | K0, B1, B2, F1 |

Controlar permisos, módulos, capas, SOLID, errores y costo con la lista del plan de T23. Actualizar docs/features/formularios-respuestas.md y formularios-documentos.md y docs/manual/formularios/respuestas.mdx y documentos.mdx con combinación, limpieza, detalle y reintento.

## Verificación de la etapa

Con el corte de los dos repos, recorrido Playwright de la galería del área en 1440, 390 y 320 y contraste a 768, cuatro marcas. Cubrir los dos escenarios de aceptación, retorno y teclado. Comparar resultados con volumen y revisar espera de los selectores en dispositivo. Probar el retiro del módulo en base vacía.

## Relación con otras etapas

**Usa de las anteriores.** Resolver o descartar con prueba KAN-879. Coordinar B2 con IA.

**Deja para las siguientes.** Selección común reutilizable solo en listados que justifiquen varias opciones.

## Cambios al contrato

Sin diferencias registradas.

## Para decidir

Elegir si se incorpora KAN-881 y se modifica la decisión 143. Confirmar las dos parejas antes de implementar.
