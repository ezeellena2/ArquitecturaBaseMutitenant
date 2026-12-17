# Notificaciones · Revisión transversal de diseño e integraciones

**Estado:** insumo · se retira cuando los controles pendientes estén verificados en las etapas dueñas y los contratos definitivos queden en las fichas. Corte del 17/12/2026. [Programa](2026-12-15-notificaciones.md) · [Contratos](2026-12-15-notificaciones-contratos.md) · [Aceptación](2026-12-15-notificaciones-verificacion.md) · [Diseño](2026-12-15-notificaciones-diseno.md).

## Qué se cierra

**61 de 61 pantallas modernizadas aprobadas.** El [índice por tarea, actor y ruta](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/9d73224b5e68d1e47ff35614c670f85aae7cb7f2/docs/design/estudio/notificaciones.md) relaciona cada pareja vigente con NT, el plan y sus casos. Los ejemplos son independientes. El mismo código de solicitud, nombre de campaña o identificador de ejecución en dos escenas no prueba que coincidan audiencia, canal, revisión, hora ni acceso. Para el ensayo integral generar una correlación nueva por escenario y conservarla de punta a punta.

| Decisión | Pantallas | Pasos por dispositivo | Control que debe sobrevivir al desarrollo |
| --- | --- | ---: | --- |
| [V3B](2026-12-17-notificaciones-n1-n3-diseno.md) | 01–14 | 320 | En 06, paso 118, pausar frena lo cancelable. Reanudar solo evalúa solicitudes nuevas. |
| [V3C](2026-12-17-notificaciones-n4-n6-diseno.md) | 15–35 | 475 | El ensayo no despacha. El retiro posterior a la aprobación excluye al contacto incluso con lotes preparados. |
| [V3D](2026-12-17-notificaciones-n7-n9-diseno.md) | 36–47 | 282 | En 41, paso 122, la hora repetida del 07/11/2027 genera solo las 05:30 UTC. En 44 el silencio se acota al recurso y canal elegidos. |
| [V3E](2026-12-17-notificaciones-n10-n12-diseno.md) | 48–61 | 341 | Una duda detiene alternativas. Descartar la banda conserva el acuse pendiente. Reabrir exige evidencia del tramo vigente. |

Hay 122 tableros vigentes y 488 vistas principales entre Genérico, Nexobyte, Tower Travel y Del Sud. Los 1418 estados por dispositivo incluyen los 61 iniciales. Los recorridos **01–61** y **Integraciones** son selecciones de esos mismos estados. El panel NT conserva sus 24 recorridos y 244 pasos. En AV-00A validar ambos inventarios por separado. Eliminar una referencia moderna, su pareja móvil o una situación esperada debe fallar aunque siga existiendo NT. La galería futura compara con la presentación aprobada.

**Alcance del contraste.** Las 13 specs suman [242 combinaciones únicas de método y ruta](2026-12-15-notificaciones-contratos.md#inventario-para-k1), también normalizando nombres de parámetros. Coinciden las siete clases por etapa. Los 92 GET requieren proyección explícita para cada herramienta. De las demás operaciones hay 5 propuestas personales A, 25 W, 79 H, 7 L, 28 P y 6 T. Las variantes siguientes se incluyen en los 27 casos AV y diez circuitos integrales existentes. Falta demostrar el registro efectivo de rutas, permisos, exclusiones y herramientas en la aplicación.

## Hallazgos y tratamiento

| Prioridad y dueño | Diferencia comprobada | Resolución documental y prueba pendiente |
| --- | --- | --- |
| Antes del control de N0 · AV-00A/B | El inventario de base encuentra NT aunque falte una modernización. El prefijo N1 también puede confundir N10–N12. | Resolver claves exactas y verificar la pareja vigente, tarea, paso inicial y alternativo por separado. Retirar solo M-V3E-Recuperacion en la muestra debe señalar N12 F4. Cerrar E1 sin cerrar N1. |
| Antes de B6/F6 de N8 · AV-08B | 44 permite un canal. Las cuatro operaciones y las dos filas de datos solo identificaban objeto y elección. | [Contrato de seguimiento](formularios/n8-secuencias.md#seguimiento-por-canal). Releer, restablecer y competir desde dos pestañas. Mantener S-083, la campana, los obligatorios y el período ajeno intactos. |
| N2 y N8 · AV-02A/08B | La lista de propuestas enviaba también las personales al módulo extraíble. | Separar registro, adaptador y guardado de Notifications. Probar retiro físico de Automations con Asistente instalado. Las operaciones personales quedan fuera de MCP por catálogo y por llamada directa. |
| N9 y N10 · AV-09A/B y 10B | Una herramienta disponible al usuario en conversación no acredita uso autónomo ni representa un mandato. El diseño de IA distingue tres superficies. | Probar entradas y salidas por separado, con el constructor desconectado. Retirar una asignación con caché caliente. Bloquear invocación y lectura privada repetida. |
| N9 y E10 · integral 8 | [RedisExclusiveSlots](../../src/ArquitecturaBaseMultitenant.Infrastructure/Caching/RedisExclusiveSlots.cs) puede delegar en exclusión local al fallar Redis. Esa exclusión no cubre otras réplicas. | La garantía del último cupo corresponde a la autoridad durable. Probar corte parcial, pérdida total y cambio de primario donde exista. No se comprobó duplicación en producción. |
| E10 y N12 · AV-12A | [La recuperación actual](../../scripts/despliegue/recuperar-colas.sql) limita familias, versión, estado y contrato. Un broker vacío puede ocultar trabajo publicado. | Exigir estrategia por contrato antes de admitir su familia. Pérdida entre confirmación y acuse, evidencia tardía y doble operador. Ver matriz de recuperación. |
| N11 y N12 · AV-11A/B y 12B | El ejemplo de orden, un resultado suprimido o un botón deshabilitado cubren una parte del comportamiento. | Probar todas las posiciones permitidas, acceso por URL, API, reporte y descarga. Denegar por servidor aunque se conserve una referencia anterior. |

## Siete recorridos de integración

Usá los mismos números en [escritorio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/9d73224b5e68d1e47ff35614c670f85aae7cb7f2/docs/design/recorridos/avisos-cruces-escritorio.json) y [celular](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/9d73224b5e68d1e47ff35614c670f85aae7cb7f2/docs/design/recorridos/avisos-cruces-telefono.json). En cada cambio de actor iniciar otra sesión. Las posiciones de esta sección son pasos del recorrido de 71, no números de pantalla.

### 1. Acceso, tarea y seguimiento · pasos 1–8

- **Identidad, permisos, Inicio y campana.** Abrir como Lucía en Delta, cambiar a Bosque y luego a Personal con un enlace, una respuesta en vuelo y SSE abierto. Descartar caché, título, conteo, detalle, destino y mensaje del acceso anterior. El enlace opaco vuelve a autorizar. Recurso ajeno u oculto da 404. La cuenta personal nunca hereda el permiso laboral. Quitar pertenencia y volver a ingresar genera otro período.
- **Novedad y tarea.** Probar el elemento 51 frente al límite de la campana vigente. Separar historial de atención, lectura de resolución, guardado de retención y silencio de autorización. Repetir tras pérdida de señal. La proyección durable permite releer por cursor sin recorrer toda la base.
- **Soporte y Jira.** [D4/D5](formularios/soporte-parte-contratos-y-pruebas.md) agrupan por caso, episodio, sujeto, período y canal. Una nota interna, una edición y una retirada no producen un WhatsApp nuevo. Reabrir genera otro episodio. Tras perder acceso no mostrar tema ni enlace. El resumen de N1 y la preferencia de N11 se aplican sobre hechos permitidos.

### 2. Agenda y áreas de origen · pasos 9–19

- **Recordatorios.** Mantener el alta propia con Automations retirado, probar cancelación y objeto inaccesible. La propuesta vuelve al diálogo del acceso. El reloj del servidor y el calendario sellado determinan la ocurrencia. Cambiar la zona de visualización no genera una segunda cita.
- **Formularios, catálogos, documentos y carpetas.** El origen conserva cálculo, revisión, permiso por empresa, publicación y ACL de respuesta, fila, carpeta y archivo. Ensayar aprobación pendiente, respuesta aprobada y vencimiento. Un cambio revertido no publica. Un documento privado se vuelve a resolver al abrir. Si Forms ya despacha una acción, definir un solo dueño antes de activar la regla equivalente. Una modificación de catálogo no dispara todo el histórico.
- **Secuencia y escalamiento.** Probar dos empresas con el mismo ID local, asignación retirada, fin de semana, excepción, hora inexistente, hora repetida y cambio de revisión. Simulación y ejecución usan el mismo cálculo. Hangfire despierta la ocurrencia. Volver a verificar condición de salida al vencer. La falta de evidencia de lectura no demuestra que no se leyó. Distinguir detener el episodio de pausar la definición.

### 3. Plataforma hacia organizaciones · pasos 20–29

- **Política.** Comparar aprobación por envío y por regla previamente autorizada. Plataforma fija el mínimo por riesgo. Organización puede exigir más. Un cambio de público, revisión de plantilla, origen, costo autorizado o política que invalide la cobertura exige volver a evaluar. Ampliar la audiencia requiere decisión humana. Probar también autor que intenta aprobar su propio trabajo cuando se exige otra persona.
- **Responsables.** Enviar a Delta y Bosque por tema con responsables distintos, canal institucional verificado y una organización sin cobertura. Mostrar el faltante sin sustituirlo por todos los administradores. Quitar el permiso después del reparto. El primer acuse institucional válido cierra su obligación una vez. Un recibo del proveedor no lo sustituye.
- **Operación.** El operador usa permisos individuales de Plataforma. Separar cobertura central, proyección local y acuse. Una intervención excepcional en una organización exige autorización y evento de seguridad antes del cambio de ámbito y fuera de transacción. El comunicado masivo no abre sesiones de operadores dentro de clientes.

### 4. Organización hacia clientes · pasos 30–42

- **Público.** Preparar la misma persona como cuenta vinculada y contacto verificado, un homónimo y un contacto de otra organización. No unir por parecido. Resolver por vínculo probado y deduplicar el destino permitido por efecto. Apartar las coincidencias ambiguas. Validar finalidad, emisor, prueba de autorización, vigencia, idioma y límite al fijar la revisión y al salir.
- **Plantillas y ensayo.** Probar una variable ausente, revisión retirada, cultura inglesa, zona del receptor, importe y moneda. El ensayo emplea datos y destinos de prueba. No consume el envío real. Si se modifica la plantilla aprobada nace otra revisión. Separar dominio de Delta del remitente institucional de Plataforma.
- **Baja.** Retirar una finalidad entre aprobación y envío, suspender el módulo y repetir la importación. La supresión sigue vigente, tampoco se recupera al recontratar. Probar Mi cuenta y enlace externo opaco, vencido, repetido y visitado por un lector automático. La visita sola no da de baja. La respuesta no revela si existe la cuenta.

### 5. Canales, dispositivos y conversación · pasos 43–52

| Destino | Qué se debe validar antes de salir | Evidencia o fallo decisivo |
| --- | --- | --- |
| Campana, Inicio y SSE | Dueño, período, visibilidad actual, recurso y tema. Diferenciar tarea de copia informativa. | Persistir antes de señalar. Perder la señal no pierde el historial. Limitar relecturas al volver. |
| Correo individual, resumen y campaña | Dominio y remitente verificados, autorización, cultura, vencimiento y ventana. Aislar Identidad del volumen comercial. | Rebote, rechazo, supresión y aceptación tardía pertenecen al intento correcto. Abrir un correo no prueba un acuse. |
| WhatsApp, difusión y atención | Organización, cuenta, número, destinatario, categoría, idioma, plantilla vigente y ventana aplicable. Separar conversación humana, Flow, bot y automatización. | Un solo dueño emite. La revisión KAN-825 de un aviso de MS no habilita difusión. Retiro de Automations no rompe atención básica. Recibos repetidos o fuera de orden no duplican costo. |
| Mensajería y chat | El hilo conserva miembros, permisos y destinatarios. Un conector de chat requiere espacio y destino verificados. | No copiar conversaciones privadas a otro canal. Una respuesta entrante no equivale al acuse de una obligación distinta. |
| Push web y móvil | Certificar por adaptador y entorno. Asociar al acceso y dispositivo vigentes. Minimizar la vista de bloqueo. | Probar permiso denegado, token rotado, cierre sin red, segunda cuenta y señal anterior. No mostrar el contenido al cambiar de titular. |
| SMS | Verificar número, política, país, contenido permitido, segmentos y costo autorizado antes de probar o enviar. | Un rechazo previo a aceptación permite evaluar el candidato autorizado siguiente. Un corte tras solicitar el envío exige conciliación. |
| Aviso dentro de la app | Acceso y vigencia de la ocurrencia. Distinguir descartable de obligatorio. | Con el formulario editado descartar, abrir en bandeja y acusar desde otra pestaña. Conservar texto y foco. Un solo acuse. |
| Webhook saliente | Solo destino registrado, contenido permitido, firma y versión. Verificar retiro antes de reintentar. | Distinguir rechazo definitivo, duplicado y respuesta perdida. El comprobante entrante usa otro perfil y no selecciona organización por el cuerpo. |

**Prueba con varios destinos.** Crear una obligación para Lucía con campana y correo independientes y otra para un contacto con SMS alternativo autorizado. La campana queda entregada aunque falle el correo. Un rechazo cierto antes de aceptar puede usar el proveedor siguiente y luego otro canal si la revisión lo permite. Reautorizar y reservar por candidato. Ante aceptación, resultado incierto, baja, freno o falta de autorización, parar la cadena afectada. Nunca repetir el éxito anterior. Una escalada por falta de acuse requiere otra condición, plazo y destinatario autorizado. En 56 probar primero, último y orden intermedio con teclado y tacto, canal retirado entre lectura y guardado, dos editores y recarga por emisor y finalidad.

### 6. Asistente, MCP, bases y receptores · pasos 53–61

| Superficie | Autoridad y operación | Caso negativo exigido |
| --- | --- | --- |
| Asistente del portal y WhatsApp vinculado | El acceso vigente controla consulta y propuesta. La edición vuelve al formulario con versión y permisos actuales. El enlace se reautoriza en destino. | Cambiar empresa al volver, retirar vínculo, modificar los campos sugeridos o pedir datos de otra persona. Sin guardado desde lectura ni contenido sensible en el enlace. |
| MCP del sistema, N9 | Herramienta declarada, credencial, permiso, alcance, revisión y mandato cuando corresponde. Solo borradores W y ejecución prevista. Operaciones del mandato limitadas a lectura o lectura más ejecución. | Con lectura sola ocultar y denegar ejecución directa. Repetir tras revocar sin recuperar resultado privado. Rechazar público o contenido extra. La credencial no administra su mandato. |
| MCP externo, N10 | Conexión saliente habilitada, herramienta de lectura certificada para automatización, empresa, identidad técnica y versión explícitas. | Conexión de Plataforma no heredable. Una respuesta que pide llamar otra herramienta es dato inerte. Revocar antes de la página siguiente y mantener posición. |
| Constructor MCP | [Propuesta independiente de IA](formularios/ia-empresas-parte-mcp.md). Verificar partición, revisión publicada y autorizaciones de salida si se incorpora. | Publicar una herramienta no la habilita en un agente, regla o canal. No asumir disponibilidad del constructor ni ampliar la delegación de N9. |
| Base externa y túneles | KAN-477 condiciona SQL. Usar consulta aprobada, campos acotados, clave estable, orden total y alcance demostrado por empresa. Diferenciar KAN-476 y restricciones de KAN-784. | Probar ambas conexiones, línea base sin históricos, página truncada, registro repetido, cambio de esquema, permiso retirado y dos réplicas. El cursor y los hechos avanzan juntos una vez. Una ausencia parcial no demuestra una baja. |
| Entrada autenticada | Emisor registrado, perfil, referencia, firma, vigencia e identidad del hecho. Mapear solo campos publicados y separar el ensayo. | Rotación, firma inválida, replay y mismo identificador con otro contenido. El ensayo no ocupa el identificador real. La entrada no amplía público ni dispara por sí sola una acción administrativa. |

**Cupo y revocación.** Con A y B autorizadas, calentar caché en A. Desconectar solo su Redis. Desde B retirar permiso y luego repetir con mandato revocado. En A intentar descubrir, leer, invocar y repetir una respuesta previa. Cero datos privados y efectos nuevos. En un ensayo independiente, con mandato vigente, disputar una unidad desde ambas réplicas con hechos distintos. Un único ganador por reserva transaccional condicionada en la autoridad del mandato. Verificar efecto y costo únicos también con dos claves de solicitud para el mismo hecho. Sin autoridad disponible, no admitir. Repetir tras cambio de primario cuando corresponda y distinguir la topología ensayada de la proyectada.

### 7. Resultados y recuperación · pasos 62–71

- **Resultados, Asistente y reportes.** Mismo alcance en consulta base, totales, filtros, páginas, exportación, herramienta y detalle. Con grupo pequeño probar resta entre dos cortes, filtro cruzado y descarga directa. Evitar reconstrucción por diferencias. Distinguir dato parcial de cero, moneda y zona, corte y evidencia posterior. La revocación del origen elimina el acceso aunque persista evidencia técnica.
- **Archivos.** Importación, ensayo, adjunto y descarga usan vínculos al registro de StoredFiles. Quitar el permiso después de generar y antes de descargar. Verificar titular del pedido, expiración y retiro. Limpiar el temporal al vencer sin borrar el archivo de otra área. Evitar rutas, secretos y destinatarios completos en registros operativos.
- **Operación.** Separar vista de Plataforma y diagnóstico de la organización. Controlar permiso, prueba vigente, motivo, revisión, alcance y generación. Dos operadores intentan reabrir el mismo tramo. Una repetición idéntica devuelve su resultado. Una orden atrasada exige releer. Un freno todavía vigente, obligaciones dudosas sin tratar o saturación impiden ampliar el tramo.

## Transporte y recuperación por familia

Las consultas, preferencias y comandos de control se confirman en el servicio dueño. El hecho y el trabajo pendiente se registran en la misma transacción local. RabbitMQ transporta trabajo durable según la ruta activa de E10. Se reautoriza al consumir. El calendario conserva el vencimiento. SSE avisa de cambios tras la confirmación. Ninguna de esas señales sustituye el resultado del proveedor. Ver [entrega](../features/notificaciones-entrega.md) y [ADR 0083](../decisions/0083-transporte-rabbitmq.md).

| Familia actual | Alcance de recuperar-colas.sql con trabajo en envío y concesión vencida | Control antes de reabrir |
| --- | --- | --- |
| outbox | `messaging.drain-outbox` | Conciliar cada entrega. Reponer el drenaje no autoriza una segunda llamada al proveedor. |
| whatsappinbound | `whatsapp.drain-inbound` | Conservar identidad del mensaje y único dueño de la respuesta. |
| forms | `forms.execute-action` | Comprobar la acción sellada y el efecto que ya ejecutó Forms. |
| whatsapp | `whatsapp.download-chat-media`, `whatsapp.copy-form-action-notices`, `whatsapp.trigger-broadcast` | La difusión exige esta cola y organización identificada. Contrastar archivo, acción y difusión con el dueño. |
| whatsappassistant y whatsapptranscription | `whatsapp.run-assistant-turns`, `whatsapp.transcribe-chat-audios` | Confirmar turno, audio y costo antes de continuar. |
| formpublications, work y assistant | Figuran en la lista de familias. La lista de contratos en envío es independiente y cerrada. | No inferir elegibilidad por pertenecer a la cola. Exigir coincidencia exacta con el registro del despachador. |
| files y trabajos de N todavía sin registro | `files.delete-stored-files` está excluido. Ningún contrato nuevo tiene cobertura automática. | Restaurar por el dueño mediante procedimiento específico probado o mantener el freno. Nunca sustituir un contrato por otro ya admitido. |

**Cruce con los seis registros de mensajes del back en este corte.** Hay 28 declaraciones. Ocho identidades figuran en la condición especial de envío vencido. Las otras veinte se distribuyen así. La ausencia en esa condición no excluye el caso listo si cumple el resto de requisitos.

| Familia | Contratos sin esa vía para envío vencido | Decisión operativa |
| --- | --- | --- |
| work | `identity.notify-account-recovery`, `whatsapp.resend-lost-flow-reply`, `whatsapp.check-waiting-notices` | Revalidar vigencia de la recuperación, respuesta de Flow o vencimiento con el dueño. |
| assistant | `assistant.execute-turn`, `assistant.transcribe-audio` | Conciliar turno, consumo y artefacto antes de repetir procesamiento. |
| forms y formpublications | `forms.resume-activation`, `forms.reconcile-action`, `forms.notify-stalled-action`, `forms.read-document`, `forms.auto-load-document`, `forms.extract-document`, `forms.prepare-published-document-rereads`, `forms.execute-publication` | Conservar revisión y posición. Recuperar por acción o documento con su dueño, sin repetir publicación ni disparar avisos históricos. |
| whatsapp | `whatsapp.sync-templates`, `whatsapp.check-flow-deprecation`, `whatsapp.copy-form-action-notice` | Consultar estado remoto y vínculo local. La copia singular es distinta del turno plural. |
| whatsappassistant | `whatsapp.run-assistant-turn`, `whatsapp.transcribe-chat-audio`, `whatsapp.prepare-form-document` | Reconciliar por turno, audio o documento. El permiso para el drenaje plural no autoriza el singular. |
| files | `files.delete-stored-files` | Excluido incluso listo. Verificar vínculos y política de borrado mediante el procedimiento de archivos. |

La tabla agrupa por uso. La consulta filtra familia y contrato, sin validar por sí sola toda asociación entre ambos. Exige manifiesto y versiones coincidentes, origen, linaje y generación vigentes, ruta fuera de Rabbit, evento publicado de generación anterior, identidad de efecto igual al evento, revisión y versión 1, sin archivos declarados, cuarentena, otra revisión ni incertidumbre registrada. Distinguir efecto ausente o listo de un envío con concesión vencida. Para cada futuro contrato de evaluación, expansión, entrega, comprobante o conciliación documentar identidad, dueño, compatibilidad, evidencia y mecanismo antes de activarlo.

1. Confirmar publicación y vaciar el broker antes del acuse del consumidor en un entorno de prueba aislado. Comparar manifiesto y obligación durable por destino. Incluir pendiente sin consumo, efecto completado, intento incierto y baja posterior a la copia.
2. Frenar el tramo, comprobar barreras y generación, reconstruir solo lo elegible y conciliar lo incierto. Una fila obsoleta invalida el lote. Probar duplicado, consumidor anterior y cambio de destino durante recuperación. Una lectura del proveedor no es autorización para reenviar.
3. Reabrir por tramos con evidencia de posición, retiros, reservas y capacidad de Identidad. Volver a perder una señal y recuperar por identidad. Medir conexiones, atraso y costos al escalar procesos y réplicas. Tras drenar, sin bucles SQL de búsqueda de pendientes. Distinguir el calendario, mantenimiento y acciones explícitas de recuperación.

## Condiciones para empezar y extender

- **E10 y Módulos y suscripciones preceden a N0.** [K0 de MS](2026-12-16-modulos-k0.md) sigue abierto. Acreditar H01, traslado, barreras, versiones, transporte y catálogo comercial por operación. En MS probar alta, suspensión, vencimiento, baja y recontratación con campaña en curso. Un evento comercial tiene un único emisor durante el traspaso. El pago lo confirma el circuito de MS. Un aviso o el regreso del checkout de Mercado Pago no activa la suscripción. Mantener KAN-789 en prueba y facturación como requisito del cobro real.
- **N0 deja contratos sin emisión.** Exigir AV-00A–D, detección de ausencias, clasificación de capacidades y un dueño por origen. El núcleo conserva preferencias, baja, recordatorio y seguimiento vigentes al retirar un módulo. Lo retenido vuelve pausado. Sin ejecuciones históricas. Los conectores se habilitan por separado al demostrar su certificación.
- **Cada área nueva** completa la [ficha de integración](../features/notificaciones-integracion.md) con autoridad, clave, revisión, acceso, política, datos mínimos, destino de persistencia, retiro y conciliación. Probar ausencia del módulo, lector anterior, fuente parcial, baja posterior al respaldo y duplicado sin cambiar el evaluador general.
- **Aplicación pendiente.** Probar en escritorio, celular, 320 px y quiebre de 768, ambas culturas, lector de pantalla, foco, teclado, contraste y áreas táctiles. La revisión actual no acredita accesibilidad real, proveedores, capacidad, aislamiento, restauraciones ni funcionamiento de las integraciones.
