# Formularios · filtros con varias opciones · spec

_Fecha de origen · 2026-12-28_

**Estado:** pendiente · KAN-881. Propuesta pendiente de elección individual según el [alcance de T23](../../traspasos/23/plan.md#alcance-y-dependencias). No iniciar su implementación.

## Qué leer ✓

1. [Decisiones](../../../plans/formularios/hoja-de-ruta.md#traspaso-23), [guía de desarrollo](../../../guides/nuevo-desarrollo.md) y guías AGENTS de cada carpeta. ArquitecturaBase solo aporta casos.
2. [Reglas](../../../rules/README.md) de capas y duplicación para elegir responsabilidades y patrones, multitenancy, datos personales, módulos y permisos para aislar, validación, Result, textos y pruebas para cada salida. Paginado y rendimiento para facetas y volumen. API HTTP, cuotas y errores para el POST privado. Front, paginado y listados, responsive y pantallas.
3. Contrastar las referencias de Pasos con el código de main y [condición de cierre](../../../guides/condicion-de-cierre.md). Cambios de alcance vuelven al titular.

## Qué se construye

Respuestas permite varios estados, canales, empresas, versiones, respondentes y valores de una pregunta de opciones cuando la condición existente permite una lista. En Documentos recibidos, estados, empresas, remitentes y formularios. Una fecha o intervalo, texto de búsqueda y operadores no se multiplican. No incluir fotos ni documentos como valores de pregunta. Dentro de una dimensión alcanza cualquier valor. Las dimensiones distintas se intersectan.

Selección inmediata con tilde y nombre, sin conteo por opción. Buscar dentro del selector, mantener lo marcado fuera de página y al volver del detalle. Quitar por chip o limpiar todo. Si se quita la última opción voluntariamente queda sin restricción, no al fallar una carga o perder permiso. Reiniciar página una vez por cambio y conservar orden. En teléfono Filtros ocupa toda la pantalla, volver conserva elecciones.

## Pantallas ✓

| Tablero | Qué muestra |
|---|---|
| T23-Respuestas | Estado con dos valores y empresa, opciones, filtros aplicados y sin resultados |
| T23-Documentos | Formularios, estados, remitentes y error de facetas con reintento |

[Fuentes del Estudio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/tree/3b6909b89b5d64a8e2c2b6e0dfe00e4fa2718b8d/docs/design/estudio/T23-Respuestas). La confirmación de los tableros (347) está pendiente para cada ID de escritorio y su par de teléfono `M-` en Genérico, Nexobyte, Tower Travel y Del Sud.

## Contrato ✓

Bajo /api/organization/forms mantener el POST privado a {id}/records/search, facets, opciones y navegación, dashboard y export con su contrato. Reusar FormRecordFiltersHttpRequest dentro de filters, listas state, channel, companies, respondents, versions y conditions[].values. No convertirlos en parámetros públicos repetidos. Conservar {id}/own-records/search, facets, facet-options y navigation con formrecords.create y FormRecordReadScope.Own impuesto por servidor. El alcance propio no habilita consulta general, exportación ni tablero. Para opciones de la misma pregunta usar una condición de pertenencia con varios valores, no varias condiciones AND. No alterar comportamiento de reglas.

El POST documents/options/senders conserva exclusivamente page, pageSize y search de FormDocumentSenderOptionsHttpRequest. Busca entre remitentes visibles, sin filtrar por las demás facetas. En POST documents/search y documents/facets conservar states, companies, senders y received del DTO plano. Agregar forms opcional de identificadores además de form legado. Ausencia o lista vacía equivale a sin filtro, form solo a lista de uno. Rechazar ambos presentes, identificador inválido o exceso con 400 de validación antes de consultar. Reusar MaxRecordFilterValues (100), límites de enumeraciones y de condiciones, sin recorte silencioso. Validar longitud antes de deduplicar. No convertir un valor desconocido en ausencia de filtro. Mantener none de empresa y par tipo e id para persona o contacto. Una opción inaccesible no expone su nombre. Error de facetas conserva selección y ofrece reintento.

Aplicar una misma expresión parametrizada en servidor antes de ordenar y paginar, con desempate por id. Cada faceta mantiene las demás dimensiones. No ampliar por error o permiso perdido. Probar búsqueda, totales sobre todo el resultado, exportación y vecino del detalle con idéntica selección. Respetar restricciones de solo aprobadores al consultar pendientes.

**Contrato del catálogo.** En FormRecordReadSource, org_form_record_search ya declara companies, respondents, versions, channel y conditions. Añadir state como lista tipada de los estados de negocio permitidos tanto en la declaración como en el mapeo a la búsqueda. Mantener el rechazo de estados protegidos sin permiso. Publicar la revisión del esquema en Asistente y en el inventario MCP solo cuando todos los lectores lo interpreten. La versión anterior rechaza filtros desconocidos y nunca los descarta para buscar más. FormSubmissionDatasetSource mantiene su semántica de reporte, sin exponer dimensiones privadas por herencia.

Documentos tiene acciones en FormDocumentActionSource, no una búsqueda equivalente. B2 declara una lectura de metadatos paginada y acotada en el catálogo con formrecords.read y los mismos filtros del servidor. Confirmar identidad antes de describir la consulta o una fila. Excluir texto extraído, originales, enlaces y datos de terceros. Si el canal no permite esa lectura, solo orientar a la pantalla. Documentar exclusión de MCP externo por contenido sensible y ausencia de publicación aprobada. No habilitar una capacidad externa ni una escritura en el motor para filtrar.

Antes de descubrir, ejecutar y entregar, revalidar cuenta registrada, sesión, acceso, organización, empresa aplicable, suscripción, módulo y permisos. El canal solo restringe. Fuera de ámbito, 404 sin pistas. Denegación de operación propia, 403. Conservar el contrato de mantenimiento y cuotas de la ruta. La interfaz cancela respuestas tardías, borra datos privados al perder acceso y no ofrece datos viejos en otro contexto.

## Datos ✓

Sin tablas nuevas. No incluir identidades, texto ni valores privados en URL, logs o almacenamiento durable. Clave de consulta por acceso, cuenta, organización, ámbito, formulario y filtros canónicos. Al cambiar de acceso purgar estado, no reutilizar caché. Primero lectores N+1 de forms y OpenAPI aditivo. Durante mezcla enviar únicamente form para dimensión singular y ocultar selección múltiple de formulario. Habilitar esa escritura después de retirar N en todas las réplicas. Antes de revertir desactivar el escritor y drenar solicitudes. No emitir una lista que un lector viejo podría ignorar.

Hoy una base. El tenant sale del contexto autenticado, nunca del cuerpo. Datos operativos privados bajo RLS de su organización, sin estado de autoridad en memoria de una réplica. No adelantar E10-H ni crear dependencias del núcleo a módulos. Sin contenido, tokens ni identificadores personales en logs. Fechas UTC con TimeProvider y presentación regional.

## Pasos ✓

| # | Qué hace | Archivos | Copia de | Test |
|---|---|---|---|---|
| B1 | DTO aditivo, validación, búsqueda y facetas | FormDocumentHttpContracts.cs, FormDocumentSearchRequestValidator.cs, FormDocumentReader.cs | FormRecordFiltersValidator.cs | POST antiguo, mixto y 101 valores |
| B2 | Unificar filtro de lectura y límites de canales | FormRecordReadSource.cs, catálogo de datasets | ReportDatasetQuery.cs | Paridad de identificadores, SQL y permiso |
| F1 | Reutilizar selección múltiple, chips y retorno | RecordFacetControl.tsx, recordFilters.ts, DocumentsPage.tsx, documentFilters.ts | Picker, RecordsFilterBar.tsx y FilterChip.tsx | Dos cambios rápidos, vacío y retiro |

## Aceptación de contrato

### FM-01 · Unión e intersección

**Cambio.** Modificado

**Prueba.** En Norte cargar dos estados y un tercero excluido. Repetir en Sur. Elegir los dos primeros y Norte. Quitar uno y volver del detalle. En Documentos elegir dos formularios.

**Resultado exigido.** Primero falla si solo viaja el último. Obtener exactamente los dos de Norte y luego uno. Faceta y exportación coherentes. No abrir la búsqueda sin autorización si falla otra dimensión.

### FM-02 · Aislamiento y continuidad

**Cambio.** Modificado

**Prueba.** Crear Acme y Delta con Norte y Sur en ambas, usar dos réplicas N y N+1 y un mismo actor con alcances distintos. Revocar permiso durante el turno, repetir con módulo apagado y luego quitado. Intentar desde Personal y Plataforma.

**Resultado exigido.** Ningún dato de otra organización ni efecto con autoridad caduca. Sin acceso implícito de Personal o Plataforma. La empresa solo restringe donde el recurso la usa. Sin acceso alternativo por historial, voz, exportación o MCP. El área base funciona con IA apagada.

## Acciones del asistente ✓

| Operación y ruta | Acceso, dueño, módulo y permiso | Acción del asistente y confirmación | Lectura interna y reporte | WhatsApp empleado y cliente | MCP externo | Prueba y tarea |
|---|---|---|---|---|---|---|
| Respuestas y exportación | B2B Formularios, formrecords.read o formrecords.create solo en propias, formrecords.export para exportar | Lectura con filtros, respetar confirmación al exportar | Misma consulta y datasets existentes, sin motor paralelo | Empleado autenticado solo donde ya existe lectura. Cliente sin acceso a la planilla | Solo lector y operadores publicados, nunca ampliar si no admite filtro | FM-01/02 B2 F1 |
| Documentos y facetas | Organización, Formularios, formrecords.read y alcance vigente | Filtros tipados en consulta habilitada, no nueva acción de gestión | Reutilizar lector, no indexar adjuntos | No listar documentos de equipo al remitente | Excluido hasta publicación específica por sensibilidad | FM-01/02 B1 B2 F1 |
| Respuestas propias | B2B, formrecords.create y dueño actual | Guiar al circuito propio, nunca sustituirlo por búsqueda general | Sin exportación ni reporte general | Sin acceso delegado por teléfono | Excluido del lector general | FM-02 B2 F1 |

Usar el catálogo de capacidades con el chat IA. Voz y texto usan la misma operación y contexto mínimo permitido. Ningún prompt, teléfono o clave de proveedor autoriza. Cobertura en inventario de acciones, lecturas y exclusiones con prueba de paridad. No ampliar las capacidades de un cliente externo por analogía.

## Con qué se integra

| Pieza | Sí, no o pendiente | Con qué clase, por qué no o qué tarea lo hace |
|---|---|---|
| Archivos, reportes y motor | Sí | Misma proyección y exportación autorizada, sin descargar el original para filtrar |
| Inicio, avisos, SSE y auditoría | Sin efecto adicional | Filtrar es lectura. Conservar invalidación actual y auditoría de exportación, sin registrar criterios privados |
| Marca, ayuda y manual | Sí | Marco y componentes existentes. Ayuda contextual según acceso y las páginas de cierre |
| Módulos, baja y reingreso | Sí | Respetar activación, retiro, borrado y pertenencia vigentes. No restaurar información al reingresar |
| Novedades, recordatorios, Soporte y pedidos de módulo | No | No se abre un pedido, suscripción ni vencimiento adicional |
| Exportar mis datos y panel de trabajos | Sin superficie nueva | Mismo titular y ciclo de vida. No crear tareas periódicas ni copias independientes |

## Qué verificar al arrancar ✓

| Marca | Qué hay que confirmar | Qué asume esta spec |
|---|---|---|
| K0 | KAN-879 y estado de 751 y 778, contratos de selección y validador de opciones | POST ya admite vectores salvo form en Documentos. No importar el máximo 50 de origen |
| K1 | Catálogo y OpenAPI de ambas versiones, permisos y módulos, reservas de archivos | No hay otra implementación del mismo puerto ni migración superpuesta |

## Decisiones tomadas

La propuesta 337 requeriría modificar 143. Hasta entonces sigue vigente la selección simple con 144 y 262. Respetar lista compacta y marco 325 y 328.

## Fuera de esta etapa

Otros listados, motor de reportes de pantalla, filtros guardados y cambios de permisos.

## Cómo se cierra ✓

Primero la regresión, después prueba dirigida y build por tarea. Revisar arquitectura limpia, SOLID, patrones compartidos y los tres cazadores. Verificar dos versiones, reintento, retiro de módulos, idioma es/en y accesibilidad. Actualizar docs/features/formularios-respuestas.md y formularios-documentos.md y docs/manual/formularios/respuestas.mdx y documentos.mdx con combinación, limpieza, detalle y reintento. No cambiar ficha o manual antes del PR de producto. Probar con dobles. Separar código listo de verificación de la etapa.

## Requisitos previos

Elección de KAN-881, confirmación visual y resolución o descarte con prueba de KAN-879. Coordinar B2 con IA.
