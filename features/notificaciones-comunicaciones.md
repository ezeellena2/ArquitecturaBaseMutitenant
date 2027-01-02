---
title: "Comunicaciones y pantallas"
icon: "messages-square"
description: "El diseño de los correos, los WhatsApp y las preferencias que vienen."
---

<Tip>¿Querés usar o probar esta función? [Ver el manual](/manual/identidad/avisos) · [Recorridos de QA](/manual/pruebas/index)</Tip>

Hoy están disponibles la [campana y los avisos en vivo](/features/notificaciones). Esta página describe el diseño de las etapas N1 a N12: nada de lo que sigue está programado. Qué se entrega primero y qué espera cada etapa, en el [plan](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/notificaciones/plan.md). Si algo no coincide, mandan la [especificación](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/notificaciones/spec.md) y su etapa. Qué se hace por cada canal, en la [matriz por operación](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/notificaciones/spec-parte-canales.md#matriz-por-operación).

## Cómo revisar los prototipos

El [lienzo del Centro de avisos](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/6cbe1dc2b8893e86cc227e0f7927fb86b45ea7e3/docs/design/estudio/NT-Bandeja/canvas.json) reúne 61 escenas con su versión de escritorio y teléfono. En el [Estudio de diseño](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/scripts/estudio-diseno/README.md) abrí **Seguimiento**, elegí el Centro de avisos y filtrá por etapa y marca. **Recorrer** muestra la situación inicial, el resultado esperado y un caso límite. **Abrir** permite probar el tablero y cambiar su estado.

| Tanda | Qué contrastar con el diseño |
|---|---|
| N1–N3 | Abrí una tarea de Delta desde Bosque, cancelá el cambio de acceso y repetí con el vínculo vencido. En la entrega incierta comprobá que no haya reenvío. |
| N4–N6 | Compará la confirmación propia con la revisión independiente. Sumá destinatarios, cambiá de responsable y revisá un contacto que ya pidió la baja. |
| N7–N9 | Retirá el acceso a la conversación. Contrastá la regla de empresa con el permiso de organización. Ante dos segmentos posibles, el Asistente debe pedir una elección antes de preparar la revisión. |
| N10–N12 | Compará lectura incompleta y vacía, frená el cambio de canal ante un resultado incierto y revisá que nadie pueda abrir un lote sin conciliación. |

Los datos son ficticios. Los recorridos de diseño no contactan proveedores. El registro local del Estudio no concede permisos ni acredita una implementación. La comprobación de aislamientos, entregas, réplicas y recuperación se realiza sobre la aplicación al ejecutar cada etapa.

## Recorrido por acceso

| Quién | Desde dónde | Qué puede hacer en el diseño |
|---|---|---|
| Alicia, operadora de Plataforma | Configuración y Comunicaciones | Fijar topes y políticas por riesgo, habilitar canales, enviar comunicados por tema a organizaciones y comprobar la cobertura B2B. |
| Noelia, administradora de Delta | Automatizaciones y campañas | Designar responsables, verificar un canal institucional, configurar remitentes, costos, reglas, plantillas, campañas y aprobaciones. |
| Martín, miembro de Delta | Campana → Avisos | Resolver una tarea con su permiso, guardar una novedad, elegir un resumen o programar un recordatorio. |
| Inés, cliente con cuenta | Personal → Avisos y Mi cuenta | Ver su lado de una interacción, elegir el canal por organización y tema, dar o retirar autorizaciones. |
| Bruno, contacto sin cuenta | Canal autorizado | Recibir únicamente lo habilitado y gestionar una baja acotada sin crear una cuenta. |

La identidad de una persona puede participar en varios accesos. Los avisos de trabajo de Delta, los de Bosque y los personales se abren en contextos independientes. Plataforma conserva su sesión exclusiva y su aplicación de operadores.

## Bandeja y automatizaciones (N1–N3)

**Necesitan mi atención** agrupa situaciones todavía vigentes. Leer la fila o acusar recibo no decide una aprobación. «Ver todos» abre el listado del área con su autorización. **Novedades** muestra hechos dirigidos, paginados desde el más reciente. **Guardados** selecciona esas mismas novedades mientras conserven vigencia y acceso. El resumen de la campana tiene un límite propio. Una novedad anterior al puesto 50 se puede marcar desde el historial.

Lucía carga una solicitud. Forms crea la tarea y determina quién puede decidir. Un administrador programa «Si la aprobación sigue pendiente después de 30 minutos, avisá a Supervisión». El plazo es un ejemplo configurable. El editor permite probar la regla con un caso visible. Al cumplirse el plazo, el motor vuelve a verificar tarea, revisión, destinatarios y exclusiones. Si Martín ya decidió, la programación se cierra. Si sigue abierta, Eva recibe un aviso de seguimiento solo si puede conocer ese caso. El rol de Supervisión no adquiere permiso para decidir.

Los recordatorios propios son gratuitos. Empiezan por Organización, y Personal va después. Se pueden editar o cancelar antes del vencimiento. Usan la campana. En Organización, el módulo comercial agrega correo opcional, horario silencioso y resumen diario. Al preparar el resumen se descartan elementos que hayan perdido vigencia o autorización. Si no queda ninguno, no sale el mensaje.

## Panel de Plataforma y configuración de cada organización (N4–N12)

| Control | Plataforma | Organización | Persona |
|---|---|---|---|
| Disponibilidad | Activa módulos, familias de eventos, proveedores y canales admitidos. Puede suspender salidas por un incidente. | Habilita un subconjunto y configura sus propios canales. | Elige entre canales disponibles para cada finalidad. |
| Gobierno | Fija el mínimo de aprobación por riesgo, alcance, canal y finalidad. Se auditan motivo y versión. | Puede exigir más control. Se muestra el origen del valor efectivo. | Puede retirar una autorización. Nadie puede reotorgarla en su nombre. |
| Límites | Administra máximos de reglas, pasos, audiencias, frecuencia, costo, retención, vigencias y consumo. | Reduce presupuestos, fecha de vencimiento, frecuencia o tamaño de un envío. | Elige silencio, pausa y agrupación para comunicaciones opcionales. |
| Remitentes y contenido | Mantiene identidad institucional, categorías reservadas y plantillas de Plataforma. | Verifica dominio, número o conexión propia y administra idiomas, variables y revisiones. | Ve el remitente y dispone de una vía para gestionar sus preferencias. |
| Seguimiento | Revisa salud por canal, uso, rechazo, atraso y sus propios comunicados. | Revisa resultados autorizados de sus campañas y atiende incidencias propias. | Ve su diagnóstico mientras tenga acceso al hecho. |
| Emergencia | Puede detener una familia, proveedor u organización con motivo, permiso y prueba reciente. | Detiene sus reglas o campañas. | Puede bloquear el contacto opcional. |

El panel muestra valor heredado, solicitud local, valor efectivo, unidad, alcance, vigencia y motivo. Para máximos rige el menor permitido, para controles mínimos rige el más exigente y para canales rige la intersección. Una prohibición prevalece. Reducir un máximo detiene nuevas admisiones que lo excedan. Una orden de freno se aplica también al trabajo todavía cancelable. Guardar una nueva configuración no reactiva campañas suspendidas.

## Catálogo de usos

| Familia | Caso concreto | Condición de cierre |
|---|---|---|
| Servicio y continuidad | Mantenimiento, degradación, interrupción y restablecimiento | Actualizar el mismo incidente y cancelar los recordatorios obsoletos al resolver. |
| Cuenta y seguridad | Código, recuperación, método de acceso, aviso legal | Circuito fijo de Identidad o Plataforma. Un editor comercial no puede elegir esta categoría. |
| Relación B2B | Alta, activación de módulo, prueba que vence, pago, renovación, factura o consumo próximo al máximo | Confirmación del área de suscripciones o facturación. |
| Trabajo interno | Aprobación, corrección, asignación, tarea vencida, documento o conversación esperando atención | El módulo dueño resuelve, reemplaza o invalida el episodio. |
| Operación B2C | Confirmación de pedido, retiro, entrega, turno, cambio de horario, comprobante, garantía o reposición | El área instalada confirma la transición y la parte compartida con el cliente. |
| Atención | Ticket recibido, primera respuesta, recordatorio, derivación y cierre | Respuesta registrada, toma o resolución según el canal. |
| Relación comercial | Bienvenida opcional, novedades, promoción, producto disponible, recuperación de interés o fidelización | Consentimiento vigente, objetivo cumplido, vencimiento, límite o baja. |
| Participación | Encuesta, confirmación de asistencia, invitación a completar un formulario, capacitación o acuse | Acción válida en el módulo dueño, retiro o vencimiento. |
| Integraciones | Sincronización atrasada, cambio de contrato, próxima renovación o fallo de entrega | Recuperación comprobada o revisión de un administrador autorizado. |

Pedidos, turnos, facturas y otros casos ilustran cómo se conecta un producto nuevo. La plantilla solo ofrece los tipos aportados por áreas instaladas. Cada finalidad especifica su audiencia, base de autorización del producto, posibilidad de baja, contenido admitido y canales. La disponibilidad técnica de un destino no acredita permiso para usarlo.

## Comunicado de Plataforma a organizaciones (N5)

1. Alicia selecciona «Mantenimiento», alcance por organizaciones o módulos instalados, período, zona y nivel de urgencia. Prepara asunto, mensaje, traducciones y acción interna permitida.
2. El sistema calcula organizaciones incluidas, excluidas y sin contacto institucional. Muestra cobertura sin entregar a Alicia los contactos personales de los miembros.
3. Delta designa responsables por tema. La persona necesita membresía y permiso vigentes. La organización puede confirmar un canal institucional mediante una prueba de control del destino. Cambiarlo invalida la verificación anterior.
4. Tras la aprobación se genera una obligación por organización. Un participante autorizado de Delta resuelve los destinatarios locales. La salida institucional solo recibe contenido adecuado para ese canal. Se deduplican destinatarios compatibles.
5. Un comunicado que exige acuse distingue aceptado por el transporte, recibido en la app y confirmado por un responsable. La primera confirmación válida satisface el acuse organizacional y conserva autor y hora. Si falta un responsable, se informa «Sin responsable habilitado». Nunca se expande a todos los miembros.
6. Una actualización de incidente referencia la anterior. El cierre cancela lo pendiente. Una organización sin el módulo comercial conserva los comunicados de servicio que le corresponden.

## Campaña de una organización a sus clientes (N6–N11)

Noelia prepara un aviso de reposición. Selecciona la opción publicada del catálogo y una audiencia previamente habilitada para ese propósito. Revisa la plantilla, los idiomas, la duración de la campaña, la fecha de corte, los límites por persona y el costo máximo. El editor explica las exclusiones seguras y qué cambios obligarían a volver a aprobar.

Una cuenta vinculada puede recibir una novedad personal de su lado de la interacción. Un contacto externo solo recibe por el canal autorizado. El vínculo es específico del emisor. No se busca una cuenta global a partir de una dirección incluida en una lista. Una persona que además trabaja en Delta recibe el aviso comercial en su contexto de cliente.

La autorización guarda emisor, sujeto o contacto, destino verificado, canal, finalidad, origen, versión del texto aceptado, momento y retiro. Una importación exige procedencia comprobable. La revocación prevalece ante una importación repetida. Una baja de Delta no cambia las preferencias de Bosque. El enlace externo permite únicamente la gestión correspondiente, con confirmación explícita, vencimiento y respuesta neutra. El acceso automático de un lector de correos no ejecuta bajas por visitar la URL.

Para WhatsApp se usa el número de la organización y el circuito de [plantillas y difusiones](/features/whatsapp-plantillas-y-difusiones). Una promoción mantiene el requisito de Marketing y baja. Una comunicación operativa no puede reutilizar una conversación de otra organización. La [agenda de entregas](/features/notificaciones-entrega) registra el resultado del único dueño de envío.

## Quién puede aprobar y qué pasa si cambia la audiencia (N4)

| Modalidad | Qué valida el sistema |
|---|---|
| Confirmación propia reforzada | El autor revisa alcance, costo y cambios, aporta motivo y confirma la revisión exacta. Para alto riesgo se exige evidencia reciente admitida. Sin ella corresponde revisión independiente. |
| Aprobación independiente | Otra persona con permiso y alcance suficientes acepta o devuelve con motivo. La misma cuenta con otro rol sigue siendo el autor. |
| Cambio después de aprobar | Si cambia contenido, canal, finalidad, criterio de selección, alcance, presupuesto o efecto autorizado se crea un borrador nuevo. La aprobación anterior no se traslada. |
| Campaña cerrada | La selección se materializa por lotes antes de la revisión y se sella al aprobar. Las revocaciones la reducen. Los nuevos integrantes quedan afuera. |
| Regla continua | Se aprueba un criterio, origen, propósito, roles, límites y vigencia. Cada hecho nuevo debe cumplir ese perímetro y los permisos actuales. Ampliar el criterio exige otra confirmación humana. |

Si se exige otra persona y no hay ninguna habilitada, el editor explica el bloqueo. El Asistente y una credencial pueden preparar borradores y solicitar la ejecución de reglas aprobadas. No pueden aprobar, ampliar el público, cambiar el destinatario de un caso ni disminuir un mínimo de Plataforma.

Ver [integración con áreas y sistemas externos](/features/notificaciones-integracion), [entrega y operación](/features/notificaciones-entrega) y las [pantallas](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/notificaciones/diseno.md).

### Cómo se calcula la aprobación

1. La autoridad del origen determina las finalidades admisibles. Un texto comercial no puede declararse incidente para saltar preferencias. El editor muestra el motivo cuando una combinación se excluye.
2. El servidor calcula el riesgo a partir de finalidad, canal, tipo de destinatario, volumen acumulado del período, costo máximo y sensibilidad de los campos. Agrupa envíos relacionados para que dividir una campaña no eluda los controles. Aplica todas las políticas coincidentes y elige la más exigente. Sin política aplicable la salida queda bloqueada.
3. La revisión muestra autor, destinatarios elegibles y excluidos, gasto máximo, versiones de contenido y políticas, plazo y diferencia con la revisión anterior. Para aprobar se vuelven a comprobar permisos, política y la evidencia que exija el riesgo. Una misma persona con dos accesos no satisface la revisión independiente.
4. Si cambian los límites durante el envío, bloquear las unidades aún no admitidas que hayan quedado fuera de política. Mantener los recibos de las ya aceptadas. La persona puede reducir y volver a presentar el borrador. Un cambio de revisión no envía otra vez a quienes ya recibieron el mismo hecho.

Por ejemplo, Plataforma admite confirmación propia para una convocatoria interna. Delta exige revisión independiente para ese tema. La administradora de Delta puede preparar y someter la convocatoria, pero tiene que resolverla otra persona con el alcance necesario. Si Plataforma exige revisión independiente para una promoción externa, ninguna organización puede rebajarla.

## Qué administra cada panel (N0–N12)

En el diseño, **Avisos** es el espacio de la persona. **Automatizaciones y campañas** aparece en la organización con la capacidad comercial correspondiente. **Comunicaciones de servicio** sigue siendo accesible para los responsables aunque la organización no compre el módulo. El menú de Plataforma tiene sus propias políticas, comunicaciones, canales y operación. Los controles que administra cada persona se habilitan por permisos efectivos.

| Configuración | Qué ve quien administra | Cuándo cambia una salida ya preparada |
|---|---|---|
| Plan y habilitación | Funcionalidad contratada, prueba, fecha de suspensión, origen del límite y máximo efectivo. | Una baja impide admitir trabajos nuevos. La limpieza y las revocaciones continúan. |
| Riesgo | Tema, finalidad, sensibilidad, volumen acumulado, costo máximo, modalidad y vencimiento de aprobación. | Si cambia el riesgo o el alcance autorizado, vuelve a revisión. |
| Canales y remitentes | Capacidades verificadas, dominio o número, proveedor, estado, prueba autorizada, última comprobación y estado de incidentes. | Un remitente revocado interrumpe lo que aún se puede cancelar. |
| Preferencias | Finalidad, emisor, canal, horario silencioso, zona, pausa, frecuencia y seguimiento de objetos. | Evaluar en la hora efectiva de envío. Una pausa no extiende la vigencia. |
| Públicos | Procedencia, versión, corte, cobertura, exclusiones, incidencias de carga y responsable de la revisión. | La baja excluye a la persona. Un nuevo contacto espera otro corte. |
| Operación | Atraso, recibos, costo, fallas confirmadas, resultados sin confirmar y frenos vigentes. | Reabrir exige que hayan desaparecido todos los bloqueos aplicables. |

### Confirmar por cuenta propia o pedir otra revisión (N4)

Al guardar, la pantalla muestra una diferencia legible entre el borrador y la última versión aprobada. Indica qué campos cambiaron, si creció el público y cuánto puede costar. El autor puede continuar con su propia confirmación cuando la política lo admite. Para alto riesgo la aplicación comprueba la evidencia reciente habilitada en ese acceso. Escribir la cantidad de destinatarios puede ayudar a revisar el alcance, pero carece de valor como prueba de identidad.

Si ese acceso carece de evidencia suficiente, se solicita a otra persona habilitada. La solicitud queda pendiente cuando nadie puede aceptarla. Un administrador no puede resolverla cambiando de rol, entrando desde otro dispositivo o modificando el mínimo en la misma operación. El operador de Plataforma mantiene el control de segundo factor de su propio acceso.

| Estado de la revisión | Acción humana | Resultado |
|---|---|---|
| Borrador | Guardar o ensayar | Conserva la versión activa anterior. Ninguna salida del borrador. |
| En preparación | Consultar avance o cancelar | El conjunto incompleto todavía no se puede aprobar. |
| Lista para revisar | Presentar a revisión o confirmar en el modo permitido | Quedan fijados el contenido, el alcance y los límites. |
| Pendiente | Aprobar o devolver con motivo | Una devolución exige cambios y otra presentación. |
| Aprobada | Programar o activar | Solo se admiten hechos y destinos que sigan siendo elegibles. |
| Pausada | Revisar y reanudar | Mantiene el límite original. Una ampliación exige otra aprobación. |
| Detenida, vencida o retirada | Consultar resultados o duplicar como borrador | No se reabre el envío ni se renuevan permisos. |

### Plantillas y ejemplos (N4)

El contenido de la interfaz y las plantillas de sistema se entregan en español e inglés. Delta puede redactar una plantilla solo en castellano y, más adelante, agregar una variante en inglés. Cambiar el idioma del menú no traduce lo escrito por la organización. La variante debe ser compatible con el formato y el idioma exigidos por el canal. Si no hay una variante autorizada ni alternativa definida, se explica el bloqueo.

El editor ofrece variables del origen como nombre visible del recurso, fecha y estado. La vista previa usa casos ficticios y muestra cuándo faltan datos requeridos. Las acciones dirigen a páginas registradas que vuelven a comprobar permiso. La previsualización nunca concede acceso a la respuesta del formulario ni expone un adjunto privado.

### Entrega institucional cuando cambia la organización (N5)

| Estado | Seguridad, privacidad, legales o facturación imprescindibles | Servicio ordinario o comercial |
|---|---|---|
| Activa | Responsables habilitados y canal institucional verificado según el tema | Servicio según destinatarios configurados. Comercial solo con autorización específica. |
| Suspendida | Solo temas clasificados como esenciales y destinos expresamente habilitados para esa situación. Sin reactivar sesiones. | Se omite y se conserva el motivo de cobertura. |
| En mantenimiento | Mantener la intención dentro de su vigencia y esperar. | No ejecutar mientras dure. Revalidar al volver. |
| Cerrada | No realizar nuevas entregas de este circuito. | Sin envío. |

No hay un botón de operador para saltar una suspensión ni una derivación automática a todas las personas dueñas. Si falta un destino habilitado se informa la falta de cobertura. Un incidente que cambia de severidad se actualiza con una revisión vinculada. La acción «Acusar recibo» registra una aceptación institucional y no modifica permisos ni resuelve una tarea de negocio.

### Cuentas y contactos externos (N6–N7)

Una importación recorre el archivo registrado, verifica procedencia y presenta filas admisibles, duplicadas, descartadas o pendientes de aclaración. Una dirección por sí sola no prueba consentimiento. La persona administradora puede bloquear un contacto. Para volver a habilitarlo se necesita evidencia nueva del titular. No se ofrece una búsqueda de cuentas del sistema por teléfono o correo.

- **Inés tiene cuenta.** Abre Mi cuenta, elige Delta y desactiva promociones por correo. Los mensajes de Bosque y sus tareas como miembro de Delta conservan su estado. Su preferencia tiene efecto aunque la campaña se haya aprobado.
- **Bruno no tiene cuenta.** El enlace de gestión del mensaje abre una confirmación acotada sin sesión. El resultado es neutro aunque el enlace ya se haya utilizado. La baja automática del cliente de correo es un circuito separado.
- **Elena usa WhatsApp.** Una baja recibida por el canal se refleja en futuras evaluaciones. Una importación anterior no puede rehabilitar el destino. Difusiones muestra el mismo envío que la campaña multicanal.

### Una secuencia que se puede explicar (N8)

Una solicitud no resuelta se muestra en la campana. A la siguiente hora hábil, si continúa pendiente y hay autorización, el equipo recibe una comunicación. Un acuse verificado detiene ese escalamiento. Una lectura sin acuse solo cuenta como lectura. Si el canal desconoce el estado de lectura, la regla necesita una rama explícita para ese caso. El reloj y el calendario se muestran en la simulación antes de activar.

El destinatario puede seguir o silenciar un recurso que todavía puede consultar. La elección se evalúa dentro de sus preferencias generales. Silenciar un ticket no retira el consentimiento de todo el tema ni bloquea una comunicación obligatoria. El tope de frecuencia de la organización impide que dos campañas relacionadas usen por separado la misma disponibilidad.

### Tres maneras de probar

| Acción | Datos | Resultado y costo |
|---|---|---|
| Probar sin enviar | Borrador y caso permitido o ejemplo | Evaluación puntual sin guardar entregas, reservar consumo ni llamar a un proveedor. |
| Ensayar | Escenario registrado ficticio y reloj de prueba | Resultados aislados y comparables. Adaptadores simulados, sin comunicación real. |
| Enviar prueba | Remitente habilitado y destino de control verificado | Operación real con permiso, confirmación y costo informado. Nunca toma los contactos del corte. |

### Cancelar y volver a contratar

Al cancelar, se detienen nuevas admisiones y se distinguen los mensajes todavía cancelables de los que un proveedor ya aceptó. Los retiros, quejas, conciliación y vencimientos siguen funcionando. Al volver, la configuración conservada dentro de retención se presenta en pausa. La pantalla muestra cambios de remitente, miembro, plantilla, conexión y consentimiento. El administrador resuelve cada impedimento y reanuda las versiones válidas. No se reproducen campañas terminadas ni períodos omitidos.

## Casos de aceptación por acceso (N2 a N7)

Estos recorridos usan datos ficticios y describen el resultado esperado del diseño. Para el caso de correo de la pantalla 11, consultá [Entrega y recuperación](/features/notificaciones-entrega#pruebas-de-entrega-y-recuperación-n3-n11-y-n12).

### Mis recordatorios y los del equipo (AV-02A y AV-02B)

Cuando llegue a Personal, Lucía va a poder programar «Revisar mis pendientes» sin asociar un recurso. En Delta el recordatorio exige un objeto que pueda abrir y pertenece a su período en la organización. Al llegar la fecha se revisa otra vez el permiso. El Asistente debe respetar la misma diferencia al preparar el formulario.

**Para probar.** Pausá la regla de la pantalla 06 mientras Martín resuelve la solicitud. La pausa cancela los pasos todavía recuperables. Si una entrega ya fue aceptada se conserva su resultado. Al reanudar no se recupera la agenda vencida. Una corrección que abre otra aprobación inicia un episodio diferente.

### Quién confirma y qué queda autorizado (AV-04A y AV-04B)

Elegí el mismo tema para correo y SMS. Una aprobación para correo vale solo para la política, riesgo, contenido, público y gasto revisados. Una segunda sesión de la misma persona sigue siendo la misma autoría. Si se exige independencia, otra persona habilitada tiene que revisar el cambio. Si se admite confirmación propia, debe ser explícita y cumplir la prueba exigida.

**Para probar.** Endurecé el mínimo de Plataforma con una propuesta abierta. Al volver, la versión anterior no se aplica. La organización puede pedir más control. Agregar destinatarios, incluso desde el Asistente, exige volver a presentar el alcance a una persona.

### Un comunicado con varias actualizaciones (AV-05A y AV-05B)

Delta verifica su dirección institucional para el tema. Al reemplazarla se invalida la prueba del canal anterior. Sin responsable habilitado o canal exigido, Plataforma ve el motivo de cobertura faltante sin recibir la lista interna de miembros.

**Para probar.** Abrí la primera revisión, publicá una actualización y tratá de acusar desde la vista anterior. Hay que leer la vigente para dar el primer acuse. Si dos responsables confirman juntos, queda un solo acuse institucional. Al actualizar de nuevo se conserva qué revisión se reconoció. La última actualización no figura leída por ese motivo. Al cerrar el incidente dejan de programarse recordatorios.

### Un cliente con más de un vínculo (AV-06A, AV-06B y AV-07A)

Prepará una campaña de Delta con una cuenta vinculada y un contacto externo. Un mismo destino autorizado se unifica cuando hay evidencia de que los vínculos representan al mismo destinatario para ese uso. Un teléfono compartido por dos personas no permite intercambiar sus permisos. La autorización comercial de Delta tampoco sirve para Bosque.

**Para probar.** Retirá la autorización después de preparar el público. Al volver a contratar, la campaña queda pausada y respeta la baja aun si la organización recuperó una copia anterior. Reanudar no añade contactos nuevos al conjunto aprobado. Desde WhatsApp y desde la campaña debe verse la misma entrega. Una plantilla vencida o un número inhabilitado detienen lo pendiente. El acuse inmediato en el chat de Soporte no genera un segundo envío.

## Carpetas

`Api/Controllers/Account/` y `Application/Services/Notifications/` mantienen la campana actual. El front la presenta en `src/layouts/notifications/`. Las páginas nuevas de cada acceso se ubican según el [diseño](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/notificaciones/diseno.md).

## Lo verifica

`NotificationsTests` y `NotificationsPage.test.tsx` cubren la experiencia vigente. Lo que falta se prueba con los casos de cada [etapa](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/notificaciones/README.md#etapas).
