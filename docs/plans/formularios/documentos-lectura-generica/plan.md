# Documentos · lectura genérica con IA

> Premisas · 🔴 0 · 🟡 0

**Estado:** pendiente · [Especificación aprobada el 19/12/2026](spec.md). Esta revisión del 29/12 no habilita programación, gasto ni despliegue. El corte y la prioridad los fija la [hoja de ruta](../../plan-de-desarrollo.md).

## Qué falta

| Orden | Trabajo pendiente | Condición para pasar |
|---|---|---|
| K0 · KAN-874 | Medir precisión y costo por libro y por bloque con datos de prueba. Usar dobles antes del proveedor real, que requiere autorización y estimación previa. | Registrar qué celdas no se justifican, qué se omite y cuánto cuesta reintentar. Contrastar ambos tamaños de la [spec](spec.md#qué-verificar-al-arrancar-). |
| K1 · KAN-870 | B1 y contrato B7. Coordinar la fuente efectiva y el lector con [318](../../traspasos/22/plan.md#proveedor-y-modelo). | Revisar máximos de Plataforma, clave propia, cambio de fuente, OpenAPI y compatibilidad de lectores. |
| KAN-869 y 871 | B2–B6. Componer el libro, leerlo por bloques, comprobar cada celda, guardar una vez y permitir cambiar el formulario. | Conservar datos anteriores, revisión humana y autocarga vigente. KAN-758 queda aparte. |
| KAN-872 y 870 | F1 y F2 sobre el contrato compatible. | Aprobar antes las cuatro diferencias de diseño, en escritorio y teléfono. |
| KAN-873 | B8 tras el despliegue de lectores compatibles. | Demostrar que nadie usa ya el mapeo anterior y que Catálogos conserva la importación. |

La [tabla de pasos](spec.md#pasos-) conserva archivos, pruebas y responsables por capa. Cada identificador de abajo distingue una comprobación de esos pasos. El cierre requiere ejecutar las pruebas y contrastar cada fila. No se dan por hechas por completar el plan.

## Canales y permisos

La [matriz por operación](spec.md#acciones-del-asistente-) separa los documentos privados de la configuración. Con Formularios e Integraciones activos, conservar desde Claude u otra IA las herramientas y los resultados autorizados de la organización. La [vista común para confirmar acciones](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/pull/284) sigue en revisión.

- Con `formrecords.read`, [buscar documentos y consultar el estado](../../../features/mcp.md#org_form_documents_v1) mediante `org_form_documents_v1`. Mantener los metadatos previstos. Nunca incluir el archivo, enlaces, celdas, valores extraídos ni citas. El operador revisa, corrige, descarta, reabre y registra en la bandeja con su propia identidad.
- Con `forms.read`, [consultar ajustes](../../../features/mcp.md#org_form_settings_v1) mediante `org_form_settings_v1`. Con `forms.manage`, cambiar los ajustes ya autorizados mediante `forms.settings.edit` en versiones 1 y 2.

En B1 y B7, extender `McpFormManagementTests` y `FormManagementReadSourceTests`. Probar que una actualización anterior no borre máximos ni habilite valores ilimitados. La exclusión de los dos campos nuevos se debe cumplir también al invocar la herramienta directamente. Si requiere un contrato distinto, resolverlo en B1 antes de publicarlo. No retirar el acceso existente.

## 1. Qué es

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Qué resuelve y para quién](../../../rules/documentacion.md) | Sí | B2-lectura · Procesar el libro completo para quien revisa la bandeja | `FormDocumentService.cs` | Dos hojas, encabezados invertidos y primera hoja vacía. |  |
| ★ [Qué queda afuera](../../../rules/capas-y-flujo.md) | No | Gráficos, evaluación de fórmulas y cambios en el rechazo por fila quedan fuera. |  |  |  |
| ★ [Qué puede fallar](../../../rules/result-y-errores.md) | Sí | B4-revision · Detectar citas ausentes o falsas | `FormDocumentValuePolicy.cs` | Sin coincidencia, el campo queda para revisar. |  |

## 2. Módulo

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Va en el núcleo o es un módulo](../../../rules/modulos.md) | Sí | B1-modulo · Mantener la lectura en Formularios | `FormsModule.cs` | El núcleo compila sin el módulo. |  |
| ★ [Se quita sin romper nada](../../../rules/modulos.md) | Sí | B7-retiro · Apagar o quitar Formularios | `ModuleIsolationTests.cs` | Retirar aportes del Asistente y Claude. Denegar llamada directa y entrega en curso. |  |
| ★ [A quién necesita y quién lo necesita](../../../rules/modulos.md) | Sí | B3-puerto · Usar el lector estructurado del núcleo | `IStructuredDocumentReader.cs` | Sin proveedor disponible no hay autocarga inventada. |  |
| ☆ [Se prende por organización](../../../rules/modulos-habilitados.md) | Sí | B3-alcance · Resolver módulos y fuente por organización | `AssistantChannelModelPolicy.cs` | Revocarla entre bloques detiene la lectura siguiente. |  |
| ☆ [Podría separarse como servicio](../../../rules/capas-y-flujo.md) | No | Ya hay consumidor y puerto de lectura. Un servicio adicional duplicaría su recuperación. |  |  |  |

## 3. Datos y seguridad

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [De quién es cada dato](../../../rules/multitenancy.md) | Sí | B5-datos · Mantener el libro y sus filas en la organización receptora | `FormDocumentConfiguration.cs` | Otra organización no accede a los valores ni al archivo. |  |
| ★ [Permisos](../../../rules/permisos.md) | Sí | B7-bandeja · Revalidar organización, permiso y acceso a la bandeja correspondiente | `FormDocumentQueryService.cs` | Rechazar al perder el acceso entre listado y detalle. |  |
| ★ [Base y migración, con dos versiones a la vez](../../../rules/persistencia-ef.md) | Sí | B1-versiones · Agregar límites opcionales y lectores compatibles | `FormSettingsConfiguration.cs` | Una copia anterior no borra límites. B8 espera a todos los lectores. |  |
| ★ [Datos personales, exportar, baja de la cuenta y fin de la membresía](../../../rules/datos-personales.md) | Sí | B5-baja · Incluir texto, citas y omitidas en el ciclo privado del documento | `FormDocumentAccountDeletionParticipant.cs` | Verificar exportación, baja y pérdida de membresía sin recuperar datos ajenos al volver. |  |
| ★ [Auditoría](../../../rules/auditoria.md) | Sí | B1-auditoria · Conservar la autoría del cambio de límites | `FormSettingsService.cs` | Una sola entrada por cambio, sin celdas. |  |

## 4. Reglas del negocio

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Validaciones y errores](../../../rules/validacion.md) | Sí | B4-error · Comparar con la celda original | `FormDocumentValuePolicy.cs` | Una cifra calculada por el modelo no pasa como dato leído. |  |
| ★ [Dos personas a la vez y no repetir](../../../rules/concurrencia.md) | Sí | B5-reintento · Conservar clave de bloque y unicidad de fila | `FormDocumentReadingWriter.cs` | Dos réplicas y reentrega no duplican operación ni cargo. |  |
| ☆ [Fechas, montos, monedas, teléfonos e identificación fiscal](../../../rules/fechas-y-zonas.md) | Sí | B4-tipos · Comparar el decimal exacto y la fecha civil | `FormDocumentValuePolicy.cs` | No redondear para aceptar. Conservar validadores del formulario. |  |
| ☆ [Límites que se cambian en pantalla](../../../rules/validacion.md) | Sí | B1-topes · Hojas y filas según fuente efectiva | `FormDocumentLimits.cs` | Con clave propia sin tope de negocio se conservan protecciones técnicas. Al volver se aplican máximos. |  |

## 5. Pantallas

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Diseño aprobado](../../../rules/documentacion.md) | Después | F1-dibujo · Aprobar bandeja, detalle y configuración de organización y Plataforma antes del front. |  |  |  |
| ★ [Textos y traducciones](../../../rules/textos-y-traducciones.md) | Sí | F1-textos · Traducir los motivos y el origen | `DocumentsPage.tsx` | En español e inglés mostrar hoja y fila solo en planillas. |  |
| ★ [Paginado, búsqueda y filtros](../../../rules/paginado-y-busqueda.md) | Sí | F1-lista · Conservar filtros y páginas de la bandeja | `DocumentsPage.test.tsx` | Al volver del detalle no cargar libros ni todas las páginas. |  |
| ★ [Celular y accesibilidad](../../../rules/tests.md) | Sí | F1-acceso · Revisar citas y omitidas con teclado y tacto | `DocumentPanel.tsx` | Orden de foco, lectura del motivo y ausencia de desborde. |  |
| ☆ [Marca](../../../rules/integrarse-con-lo-comun.md) | Sí | F2-marca · Reutilizar el diseño de ajustes | `FormSettingsPage.test.tsx` | Revisar las cuatro marcas en ambos tamaños. |  |
| ☆ [Inicio](../../../rules/integrarse-con-lo-comun.md) | No | La revisión sigue en Documentos recibidos, sin nueva tarjeta de Inicio. |  |  |  |
| ☆ [Ver cambios sin recargar](../../../rules/concurrencia.md) | Sí | F1-vigencia · Releer el detalle al cambiar de formulario | `DocumentPanel.tsx` | Una respuesta tardía no repone la revisión anterior. |  |

## 6. Avisos

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Campana y «Para resolver»](../../../rules/integrarse-con-lo-comun.md) | No | No se agrega una decisión a la campana. La bandeja conserva su estado. |  |  |  |
| ☆ [Correo](../../../rules/emails.md) | No | El aviso al remitente va por el canal de origen, sin correo adicional. |  |  |  |
| ☆ [WhatsApp](../../../rules/integrarse-con-lo-comun.md) | Sí | B5-aviso · Explicar el exceso al remitente | `WhatsAppFormDocumentService.cs` | Sin informe parcial, pase automático ni mensaje fuera de ventana. Conservar 876 y 877. |  |
| ☆ [Recordatorios y demoras](../../../rules/trabajos-de-fondo.md) | No | Un libro omitido no genera un vencimiento nuevo. |  |  |  |

## 7. IA

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Preguntar](../../../rules/capas-y-flujo.md) | Sí | B7-contexto · Conservar la ayuda permitida en la pantalla | `AssistantScreenContextResolver.cs` | El contexto no incluye contenido de terceros sin permiso. |  |
| ★ [Pedir que lo haga](../../../rules/capas-y-flujo.md) | Sí | B1-propuesta · Preparar límites de la organización con `forms.manage` y confirmación | `FormSettingsActionSource.cs` | Simular no modifica nada. Una revisión vieja impide guardar. |  |
| ★ [Ícono en la pantalla](../../../rules/capas-y-flujo.md) | Sí | F1-icono · Mantener acceso contextual cuando esté habilitado | `DocumentsPage.tsx` | Sin Asistente la revisión manual sigue disponible. |  |
| ★ [Usarlo desde Claude u otra IA](../../../rules/integrarse-con-lo-comun.md) | Sí | B1-vista · Conservar las consultas de estado y la edición de ajustes previos de la organización sin presuponer una vista incrustada. Excluir campos nuevos y revisión privada según la matriz | `FormSettingsMcpWriter.cs` | Comparar los campos permitidos con web y Asistente. Rechazar los excluidos aun por nombre. |  |
| ★ [Ayuda](../../../rules/documentacion.md) | Sí | F1-ayuda · Explicar cita, omisión y cambio de formulario | `documentos.mdx` | La ayuda distingue una omisión de un rechazo por límite. |  |
| ★ [MCP](../../../rules/api-http.md) | Sí | B7-mcp · Comparar ambas versiones de forms.settings.edit y restricciones de formdocuments | `assistant-capabilities.json` | La integración no obtiene lectura privada, descarte, reapertura ni registro de terceros. |  |
| ☆ [Por WhatsApp](../../../rules/permisos.md) | No | No habilitar consultas de celdas por chat. El mensaje de entrada inicia el procesamiento. |  |  |  |
| ☆ [Reportes](../../../rules/paginado-y-busqueda.md) | No | Las omitidas sirven para revisión, no constituyen respuestas para un reporte. |  |  |  |

## 8. Por detrás

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ☆ [RabbitMQ](../../../rules/rabbitmq.md) | Sí | B5-cola · Continuar ReadFormDocument en forms | `ReadFormDocument.cs` | Caída tras un bloque confirmado recupera el siguiente sin sondeo. |  |
| ☆ [Hangfire](../../../rules/trabajos-de-fondo.md) | No | No hay calendario nuevo. La recuperación pertenece al consumidor. |  |  |  |
| ☆ [Caché en Redis](../../../rules/cache.md) | No | No almacenar libros ni celdas en una caché compartida. |  |  |  |
| ☆ [Cuotas](../../../rules/cuotas.md) | Sí | B3-consumo · Un archivo equivale a una lectura de cupo | `AssistantDocumentReader.cs` | Conciliar costo por llamada y resultado incierto antes de reintentar. |  |
| ☆ [Archivos](../../../rules/archivos.md) | Sí | B2-archivo · Preparar sin ejecutar contenido | `TabularSpreadsheet.cs` | Rechazar descompresión excesiva y conservar vínculo al original. |  |
| ☆ [Formularios](../../../rules/integrarse-con-lo-comun.md) | Sí | B6-relectura · Reutilizar el libro preparado al cambiar de formulario | `FormDocumentReclassificationService.cs` | El segundo pedido no arrastra respuestas del primero. |  |
| ★ [Paneles de Plataforma, si hay trabajos](../../../rules/trabajos-de-fondo.md) | No | Sin trabajo periódico ni horario nuevo que administrar. |  |  |  |
| ★ [Registros](../../../rules/logs.md) | Sí | B3-privacidad · Evitar contenido de filas en trazas | `AssistantDocumentReader.cs` | Inspeccionar error y reintento sin texto ni identificadores privados. |  |
| ★ [Volumen y varias copias](../../../rules/rendimiento.md) | Sí | B3-volumen · Dividir por hoja y bloques acotados | `FormDocumentService.cs` | Un libro grande no monopoliza la cola de otra organización. |  |

## 9. Código

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Capas](../../../rules/capas-y-flujo.md) | Sí | B2-capas · Preparar en infraestructura y validar en aplicación | `TabularSpreadsheet.cs` | El proveedor no decide persistencia. |  |
| ★ [SOLID y responsabilidades](../../../rules/capas-y-flujo.md) | Sí | B4-politica · Separar propuesta y validación por tipo | `FormDocumentValuePolicy.cs` | Los mismos criterios sirven para dos formularios distintos. |  |
| ★ [Patrones y piezas que ya existen](../../../rules/duplicacion.md) | Sí | B8-reuso · Retirar solo lo obsoleto en Documentos | `FormDocumentSheetBuilder.cs` | Se conserva la importación con totales de Catálogos. |  |
| ★ [Inyección de dependencias](../../../rules/capas-y-flujo.md) | Sí | B3-registro · Mantener la composición del lector por módulo | `FormsModule.cs` | Resolver con y sin Asistente. |  |
| ☆ [Librería antes que código propio](../../../rules/duplicacion.md) | Sí | B2-libreria · Reusar el escaneo y la biblioteca de planillas | `SpreadsheetScanner.cs` | Texto de fórmula y valor almacenado se distinguen sin recalcular. |  |

## 10. Cierre

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Pruebas que pueden fallar](../../../rules/tests.md) | Sí | B5-prueba · Cubrir una operación llamada Total y un subtotal real | `FormDocumentAutoLoadTests.cs` | La primera se conserva y la segunda queda explicada. |  |
| ★ [Manual y documentación](../../../rules/documentacion.md) | Sí | F2-manual · Actualizar límites y revisión junto al producto | `documentos.mdx` | Probar los pasos con y sin clave propia. |  |
| ★ [Qué se le muestra a Ezequiel](../../../rules/tests.md) | Sí | F1-demo · Mostrar origen, omisiones y relectura | `DocumentPanel.tsx` | Recorrer escritorio y celular con datos ficticios. |  |
