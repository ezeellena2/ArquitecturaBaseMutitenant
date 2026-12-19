---
title: "ADR 0064 · Reglas de toda la IA en varias copias y organizaciones"
sidebarTitle: "Reglas de toda la IA en varias copias y organizaciones"
---

<Info>
**Estado:** enmendada · **Programada:** sí · **Aceptada:** 2026-11-18
</Info>

## Contexto

La [0048](/decisions/0048-asistente) y la [0049](/decisions/0049-precisiones-whatsapp-y-asistente) definen el asistente del Inicio: un cupo diario por persona en el día UTC, el tope mensual en dólares por organización ([0051](/decisions/0051-precision-tecnica-de-costos-ia)) y una caída con un lease de 45 s. Desde la E23 la IA también atiende WhatsApp, transcribe, lee documentos y arma. La app corre en varias copias que atienden a todas las organizaciones, en cada despliegue conviven dos versiones ([0060](/decisions/0060-dos-versiones-conviven)), y la IA la paga la plataforma o la organización, con su propia clave. ArquitecturaBase encontró qué pasa cuando algo de eso falla: cupo perdido, subidas que voltean una copia, lecturas que sobreviven a la conversación, fallas del proveedor con un solo texto, cortes en cada despliegue y claves que una copia nueva no puede leer.

## Decisión

1. **El cupo vuelve solo si el pedido no llegó al proveedor** (I1; 223). Un pedido que venció sin reservar un paso con el proveedor deja de contar en el cupo diario de la persona, en los topes de lectura (217) y en la reserva del tope mensual; su recibo sigue reconociendo la clave repetida. Lo que reservó un paso cuenta aunque termine incierto, y lo paga quien financia el turno. «Borrar no libera» vale solo para lo intentado.
2. **Sin cupo no se lee ni se guarda el archivo** (I14). Antes de leer el cuerpo de una subida del Inicio (adjunto, audio o planilla) se miran el cupo diario de la persona, el tope mensual de la organización y el de la capacidad (en un audio, también el de transcripción). Si no hay, responde el mismo 429 con su espera y no guarda nada. Por WhatsApp el archivo ya lo bajó el chat: sin cupo no se transcribe ni se lee, y queda en el chat o en la bandeja.
3. **El día es el UTC en todos los contadores de IA** (0049; también el de lecturas). Un contacto sin cuenta no tiene zona, y un solo corte evita dos días distintos en la misma cuota. La pantalla y el error muestran la hora local en que se renueva. Los topes por conversación de WhatsApp siguen en la zona de la organización (E23), porque son de un chat.
4. **Las subidas no voltean una copia ni dejan sin lugar a otra organización** (I9, I13, B2). Cada ruta que recibe un archivo toma un lugar: uno por persona, sin cola (la segunda a la vez da 429 enseguida), y uno de la copia, con una cola corta en la que una organización ocupa como mucho dos lugares. Con la cola llena, 429 con espera. El lugar se toma después de la sesión, el permiso y el cupo, y el cuerpo tiene un plazo de 120 s. Valores de piloto: 4 a la vez y 8 en espera por copia. El mismo archivo dos veces con el mismo pedido da una sola transcripción o lectura, y otro archivo con el mismo pedido da 409. La consulta de una lectura en curso es por persona y pedido, sin exigir el mismo idioma ni la misma zona.
5. **Lo que se borra** (I2, I19, I20; 223). Borrar una conversación del Inicio purga, en la misma operación, las transcripciones y las lecturas que nombraron sus turnos; si otra conversación usó esa lectura, conserva su copia sellada. Lo que ningún turno nombró vence a las 24 horas, como un adjunto pendiente (0048, D14). Un turno cuyo audio o documento venció lo vuelve a subir al reenviarse. La purga busca por índices parciales, recorre las organizaciones con `TenantJobRunner` y nunca las cruza; abrir el Inicio y el claim cuentan solo lo pendiente. La retención de 30 días (0048, D4) no cambia, así que el borrado de una conversación vencida de allá (I3) no aplica.
6. **Las versiones del motor** (I4, I8, I11; 0060). Lo que el motor sella en cada turno (propósito, tipo de archivo, modo, instrucciones, capacidades y versión del perfil) y el proveedor guardado se escriben un despliegue después de la versión que ya los lee. Un turno con algo que la copia no conoce queda pendiente para la que lo conoce, y si nadie lo toma, vence y devuelve el cupo (1). La versión sellada de una capacidad sigue valiendo mientras el catálogo la conozca: una extracción o un turno de WhatsApp en vuelo no fallan porque se subió. Un proveedor guardado que esta versión no conoce deja la conexión «Pausada», con `unsupportedProvider`: con la clave propia frena a esa organización, y con la de la plataforma, a todas. Guardar sin tocar la clave la descarta, y nunca va a otro proveedor. Una conversación ilegible se ve «no disponible», con un título genérico, y se puede borrar; una pestaña abierta descarta lo que no conoce.
7. **Cada falla del proveedor con su texto** (I5 a I7, B3 y B4). Se distinguen por el estado HTTP, sin leer el cuerpo:
   - 401 y 403, `Assistant.Provider.CredentialRejected`, con «Reemplazar clave»;
   - 402 y 429, `Assistant.Provider.Limited`: la cuenta del proveedor llegó a su cupo;
   - 400 y 404, `Assistant.Provider.ModelRejected`: el modelo de esa tarea, o el archivo o el pedido;
   - otro 4xx, `Assistant.Provider.Rejected`, y un 5xx, `Assistant.Provider.Uncertain`, porque la generación pudo empezar;
   - sin conexión, nombre sin resolver, TLS o 10 s sin respuesta, `Assistant.Provider.Unavailable`: no se mandó nada y no gasta.

   Una capacidad cuya base falla no culpa al proveedor. Una clave guardada que no se puede descifrar dice «No pudimos leer la clave guardada: reemplazala.» y no quema cupo, porque la disponibilidad prueba el descifrado sin llamar al proveedor; el asistente, el audio, los documentos y armar quedan no disponibles, también por WhatsApp. **Quién actúa depende de quién paga:** con la clave de la plataforma, «Reemplazar clave» y los demás avisos son del operador (`platform.assistant.configure`), y la organización ve «El asistente no está disponible por ahora.»; con la clave propia, son del Dueño (`assistant.configure`). Es el mismo reparto que los correos del tope (0048, D23). Una falla pasajera de la base no cancela la consulta, y una instrucción que falta es un bug: lanza.
8. **El apagado deja terminar el paso en curso** (I12; 223). La copia que se apaga deja de tomar turnos, y el que está en un paso con el proveedor sigue hasta el plazo de vaciado: el apagado del host menos el margen de cierre, unos 18 s de 25. Lo que no reservó un paso vuelve a pendiente, sin intento ni falla, y lo toma otra copia. Al vencer el plazo se corta con `Assistant.Turn.Interrupted`: «La consulta se cortó porque el servicio se reinició antes de terminarla.», con el aviso de revisar el consumo solo si pudo llegar al proveedor. Nunca dice «cancelada», salvo que la haya cancelado la persona. La caída sigue como en la 0048: lease de 45 s y `Failed` sin repetir.
9. **La fecha, la historia y los hechos** (I15, B1 y B5). En el Inicio, la hora del pedido y la zona del perfil (sin ella, la de la organización) van al final del mensaje, como en el canal (0054 §1), sin cambiar las instrucciones. La última propuesta nunca queda afuera de la historia: si sola no entra, el turno falla con `Assistant.Turn.ProposalTooLarge`, «Empezá una conversación nueva y pedila con los cambios.». El Inicio y los canales arman los hechos del negocio con la misma regla: solo lo confirmado de la información del negocio, nunca una pregunta sin respuesta ni un texto sin revisar.
10. **Lo de una persona no viaja en el pedido de otra** (216 y 219). Ningún pedido a la IA lleva respuestas, correcciones, documentos ni mensajes de otras personas, ni como ejemplo ni como contexto. Lo que la IA anota con lo que escriben los clientes llega a otros chats solo revisado, y solo su nombre.
11. **El anillo de claves y la traza** (I17 e I10; 223). El anillo de Data Protection es uno de la instalación (`platform.DataProtectionKeys`), y la clave de cada organización lo usa con su propósito propio. Cada clave del anillo tiene en la base un valor de control, un HMAC que no la revela, en `platform.AiKeyRingControls`: la primera copia lo escribe y las demás lo recalculan. Una copia que no coincide no queda lista: no recibe tráfico ni toma turnos, y no acepta nada por WhatsApp ni por Formularios. Nunca se borra un control para que pase otro anillo. El turno guarda el contexto de traza de quien lo pidió, el worker abre una actividad por turno, y un turno fallido se marca como error.
12. **El tope de turnos pendientes es de la copia:** 4, lo que alcanzan a empezar cuatro carriles antes de que venza un turno. Lo calibra el piloto, y si una organización frena a las otras, se reparte como la cola de las subidas (4).

## Consecuencias

- El Inicio ya programado suma 1, 2 y 4 a 12 en la segunda parte de la base; la E23 y la E25 los aplican al canal, la transcripción, la lectura y armar.
- Códigos con su texto en `Errors.resx` y `.en.resx`: los de 7, `Interrupted` y `ProposalTooLarge`. La configuración del asistente suma `unsupportedProvider` (aditivo), y las subidas dan 429 con `retryAfter`.
- Migraciones aditivas: la traza del turno, los índices parciales y `platform.AiKeyRingControls`.
- «Configuración del asistente» de la organización y de Plataforma muestran cada falla, la clave ilegible y el proveedor desconocido según quién financia.
- Nada de allá pasó su prueba integral: un detalle puede cambiar con el traspaso 16.

## Alternativas descartadas

- **Nunca devolver el cupo:** una caída del proveedor le quita el día a cada persona.
- **El día en la zona de cada organización:** con la clave de la plataforma, el cupo es de la persona en todas sus organizaciones, que tienen zonas distintas.
- **Un anillo de claves por organización:** más claves que custodiar, sin un caso que lo pida.
- **Cortar todo al apagar:** cada despliegue deja turnos fallidos y pagados.
- **Un tope propio de tokens:** acá ya hay un tope mensual en dólares por organización (0051), con avisos al 80 y al 100 %.

## Verificación

Con la segunda parte de la base, para el Inicio, y con la E23 y la E25, para lo suyo: lo vencido sin intentarse devuelve y lo intentado no; sin cupo no se guarda el archivo; un lugar por persona, y una organización no llena la cola; el mismo audio dos veces; borrar purga los audios y las lecturas; un turno con algo más nuevo queda pendiente; cada estado HTTP con su código; la clave ilegible no gasta; el apagado vuelve a pendiente lo no reservado; `ProposalTooLarge`; una copia con otro anillo no queda lista. Los tests de lo que se manda al proveedor comprueban que no va nada de otra persona.

## Enmiendas

**2026-11-23.** Todo cupo diario de la IA es de la persona en cada organización y corta a la medianoche de la organización, también con la clave de la plataforma y en las lecturas; fuera de una organización, a la de la zona del perfil. Reemplaza el día UTC del punto 3.
