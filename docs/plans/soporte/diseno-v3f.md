# Soporte S1 a S7 · Modernización V3F

_Fecha de origen · 2026-12-17_

**Estado:** insumo · se retira cuando las pruebas de la etapa recojan los controles de diseño. [V3F aprobada el 17/12/2026](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/92d8f23fe37a5193783a39699a02937bd1f97d7e/docs/design/estudio/V3F-Soporte/README.md). Implementación pendiente.

[Plan visual](../modernizacion-visual/plan-maestro.md#v3f-aprobada) · [Spec de Soporte](spec.md) · [Matriz de autorización](spec-parte-matriz-y-auditoria.md) · [Pruebas cruzadas](spec-parte-contratos-y-pruebas.md) · [Notificaciones](../notificaciones/revision-transversal.md)

## Cómo comparar

En el paquete de diseño, abrí **V3F.html** y elegí pantalla, situación, marca, dispositivo e idioma del lienzo. **Ver original** recupera la misma situación de la [base aprobada](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/9d73224b5e68d1e47ff35614c670f85aae7cb7f2/docs/design/estudio/SO-Pedidos/README.md) o el antecedente identificado para un caso nuevo. **Reiniciar** descarta las ediciones. Las vistas son independientes. La navegación de muestra no comparte sesión, persistencia ni efectos entre tamaños o escenas.

Son 288 variantes principales en Genérico, Nexobyte, Tower Travel y Del Sud, escritorio y celular, español e inglés. V3F reutiliza 216 situaciones de origen y añade 63 para revisar 279 posiciones por dispositivo. Los 39 pasos de integración y los 36 de comparación reutilizan posiciones. No constituyen pantallas adicionales.

**Lectura de los archivos.** En Cuatro marcas, la página coincide con la pantalla. En Recorrido y English, cada pantalla ocupa cuatro páginas consecutivas en el orden de marcas anterior. Integraciones tiene una página por paso y alterna marcas. En celular desplazá el contenido en el visor.

## Listas compactas

La [decisión 327](../modernizacion-visual/etapas/v7b-usuarios/spec.md#listas-de-las-tandas-02-a-04) del 19/12/2026 aprueba en Genérico las [consultas de 01, 05 y 11](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/4c956f06a55c5698906de04e5be65c94d8930a39/docs/design/estudio/Comunicacion-Compacta/README.md?plain=1#L44-L46) y sus acciones en escritorio y celular. Compará las otras marcas. Ver [correspondencias y pruebas](spec-parte-contratos-y-pruebas.md#h9--descubrimiento-del-plan--k0).

## Referencias y límites

Se conserva el alcance de las decisiones [304, 305 y D1 a D5](../formularios/hoja-de-ruta.md#decisiones-de-soporte-d1-a-d5). La estructura parte de SO, la jerarquía de V1E y la edición por acceso de V2. Para conversación y propuesta se cotejan V3A y V2G. Para el regreso autorizado y la bandeja se coteja V3B. La gestión de audiencia se mantiene separada de los envíos comerciales de V3C. El seguimiento se inspira en 44 de V3D. Los motivos por destino y los resultados inciertos se contrastan con 54, 56 y 60 de V3E.

La muestra se limita al acceso Empresa de la organización activa y a las dos tareas propias del operador de Plataforma. En WhatsApp la selección explícita precede al envío. No se agrega un portal B2C de Soporte ni se ofrecen acciones privilegiadas a una credencial. Los canales posibles del Centro no se activan automáticamente para Soporte. Se conserva la bandeja y se aplica la política específica de WhatsApp de Plataforma. Un correo del solicitante en la ficha del proveedor no es un consentimiento para avisarlo por correo.

## Índice de decisión

| Pantalla | Fase y pareja aprobada | Actor inicial | Superficie | Situaciones | Páginas por marca |
| --- | --- | --- | --- | ---: | --- |
| 01 · Pedidos de soporte | S1 · `V3F-Pedidos` | Lucía · Delta | /soporte | 18 | 1–4 |
| 02 · Nuevo pedido | S1 · `V3F-Nuevo` | Lucía · Delta | /soporte/nuevo | 18 | 5–8 |
| 03 · Propuesta del Asistente | S1 · `V3F-Inicio` | Lucía · Delta | Inicio · Asistente | 11 | 9–12 |
| 04 · Conversación | S2 · `V3F-Detalle` | Lucía · Delta | /soporte/{id} | 25 | 13–16 |
| 05 · Avisos de Soporte | S2 · `V3F-Avisos` | Lucía · Delta | /avisos | 30 | 17–20 |
| 06 · Preferencias de avisos | S2 · `V3F-Preferencias` | Lucía · Delta | /avisos/preferencias | 24 | 21–24 |
| 07 · Grabación y cámara | S3 · `V3F-Grabacion` | Lucía · Delta | Formularios · Grabación | 12 | 25–28 |
| 08 · Video del pedido | S3 · `V3F-Video` | Lucía · Delta | /soporte/nuevo · Archivos | 16 | 29–32 |
| 09 · Límites de Soporte | S3 · `V3F-Limites` | Martín · Plataforma | Plataforma · Configuración | 11 | 33–36 |
| 10 · Eliminar pedido | S3 · `V3F-Borrar` | Lucía · Delta | /soporte/{id} · Cierre | 10 | 37–40 |
| 11 · Pedidos parecidos | S4 · `V3F-Similares` | Lucía · Delta | /soporte/nuevo · Sugerencias | 11 | 41–44 |
| 12 · Sumarse a un pedido | S4 · `V3F-Adhesion` | Lucía · Delta | /soporte/{id} · Compañero | 11 | 45–48 |
| 13 · Clasificación | S5 · `V3F-Clasificacion` | Lucía · Delta | /soporte/nuevo · Orden | 9 | 49–52 |
| 14 · Reportar un problema | S6 · `V3F-Falla` | Lucía · Delta | Formularios · Error | 11 | 53–56 |
| 15 · Falla del sistema | S6 · `V3F-Sistema` | Lucía · Delta | /soporte · De todos | 10 | 57–60 |
| 16 · Confirmar la solución | S6 · `V3F-Resolucion` | Lucía · Delta | /soporte/{id} · Resolución | 17 | 61–64 |
| 17 · Soporte por WhatsApp | S7 · `V3F-WhatsApp` | Lucía · Delta | WhatsApp · Número de Plataforma | 24 | 65–68 |
| 18 · Casos del asistente | S7 · `V3F-Agente` | Martín · Plataforma | Plataforma · WhatsApp · Asistente | 11 | 69–72 |

Cada ID tiene su par `M-`. Para comparar, sustituí `V3F-` por `SO-`.

## Recorrido de las 18 pantallas

### 01 · Pedidos de soporte

**Ajustar el listado.** La creación queda en la cabecera de la tarea. La tabla conserva sus columnas, orden y filtros. En celular, la referencia y la fecha acompañan al título y el estado tiene texto propio.

**Recorrido.** Buscá por título, filtrá por tipo o estado y volvé desde el detalle. Compará Míos con De todos y el reingreso.

**Control al implementar.** Distinguir reactivación de reingreso con una respuesta anterior en vuelo. El antiguo permiso de lectura total no da autoridad para responder o consumir novedades ajenas. Probar la última fila y volver con la misma selección.

**Variantes.** Sin automatizaciones · Solo seguimiento.

### 02 · Nuevo pedido

**Rediseñar el alta.** En escritorio el contenido queda junto a privacidad y destinatario. En celular el aviso de audiencia aparece antes de los archivos. Revisar envío vuelve a exponer destinatario y privacidad.

**Recorrido.** Probá Privado, revisá quién puede ver archivos y comprobá el destino antes de confirmar. En móvil hay una revisión previa.

**Control al implementar.** Probar datos de contacto ausentes, cinco capturas, archivo repetido, falta de almacenamiento, cuota y desconexión. La aceptación local sin número no habilita otro envío. Jira temporalmente inaccesible conserva el pedido. Sin integración configurada se oculta la capacidad.

**Variantes.** Sin Jira · Revisión de audiencia.

### 03 · Propuesta del Asistente

**Ajustar la propuesta.** La conversación muestra el pedido como borrador con organización, tipo, título y detalle. Revisar pedido lleva al editor de 02. Cancelar permite volver.

**Recorrido.** El Asistente prepara el contenido. La persona revisa la propuesta en el editor habitual y confirma el envío.

**Control al implementar.** Verificar edición manual, propuesta vencida, cambio de organización y revocación antes de guardar. No adjuntar datos que invente el modelo. Consultar por Asistente no marca leído. El permiso de una herramienta de N9 no sustituye el de Soporte.

**Variantes.** Permiso retirado · Propuesta revisada.

### 04 · Conversación

**Rediseñar el detalle.** La lista deja lugar al hilo en escritorio. En celular, la conversación ocupa el ancho completo. Avisos del pedido abre el control de WhatsApp específico de N8.

**Recorrido.** Abrí los avisos del pedido. Silenciar WhatsApp conserva la bandeja. Una lectura incompleta deja novedades pendientes.

**Control al implementar.** Probar lectura parcial, autor ausente, adjunto retirado, mensaje pendiente y reintento tras fallo comprobado. No confundir acceso a Jira sin verificar con eliminación confirmada. Un seguidor puede responder, nunca confirmar la solución de otro. El retorno respeta la lista, el enlace o la bandeja de origen.

**Variantes.** Silencio de WhatsApp · Sin novedades · Seguimiento vencido · Respuesta repetida · Participación revocada · Recurso privado · Enlace de aviso.

### 05 · Avisos de Soporte

**Rediseñar la entrega.** Una línea temporal separa los hechos publicados de la entrega por destino. El detalle distingue bandeja, número de Plataforma, demora, incertidumbre y comprobante posterior.

**Recorrido.** Compará los dos hechos de un mismo episodio con la única salida de WhatsApp. Abrí el pedido desde la novedad.

**Control al implementar.** Repetir el mismo mensaje y la misma revisión desde dos réplicas. Sin duplicar. Si llega otro comentario una vez cerrado el grupo, pertenece a otra entrega. Una edición queda en la app. Una nota interna ni siquiera aparece. Una señal SSE perdida se recompone al releer.

**Variantes.** Nota interna · Entrega incierta · Aviso repetido · Canal desactivado · Silenciado por pedido · Permiso retirado · Sin automatizaciones · Cambio menor · Entrega demorada · Señal recuperada · Entrega confirmada · Baja y reingreso · Otra cuenta · Lectura incompleta · Mismo hecho · Nuevo episodio · Resumen desactivado.

### 06 · Preferencias de avisos

**Rediseñar las preferencias.** Tres interruptores separan respuesta pública, resolución y reapertura. El resumen, la bandeja y el origen del WhatsApp se muestran por separado. La ficha del pedido permite contrastar la excepción puntual.

**Recorrido.** Probá el cambio por organización, el emisor de Plataforma, los tres motivos y el silencio exclusivo de un pedido.

**Control al implementar.** Cruzar N1, N8 y N11. Con el mismo usuario en dos organizaciones, desactivar solo Delta entre preparación y entrega. Bosque conserva su decisión. Probar autorización retirada, ausencia de plantilla, conflicto de dos sesiones, suspensión y reingreso. El silencio específico no desactiva el historial.

**Variantes.** Silencio de WhatsApp · Resumen desactivado · Canal desactivado · Fuera de ventana sin plantilla · Número no verificado · Preferencias guardadas · Otra organización activa · Versión anterior · Membresía suspendida · Solo bandeja · Sin automatizaciones · Sin WhatsApp.

### 07 · Grabación y cámara

**Ajustar la captura.** Comprobar en S3 la decisión explícita de iniciar y el permiso del dispositivo antes de capturar. En escritorio, una barra persistente acompaña la navegación con tiempo, límite y acción para detener. El teléfono ofrece cámara o galería desde el borrador.

**Recorrido.** Detené la captura antes de volver. En el teléfono elegí cámara o galería. Cambiar de organización descarta el borrador.

**Control al implementar.** Cancelar un cambio de organización mantiene el contexto. Confirmarlo descarta grabación y borrador del acceso anterior. Probar límite automático, permiso denegado y navegador incompatible. La muestra no solicita permiso de grabación.

**Variantes.** Regreso al pedido.

### 08 · Video del pedido

**Rediseñar la vista previa.** El video se muestra al principio, con miniatura, nombre, duración, tamaño, reproducción y retiro. La carga incompleta ofrece la acción aplicable a su estado.

**Recorrido.** Probá la vista previa, la interrupción al 64 % y la renovación del permiso. Quitar el video conserva el texto.

**Control al implementar.** Probar interrupción al 64 %, reanudación con versión distinta, renovación, acceso revocado y retiro sin perder la descripción. La descarga respeta la autorización presente. Una novedad no incorpora la URL privada ni concede acceso al archivo.

**Variantes.** Archivo vencido · Carga cancelada.

### 09 · Límites de Soporte

**Ajustar la configuración.** El operador distingue límites de adjuntos, volumen de pedidos y plazos. El área de decisión conserva guardar y descartar fuera del desplazamiento del formulario.

**Recorrido.** Martín administra topes de Plataforma. Compará una edición conflictiva y un valor fuera del intervalo permitido.

**Control al implementar.** Revisar valores fuera del rango y dos operadores editando la misma versión. Exigir verificación reciente. El cambio de topes no revela pedidos ni destinatarios. Los números de la escena son ejemplos configurables.

**Variantes.** Verificación necesaria.

### 10 · Eliminar pedido

**Ajustar la confirmación.** El diálogo identifica referencia, título y alcance local del borrado. En celular se abre como hoja desde el pie. El texto conserva el pedido remoto en Jira.

**Recorrido.** El borrado local elimina conversación y archivos de la organización. El pedido remoto se conserva.

**Control al implementar.** Contrastar permiso propio y ajeno, pedido cerrado y envío pendiente. Revalidar vínculos compartidos de archivos, obligaciones inciertas y enlaces anteriores. Un enlace viejo no debe revelar el título tras la eliminación.

**Variantes.** Novedades pendientes.

### 11 · Pedidos parecidos

**Ajustar las sugerencias.** Los pedidos parecidos quedan dentro del alta, junto a la descripción y antes de los adjuntos. En teléfono se llega al bloque sin perder la edición.

**Recorrido.** Compará las sugerencias con un borrador privado. Abrir un pedido parecido conserva el contenido que escribiste.

**Control al implementar.** Solo se consideran recibidos, abiertos, humanos y compartidos de la misma organización. Privados y Sistema quedan fuera. No buscar con datos privados del borrador. Cambiar el texto y descartar resultados de una solicitud anterior.

**Variantes.** Privado de otra persona.

### 12 · Sumarse a un pedido

**Ajustar la adhesión.** Se ve la conversación permitida antes de decidir. El diálogo expone organización, pedido, datos que se compartirán y comentario opcional.

**Recorrido.** Revisá qué comparte la adhesión. Volvé al borrador o sumate una vez. Un cierre concurrente impide confirmar.

**Control al implementar.** Comparar la primera adhesión con dos confirmaciones simultáneas, cierre durante la lectura y usuario que ya sigue el caso. Mantener un único vínculo. No habilitar WhatsApp por adhesión ni conceder autoridad del autor.

**Variantes.** Respuesta del seguidor.

### 13 · Clasificación

**Ajustar la clasificación.** La ficha del proveedor distingue cuándo interviene la IA. En teléfono conserva los datos que recibe el proveedor con la autoría de la clasificación cuando corresponde.

**Recorrido.** Verificá el destinatario y quién ordena el pedido con IA y sin ella. La clasificación interna queda reservada.

**Control al implementar.** Probar sin motor o con decisión manual. Conservar el alta. No exponer prioridad, componente ni motivo interno al cliente. El contenido de una captura o respuesta externa no puede ordenar acciones.

**Variantes.** Clasificación manual.

### 14 · Reportar un problema

**Rediseñar el aviso de falla.** El mensaje mantiene visible el formulario original y ofrece cerrar o reportar. El borrador incluye el código disponible sin copiar el diagnóstico técnico.

**Recorrido.** Probá Reportar el problema y volver al formulario. El código permite localizar la falla sin enviar el diagnóstico interno.

**Control al implementar.** Comparar falla sin código, borrador previo, reporte ya registrado y cancelación. Una falla automática de Sistema y el pedido que inicia la persona mantienen identidades distintas. Evitar crear pedidos cada vez que se vuelve a abrir una novedad.

**Variantes.** Falla ya reportada.

### 15 · Falla del sistema

**Ajustar el resumen seguro.** De todos abre una ficha con referencia, fecha, estado y resumen seguro. La inspección no se parece a un hilo que permita contestar.

**Recorrido.** Compará el resumen de Sistema con el historial de una membresía anterior. Ninguno habilita responder en nombre de otra persona.

**Control al implementar.** Probar lectura total retirada, falla de otra organización e historial privado antiguo. El permiso de inspección no convierte al operador en solicitante o seguidor. Excluir rastros internos de reportes, avisos, resultados de búsqueda y Asistente.

**Variantes.** Detalle reservado.

### 16 · Confirmar la solución

**Rediseñar la resolución.** La pregunta queda junto al plazo y las dos decisiones. Sigue pasando pide una explicación. Una solución posterior muestra un plazo nuevo.

**Recorrido.** Respondé si se resolvió. Si se repite, explicá el motivo y reabrí. Compará con plazo vencido y con el acceso de un seguidor.

**Control al implementar.** Solo el solicitante vigente puede decidir dentro del plazo de esa revisión. El acuse de transporte no resuelve el caso. Probar confirmación simultánea, botón viejo, plazo vencido, reapertura y segundo cierre. Volver a evaluar D4 al abrir cada episodio.

**Variantes.** Confirmación repetida · Reapertura avisada · Solo seguidor · Aviso de resolución.

### 17 · Soporte por WhatsApp

**Ajustar la conversación de WhatsApp.** Se ilustra el diálogo de entrada del número de Plataforma. Selección de organización, privacidad y resumen con confirmación antes de crear. El aviso de seguimiento se muestra por separado.

**Recorrido.** Elegí una organización, revisá privacidad y confirmá el pedido. Compará con un operador activo y una propuesta vencida.

**Control al implementar.** Probar cero, una y varias organizaciones, número sin vincular, propuesta vencida, operador al mando y consultas apagadas. Verificar explícitamente el acceso al abrir. No prometer número de Jira al admitir. No enviar asunto, mensajes ni adjuntos privados en el aviso externo.

**Variantes.** Aviso de reapertura · Enlace vencido · Membresía suspendida · Canal desactivado · Entrega incierta · Cambio de cuenta.

### 18 · Casos del asistente

**Ajustar el orden de atención.** Casos del asistente distingue el caso fijo, el de Formularios y la derivación humana. La prueba simula la conversación.

**Recorrido.** Verificá el caso fijo y el orden de derivación. Probar muestra una simulación sin crear pedidos reales.

**Control al implementar.** Con Soporte retirado, ingreso, Formularios y atención humana continúan. Un operador activo toma precedencia. Controlar la elección explícita de Soporte, la identidad, el consumo único de cada mensaje y la independencia de los avisos salientes.

**Variantes.** Atención manual.

## Cruces con Notificaciones

| Paso | Pantalla y situación | Qué comprobar |
| --- | --- | --- |
| 01 | 01 · Reingreso | D5 · El acceso nuevo no hereda los pedidos ni las preferencias del período anterior. |
| 02 | 01 · Sin automatizaciones | N1 · La bandeja y Soporte siguen funcionando sin el módulo comercial. |
| 03 | 03 · Propuesta | N9 · La propuesta no crea un pedido. La confirmación pertenece a la persona. |
| 04 | 02 · Privado | D1 · Verificá quién puede ver el contenido y quién participa en los avisos. |
| 05 | 02 · Sin Jira | La admisión local se conserva hasta recuperar el proveedor. Evitá un segundo envío. |
| 06 | 04 · Lectura parcial | N1 · No marcar como leído si faltan mensajes. |
| 07 | 04 · Acceso sin verificar | Jira sin verificar conserva lo pendiente. No confundir con eliminación confirmada. |
| 08 | 04 · Eliminación confirmada | El pedido remoto se eliminó. La conversación local sigue disponible. |
| 09 | 05 · Nota interna | D4 · Una nota privada del proveedor no genera una novedad visible. |
| 10 | 05 · Episodio agrupado | D4 · Respuesta publicada y resolución se agrupan para este destinatario y canal. |
| 11 | 05 · Campana | N1 · Abrir desde la campana y volver al origen autorizado. |
| 12 | 05 · Lectura incompleta | N1 · Una lectura parcial conserva las novedades pendientes. |
| 13 | 05 · Señal recuperada | Tras reconectar, la bandeja se reconstruye desde el historial sin duplicar el aviso. |
| 14 | 05 · Mismo hecho | N2 · Una recepción repetida conserva el episodio y sus efectos. |
| 15 | 05 · Cambio menor | Una edición queda en la app y no repite WhatsApp. |
| 16 | 06 · Canal activo | N11 · El emisor de Soporte es Plataforma. Probá desactivar solo un motivo. |
| 17 | 06 · Fuera de ventana | 305 · Al superar la ventana se requiere plantilla de servicio aprobada. |
| 18 | 06 · Fuera de ventana sin plantilla | Sin plantilla válida se conserva la bandeja y se explica el motivo. |
| 19 | 06 · Número no verificado | Una preferencia guardada no otorga autorización sobre el destino. |
| 20 | 04 · Silencio de WhatsApp | N8 · Silenciar WhatsApp de un pedido. Mantener otros pedidos y la bandeja. |
| 21 | 05 · Silenciado por pedido | La preferencia específica limita la salida. No afecta otro pedido. |
| 22 | 06 · Resumen desactivado | N1 · Ocultar novedades opcionales del resumen conserva el historial. |
| 23 | 06 · Canal desactivado | N11 · Desactivar WhatsApp en Delta con una entrega pendiente. |
| 24 | 06 · Otra organización activa | La misma persona en Bosque conserva sus propias elecciones. |
| 25 | 06 · Conflicto | Dos sesiones editaron la preferencia. Releer antes de guardar. |
| 26 | 05 · Entrega incierta | N12 · Sin constancia de aceptación no repetir ni pasar a otro canal. |
| 27 | 05 · Entrega confirmada | N12 · El recibo tardío completa el intento original. No equivale a lectura. |
| 28 | 05 · Otra organización | N1 · Cambiar de acceso con confirmación explícita antes de mostrar el pedido. |
| 29 | 05 · Enlace vencido | Una referencia vieja no revela asunto, autor ni destino. |
| 30 | 12 · Respuesta del seguidor | Un seguidor puede leer y responder, sin confirmar la resolución por el autor. |
| 31 | 16 · Pregunta | S6 · Solo el autor vigente puede responder dentro del plazo. |
| 32 | 16 · Reapertura avisada | D4 · Reabrir con motivo crea un episodio y vuelve a evaluar preferencias. |
| 33 | 05 · Nuevo episodio | La reapertura no se suma a una entrega que ya salió. |
| 34 | 16 · Nueva resolución | Una resolución posterior abre un plazo propio. |
| 35 | 17 · Aviso agrupado | WhatsApp de Plataforma entrega un aviso mínimo y un enlace al panel. |
| 36 | 17 · Enlace vencido | La referencia no permite abrir el recurso desde otra sesión. |
| 37 | 18 · Operador | D3 · Si atiende una persona, el Asistente deja el turno. |
| 38 | 05 · Permiso retirado | El retiro de acceso corta detalle, enlaces y entregas pendientes. |
| 39 | 05 · Baja y reingreso | D5 · El nuevo período comienza sin novedades heredadas. |

## Contrato de la experiencia

1. **Antes de mostrar.** Verificar sesión, pertenencia, período, módulo, permiso de organización y participación en el pedido. Filtrar antes de recuperar títulos, adjuntos, conteos y sugerencias. Repetir al seguir un enlace o regresar de WhatsApp. Con una cuenta laboral nueva no reusar datos del período anterior.
2. **Antes de notificar.** Soporte determina si existe una respuesta publicada, resolución o reapertura. El área mantiene su identidad, revisión y episodio. Primero resolver destinatario, luego seguimiento general o por canal de [N8](../notificaciones/etapas/n08-secuencias/spec.md#seguimiento-por-canal), preferencias de [N11](../notificaciones/etapas/n11-canales/spec.md) por organización, período, emisor y finalidad, y autorización real del destino. El [resumen de N1](../notificaciones/etapas/n01-bandeja/spec.md) se trata por separado. Un seguimiento no duplica la obligación del autor. La hora de silencio del diálogo es ficticia.
3. **Antes de entregar.** Agrupar solo lo pendiente del mismo caso, episodio, destinatario, período y canal. Revalidar el acceso, el retiro y la ventana al despachar. Dentro de la ventana de 24 horas usar el circuito del número de Plataforma. Fuera de ella se requiere la plantilla de sistema aprobada en el idioma elegido. Sin autorización o plantilla conservar la bandeja y un motivo seguro. El número comercial de otra organización nunca funciona como alternativa.
4. **Después de entregar.** Mantener separados la recepción técnica, la lectura de lo efectivamente mostrado y la decisión sobre la solución. Si el proveedor pudo aceptar, conciliar antes de repetir. Un comprobante tardío actualiza el intento original. La baja, la edición, el retiro de la respuesta o el cambio de autoridad deben cortar lo cancelable. Las notificaciones no reponen permisos de archivos.
5. **Prueba real pendiente.** Cruzar Jira, almacenamiento, calendario, señalización SSE, RabbitMQ y caché con dos réplicas, corte parcial de Redis, versiones coexistentes y traslado de organización. Incluir duplicados, recuperación de una cola vacía, proveedor sin respuesta y reposo sin búsqueda periódica de pendientes. Ver [entrega y recuperación](../../features/notificaciones-entrega.md). Para IA y MCP usar únicamente las filas permitidas de la matriz H8. Una lectura autorizada no marca leído ni genera una respuesta.
6. **Prueba en aplicación pendiente.** Verificar en la implementación navegación con teclado, lector de pantalla, regreso del foco, contraste, texto ampliado, teclado virtual, permisos del dispositivo, captura real y reproducción. Comprobar con contenido extremo, ambas culturas, cuatro marcas, 320, 390, 768 y 1440 px. El control de maquetas no certifica accesibilidad, seguridad, entrega ni rendimiento productivos.

La muestra no llama a Jira, Meta, almacenamiento, proveedores de IA o MCP. No solicita cámara ni micrófono. No publica una plantilla, programa un envío, ejecuta una migración o cambia la app.
