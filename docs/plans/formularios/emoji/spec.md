# Formularios · emoji de formulario y catálogo · spec

_Fecha de origen · 2026-12-28_

**Estado:** en curso · KAN-882. Ezequiel eligió la opción A el 01/01/2027 a las 14:14. [Alcance de T23](../../traspasos/23/plan.md#alcance-y-dependencias).

## Qué leer ✓

1. [Decisiones](../../../plans/formularios/hoja-de-ruta.md#traspaso-23), [guía de desarrollo](../../../guides/nuevo-desarrollo.md) y guías AGENTS de cada carpeta. ArquitecturaBase solo aporta casos.
2. [Reglas](../../../rules/README.md) de capas y duplicación para elegir responsabilidades y patrones, multitenancy, datos personales, módulos y permisos para aislar, validación, Result, textos y pruebas para cada salida. Persistencia EF, migración, auditoría, concurrencia, API HTTP, caché por generaciones e idempotencia para guardado y publicación. Front, controles, marca y responsive.
3. Contrastar las referencias de Pasos con el código de main y [condición de cierre](../../../guides/condicion-de-cierre.md). Cambios de alcance vuelven al titular.

## Qué se construye

En el menú del formulario o catálogo editable abrir el selector de Carpetas. Mostrar nombre, emoji actual y opción de quitar. Reutilizar EmojiField. El nombre sigue identificando el elemento incluso sin soporte del glifo. El ícono es decorativo. Mostrarlo junto al nombre en listas, detalle y selector autorizado. Sin valor, conservar el ícono de tipo. No usar la carpeta como reemplazo.

En el segundo tramo mostrarlo en las ofertas, listas y botones del canal en que ya aparece el nombre. Mantener el texto accesible. El nombre y el identificador estable prevalecen si no entra. No cambiar mensajes históricos.

## Pantallas ✓

| Tablero | Qué muestra |
|---|---|
| T23-Formulario y T23-Catalogo | Elegir, cambiar, quitar, sin permiso y conflicto |
| T23-Canal | Oferta con emoji y variante sin emoji ante límite del canal |

[Fuentes del Estudio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/tree/ee5b97a18f6bd7075c3460978744e42a15f454a1/docs/design/estudio/T23-Respuestas). Aprobados los tres tableros de escritorio y sus pares `M-` de teléfono para la aplicación y WhatsApp simulado. Probar las cuatro marcas.

## Contrato ✓

Bajo /api/organization/forms usar PUT {id}/icon y PUT catalogs/{id}/icon. Cuerpo con icon (emoji o null explícito), expectedIcon (último valor visto o null) y version vigente del recurso. Respuesta 200 con id, icon y version, propiedades aditivas en lecturas de lista y detalle. Reusar la versión de la entidad, nunca la revisión publicada del formulario para representar la edición. Si se perdió una respuesta releer y reconciliar antes de repetir. Una solicitud ya satisfecha con la versión vigente no genera otro evento. Comparar revisión e icono en la transacción. Abrir desde el detalle autorizado GET del recurso. FormDetailResponse y FormCatalogResponse ya informan version. En ambos detalles y en FormSummaryResponse y FormCatalogRow admitir icon opcional y nulo. Al faltar, mostrar el tipo. En las cuatro respuestas, iconEditingEnabled es opcional. Solo true con estado editable y permiso vigente permite ofrecer edición. Si falta o es false, seguir leyendo el emoji almacenado sin ofrecer cambios. Aplicar la misma condición a la edición directa, a la disponibilidad del Asistente y al revisar la propuesta. Nunca habilitar el escritor en convivencia con lectores anteriores. 409 por cambio, mostrar actual y elegido, conservar propuesta y exigir lectura y confirmación explícita con nueva versión. Sin reintento ciego. No cambiar un recurso de baja ni saltar restricciones del tipo. Validar con FormIcon.IsValid para todo valor no nulo. Un único grafema permitido hasta FormIcon.MaxLength (32 unidades UTF-16), 400 para texto vacío, dos emojis o secuencia inválida.

En cada superficie de WhatsApp medir el texto final localizado según el contrato vigente de ese campo, incluyendo separador, secuencias compuestas y variables. Si excede el máximo usar el nombre original completo sin emoji. Si tampoco cabe aplicar la validación existente y conservar vía alternativa. No cortar grafemas ni sustituir el ID de respuesta. No alterar plantillas aprobadas ni publicar un Flow por una edición decorativa.

Declarar dos propuestas específicas de edición del ícono, forms.icon.edit y formcatalogs.icon.edit, versión 1. Excluir explícitamente MCP y WhatsApp de la edición. Mantener la proyección de lecturas externas publicada. En B1 y B2 comprobar Q01, A08, A26, A28, A30 y A07 con EM-01 y EM-02. Un permiso revocado impide confirmar y entregar, incluso al cambiar de réplica. El permiso catalogoptions.edit solo edita opciones, nunca el catálogo. Revalidar forms.manage o formcatalogs.manage en confirmación y envío. Conservar FormFolderActionSource como patrón. Rechazar propuestas con revisión vencida aunque la persona conserve permisos.

Antes de descubrir, ejecutar y entregar, revalidar cuenta registrada, sesión, acceso, organización, empresa aplicable, suscripción, módulo y permisos. El canal solo restringe. Fuera de ámbito, 404 sin pistas. Denegación de operación propia, 403. Conservar el contrato de mantenimiento y cuotas de la ruta. La interfaz cancela respuestas tardías, borra datos privados al perder acceso y no ofrece datos viejos en otro contexto.

## Datos ✓

Añadir Icon nullable a FormDefinition y FormCatalog en sus tablas operativas privadas, misma clasificación y RLS. Sin relleno masivo, valor null para filas anteriores. Migración aditiva y snapshot bajo turno. No modificar nombre, código, versión de contenido ni respuestas. Validación previa y una unidad de trabajo para lock, permisos actuales, comparación, escritura y auditoría. Actualizar generaciones poscommit con soporte de caída parcial. Leer primero en ambas versiones tolerando ausencia. Mantener escritor apagado hasta retirar lectores que pudieran perder el campo. Ante reversión apagar edición y composición del canal sin quitar columnas.

Hoy una base. El tenant sale del contexto autenticado, nunca del cuerpo. Datos operativos privados bajo RLS de su organización, sin estado de autoridad en memoria de una réplica. No adelantar E10-H ni crear dependencias del núcleo a módulos. Sin contenido, tokens ni identificadores personales en logs. Fechas UTC con TimeProvider y presentación regional.

## Pasos ✓

| # | Qué hace | Archivos | Copia de | Test |
|---|---|---|---|---|
| B1 | Agregar dato, permisos, rutas y operación común | FormDefinition.cs, FormCatalog.cs, configuraciones EF y controllers del área | FormIcon.cs y FormFolderConfiguration.cs | Migración, snapshot y dos sesiones |
| B2 | Publicar capacidad y lectura con revisión | FormIconActionSource.cs, FormActionTargetResolver.cs y FormIconWriteGuard.cs | FormFolderActionSource.cs | Confirmar tras cambio ajeno |
| F1 | Editor, quitar, conflicto y etiquetas | Listas de formularios y catálogos y selector | FolderFields.tsx y EmojiField.tsx | Teclado, 409, sin permiso |
| B3 | Composición segura del canal tras F1 | WhatsAppFormCardBuilder.cs y adaptadores de opciones | WhatsAppFlowBuilder y validadores del canal | Límite exacto y excedido en cada idioma |

## Aceptación de contrato

### EM-01 · Edición concurrente

**Cambio.** Modificado

**Prueba.** Abrir el mismo recurso en dos sesiones. Guardar un emoji compuesto y quitar desde otra sesión con la versión anterior. Repetir con papel de solo lectura y catálogo.

**Resultado exigido.** Primero falta la operación. Exigir 200, luego 409 con posibilidad de releer y sin segunda escritura. Solo lectura no edita. El nombre se conserva con y sin emoji.

### EM-02 · Aislamiento y continuidad

**Cambio.** Modificado

**Prueba.** Crear Acme y Delta con Norte y Sur en ambas, usar dos réplicas N y N+1 y un mismo actor con alcances distintos. Revocar permiso durante el turno, repetir con módulo apagado y luego quitado. Intentar desde Personal y Plataforma.

**Resultado exigido.** Ningún dato de otra organización ni efecto con autoridad caduca. Sin acceso implícito de Personal o Plataforma. La empresa solo restringe donde el recurso la usa. Sin acceso alternativo por historial, voz, exportación o MCP. El área base funciona con IA apagada.

## Acciones del asistente ✓

| Operación y ruta | Acceso, dueño, módulo y permiso | Acción del asistente y confirmación | Lectura interna y reporte | WhatsApp empleado y cliente | MCP externo | Prueba y tarea |
|---|---|---|---|---|---|---|
| PUT de formulario | B2B Formularios, forms.manage y recurso editable | Propuesta tipada, antes y después y confirmación con versión | Misma lectura del nombre. Sin métrica por emoji | Empleado autorizado y cliente ven solo oferta elegible. Sin edición por canal | No escritura. Lectura solo si está publicada | EM-01/02 B1 B2 F1 |
| PUT de catálogo | B2B Formularios, formcatalogs.manage, sin acceso implícito desde formulario | Misma confirmación, acción por tipo | Opciones respetan alcance y vigencia | Solo texto de la opción permitida. No exponer catálogo privado | Misma exclusión de escritura | EM-01/02 B1 B2 F1 |
| Presentación de canal | WhatsApp y Formularios activos, audiencia y destinatario válidos | Decoración determinista, sin nueva inferencia | No crear reporte ni descargar archivos | Aplicar límite real en empleado y cliente, sin dar permisos por teléfono | No aplica, adaptador de envío | EM-02 B3 |

Usar el catálogo de capacidades con el chat IA. Voz y texto usan la misma operación y contexto mínimo permitido. Ningún prompt, teléfono o clave de proveedor autoriza. Cobertura en inventario de acciones, lecturas y exclusiones con prueba de paridad. No ampliar las capacidades de un cliente externo por analogía.

## Con qué se integra

| Pieza | Sí, no o pendiente | Con qué clase, por qué no o qué tarea lo hace |
|---|---|---|
| Datos, auditoría y SSE | Sí | Auditar actor y recurso, refrescar por el mecanismo actual tras confirmar. Mismo contexto de empresa del recurso, sin duplicarlo |
| Inicio, avisos, archivos y reportes | Sin efecto nuevo | Cambio decorativo, sin archivo, aviso, indicador ni dato calculado |
| Marca, ayuda y manual | Sí | Marco y componentes existentes. Ayuda contextual según acceso y las páginas de cierre |
| Módulos, baja y reingreso | Sí | Respetar activación, retiro, borrado y pertenencia vigentes. No restaurar información al reingresar |
| Novedades, recordatorios, Soporte y pedidos de módulo | No | No se abre un pedido, suscripción ni vencimiento adicional |
| Exportar mis datos y panel de trabajos | Sin superficie nueva | Mismo titular y ciclo de vida. No crear tareas periódicas ni copias independientes |

## Qué verificar al arrancar ✓

| Marca | Qué hay que confirmar | Qué asume esta spec |
|---|---|---|
| K0 | Versión efectiva de cada entidad, controles de baja y topes del canal | El selector ya existe en Carpetas. Las carpetas no cambian |
| K1 | Catálogo y OpenAPI de ambas versiones, permisos y módulos, reservas de archivos | No hay otra implementación del mismo puerto ni migración superpuesta |

## Decisiones tomadas

La elección individual de 341 y 347 autoriza primero la aplicación y después WhatsApp simulado. El emoji no cambia el contenido. Sin envíos reales.

## Fuera de esta etapa

Emojis personalizados cargados como imagen, carpetas nuevas, renombre, cambios en PDFs, claves o plantillas.

## Cómo se cierra ✓

Primero la regresión, después prueba dirigida y build por tarea. Revisar arquitectura limpia, SOLID, patrones compartidos y los tres cazadores. Verificar dos versiones, reintento, retiro de módulos, idioma es/en y accesibilidad. Actualizar docs/features/formularios-diseno.md, formularios-catalogos.md y whatsapp-flows.md y docs/manual/formularios/publicar.mdx, catalogos.mdx y por-whatsapp.mdx con opcionalidad, conflicto, quitar y omisión por longitud. No cambiar ficha o manual antes del PR de producto. Probar con dobles. Separar código listo de verificación de la etapa.

## Requisitos previos

Elección y diseño aprobados. La migración y la generación del contrato esperan el turno de PR tras S5. B3 espera medición en simulador y contrato de límites por superficie.
