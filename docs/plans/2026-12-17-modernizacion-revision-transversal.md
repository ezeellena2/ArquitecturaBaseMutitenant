# Modernización visual · Revisión transversal V0 a V4 y preparación de V5 y V6

**Estado:** insumo · se retira cuando las tareas de diseño y pruebas que siguen queden cubiertas en las etapas responsables. Cierre visual del 18/12/2026. V4E aprobada en Genérico, Nexobyte, Tower Travel y Del Sud. V4 cerrada en diseño. V4F aprobada en ambas vistas y las cuatro marcas. V5 tiene inventario definitivo y V5A queda en revisión. La revisión cubre el Estudio de diseño y los documentos de producto.

[Plan de modernización](2026-12-16-modernizacion-visual.md) · [Inventario por ID](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/8bbef3a9d2cafaebf6989360003a9cfdf74fb786/docs/design/estudio/modernizacion.md) · [Circuitos y responsables visuales](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/8bbef3a9d2cafaebf6989360003a9cfdf74fb786/docs/design/estudio/revision-transversal.md) · [Notificaciones](2026-12-17-notificaciones-revision-transversal.md) · [Soporte](2026-12-17-soporte-v3f-diseno.md)

## Qué puede tomarse como referencia

| Corte | Decisión | Condición de uso |
| --- | --- | --- |
| V0–V1D | 13 parejas aprobadas | Conservar precio, fecha efectiva, continuidad, salida y revisión humana. V1E es la biblioteca de patrones. Repetir en F4 la separación de O06 y O07 de V3G. |
| V2 | 160 parejas aprobadas | Organización, Empresa, Plataforma y Persona conservan sus facultades. No unificar la autorización de una tarea porque se vea parecida en otro acceso. |
| V3A | 56 parejas aprobadas | Distinguir las conversaciones personales, la atención de Organización, los permisos de envío y el presupuesto del Asistente. |
| V3B–E | 61 parejas aprobadas | Rigen los contratos de N0–N12. Conservar las decisiones de 06 y 41, el seguimiento por objeto y canal, la evidencia por destino y la recuperación. |
| V3F | 18 parejas aprobadas | S1–S7 toman V3F. Las versiones SO y sus recorridos quedan disponibles como antecedente. [Spec](formularios/soporte.md) y [matriz](formularios/soporte-parte-matriz-y-auditoria.md) conservan las mismas operaciones y restricciones. |
| V4 | 97 parejas aprobadas | [A–E](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/8bbef3a9d2cafaebf6989360003a9cfdf74fb786/docs/design/estudio/inventario-v4.md) incluyen 24 adaptaciones móviles y dos contextos del canal. Conservar el acceso del actor, la versión publicada y la autonomía de cada copia. |

Hay 405 parejas, 810 tableros de producto y 3240 combinaciones iniciales. Los 1894 tableros del catálogo completo incluyen también antecedentes y propuestas. Los 97 archivos terminados en `Page.tsx` coinciden con el índice del front. El sufijo también aparece en piezas auxiliares. Para asociar una tarea con código, seguir el registro del módulo y la ruta anfitriona, incluidos menús, ventanas, paneles y diálogos. El estado de cada implementación se consulta en la [hoja de ruta](2026-09-27-plan-de-desarrollo.md).

## Resultado por riesgo

| Prioridad y alcance | Diferencia y consecuencia | Tratamiento y prueba de salida |
| --- | --- | --- |
| V3G · O06 resuelto en diseño | M-MS-Suscribir permite elegir Suscripto y conserva el caso Pago sin confirmar. | [F4](2026-12-16-etapa-ms-modulos-y-suscripciones.md) debe comparar confirmación, regreso incierto, cambio de cuenta y recarga sin una segunda alta. |
| V3G · O07 resuelto en diseño | Cambiando la tarjeta mantiene el contrato visible, muestra progreso y desactiva el cambio. Ambos tamaños ofrecen 20 estados. | En F4 probar doble toque, pérdida de red y retorno al contrato. El alta alojada y la sustitución conservan contratos distintos. |
| V3G · V2C, V2D y V2E resuelto en diseño | Los seis controles conservan 36 px visibles y una superficie táctil de 44 px de alto. | [Pasos 09 a 14](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/8bbef3a9d2cafaebf6989360003a9cfdf74fb786/docs/design/estudio/V1E-Sistema/pruebas.md#consolidación-v3g). Repetir con teclado, lector de pantalla y desplazamiento. Comprobar que la acción vecina conserva su propio destino. |
| Soporte 05 · resuelto en la maqueta | El enlace de la novedad agrupada perdía superficie táctil al caber en una línea. | Se amplió el toque dentro del margen sin agrandar el botón visible. Al implementar F2 repetir con traducción, dos líneas y acceso por teclado. La apertura del aviso no constituye un acuse de solución. |
| Celular y diálogos · resuelto en la promoción | Al pasar del visor a la carpeta del Estudio el orden de estilos modificaba la tipografía móvil y dos diálogos. | Se reprodujo el orden del visor. En 07 conservar cámara y galería en celular. En 10 conservar Cancelar como acción inicial, el alcance local y el retorno de foco. La comparación detectó variación del borde de Cancelar en cuatro vistas, sin cambio de textos ni geometría. |
| Inventario · resuelto | Faltaban las 14 parejas más recientes de IA y cuatro recorridos en el recuento anterior. Las comparaciones podían mezclar la propuesta de IA con V2G y V6. | Quedaron incluidas como propuesta independiente. Al revisar la siguiente tanda volver a contrastar los manifiestos, las páginas y los recorridos por ID y propiedad. |
| Comprobación de recorte | El dibujo de fondo de seis cabeceras MS excede su contenedor. | Se conserva el recorte del SVG. Revisar por separado que nombres, controles, datos y foco permanezcan dentro del área disponible. |

Los ocho ajustes de V3G son de presentación. En el [Estudio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/8bbef3a9d2cafaebf6989360003a9cfdf74fb786/docs/design/estudio/revision-transversal.md) se verifican con los ejemplos de la biblioteca sin alterar permisos, proveedor ni componentes de producción.

## Doce circuitos de aceptación

Los [66 pasos por dispositivo](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/8bbef3a9d2cafaebf6989360003a9cfdf74fb786/docs/design/estudio/revision-transversal.md#recorrido-entre-áreas) comparten estados de las familias aprobadas. Una escena ilustra la decisión que ve una persona. La prueba funcional debe transportar el contexto autorizado entre pantallas reales y descartar el anterior cuando corresponda.

| Pasos | Preparación y acción | Resultado observable y prueba negativa |
| --- | --- | --- |
| 01–05 | Entrar como Empresa, abrir una propuesta y retirar una asignación en otra sesión. | Desaparece la facultad y el borrador no se confirma. Atrás, recarga y respuesta tardía no devuelven contenido de la otra empresa. |
| 06–11 | Comparar un permiso individual de operador con la administración de una organización. Inspeccionar la misma acción desde ambas auditorías. | El acceso de Organización oculta el operador interno, los motivos privados y la IP de Plataforma. Ningún filtro habilita actuar por otro perfil. |
| 12–17 | Desde una sugerencia del Asistente abrir la oferta, aceptar, salir al proveedor y volver antes del resultado. | La persona confirma la cotización vigente. Si cambia el importe se pide otra aceptación. Un aviso o una redirección no confirman el cobro. |
| 18–22 | Aprobar una recuperación autorizada y comparar con una tarea que pierde la respuesta. | Mostrar qué se pidió y consultar por identidad. Doble clic y reconexión deben conservar una sola operación. |
| 23–28 | Cambiar el número de Plataforma, revisar una plantilla y comparar un chat de Organización fuera de ventana con Soporte. | El emisor se conserva por finalidad. Si falta plantilla autorizada para Soporte, queda el aviso interno y un motivo seguro. No usar como alternativa el número de otra empresa. |
| 29–33 | Abrir desde la campana, vencer el enlace, cargar parte del hilo y cambiar de acceso. | Una referencia vencida no muestra el asunto. La lectura solo avanza hasta lo mostrado. Se reconstruye la bandeja del acceso activo. |
| 34–39 | Preparar una campaña, intentar aprobar como autor cuando se exige otra persona y retirar un destinatario antes de despachar. | La política mínima de Plataforma se cumple. Un control más estricto de Organización se respeta. La baja impide la salida afectada. No ampliar audiencia desde IA. |
| 40–44 | Quitar acceso a la fuente de un informe y revocar un mandato mientras se prepara la consulta externa. | Asistente y MCP respetan la misma matriz incluso por invocación directa. El ensayo de una conexión no habilita automatización ni devuelve datos de terceros. |
| 45–50 | Pausar una regla, silenciar un canal del pedido A con vencimiento y luego cambiar de organización. | Otro pedido conserva preferencias. El resumen sigue su regla. Restablecer el canal no revive una autorización retirada. Repetir con un cliente anterior y conflicto de versión. |
| 51–56 | Perder la cola después de publicar y recibir tarde la evidencia del proveedor. | La conciliación actualiza el intento original. No se repite el costo ni se activa una alternativa ante aceptación incierta. El acuse técnico no prueba lectura. |
| 57–61 | Entrar a una exportación de otra persona, revocar un archivo y probar la adhesión a un pedido. | El enlace o el seguimiento no conceden acceso. Cortar previsualización y descargas futuras. Al perder sesión se liberan borradores, permisos temporales y captura. |
| 62–66 | Como seguidor intentar confirmar una solución. Como autor reabrir con motivo. Dar de baja la membresía y generar otra. | El seguidor conserva solo la participación autorizada. Cada reapertura tiene episodio propio. El nuevo período empieza sin recuperar preferencias ni avisos anteriores. |

## Circuitos 13 a 24 y cierre de V4

**V4F · Aprobada el 18/12/2026 en el Estudio.** Se ajustaron 73 tareas iniciales y cuatro adicionales al cambiar de situación. La [lista por tarea](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/8bbef3a9d2cafaebf6989360003a9cfdf74fb786/docs/design/estudio/revision-transversal.md#control-transversal-de-presentación) incluye los casos de Registro, Soporte y Formularios. En la maqueta se comprobó el destino de 12 672 puntos de toque. La verificación de selección con puntero y teclado en Registro complementa la medición geométrica. B19 y C15 mantienen separados el permiso de la tarea y la posibilidad de entrar.

**Cobertura y seguimiento.** Las 405 parejas disponen de referencia, contexto, control, límite y revisión de cada fuente. Los [14 recorridos de V4F](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/8bbef3a9d2cafaebf6989360003a9cfdf74fb786/docs/design/estudio/V1E-Sistema/pruebas.md#consolidación-v4f) incluyen 204 pasos táctiles y los 1492 estados que solo estaban en el selector. Las 9518 opciones de estado tienen referencias válidas. Se montaron los estados adicionales distribuidos entre marcas. La prueba funcional deberá comprobar los efectos, incluidos reintentos, cambios de identidad, lectores de pantalla y dispositivos físicos.

Los [138 pasos de escritorio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/5e9420af0bcd01fb9027b9c428813fae1bcd069b/docs/design/recorridos/cruces-v4-escritorio.json) y [138 de celular](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/5e9420af0bcd01fb9027b9c428813fae1bcd069b/docs/design/recorridos/cruces-v4-telefono.json) agregan 97 tareas de V4 y 26 relacionadas. Los ejemplos se reinician al cambiar de paso. Consultar [hallazgos por familia](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/8bbef3a9d2cafaebf6989360003a9cfdf74fb786/docs/design/estudio/revision-transversal.md#control-transversal-de-presentación) para distinguir controles geométricos, recorridos y validación funcional.

| Circuitos | Comprobación pendiente en aplicación | Criterio de rechazo |
| --- | --- | --- |
| 13–14 · Estructura y catálogos | Cambiar de empresa mientras se elige una carpeta o se revisa un reemplazo. Volver desde una opción retirada. | Se filtra un contacto, se reutiliza un destino ajeno o se aplica una propuesta sin confirmar. |
| 15–16 · Biblioteca y versión | Crear y guardar en celular, cancelar identidad, revocar permiso y confirmar desde otra sesión. Comparar máximo efectivo, copia y baja. | Se escribe sin motivo o identidad, se pisa una versión o se reescribe una copia ya tomada. Adaptar primero los [contratos pendientes](../features/formularios-diseno.md#biblioteca-de-plantillas). |
| 17–18 · Carga y reglas | Usar dos ítems, cambiar una condición, corregir una respuesta y perder el acuse. Contrastar autor, revisor, seguidor y destinatario. | Se mezclan condiciones de ítems distintos, se cobra o notifica dos veces, o se abre un origen sin autorización. |
| 19–20 · Canales | Separar la propuesta de edición de la confirmación del participante. Desvincular el teléfono y probar el retorno por WhatsApp y por campana. | Se conserva un resumen obsoleto, se amplía la audiencia o se reutiliza el emisor de otro acceso. |
| 21–22 · Atención y archivo | Tomar el control durante la generación, agotar presupuesto y consultar un adjunto tras perder permiso. | Sale una respuesta automática tardía, se leen datos privados por el vínculo al chat o se confunde la fecha del mensaje con la de la carga. |
| 23–24 · Resultado | Disputar una aprobación, consultar el historial, exportar por ítem y comparar la marca y versión del PDF. | Se modifica una revisión anterior, se filtra un motivo interno o el archivo ignora los filtros y el alcance autorizados. |

## Cómo revisar las pantallas comunes

1. **Tarea y datos.** Identificar un objetivo, un acceso, su origen y el resultado. Separar lista, inspección, elección y edición. En escritorio conservar comparación y orden por columna. En celular agrupar por objeto y mantener el dato que cambia la decisión. Contrastar vacío inicial, filtro vacío, carga, permiso retirado, dato extenso y error recuperable.
2. **Interacción.** Verificar control de selección, acción primaria última, destructiva separada, consecuencia explícita y motivo accesible de una acción inhabilitada. Revisar validación junto al dato, borrador, conflicto y foco de retorno. El resultado debe tener un único dueño. Un cambio de tema conserva acceso, valores, errores y estado del formulario.
3. **Identidad.** Repetir la misma escena en Genérico, Nexobyte, Tower Travel y Del Sud, conservando actor, textos, permiso y orden. Verificar marco, logo, encabezado, menú activo, foco y contraste. Separar la marca del panel de la organización pública, el contenido del canal y el documento exportado. Revisar en es/en con montos y fechas de la cultura.
4. **Continuidad.** Al reconstruir filtros desde URL o recibir datos después de una demora, validar la organización y la revisión actuales. En reintentos conservar la identidad de las escrituras. Si se retira un módulo opcional, mantener disponibles la entrada y las tareas independientes del núcleo.
5. **Operación real pendiente.** Cruzar el regreso desde campana, WhatsApp y correo con dos réplicas, pérdida parcial de Redis, versiones coexistentes, traslado de organización y recuperación de RabbitMQ. El historial se recompone desde la fuente autorizada. Validar el reposo sin consultar pendientes periódicamente. Probar cámara y permisos, lector de pantalla, navegación por teclado y zoom con el dispositivo y la aplicación reales.

## Contrastes de V4 y siguientes tandas de diseño

Consultar las [97 tareas con sus fuentes](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/8bbef3a9d2cafaebf6989360003a9cfdf74fb786/docs/design/estudio/inventario-v4.md) y la [distribución de adaptaciones](2026-12-16-modernizacion-visual.md#v4-por-tarea-y-acceso). El orden sugerido trabaja sobre el [inventario completo](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/8bbef3a9d2cafaebf6989360003a9cfdf74fb786/docs/design/estudio/modernizacion.md). V4 queda como referencia aprobada. V5 y V6 reúnen 139 fuentes por consolidar. Definir la unidad por objetivo, acceso y anfitrión antes de estimar pantallas nuevas.

| Frente | Conjunto para comparar | Cruce prioritario |
| --- | --- | --- |
| V4 · exploración y catálogos | Formularios, biblioteca, filtros, catálogos extensos, contactos, importación y opciones propuestas. | Conservar selección, vigencia y permisos al volver de un detalle. Comparar datos reales de ejemplo, búsqueda vacía, duplicados y fuente retirada. |
| V4 · edición y publicación | Editor, reglas, ayuda, plantillas, publicación, versiones y retiro. | Separar editar de publicar. Mantener una versión en uso mientras se edita el borrador. Revalidar propuestas de IA, conflictos y acciones protegidas. |
| V4 · carga y atención | Carga manual, faltantes, cámaras, WhatsApp, respuestas asistidas y reportes de falla a Soporte. | Probar varios ítems, archivos, teclado, señal interrumpida, retorno a la respuesta y ausencia de duplicados. |
| V4 · aprobación y resultados | Respuestas, cadenas, decisiones, actividad, avisos, exportación, PDF, documentos y [carpetas E26](formularios/26-carpetas.md). | La campana abre el objeto autorizado. Un resumen no sustituye la respuesta completa. Revisar clasificación de archivos, alcance de la descarga y representación PDF independiente. |
| V4 · Plataforma | Plantillas oficiales, categorías, reglas, publicación y retiro. | Conservar autoría y disponibilidad de versiones. Probar la perspectiva de Organización sin exponer configuración privilegiada. |
| V5 | [44 originales y 37 unidades de revisión](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/5781446535219b1d4482c3c0883bdea693b69aad/docs/design/estudio/inventario-v5.md). A cubre ingreso, registro, recuperación y sesión. B–D cubren invitación, cambios de acceso, cuenta y sitio. E verifica los cruces. | Separar dominio principal y sitio público. Revisar expiración y cambio de perfil sin heredar conversación, preferencias ni datos de otra organización. |
| V6 | Segunda base, conectores, credenciales, vigencia de mandatos, MCP propio y externo y fuentes de datos. | Contrastar T22R y las propuestas independientes. No adelantar SQL sujeto a K0. Mostrar alcance y revocación sin exponer secretos. |

La prueba de diseño comprueba fuentes y ejemplos simulados. La publicación de un módulo, las pruebas contra proveedores y los hitos de código y verificación de etapa siguen separados.
