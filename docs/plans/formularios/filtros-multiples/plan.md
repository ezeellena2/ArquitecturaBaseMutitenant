# Formularios · filtros con varias opciones · plan

> Premisas · 🔴 0 · 🟡 0

_Fecha de origen · 2026-12-28_

**Estado:** en curso · KAN-881. [Spec](spec.md) y [orden del traspaso](../../traspasos/23/plan.md). Diseño y funcionamiento aprobados el 31/12/2026 para escritorio y teléfono (344 y 347).

## Forma de trabajo

K0 y contrato primero. Back y front en paralelo después del contrato. Prueba que falla, cambio mínimo y build por tarea. [Conductor](../../../guides/conducir-una-etapa.md) para revisión, correcciones, revisión final y cierre. Verificación en un segundo hito. Sin duplicar tickets, integración ni puerta.

## Contrato

### K0 · Hecha.

KAN-879 verificado en #377 y web #153. Preservar los cambios rápidos ya resueltos. Para 751 evitar solicitar juntas más dimensiones que las admitidas sin truncar opciones. Para 778 mostrar el error de facetas y reintentar sin perder lo elegido. Ambos mantienen su verificación propia. El único campo singular a extender es form en Documentos.

### K1 · Hecha.

Fijar en OpenAPI los [cuerpos, errores y permisos](spec.md#contrato-), compatibilidad de lectores y prueba de contrato en los dos repos. Revisión adversarial de permisos y versiones.
- **Texto para Contrato.** Tomá KAN-881 con la spec y reglas actuales. Comprobá K0 en el código, cerrá K1 con DTO, validación y fixtures compatibles. Registrá diferencias en Cambios al contrato antes de habilitar escritores.

## Back

### B1 · Hecha.

DTO aditivo, validación, búsqueda y facetas en FormDocumentHttpContracts.cs, FormDocumentSearchRequestValidator.cs, FormDocumentReader.cs. Referencia FormRecordFiltersValidator.cs. FormDocumentRecordTests.Filters.cs cubre POST antiguo, listas, mezcla, límite, paginado, opciones alternativas y dos organizaciones.
### B2 · Hecha.

Comprobar las lecturas vigentes de Respuestas y Documentos con IA. Mantener permisos, versiones y proyección de reportes. Verificar que las solicitudes no representables se rechacen sin ampliar la búsqueda. No registrar acciones ni publicar otra versión.

**Texto para Back.** Usá el contrato de KAN-881 y sus fixtures. Seguí las tareas B en orden, aplicá RLS y control de permisos en cada entrega y coordiná capacidades con IA. Probar cardinalidad, opciones inaccesibles y volumen con datos de dos organizaciones.

## Front

### F1 · Hecha.

Reutilizar selección múltiple, chips y retorno. RecordFacetControl.tsx, recordFilters.ts, DocumentsPage.tsx, documentFilters.ts. Picker, RecordsFilterBar.tsx y FilterChip.tsx. Dos cambios rápidos, vacío y retiro.

**Texto para Front.** Aplicá la firma acordada en K1. Reutilizá las parejas confirmadas y las piezas de la spec, probá revocación con pantalla abierta y controlá es/en, tsc y lint. Dejá pruebas y manual junto al cambio.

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

**Usa de las anteriores.** Conservar la navegación de KAN-879 y las capacidades contrastadas con IA en B2.

**Deja para las siguientes.** Selección común reutilizable solo en listados que justifiquen varias opciones.

## Cambios al contrato

FormDocumentFiltersHttpRequest admite forms opcional en search y facets. La pantalla manda forms desde el 02/01/2027: el lector nuevo está en main desde el 01/01 y no hay ningún entorno desplegado con el anterior. En un despliegue escalonado con una versión previa al lector, primero sale el servidor. El Asistente ya admite filtros de estado en org_form_record_search@2 y Documentos ya expone metadatos en org_form_documents@1. No extender el contrato externo.

## Para decidir

La decisión 337 exceptúa de la 143 solo los filtros compatibles de estos dos listados. No quedan decisiones de diseño de esta entrega.


## 1. Qué es

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Qué resuelve y para quién](../../../rules/documentacion.md) | Sí | T1 · Combinar opciones al consultar respuestas y documentos | RecordFacetControl.tsx | Dos estados y una empresa devuelven la intersección |  |
| ★ [Qué queda afuera](../../../rules/capas-y-flujo.md) | No | No cambiar otros listados, permisos ni reglas de preguntas |  |  | Revisado · sigue vigente |
| ★ [Qué puede fallar](../../../rules/result-y-errores.md) | Sí | T2 · Controlar error y respuestas tardías | DocumentsPage.tsx | Reintentar conserva opciones y una revocación vacía datos | Hecho · front/src/modules/forms/documents/pages/DocumentsPage.tsx · front/src/modules/forms/documents/pages/DocumentsPage.test.tsx · reintentar conserva la selección y una respuesta tardía no se publica |

## 2. Módulo

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Va en el núcleo o es un módulo](../../../rules/modulos.md) | Sí | T3 · Mantener todo en Formularios | FormDocumentReader.cs | Con módulo apagado no hay consulta |  |
| ★ [Se quita sin romper nada](../../../rules/modulos.md) | Sí | T4 · Conservar dependencias internas al módulo | FormDocumentHttpContracts.cs | ModuleIsolationTests no encuentra referencias desde el núcleo |  |
| ★ [A quién necesita y quién lo necesita](../../../rules/modulos.md) | Sí | T5 · Usar permisos y lectores actuales | FormDocumentQueryService.cs | Listados y totales coinciden sin leer originales |  |
| ☆ [Se prende por organización](../../../rules/modulos-habilitados.md) | Sí | T6 · Respetar la habilitación de Formularios | FormManagementReadSource.cs | Sin módulo se deniega el acceso |  |
| ☆ [Podría separarse como servicio](../../../rules/capas-y-flujo.md) | No | Sin servicio nuevo, la consulta ya tiene un lector |  |  | Revisado · sigue vigente |

## 3. Datos y seguridad

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [De quién es cada dato](../../../rules/multitenancy.md) | Sí | T7 · Filtrar solo en la organización activa con RLS | FormDocumentReader.cs | Identificadores ajenos no aportan filas ni nombres | Hecho · src/ArquitecturaBaseMultitenant.Infrastructure/Modules/Forms/Persistence/Readers/FormDocumentReader.cs · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Forms/FormDocumentRecordTests.Filters.cs · los datos de la otra organización no aportan filas ni nombres |
| ★ [Permisos](../../../rules/permisos.md) | Sí | T8 · Revalidar lectura, alcance propio y exportación | FormRecordReadSource.cs | Propias no habilita búsqueda de equipo ni exportación |  |
| ★ [Base y migración, con dos versiones a la vez](../../../rules/persistencia-ef.md) | Sí | T9 · Conservar form mientras convivan versiones sin migrar | FormDocumentHttpContracts.cs | El lector nuevo admite el pedido anterior y rechaza ambos campos |  |
| ★ [Datos personales, exportar, baja de la cuenta y fin de la membresía](../../../rules/datos-personales.md) | Sí | T10 · Limitar selección a memoria por cuenta y ámbito | recordFilters.ts | Cambiar de acceso no conserva nombres ni criterios |  |
| ★ [Auditoría](../../../rules/auditoria.md) | No | No se crea un evento al consultar. Sigue la auditoría de exportación existente |  |  | Revisado · sigue vigente |
| ★ [Crecimiento e históricos a diez años](../../../rules/ciclo-de-vida.md) | Sí | T11 · Crecimiento ilimitado de filas consultables, 0 bytes persistidos por filtro · Escala ejemplo a 10 años con mil altas diarias, 3,65 millones antes de bajas · Operación página y agregados en SQL · Historia versiones de preguntas sin copiar respuestas · Índices actuales por organización y fecha, verificar plan SQL · Retención vigente de documentos y cuenta · Aislamiento RLS y empresa autorizada | FormDocumentReader.cs | Volumen cien formularios con paginado estable y sin una consulta por opción |  |

## 4. Reglas del negocio

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Validaciones y errores](../../../rules/validacion.md) | Sí | T12 · Aplicar límite antes de deduplicar y validar identificadores | FormDocumentSearchRequestValidator.cs | 101 valores o UUID vacío dan 400 | Hecho · src/ArquitecturaBaseMultitenant.Application/Modules/Forms/Validation/FormDocumentSearchRequestValidator.cs · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Forms/FormDocumentRecordTests.Filters.cs · form con forms y más de cien valores dan 400 |
| ★ [Dos personas a la vez y no repetir](../../../rules/concurrencia.md) | Sí | T13 · Conservar ambos cambios rápidos | useFormRecordViewState.ts | Solo prevalece la consulta vigente y no se escribe en la base |  |
| ☆ [Fechas, montos, monedas, teléfonos e identificación fiscal](../../../rules/fechas-y-zonas.md) | Sí | T14 · Preservar rango único y zona del usuario | FormDocumentQueryService.cs | Cambiar estado no desplaza las fechas |  |
| ☆ [Límites que se cambian en pantalla](../../../rules/validacion.md) | No | Es un límite técnico vigente de consulta, sin parámetro comercial nuevo |  |  | Revisado · sigue vigente |

## 5. Pantallas

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Diseño aprobado](../../../rules/documentacion.md) | Sí | T15 · Usar T23-Respuestas y T23-Documentos aprobados el 31/12 | RecordsFilterBar.tsx | Contrastar ambas parejas en PC y teléfono |  |
| ★ [Textos y traducciones](../../../rules/textos-y-traducciones.md) | Sí | T16 · Mantener textos en español e inglés | forms.json | Reintentar y limpiar tienen etiqueta en ambos idiomas |  |
| ★ [Paginado, búsqueda y filtros](../../../rules/paginado-y-busqueda.md) | Sí | T17 · Reiniciar página manteniendo orden y opciones fuera de página | recordFilters.ts | Buscar y quitar la última restablece la dimensión | Hecho · front/src/modules/forms/documents/pages/DocumentsPage.tsx · front/src/modules/forms/documents/pages/DocumentsPage.test.tsx · quitar el último formulario vuelve a la lista completa desde la página 1 |
| ★ [Celular y accesibilidad](../../../rules/tests.md) | Sí | T18 · Conservar foco y selección en teléfono | RecordFiltersMenu.tsx | Teclado y táctil permiten cerrar y volver |  |
| ☆ [Marca](../../../rules/integrarse-con-lo-comun.md) | Sí | T19 · Usar tokens y componentes vigentes | RecordFacetControl.tsx | No hay colores ni tipografías locales |  |
| ☆ [Inicio](../../../rules/integrarse-con-lo-comun.md) | No | No cambia el inicio, solo dos listados |  |  | Revisado · sigue vigente |
| ☆ [Ver cambios sin recargar](../../../rules/concurrencia.md) | Sí | T20 · Conservar invalidación de consultas existente | useFormRecordsData.ts | Tras refrescar no se pierde selección vigente |  |

## 6. Avisos

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Campana y «Para resolver»](../../../rules/integrarse-con-lo-comun.md) | No | Filtrar no crea pendientes ni avisos |  |  | Revisado · sigue vigente |
| ☆ [Correo](../../../rules/emails.md) | No | Sin destinatario ni correo al consultar |  |  | Revisado · sigue vigente |
| ☆ [WhatsApp](../../../rules/integrarse-con-lo-comun.md) | No | No hay mensajes salientes al filtrar |  |  | Revisado · sigue vigente |
| ☆ [Recordatorios y demoras](../../../rules/trabajos-de-fondo.md) | No | No se agenda trabajo ni se cambia vencimiento |  |  | Revisado · sigue vigente |

## 7. IA

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Preguntar](../../../rules/capas-y-flujo.md) | Sí | T21 · Reusar búsqueda autorizada por texto y voz | FormRecordReadSource.cs | La versión 2 acepta estados y excluye sustituidas |  |
| ★ [Pedir que lo haga](../../../rules/capas-y-flujo.md) | No | No crear acciones de escritura para una lectura |  |  | Revisado · sigue vigente |
| ★ [Ícono en la pantalla](../../../rules/capas-y-flujo.md) | Sí | T22 · Conservar acceso contextual actual sin pasar criterios privados | FormRecordsPage.tsx | Al cambiar de cuenta no se arrastran datos |  |
| ★ [Usarlo desde Claude u otra IA](../../../rules/integrarse-con-lo-comun.md) | Sí | T23 · Respetar versiones y alcance publicados | FormManagementReadSource.cs | Un argumento no admitido no amplía resultados |  |
| ★ [Ayuda](../../../rules/documentacion.md) | Sí | T24 · Explicar alternativas y combinación en la guía | respuestas.mdx | El ejemplo permite quitar una o todas |  |
| ★ [MCP](../../../rules/api-http.md) | Sí | T25 · Conservar metadatos y permiso de lectura | McpFormManagementTests.cs | Sin permiso no se descubre ni entrega información |  |
| ☆ [Por WhatsApp](../../../rules/permisos.md) | No | El remitente de WhatsApp no recibe acceso a la consulta de equipo |  |  | Revisado · sigue vigente |
| ☆ [Reportes](../../../rules/paginado-y-busqueda.md) | Sí | T26 · Respetar proyección y permisos existentes | FormSubmissionDatasetSource.cs | La consulta no revela adjuntos ni campos privados |  |

## 8. Por detrás

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ☆ [RabbitMQ](../../../rules/rabbitmq.md) | No | No hay cola nueva ni cambios en la exportación |  |  | Revisado · sigue vigente |
| ☆ [Hangfire](../../../rules/trabajos-de-fondo.md) | No | Sin tarea programada |  |  | Revisado · sigue vigente |
| ☆ [Caché en Redis](../../../rules/cache.md) | No | No guardar criterios ni resultados en Redis |  |  | Revisado · sigue vigente |
| ☆ [Cuotas](../../../rules/cuotas.md) | Sí | T27 · Reusar cuotas de los POST privados | FormDocumentHttpContractTests.cs | Se mantienen rutas y permisos |  |
| ☆ [Archivos](../../../rules/archivos.md) | No | No se abre el archivo para listar documentos |  |  | Revisado · sigue vigente |
| ☆ [Formularios](../../../rules/integrarse-con-lo-comun.md) | Sí | T28 · Reusar condiciones de preguntas de opciones | FormRecordFiltersValidator.cs | Una condición admite varios valores compatibles |  |
| ★ [Paneles de Plataforma, si hay trabajos](../../../rules/trabajos-de-fondo.md) | No | Sin nuevos trabajos de Plataforma |  |  | Revisado · sigue vigente |
| ★ [Registros](../../../rules/logs.md) | Sí | T29 · Mantener criterios privados fuera de logs | FormDocumentQueryModels.cs | ToString no imprime valores |  |
| ★ [Volumen y varias copias](../../../rules/rendimiento.md) | Sí | T30 · Limitar cardinalidad en todas las réplicas | FormDocumentReader.cs | Página y totales estables con orden empatado |  |

## 9. Código

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Capas](../../../rules/capas-y-flujo.md) | Sí | T31 · Separar contrato, validación y expresión SQL | FormDocumentHttpContracts.cs | Los errores de validación preceden a la consulta |  |
| ★ [SOLID y responsabilidades](../../../rules/capas-y-flujo.md) | Sí | T32 · Mantener una sola expresión para búsqueda y conteo | FormDocumentReader.cs | Los totales coinciden para la misma selección |  |
| ★ [Patrones y piezas que ya existen](../../../rules/duplicacion.md) | Sí | T33 · Reusar selector y chips | recordFilterChips.ts | Quitar una opción preserva las demás | Hecho · front/src/modules/forms/documents/pages/DocumentsPage.tsx · front/src/modules/forms/documents/pages/DocumentsPage.test.tsx · quitar un formulario desde su chip conserva el otro |
| ★ [Inyección de dependencias](../../../rules/capas-y-flujo.md) | No | No se agregan servicios, puertos ni registros |  |  | Revisado · sigue vigente |
| ☆ [Librería antes que código propio](../../../rules/duplicacion.md) | No | Los componentes y validadores existentes bastan |  |  | Revisado · sigue vigente |

## 10. Cierre

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Pruebas que pueden fallar](../../../rules/tests.md) | Sí | T34 · Probar ventana de compatibilidad, tope y aislamiento | FormDocumentReaderTests.cs | Una organización ajena no altera el total |  |
| ★ [Manual y documentación](../../../rules/documentacion.md) | Sí | T35 · Actualizar fichas y ambas guías | documentos.mdx | Manual y QA incluyen búsqueda y recuperación ante error | Hecho · docs/manual/formularios/documentos.mdx · front/src/modules/forms/documents/pages/DocumentsPage.test.tsx · une dos formularios y los conserva al volver del detalle |
| ★ [Qué se le muestra a Ezequiel](../../../rules/tests.md) | Sí | T36 · Mostrar ambos listados con selección y retorno | DocumentsPage.tsx | Capturas de PC y teléfono sin datos reales |  |
