# Notificaciones · Especificación

**Estado:** pendiente · rehecha el 26/12/2026 contra `34a43b6ec`, sin programar · [plan](plan.md)

Que una persona se entere de lo que le importa, lo encuentre después, elija cómo recibirlo y pueda pedir que le avisen. Desde la pantalla, el Asistente, WhatsApp y, lo de la organización, por MCP.

| Parte | Qué contiene |
|---|---|
| Esta página | qué se construye, las reglas que valen siempre y dónde va cada dato |
| [Canales](spec-parte-canales.md) | la [matriz por operación](spec-parte-canales.md#matriz-por-operación), qué se contesta si algo falla y las preguntas que cierran |
| [Decisiones](spec-parte-decisiones.md) | qué decidió Ezequiel, qué propongo y dónde se aplica cada cosa |
| [Diseño](diseno.md) | qué pantallas sirven y qué se ajusta |
| [N0](etapas/n00-cimientos/spec.md) · [N1](etapas/n01-bandeja/spec.md) · [N2](etapas/n02-escalamientos/spec.md) · [N3](etapas/n03-correo/spec.md) | lo primero que se programa, con sus rutas, tablas y casos |
| [N4](etapas/n04-politicas/spec.md) a [N12](etapas/n12-operacion/spec.md) | lo que sigue. Cada una se rehace cuando le toca |

## Qué hay hoy

La campana calcula hasta 50 avisos al abrirse, con diez tipos de cuatro áreas, y guarda solo cuáles se leyeron. Cuando algo se resuelve, desaparece. Hay avisos en vivo, cola de correo con prioridad y mensajes con fecha futura. No hay historial, recordatorios, resúmenes ni reglas. Ningún canal contesta «¿qué avisos tengo?». El detalle, en la [ficha](../../features/notificaciones.md).

## Qué se construye

| Qué puede hacer una persona | Etapa | Núcleo o módulo |
|---|---|---|
| Preguntar qué avisos tiene y qué quedó sin aprobar | N1, sin esperar tablas | núcleo |
| Encontrar lo que ya pasó | N1 | núcleo |
| Pedir que le recuerden algo | N2 | núcleo |
| «Avisame si se demora», y reglas para un equipo | N2 | Automatizaciones |
| Elegir campana, correo o un resumen por día, y saber por qué no le llegó | N3 | preferencias en el núcleo, correo en Automatizaciones |
| Escribir plantillas, mandar un aviso al equipo y aprobarlo | N4 | Automatizaciones |
| Recibir y confirmar un comunicado de Plataforma | N5 | núcleo |
| Que la organización les escriba a sus clientes, y que un cliente se dé de baja | N6 | Automatizaciones; la baja, en el núcleo |
| Avisar por el WhatsApp de la organización | N7 | Automatizaciones |
| Varios pasos, horario de atención y reglas por empresa | N8 | Automatizaciones |
| Que un sistema externo dispare una regla aprobada | N9 | Automatizaciones |
| Avisar por algo que pasa en otro sistema | N10 | Automatizaciones |
| Notificación del navegador o del teléfono, SMS y chat | N11 | Automatizaciones |
| Ver resultados, atender incidencias y operar | N12 | los dos |

**Automatizaciones y campañas** es un módulo aparte, clave `automations`. Arranca apagado y lo prende Plataforma por organización. Sacarlo no puede romper la campana, el historial, los recordatorios, los comunicados de Plataforma ni las bajas.

## Las palabras

| Palabra | Quiere decir |
|---|---|
| **Pendiente** (Atención) | algo que espera a esa persona. Se calcula al mirar y se va cuando se resuelve |
| **Novedad** | algo que ya pasó. Se guarda y se puede volver a ver |
| **Aviso** | cualquiera de los dos, en la campana |
| **Recordatorio** | una fecha que puso una persona para sí |
| **Regla** | «si pasa esto, avisá a tal». De una persona, de la organización o de Plataforma |
| **Entrega** | que un aviso salga por un canal, y su resultado |
| **Período** | desde que alguien entra a una organización hasta que se va |

## Reglas que valen siempre

1. **Manda el área de origen.** Ella dice quién puede ver algo. Recibir un aviso no da permiso sobre lo que nombra. Un permiso de Automatizaciones, de exportar o de Plataforma nunca alcanza solo: cada caso, formulario y cantidad pide además el de su área, también para una credencial. Sin él no se muestra ni se suma.
2. **Se vuelve a mirar cada vez:** al guardar, cuando llega la hora, al mandar y al abrir. Quien ya no puede, no recibe, y no queda ni en los totales.
3. **Leer no es resolver, ni confirmar que se recibió.** Tampoco preguntar es leer.
4. **Lo privado de alguien va con su período.** Suspender lo oculta. Irse lo termina. Volver empieza de cero, también en el chat del Asistente. **Y es solo suyo:** no aparece en una vista, un reporte, una exportación ni la auditoría de la organización, ni por MCP, ni contado. Dos aclaraciones: de lo que mandó la organización sí se ve si se leyó, como se aprobó; y lo que alguien escribe por WhatsApp lo lee quien atiende Internos, como hoy.
5. **Si algo no se pudo leer, se dice qué.** Nunca «no tenés avisos» por una falla. Se nombra solo lo que esa persona podría ver.
6. **Una vez y no más.** Cada efecto tiene su clave. Si no se sabe si salió, no se repite ni se manda por otro lado: lo revisa una persona.
7. **Nada retroactivo.** Prender un módulo, reactivar una organización o reanudar una regla no manda lo atrasado.
8. **Un solo dueño por efecto.** Formularios manda lo suyo al instante, y WhatsApp conserva su envío. Las reglas agregan tiempo, no una segunda copia.
9. **Quién queda afuera de las preferencias:** códigos de ingreso, invitaciones y avisos de la baja de una cuenta. No se silencian, no se juntan con otros, no se editan y no dependen del módulo. La baja la gobierna [su propio plan](../despliegue/10-contrato/plan.md#bajas-de-cuenta-y-simulador).
10. **Con la organización suspendida** solo sale lo esencial: seguridad, privacidad, legales y facturación.
11. **Lo que se muestra es lo mínimo:** tipo, número visible y nombre del formulario. Nunca motivos, respuestas, teléfonos ni claves. El texto lo arma el sistema: no lleva nada que escribió otra persona, como el nombre de una regla.
12. **Un correo de la organización no va a uno de otra:** ni al que administra ni al que nació de su invitación. Y se dice siempre dónde llega un aviso que alguien pide.
13. **La IA prepara y la persona confirma,** con un botón o en la pantalla. Activar una regla para otros, aprobar y mandar lo decide siempre una persona.

## Cómo suma lo suyo un área nueva

1. **Un pendiente:** una `INotificationSource`, como hoy. Mira módulo y permiso antes de consultar, y dice de qué área es.
2. **Una novedad:** una línea en la transacción donde pasa el hecho (`INoticeHistoryWriter`) y su `INoticeHistorySource`, que dice quién la puede ver todavía y su texto.
3. **Algo para recordar:** su `INoticeSubjectSource`.
4. **Algo que se puede demorar:** avisa cuándo se abre y cuándo se cierra (`IWaitingEpisodeObserver`) y contesta si sigue abierto y quién lo ve (`IWaitingEpisodeSource`).
5. **Algo con fecha:** su propio turno por organización, como los de [N2](etapas/n02-escalamientos/spec.md#datos).

Los puertos son del núcleo y nacen con la primera etapa que los usa. Ningún módulo conoce a otro. Probado: una función inventada en el proyecto de pruebas aparece y desaparece sin tocar el motor.

## Pantallas

Están en [diseño](diseno.md), todas aprobadas. Lo personal va en **Avisos**, arriba en el menú. Lo que administra la organización, en Administración → Automatizaciones. Lo de Plataforma, en su Administración.

## Contrato

Las rutas de cada etapa están en su spec. Comunes a todas:

- Lo propio no pide permiso: alcanza con la sesión de ese acceso. Lo de la organización pide `automations.read`, `.manage`, `.approve`, `.execute` o `.export`. Lo de Plataforma, `platform.notifications.read`, `.manage` u `.operate`, con segundo factor.
- Lo ajeno, lo oculto y el módulo apagado contestan 404. Editar lleva `version`, y crear, `Idempotency-Key`.
- Lo que crece va por cursor y no dice cuántas filas quedaron afuera por permiso.

**Letras que usan las tablas de N4 a N12.** Son de la versión del 20/12 y se conservan hasta rehacer cada una:

| Dónde | Letras |
|---|---|
| Acceso | C Personal · B Empresa · B+ Empresa con el módulo · E+ una empresa · P Plataforma · Z baja sin cuenta · W entrada de un proveedor · M MCP |
| Borde | GET consulta · A acción personal en la app · W acción con escritor de MCP, solo borradores · H solo una persona en la pantalla · L consulta con cuerpo, sin efectos · P operador · T técnico |
| Datos | C central de la organización · P central de la persona · T operativa · D comprobante de quien recibe · G global de Plataforma |
| Tipo de columna | `g` Guid · `t` instante UTC · `date` fecha · `time` hora local · `i` entero · `b` sí o no · `k` valor de una lista cerrada · `s` texto con tope · `h` huella · `j` documento tipado y con versión · `m` dinero con moneda · `?` puede faltar |
| Objeto que se repite | `selection` y `criteria`: a quién, con campos publicados y sin sumar a nadie que no se pueda ver · `limits`: cuánto, por qué período y en qué moneda · `choices`: motivo, canal y sí o no · `reason`: motivo de una lista más un texto que no va al log |
| Respuesta | 201 con un `Location` que solo abre su dueño · 202 con una referencia para consultar · un archivo que se prepara, 409 hasta que está, y se vuelve a mirar el permiso al bajarlo |

## Datos

**Dónde va** (H01): períodos, preferencias personales y lo de Plataforma, en la central. Novedades, recordatorios, reglas y entregas de una organización, en la operativa, con el período como un valor y sin clave foránea. Alcanza con la fila de cada tabla en el inventario. Mudar organizaciones de una base a otra está frenado hasta que un cliente lo necesite (Ezequiel, 26/12/2026), y nada se prueba con varias bases.

| Familia | Cuánto vive | Al suspender | Al irse la persona |
|---|---|---|---|
| Novedades, recordatorios, preferencias y reglas propias | su vencimiento; guardar no lo extiende | se ocultan | se borran |
| Reglas y avisos de la organización | mientras existan. Las revisiones no se editan | se pausan | siguen, sin su nombre si borra la cuenta |
| Permisos y bajas de clientes | la baja se conserva siempre, con lo mínimo | la baja sigue andando | es de la relación, no del empleado |
| Entregas y sus resultados | hasta cerrar lo dudoso, y después su plazo | no sale nada nuevo | quedan sin nombre |
| Archivos exportados | horas | se liberan | se liberan |

**La clave de cada efecto** junta la organización o la persona, el origen, el hecho, el caso, la revisión, la fecha, el paso, a quién y por dónde. Reprogramar cambia la fecha de esa clave aunque vuelva al mismo día: el mensaje viejo no revive.

Cada tabla nueva lleva filtro, RLS, quién la limpia, su fila en el inventario de almacenamiento, en `StorageCrossings.txt` si se borra al irse alguien, e `IGrowsWithoutBound` si crece sin fin. Quién la limpia se declara en un solo lugar: en `PersonalDataPurgeTests` las del núcleo con persona o período, y en `TableRetention.txt` las demás. **Los topes y los plazos** se cambian en Configuración de Plataforma: el del historial desde N1, los de recordatorios desde N2, y los de Automatizaciones los aporta el módulo.

**Quién despierta.** Nada busca pendientes cada tanto.

| Si… | Va por |
|---|---|
| pasó algo ahora | un mensaje en la misma transacción |
| hay una fecha, de una persona o de miles de casos | un turno por organización y por dueño ([0080](../../decisions/0080-turno-por-organizacion-en-las-colas.md)), agendado para lo más próximo y nunca a más de un día. Lo pendiente está en su tabla, así que si la cola se pierde se repone al arrancar |
| hay que limpiar lo vencido | un trabajo programado que entra solo donde hay algo |

Un mensaje nuevo pide su alta en las funciones de la cola, que tienen una lista cerrada, y su lugar en [recuperar-colas.sql](../../../scripts/despliegue/recuperar-colas.sql). La migración parte de la última que las reescribió: si no, borra lo que sumó otro. Para saber en qué organizaciones hay algo hace falta una función `SECURITY DEFINER`: con RLS forzada, una consulta común no encuentra nada y no falla.

## Pasos

Están en el [plan](plan.md).

## Acciones del asistente

Están en [canales](spec-parte-canales.md). Cada etapa sale con sus canales: ninguna los deja para el final.

## Qué puede salir mal y qué lo frena

| Amenaza | Qué la frena |
|---|---|
| Alguien vuelve y ve lo de antes | el período: se compara al leer, al disparar y al abrir. Sus conversaciones del Asistente se borran al irse |
| Un aviso cuenta algo que ya no se puede ver | el área dice primero qué puede ver esa persona, y la consulta filtra por eso: no hay ocultas que contar |
| Quien administra, o una credencial, ve lo propio de otro | tablas aparte, y una prueba que recorre todas las vistas de la organización |
| Con permiso de Automatizaciones se deduce qué pasa en Formularios | los dos permisos para todo, también para ver la hora de un aviso |
| Entregas delata quién tiene silencio | cuatro resultados cerrados, sin motivo ni hora |
| Los resúmenes agotan el correo del día y nadie recibe su código | un tope propio, por instalación y por organización |
| El correo de una organización llega a un buzón de otra | el destino se elige y se vuelve a mirar al salir |
| Un correo ya armado sale igual | un control al salir, en su organización: si algo cambió no sale, y se arma otro una sola vez |
| «Mis avisos» sale por una credencial | se declara de la persona: no se lista ni se puede llamar |
| Una falla se lee como «no hay nada» | cada fuente se lee por separado y se nombra lo que faltó |
| Preguntar marca leído | la lectura corre en solo lectura |
| Una regla avisa a quien no debe | se mira el rol y el permiso en el momento de avisar |
| Una organización con miles de esperas frena a las demás | el turno por organización |

## Qué verificar al arrancar

Cada etapa trae su lista. Para todas: cómo quedó `main` con Carpetas y K1, que ya están, y qué dejó la [base común de IA](../inteligencia-artificial/README.md).

## Fuera

Un sistema de tickets, mandar a clientes sin una persona que apruebe, ejecutar código escrito por alguien, textos libres en recordatorios, y el número de WhatsApp de Plataforma para campañas.
