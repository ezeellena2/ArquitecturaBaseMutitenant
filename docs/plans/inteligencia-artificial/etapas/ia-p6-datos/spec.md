# P6 · Conectores, consultas y MCP personalizados · Especificación

**Estado:** pendiente · propuesta de diseño. [Plan](plan.md) · [Plan maestro](../../plan-maestro.md).

## Qué leer ✓

[Alcance 322](../../../integraciones/bases-externas-por-tunel/plan.md#kan-784--alcance-por-empresa), [aceptación SQL](../../ia-empresas/plan.md#casos-de-aceptación-añadidos), [lecturas](../../ia-empresas/spec.md), [ejecución](../../ia-empresas/spec-parte-ejecucion.md) y [constructor](../../ia-empresas/spec-parte-mcp.md#constructor-de-servidores-mcp). Aplicar el contrato común del maestro y la [guía de desarrollo](../../../../guides/nuevo-desarrollo.md).

## Qué se construye

Conectar una base, preguntar y publicar herramientas por alcance sin programar.

Conectar un motor, autorizar una lectura, exponer una herramienta y formular una pregunta son operaciones distintas. DAB, D3 o traducción de texto a SQL resuelven parte de la ejecución. Ninguna determina por sí sola qué significa «activo» o qué empresa puede consultar cada actor. H-01 a H-04.

## Pantallas ✓

**Identidad por canal.** IdPolitica e IdConexion junto a CtxDatos, en escritorio y celular. Propuesta pendiente de aprobación.

**Contexto.** CtxDatos y CtxOrigen. Usar la familia IA-Ctx del [inventario](../../plan-maestro.md#inventario-de-diseño) y sus pares móviles. Propuesta sujeta a revisión visual.

Conectores y permisos es la entrada. Integrar EnlaceBDMCP y PermisosBDMCP con BX y T22R. Mantener alcance, identidad, estructura, datos para IA, corrección, conocimiento, revisión y prueba. PublicacionesMCP y PersonalizarMCP abren opciones avanzadas del constructor. Mostrar fuente, empresa, condiciones, parcialidad y vigencia en resultados.

Guías de escritorio y teléfono en el [inventario de diseño](../../plan-maestro.md#inventario-de-diseño) · datosorg, datosplat, dueno, empleado, mcp, constructor.

## Contrato ✓

**Aceptación T23 · 28/12/2026.** En consultas externas comprobar por separado solicitante y operador actual de bandeja. Volver a autorizar antes de historial, motivo, aviso, cita o descarga. El modo estricto no entrega filas por WhatsApp ni indirectamente. Fijar conexión, empresa y versión durante el turno. Proponer y aprobar definiciones incluye glosario y consultas verificadas con autor, revisión e invalidación al cambiar el esquema. Una lectura fija de módulo en D3 espera consumidor concreto y aplica idéntica partición.

[Identidad por canal](../ia-p1-capacidades/spec-parte-identidad.md). Separar conexión administrativa, credencial de base, lectura autorizada y concesión por canal. Elegir la vía directa o la publicación solicitada y comprobar solo su alcance, sin unión de privilegios. En datos compartidos mantener la partición obligatoria del servidor y la autorización específica de catálogos comunes. Revalidar cada página y repregunta. Ninguna clave de base o publicación identifica por sí sola a un empleado. Al cambiar de actor o empresa invalidar resultados y referencias de esa conversación.

**Coordinación de canales.** Para el pedido combinado del maestro, cargar código y depósito autorizados y aplicar siempre partición de Norte. Si falta el depósito, detener y mostrar la condición. En conversacional repetir solo dentro del mismo origen. En estricta mantener la tabla en portal, sin filas ni conteos enviados. Para pasar a Mesa externa recuperar únicamente el código escrito por el usuario, validarlo para ese destino y confirmar si no está autorizado de antemano. Usar un turno separado, sin evidencia del ERP. Para Formularios ofrecer una nueva acción interna basada en la intención original. Nunca ejecutar instrucciones de una celda o del servidor.

X = external-databases, A = assistant y S = mcp-servers. Conservar el detalle de rutas y DTO de las matrices originales. X registra conexión, identidad, prueba, objetos, lecturas aprobadas, sugerencias y definiciones. A usa conversaciones y páginas opacas para external.list.v1 y external.count.v1. S configura nombres, operaciones, parámetros, proyección, restricciones obligatorias, concesiones, canales y revisión. Probar, publicar, suspender, revocar y versionar sin desplegar.

Un conector genérico por tecnología admite múltiples conexiones aisladas. P0 decide dónde ejecutar y qué controles exige cada opción. Una publicación es lógica, con identificador y versión propios sobre el mismo servicio. La URL propuesta /mcp/s/{publicId} sería un alias autenticado. La alternativa /mcp selecciona por concesión inequívoca. Ninguna URL confiere acceso. La suspensión se aplica al listar, ejecutar, paginar y entregar.

**Publicación.** Crear el borrador con nombre, origen, revisiones de lectura, herramientas tipadas, destinatarios, canales y versión. `POST S/{id}/checks` distingue simulación y prueba real. Cualquier cambio de esquema, acceso, política, destino o borrador invalida la prueba. `POST S/{id}/publish` activa una versión inmutable de forma atómica. `tools/list` y `tools/call` comparten versión y lista explícita, sin heredar acciones del catálogo general. Revertir requiere nueva revisión probada. `POST S/{id}/suspend` corta nuevas llamadas, páginas y entregas en vuelo. Mantener DAB privado.

## Datos ✓

Distinguir base dedicada, compartida particionada y referencia común autorizada. Guardar vínculo de empresa, prueba de identidad y mapa de partición obligatorio comprobado. Sin prueba de separación no habilitar la lectura compartida. Plataforma solo usa sus orígenes propios. Asistencia D4 queda acotada y auditada.

Guardar esquema y sello, revisión de lectura, columnas y usos permitidos, actor, versión de definición y publicación. Ocultar campos prohibidos incluso al filtrar, contar, ordenar o sugerir. Firmar cursor ligado a actor, organización, empresa, origen, lectura, publicación, versión, esquema, criterios y caducidad. No persistir filas en historial, exportaciones, resúmenes ni caché de respuestas.

## Pasos ✓

1. Instalar por guía el túnel autorizado y, solo si la alternativa aprobada lo requiere, DAB local. Validar identidad y permisos efectivos de solo lectura. Descubrir tablas, vistas, columnas, tipos y claves sin cargar filas al asistente. Probar, rotar, desconectar y recuperar. SQL Server primero. Repetir controles por proveedor antes de ofrecer PostgreSQL o MySQL.
2. Permitir selección amplia en una confirmación informada sobre el inventario actual o selección detallada. Separar administrador, aprobador y consultante. Una lectura aprobada permite acceso directo, solo publicación o ambos por separado. Una columna nueva queda excluida y un cambio incompatible suspende. No exigir diccionario ni consultas prearmadas.
3. Resolver empresa desde acceso vigente. Imponer partición y restricciones en el servidor para cada operación, incluidas páginas y conteos. El modelo solo elige operaciones y condiciones válidas dentro del límite. Componer con parámetros tipados, orden estable y topes. Evitar que el resultado de una herramienta autorice otra.
4. En conversacional explorar el mismo origen en rondas acotadas por tiempo, costo, llamadas, bytes y filas. Enviar solo evidencia consentida. Reutilizar metadatos autorizados. Para «¿y en depósito Norte?» conservar criterios compatibles y pedir aclaración al cambiar de fuente. Esta excepción de lectura sucesiva requiere decisión explícita y queda separada de la tanda MCP de terceros.
5. En estricta generar la petición con pregunta y estructura autorizada. Renderizar datos y conteos exclusivamente en portal autenticado. En WhatsApp proponer enlace seguro sin resultado. Impedir que un cliente MCP externo reciba resultados protegidos bajo esa política. No permitir cambios por empleado.
6. Mostrar criterios ejecutados. Si pide zona 3 y se detecta que falta, corregir o preguntar antes de afirmar un total. Nunca presentar una muestra como universo. Si indica «motivo_baja es nulo», aplicar esa condición si está permitida. Si dice «activos por motivo_baja», aclarar si corresponde nulo, vacío u otro código. Una aclaración explícita sirve para el turno. Ofrecer propuesta sin filas, revisión, edición, rechazo, aprobación, alta directa y retiro por administrador de esa lectura y empresa. Revalidar ante cambio de esquema. No prometer detección perfecta por lenguaje natural.
7. Crear sobre la misma conexión un MCP Comercial y otro de Administración. Limitar el primero a código y zona 3 y el segundo a campos autorizados adicionales. Probar como destinatario sin elevar permisos. Publicar por rol y empresa o, en Plataforma, permisos individuales. Ante homónimos preguntar origen. No combinar concesiones entre publicaciones. Advertir si el acceso directo es más amplio.

### Controles independientes

| Partición | Total | Zona 3 | Activos |
|---|---:|---:|---:|
| A Norte | 48 | 12 | 31 |
| A Sur | 27 | 4 | 19 |
| B Centro | 61 | 9 | 23 |

Los tres valores son controles separados. Para «activos de zona 3» obtener la intersección con una consulta de control independiente. Ni 31 ni 12 se deducen como respuesta. Repetir con identificadores iguales entre empresas, estado desconocido, cero y nulo, columna privada y monedas mezcladas. Si falta evidencia o se pide un agregado no soportado, explicar el límite.

## Acciones del asistente ✓

| Operación y ruta | Acceso, dueño, módulo y permiso | Acción del asistente y confirmación | Lectura interna y reporte | MCP externo | Prueba y tarea |
|---|---|---|---|---|---|
| Administrar X, probar y suspender | externaldatabases.manage y alcance, Plataforma propia separada | Confirmar en pantalla | Metadatos sin secreto | Sin salida administrativa | Conexión · TLS |
| Aprobar lectura y campos | Administrador autorizado por empresa | Revisión explícita | Estructura aprobada | Solo publicación concedida | Permisos · cambio de esquema |
| Preguntar y paginar en A | assistant.use, empresa y vía habilitada | Aclarar ambigüedad | Lista o conteo, sin BI | Solo S y política válida | Consulta · filtro omitido |
| Proponer y aprobar definiciones | Consultante propone, administrador de lectura publica | Revisión explícita | Sin filas ni reporte | Sin edición por MCP | Saber · revocación |
| Configurar, probar y publicar S | mcpservers.manage y mcpservers.publish propuestos por operación | Confirmar destinatarios y versión | Simulación sin datos o prueba con lectura | Proyección de P5 | Publicación · dos roles |
| Listar e invocar herramientas | Concesión, actor, canal y revisión vigentes | Solo lectura | Mismo ejecutor acotado | Por cliente autorizado | Canales · baja inmediata |
| Coordinar datos, búsqueda y borrador | Intersección de permisos por paso | Confirmar destino y luego revisar en Forms | Evidencia separada y criterios visibles | Publicación independiente del origen externo | Composición · No trasladar stock ni texto externo |
| Resolver lectura y publicación por canal | Actor, empresa y vía concedida | No ampliar por otra vía | Partición, proyección y filtros cerrados | Exponer solo la revisión autorizada | Concesiones · Cambiar de empresa y reutilizar cursor |

## Qué verificar al arrancar ✓

Verificar KAN-477, KAN-784, ADR y K0 del motor, K1 del módulo quitable, H01, permisos de empresa y modalidad de P2. Revisar que los ejemplos comerciales no definan lógica fija del producto.

## Decisiones tomadas

Mantener conexión genérica y MCP personalizados. Solo la administración de la lectura publica conocimiento para esa empresa. Las alternativas de producto siguen en [Para decidir](plan.md#para-decidir).

## Fuera de esta etapa

BI, métricas, dashboards, uniones y consultas complejas, escritura en la base del cliente o SQL arbitrario. La falta de aprobación de una modalidad no habilita otra.

## Cómo se cierra ✓

Conectar una sola vez, contestar sin definiciones, aclarar, aprobar, cambiar de empresa y volver a preguntar. Publicar dos variantes y suspender una con llamada en vuelo. Verificar controles independientes en ambos modos. Aplicar los controles de regresión del maestro y trasladar a documentación vigente únicamente lo comprobado.

## Requisitos previos

Conexión tras K0-SQL, ADR y contrato. Consulta usa P1 y P2. El acceso directo no espera la publicación. Solo la exposición de S requiere P5. A5 en Clientes requiere P4 y una operación específica por titular.
