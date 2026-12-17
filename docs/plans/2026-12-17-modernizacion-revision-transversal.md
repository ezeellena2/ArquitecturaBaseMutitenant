# Modernización visual · Revisión transversal V0 a V3 y preparación de V4 a V6

**Estado:** insumo · se retira cuando las tareas de diseño y pruebas que siguen queden cubiertas en las etapas responsables. Corte del 17/12/2026. V3F y V3 aprobadas en diseño. La revisión cubre el Estudio de diseño y los documentos de producto.

[Plan de modernización](2026-12-16-modernizacion-visual.md) · [Inventario por ID](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/92d8f23fe37a5193783a39699a02937bd1f97d7e/docs/design/estudio/modernizacion.md) · [Circuitos y responsables visuales](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/92d8f23fe37a5193783a39699a02937bd1f97d7e/docs/design/estudio/revision-transversal.md) · [Notificaciones](2026-12-17-notificaciones-revision-transversal.md) · [Soporte](2026-12-17-soporte-v3f-diseno.md)

## Qué puede tomarse como referencia

| Corte | Decisión | Condición de uso |
| --- | --- | --- |
| V0–V1D | 13 parejas aprobadas | Conservar precio, fecha efectiva, continuidad, salida y revisión humana. V1E es la biblioteca de patrones. Aplicar la salvedad de F4. |
| V2 | 160 parejas aprobadas | Organización, Empresa, Plataforma y Persona conservan sus facultades. No unificar la autorización de una tarea porque se vea parecida en otro acceso. |
| V3A | 56 parejas aprobadas | Distinguir las conversaciones personales, la atención de Organización, los permisos de envío y el presupuesto del Asistente. |
| V3B–E | 61 parejas aprobadas | Rigen los contratos de N0–N12. Conservar las decisiones de 06 y 41, el seguimiento por objeto y canal, la evidencia por destino y la recuperación. |
| V3F | 18 parejas aprobadas | S1–S7 toman V3F. Las versiones SO y sus recorridos quedan disponibles como antecedente. [Spec](formularios/soporte.md) y [matriz](formularios/soporte-parte-matriz-y-auditoria.md) conservan las mismas operaciones y restricciones. |

En total son 308 parejas, 616 tableros de producto y 2464 combinaciones iniciales al aplicar las cuatro marcas. Los 1650 tableros de todo el catálogo incluyen también controles, referencias, tareas futuras y propuestas. Los 97 archivos terminados en `Page.tsx` coinciden con el índice del front. El sufijo también aparece en piezas auxiliares. Para asociar una tarea con código, seguir el registro del módulo y la ruta anfitriona, incluidos menús, ventanas, paneles y diálogos. El estado de cada implementación se consulta en la [hoja de ruta](2026-09-27-plan-de-desarrollo.md).

## Resultado por riesgo

| Prioridad y alcance | Diferencia y consecuencia | Tratamiento y prueba de salida |
| --- | --- | --- |
| Antes de F4 de MS · O06 | El selector de M-MS-Suscribir no ofrece Suscripto aunque la muestra guarda el texto. La vuelta sin confirmación y el alta efectiva pueden confundirse al preparar el teléfono. | Diseño completa el ejemplo de alta confirmada. [F4](2026-12-16-etapa-ms-modulos-y-suscripciones.md) contrasta pendiente frente a confirmada, cambio de cuenta y recarga. Conservar el identificador del intento y evitar una segunda alta. |
| Antes de F4 de MS · O07 | En móvil falta Cambiando la tarjeta entre la edición y el resultado. Tiene 18 estados frente a 20 del escritorio. | Exigir una variante con la operación en curso, acción protegida y salida segura. Probar doble toque, pérdida de red y regreso al contrato vigente. O07 se mantiene separado del alta alojada. |
| Antes de usar los botones de V2 en el front | Seis ejemplos móviles de Configuración, WhatsApp de Plataforma y tareas o errores tienen una altura visual de 36 px sin respuesta en los dos extremos de un blanco vertical de 44 px. | Revisar [los seis IDs](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/92d8f23fe37a5193783a39699a02937bd1f97d7e/docs/design/estudio/revision-transversal.md#diferencias-que-requieren-atención) y los consumidores de la pieza. Probar cada borde con acciones contiguas en 320 y 390. Verificar que el pie, el teclado y el desplazamiento no redirijan el toque. Conservar la composición aprobada. |
| Soporte 05 · resuelto en la maqueta | El enlace de la novedad agrupada perdía superficie táctil al caber en una línea. | Se amplió el toque dentro del margen sin agrandar el botón visible. Al implementar F2 repetir con traducción, dos líneas y acceso por teclado. La apertura del aviso no constituye un acuse de solución. |
| Celular y diálogos · resuelto en la promoción | Al pasar del visor a la carpeta del Estudio el orden de estilos modificaba la tipografía móvil y dos diálogos. | Se reprodujo el orden del visor. En 07 conservar cámara y galería en celular. En 10 conservar Cancelar como acción inicial, el alcance local y el retorno de foco. La comparación detectó variación del borde de Cancelar en cuatro vistas, sin cambio de textos ni geometría. |
| Inventario · resuelto | Faltaban las 14 parejas más recientes de IA y cuatro recorridos en el recuento anterior. Las comparaciones podían mezclar la propuesta de IA con V2G y V6. | Quedaron incluidas como propuesta independiente. Al revisar la siguiente tanda volver a contrastar los manifiestos, las páginas y los recorridos por ID y propiedad. |
| Comprobación de recorte | El dibujo de fondo de seis cabeceras MS excede su contenedor. | Se conserva el recorte del SVG. Revisar por separado que nombres, controles, datos y foco permanezcan dentro del área disponible. |

Las diferencias de MS y V2 se mantienen visibles para la próxima intervención sobre esas familias. La aprobación de Soporte no altera el checkout, los permisos, el diseño del resto ni los estilos globales de producción.

## Doce circuitos de aceptación

Los [66 pasos por dispositivo](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/92d8f23fe37a5193783a39699a02937bd1f97d7e/docs/design/estudio/revision-transversal.md#recorrido-entre-áreas) comparten estados de las familias aprobadas. Una escena ilustra la decisión que ve una persona. La prueba funcional debe transportar el contexto autorizado entre pantallas reales y descartar el anterior cuando corresponda.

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

## Cómo revisar las pantallas comunes

1. **Tarea y datos.** Identificar un objetivo, un acceso, su origen y el resultado. Separar lista, inspección, elección y edición. En escritorio conservar comparación y orden por columna. En celular agrupar por objeto y mantener el dato que cambia la decisión. Contrastar vacío inicial, filtro vacío, carga, permiso retirado, dato extenso y error recuperable.
2. **Interacción.** Verificar control de selección, acción primaria última, destructiva separada, consecuencia explícita y motivo accesible de una acción inhabilitada. Revisar validación junto al dato, borrador, conflicto y foco de retorno. El resultado debe tener un único dueño. Un cambio de tema conserva acceso, valores, errores y estado del formulario.
3. **Identidad.** Repetir la misma escena en Genérico, Nexobyte, Tower Travel y Del Sud, conservando actor, textos, permiso y orden. Verificar marco, logo, encabezado, menú activo, foco y contraste. Separar la marca del panel de la organización pública, el contenido del canal y el documento exportado. Revisar en es/en con montos y fechas de la cultura.
4. **Continuidad.** Al reconstruir filtros desde URL o recibir datos después de una demora, validar la organización y la revisión actuales. En reintentos conservar la identidad de las escrituras. Si se retira un módulo opcional, mantener disponibles la entrada y las tareas independientes del núcleo.
5. **Operación real pendiente.** Cruzar el regreso desde campana, WhatsApp y correo con dos réplicas, pérdida parcial de Redis, versiones coexistentes, traslado de organización y recuperación de RabbitMQ. El historial se recompone desde la fuente autorizada. Validar el reposo sin consultar pendientes periódicamente. Probar cámara y permisos, lector de pantalla, navegación por teclado y zoom con el dispositivo y la aplicación reales.

## Siguientes tandas de diseño

El orden sugerido trabaja sobre el [inventario completo](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/92d8f23fe37a5193783a39699a02937bd1f97d7e/docs/design/estudio/modernizacion.md). Antes de dibujar cada tarea, relacionar sus fuentes de escritorio y teléfono, las versiones históricas, el acceso, los permisos y el anfitrión. Colocar los casos nuevos en propuestas separadas. La relación por nombre encuentra 166 pares y otros 79 tableros en V4–V6. No deducir que falten 79 pantallas.

| Frente | Conjunto para comparar | Cruce prioritario antes de aprobar |
| --- | --- | --- |
| V4 · exploración y catálogos | Formularios, biblioteca, filtros, catálogos extensos, contactos, importación y opciones propuestas. | Conservar selección, vigencia y permisos al volver de un detalle. Comparar datos reales de ejemplo, búsqueda vacía, duplicados y fuente retirada. |
| V4 · edición y publicación | Editor, reglas, ayuda, plantillas, publicación, versiones y retiro. | Separar editar de publicar. Mantener una versión en uso mientras se edita el borrador. Revalidar propuestas de IA, conflictos y acciones protegidas. |
| V4 · carga y atención | Carga manual, faltantes, cámaras, WhatsApp, respuestas asistidas y reportes de falla a Soporte. | Probar varios ítems, archivos, teclado, señal interrumpida, retorno a la respuesta y ausencia de duplicados. |
| V4 · aprobación y resultados | Respuestas, cadenas, decisiones, actividad, avisos, exportación, PDF, documentos y [carpetas E26](formularios/26-carpetas.md). | La campana abre el objeto autorizado. Un resumen no sustituye la respuesta completa. Revisar clasificación de archivos, alcance de la descarga y representación PDF independiente. |
| V4 · Plataforma | Plantillas oficiales, categorías, reglas, publicación y retiro. | Conservar autoría y disponibilidad de versiones. Probar la perspectiva de Organización sin exponer configuración privilegiada. |
| V5 | Ingreso, invitación, registro, cuenta, perfil, sitio y retorno al acceso correcto. | Separar dominio principal y sitio público. Revisar expiración y cambio de perfil sin heredar conversación, preferencias ni datos de otra organización. |
| V6 | Segunda base, conectores, credenciales, vigencia de mandatos, MCP propio y externo y fuentes de datos. | Contrastar T22R y las propuestas independientes. No adelantar SQL sujeto a K0. Mostrar alcance y revocación sin exponer secretos. |

La prueba de diseño comprueba fuentes y ejemplos simulados. La publicación de un módulo, las pruebas contra proveedores y los hitos de código y verificación de etapa siguen separados.
