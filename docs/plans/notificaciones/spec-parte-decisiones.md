# Notificaciones · Decisiones

**Estado:** pendiente · parte de la [spec](spec.md). Junta lo que estaba en el plan maestro, la trazabilidad, las reglas y las revisiones. Una decisión se escribe acá una sola vez.

## Lo que decidió Ezequiel

### 26 de diciembre

- Este desarrollo no espera la etapa 10 ni a Módulos completo.
- Funciona desde la pantalla, el Asistente, WhatsApp y MCP.
- Lo simple se confirma con un botón en el chat. Lo que quita, borra, da permisos o mueve plata abre la pantalla. La IA nunca guarda sola.

Y contestó «sí a las tres, como lo recomendás»:

- **La pantalla de Avisos queda como en `NT1-Avisos`:** la lista de diciembre, con el menú de hoy, el selector de dos vistas, las fechas completas y solo lo que existe en la primera entrega.
- **Quien aprueba o ve las respuestas puede pedir «avisame si se demora» para sí,** desde Mis recordatorios o por el chat (`NT2-Demora`), y nadie más lo ve. Quien solo carga, no: le llega la decisión. Avisarle a un equipo sigue siendo de quien administra. Se adelanta de N8 a N2.
- **El historial se guarda 90 días.** Plataforma lo puede cambiar, de 30 a 365.

Y después:

- **«Reanudar» va en el ⋮** de la fila, como el resto de las acciones de la app, y no a la vista como lo dibuja `NT2-Demora`.

### 20 de diciembre: siete ampliaciones

| | Qué | Dónde |
|---|---|---|
| **D1** | Plataforma arma sus propias alertas de guardia: las prueba, las publica y las pausa. Si hay que avisar a clientes, nace un borrador aparte. No salen a clientes solas | N12 · [guardia e incidencias](etapas/n12-operacion/spec-parte-guardia-e-incidencias.md) |
| **D2** | Una regla puede solo avisar o abrir una incidencia compartida, que alguien toma y se cierra en su origen. Leer no es tomar. Dos que la toman a la vez: queda uno | N12 · ídem |
| **D3** | Un armador de reglas sin código: campos autorizados, cambios, cantidades, tiempo, ausencia y calendario. Si falta información, no sabe y no avisa | N8 · [armador y orígenes](etapas/n08-secuencias/spec-parte-armador-y-origenes.md) |
| **D4** | La regla es de la organización, no de quien la hizo | [abajo](#d4--de-quién-es-la-regla) |
| **D5** | Cuando coinciden varias reglas sobre lo mismo, va un solo aviso con todos los motivos | [abajo](#d5--cuando-coinciden-reglas) |
| **D6** | Avisar una sola vez al equipo, sin armar una regla | N4 · [abajo](#d6--avisar-una-sola-vez) |
| **D7** | Al cambiar una regla se elige si vale solo para lo nuevo. Acortar un plazo no adelanta lo que ya esperaba | [abajo](#d7--qué-pasa-con-lo-que-ya-esperaba) |

Además: desde el Asistente, WhatsApp interno o un MCP personal se puede crear el borrador, apagado. Aprobar y mandar siguen su trámite. Las siete pantallas nuevas y los ajustes quedaron aprobados ese día, y las listas compactas, el 19.

### 16 y 17 de diciembre

| Tema | Qué |
|---|---|
| Qué es gratis | la campana, las novedades, las preferencias y los recordatorios propios. Lo demás es Automatizaciones y campañas |
| Quién administra | la organización. Delegar en una empresa llega en N8, y solo donde el dato es de esa empresa |
| Recordatorios | propios, por la campana, sin texto libre ni correo a cualquiera |
| WhatsApp | el de cada organización, con sus plantillas. El de Plataforma queda para ingreso, avisos de servicio y Soporte |
| Clientes | con cuenta o sin ella, y siempre con su permiso para esa organización, ese motivo y ese canal. La baja sobrevive a una importación |
| Aprobar | confirma uno mismo o aprueba otro, según el riesgo. Plataforma fija el mínimo y la organización puede exigir más. Agrandar el público pide aprobar de nuevo |
| Sistemas externos | consultan, dejan borradores y disparan reglas aprobadas. Nunca aprueban, agrandan el público ni tocan consentimientos |
| Volver a una organización (D5-A de Soporte) | empieza un período nuevo. Suspender y reactivar no lo cambia |

| ID | Qué | Etapa |
|---|---|---|
| NOT-048 | El módulo se llama Automatizaciones y campañas, clave `automations`, y se puede sacar sin romper lo básico | N2 |
| NOT-049 | Confirmar es explícito sobre esa versión. Con riesgo alto hace falta prueba reciente u otra persona. Otra sesión del mismo autor no es otra persona | N4 y N9 |
| NOT-050 | Lo del sistema, en es y en. Lo de la organización, en el idioma que elija, sin traducir solo | N4 |
| NOT-051 | Formularios manda lo suyo al instante y WhatsApp conserva su envío. El módulo agrega tiempos y campañas | N7 |
| NOT-052 | Suspendida, solo sale lo esencial. Tampoco hay excepción para el operador | N5 |
| NOT-053 | Códigos e invitaciones, correo de servicio y campañas van por separado, con su remitente y su cupo | N3, N5, N6 y N11 |
| NOT-054 | Al volver a contratar vuelve lo guardado, en pausa. Se autoriza de nuevo y no sale nada atrasado | N2, N6, N10 y N12 |

## Lo que propongo

Técnico, salvo donde dice. Se cambia con una línea.

| Propuesta | Por qué |
|---|---|
| N0 pasa a ser el período de membresía, solo | es lo único de N0 que faltaba de verdad. Los controles ya reconocen estas etapas, la clasificación por canal la hace la base común de IA, y los puertos nacen con quien los usa |
| El período es una columna y no una tabla | hay uno vigente por miembro. La fila ya lo garantiza |
| El historial empieza por Empresa | en Personal y en Plataforma nadie produce una novedad hoy |
| Quien se va pierde también sus conversaciones del Asistente en esa organización, guardadas incluidas. Va en N0 | si no, al volver las encuentra con todo lo de antes, y «empieza de cero» no sería cierto |
| A quien volvió se le avisa si recién ahora le deciden una solicitud de antes | pasó ahora, y en Formularios la sigue viendo |
| Un turno por organización y no un mensaje por recordatorio, nunca a más de un día | si la cola se pierde, lo pendiente está en la tabla y se repone al arrancar. Uno por dueño, como ya hacen Formularios y WhatsApp |
| Todo lo de Automatizaciones pide también el permiso del área | con la hora de un aviso alcanza para saber cuándo entró una solicitud y cuándo se resolvió |
| Entregas muestra cuatro resultados: Salió, Falló, Dudoso y Quedó en la campana | lo aprobado decía «En espera» hasta una hora, y eso cuenta el silencio que puso cada uno |
| Lo propio de cada uno, en tablas aparte de lo de la organización | es la forma más segura de que nunca se cuele en una vista, un reporte o MCP |
| Preferencias y abrir desde afuera pasan de N1 a N3 | hacen falta cuando hay más de un tipo de novedad y correos |
| N9 queda en dejar que un sistema dispare una regla | sus lecturas, borradores y ayuda se reparten: cada etapa sale con sus canales |
| Sin `DeliveryAcceptances` ni contratos de H07 | con una sola base, el envío y la cola se guardan juntos |

## D4 · De quién es la regla

- Se distinguen el dueño, quien la hizo, quien la aprobó y a quién le llega. Una regla es de una persona, de la organización, de una empresa o de Plataforma.
- **Si se va quien la hizo,** la de la organización sigue mientras su aprobación valga y haya a quién avisar. Nadie hereda sus permisos. Si dependía de él, se pausa y se ve por qué.
- **Si el rol queda vacío,** no avisa, no se desvía y se muestra a quien administra. Al completarse no manda lo atrasado.
- Una propuesta personal sin confirmar no la puede confirmar otro.
- Que falte quien administre no apaga los avisos obligatorios de seguridad.

## D5 · Cuando coinciden reglas

1. Cada regla se evalúa y se autoriza por separado.
2. Se juntan solo si son de la misma organización y empresa, el mismo caso, la misma persona y período, y el mismo motivo. Nunca identidad, trabajo y promociones entre sí.
3. Se guarda qué regla aportó cada motivo. Vale la prioridad más alta, sin saltear silencios ni topes. Lo urgente no espera a que coincidan otras.
4. Si una causa se resuelve antes de salir, se saca y queda el resto. Si no queda ninguna, no sale.
5. Leer el aviso no resuelve los demás. El supervisor recibe el suyo solo si sigue pendiente.

## D6 · Avisar una sola vez

Desde Automatizaciones, desde una ficha o desde el chat: a quién (personas, un rol o responsables), qué dice, sobre qué, por dónde, cuándo y si hay que confirmar que se recibió. «Avisales a los responsables de esta solicitud que la revisen antes de mañana y pediles confirmación».

- Crear no manda. Sale una vez, después de la aprobación que corresponda. Quien perdió el acceso antes queda afuera, y quien se suma después no entra solo.
- Se cancela lo que todavía no salió. Se ve qué salió, qué se leyó y quién confirmó, cuando hay prueba.
- Sin direcciones ni teléfonos escritos a mano. Recibirlo no da permiso para ver lo que nombra.
- Se puede convertir en plantilla o en regla: copia el texto, no el público ni la aprobación.
- Para las organizaciones, Plataforma usa N5. Para los clientes, N6.

## D7 · Qué pasa con lo que ya esperaba

- **Solo lo nuevo** viene elegido. Lo abierto sigue con su versión y su fecha.
- **Incluir lo que espera** muestra antes qué se mueve, qué queda igual, qué queda afuera y cuánto cuesta. Si algo cambió entre mirar y confirmar, se calcula de nuevo.
- **Acortar un plazo no adelanta.** Lo que quedaría vencido conserva su fecha hasta que alguien decida sobre ese grupo. Publicar no manda nada.
- No se mueve lo que ya se aceptó ni lo dudoso. No alcanza a las bajas de cuenta.

De 48 a 24 horas, eligiendo incluir lo que espera:

| Caso | Tiene que pasar |
|---|---|
| Abierto hace 30 horas | sigue para dentro de 18. Un solo aviso, si todavía espera |
| Abierto hace 10 horas | pasa a dentro de 14. El de 38 ya no avisa |
| Venció entre mirar y confirmar | se calcula y se confirma de nuevo |
| Se resuelve antes de la fecha conservada | no avisa |
| Ya se aceptó, o no se sabe | no se mueve ni se repite |
| Pantalla vieja, o «solo lo nuevo» | lo abierto no cambia |

## Los 47 puntos de las revisiones

Salieron de la revisión del 16/12. Cada uno se prueba en su etapa.

| ID | Qué hay que cuidar | Etapa |
|---|---|---|
| NOT-001 | El módulo tiene su propio nombre técnico: `Notifications` es el núcleo | N2 |
| NOT-002 | La prueba reciente de identidad hoy es solo de operadores. Sin una para Empresa, el riesgo alto pide otra persona | N4, N6, N9 |
| NOT-003 | Volver abre otro período | N0 |
| NOT-004 | Toda escritura tiene su canal o su motivo, y las excepciones viejas solo bajan | todas |
| NOT-005 | La IA no recibe claves, actores ni listas anidadas. Lo complejo se abre en el editor | N2, N4, N6 a N11 |
| NOT-006 | Lo pago y lo básico van en carpetas y rutas distintas. La baja y el acuse andan sin módulo | todas |
| NOT-007 | Cada tabla declara dueño, base, RLS y limpieza | todas |
| NOT-008 | Si se corta después de aceptar, se recupera el mismo comprobante. Con dos bases, por H07 | N3 |
| NOT-009 | Se miden las conexiones con dos versiones a la vez | N3, N5, N12 |
| NOT-010 | El turno es de la organización o del espacio personal, y no lleva el dueño en el mensaje | N2 |
| NOT-011 | El permiso de un cliente tiene un solo dueño por emisor, motivo y canal. La baja gana siempre | N6, N7 |
| NOT-012 | Los códigos de ingreso salen aunque haya una campaña enorme | N3, N5, N6 |
| NOT-013 a 015 | Los controles leen las trece etapas y sus tableros, y cada tarea tiene prueba y dueño | hecho |
| NOT-016 | Editar devuelve la versión nueva. Lo que tarda es otra operación | N3, N4, N5, N8 |
| NOT-017 | Lo propio no pide un permiso de organización: también es de quien solo tiene roles en una empresa | N1 |
| NOT-018 | Cada tabla dice quién la limpia y cuándo, sin borrar lo que sigue abierto | N1, N2, N6, N12 |
| NOT-019 | Los avisos en vivo revalidan el acceso y se mide cuántas consultas hacen | N1, N3, N12 |
| NOT-020 | Una consulta nunca escribe. Disparar una regla pide un permiso con vencimiento | N9 |
| NOT-021 | Cada sistema externo se habilita después de probar lo suyo | N10 |
| NOT-022 | Un hecho, un solo aviso, aunque lo miren Formularios y una regla | N2, N7 |
| NOT-023 | Abrir el enlace de baja no da de baja. El botón y el de un clic, sí, y se pueden repetir | N6 |
| NOT-024 | La hora pico no atrasa una cita exacta. Lo atrasado se junta | N2, N3, N8, N10 |
| NOT-025 | Al restaurar se aísla la copia vieja y se reponen las bajas antes de abrir | N10, N12 |
| NOT-026 | Un teléfono compartido no muestra lo de la sesión anterior | N11 |
| NOT-027 | La búsqueda y Guardados son filtros, no pestañas nuevas | N1 |
| NOT-028 | Abrir desde afuera pide el acceso correcto sin decir de qué se trata | N3, N5 |
| NOT-029 | La campana no engorda la carga inicial | N1, N12 |
| NOT-030 | Repetir un pedido cortado recupera lo mismo, sin mostrar lo que ya no se puede ver | N3, N6, N9, N10 |
| NOT-031 | El público se prepara por páginas y se congela antes de aprobar | N6 |
| NOT-032 | Sin Redis, las demás organizaciones siguen avanzando | N3, N12 |
| NOT-033 | Lo de una empresa va en su ruta, con su permiso | N8 |
| NOT-034 | Rebotes y recibos se validan, no se repiten y no reviven una baja | N6, N7, N11 |
| NOT-035 | Una regla no se dispara a sí misma, tampoco por una plantilla o un público que cambió | N2, N4, N6, N8, N9 |
| NOT-036 | Cada pantalla es de su acceso: lo que administra la organización no es lo que elige el cliente | N5, N6, N8, N11 |
| NOT-037 | Con varios frenos puestos vale el más estricto. Se reabre de a tramos | N12 |
| NOT-038 y 039 | La escala sale del tema, y anda a 320, 390, 768 y 1440 | todas |
| NOT-040 | Las novedades de un incidente van en el mismo hilo de correo | N5 |
| NOT-041 | Hay un tope de avisos por persona y motivo, contando todos los canales | N4, N6, N11 |
| NOT-042 | Enviado, recibido, leído, confirmado y resuelto son cosas distintas. Sin recibo es «no se sabe» | N8, N11 |
| NOT-043 | Juntar una ráfaga no es lo mismo que un resumen diario | N3, N8 |
| NOT-044 | Otro proveedor para el mismo canal no es otro canal. Nunca a ciegas | N3, N11 |
| NOT-045 | Seguir o silenciar algo puntual, mientras se pueda ver y sin tocar lo obligatorio | N8 |
| NOT-046 | Mirar, ensayar y probar de verdad son tres cosas. Un ensayo no llama a nadie | N2, N4, N6 |
| NOT-047 | Los envíos se reparten en su ventana sin mover una hora exacta | N3, N8, N10 |

## Casos de N0 que se retiran

Eran controles del repositorio, no del producto.

| Caso | Dónde quedó |
|---|---|
| AV-00A · Descubrir las etapas | hecho: `planes.test.mjs` y `alinear-etapas` leen las trece parejas y los tableros NT, V3 y NA |
| AV-00B · Cerrar sin confundir N1 con E1 | no hace falta: cada ruta entra con su servicio, sin 501 temporales |
| AV-00C · Clasificar cada operación | base común de IA: `Exposure` y el control de cobertura por área |
| AV-00D · Dueño de cada origen | N1: `INoticeHistorySource`, y se nombra la fuente que falla |
| AV-00E · Autoridad y canales | N1 a N3, con la batería de preguntas |
| AV-01C · Historial de bajas de cuenta | N3, cuando termine el trabajo 2 |
