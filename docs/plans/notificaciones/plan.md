# Notificaciones · Plan

> Premisas · 🔴 0 · 🟡 0

**Estado:** en curso · N0 y las consultas de N1 en `main`. El historial de N1, en revisión. N2 y N3, sin empezar · [spec](spec.md)

**Quién:** lo programa Codex, esta entrega y las que siguen. Lo revisa quien escribió el plan, contra la especificación y la [condición de cierre](../../guides/condicion-de-cierre.md). Arranca con el aviso del coordinador.

**Spec:** [Notificaciones](spec.md) · [Canales](spec-parte-canales.md) · [Decisiones](spec-parte-decisiones.md)

Esta página dice el orden, qué espera de verdad cada etapa y qué falta de otros. Las tareas, con sus archivos y pruebas, están en el plan de cada una: juntos, los cuatro primeros tienen unas 4.100 palabras.

## Qué se entrega primero

| # | Entrega | Qué queda andando | Espera | Migración |
|---|---|---|---|---|
| 1 | [N0 · Período de membresía](etapas/n00-cimientos/plan.md) | quien vuelve a una organización empieza de cero, también en su chat del Asistente. Lo usa Soporte | nada | sí, chica |
| 2 | [N1 · Preguntar](etapas/n01-bandeja/plan.md) (B1 y B2) | «¿qué avisos tengo?», «¿qué quedó sin aprobar?» y «¿me aprobaron la 82?» | 1 y, para B2, la primera entrega de la base común de IA | no |
| 3 | [N1 · Historial](etapas/n01-bandeja/plan.md) (B3 a B10, F1 a F4) | «se aprobó tu solicitud», y encontrarla después | 1 | sí |
| 4 | [N2 A · Recordatorios](etapas/n02-escalamientos/plan.md) | «recordame mañana a las 9» | 3 | sí |
| 5 | [N2 B · Demoras](etapas/n02-escalamientos/plan.md) | «avisame si una aprobación se demora dos horas» | 3 | sí |
| 6 | [N3 A · Cómo lo recibo](etapas/n03-correo/plan.md) | un correo por día y «¿por qué no me llegó?» | 5 | sí |
| 7 | [N3 B · Qué salió](etapas/n03-correo/plan.md) | entregas, revisión y remitentes | 6 | sí |

**La primera entrega es 1 y 3,** con 2 apenas esté la base. La 1 puede salir ya y no choca con nadie. La 4 y la 5 van a la par. Con eso se contestan las tres preguntas que pidió Ezequiel.

## Qué espera de verdad cada etapa

| Etapa | Estaba escrito | Espera de verdad | Por qué |
|---|---|---|---|
| **N0** Período | etapa 10 y Módulos | **nada** | es una columna en una tabla que existe. No manda nada ni usa la nube |
| **N1** Historial | N0 entera y H01 a H07 | N0 | cada novedad se guarda con su período. Mientras no haya producción alcanza con N0 en `main`. H01 ya está hecho, y mudar organizaciones de base (H02 a H10) está frenado hasta que un cliente lo necesite |
| **N2 A** Recordatorios | N1 y el catálogo de Módulos | N1 | un recordatorio vencido es una novedad. Lo que [Mensajería](../trabajos-de-fondo/10-mensajeria/plan.md) pide para demoras largas, reponerlas si se pierde la cola, lo resuelve la etapa: un turno por organización, nunca a más de un día, con lo pendiente en su tabla y una reposición al arrancar |
| **N2 B** Demoras | ídem | N1 | prender un módulo por organización ya existe. El precio y el cobro no hacen falta para usarlo |
| **N3** Correo | N2 y H07 | N2 B, por el módulo | Con una sola base, el correo y su registro se guardan juntos. **Prender los resúmenes con gente de verdad espera la cuenta de correo propia:** la de hoy es compartida y tiene 80 por día para los códigos |
| **N4** Plantillas, aprobación y aviso al equipo | N3 | N2 B. Solo la parte de correo, N3 | el aviso puntual sale por la campana. Escribir y aprobar no usa correo |
| **N5** Comunicados de Plataforma | N4 y mantenimiento de la etapa 10 | N4, y N3 para el correo | usa sus plantillas y su aprobación. Un comunicado lo escribe una persona: no espera el despliegue |
| **N6** Clientes y campañas | N5 y H09 | N4 y N3 | no usa nada de N5, y nada se prueba con varias bases |
| **N7** WhatsApp de la organización | N6, medir consumo en la etapa 10 y los trabajos 11 y 12 | los trabajos 11 y 12, y N2 B. Las campañas, N6. Mandar de verdad, la aprobación de Meta | tocan los mismos envíos. Medir hace falta para habilitar, no para programar |
| **N8** Varios pasos y empresas | N7 | N4 | amplía las reglas de N2 y usa la aprobación de N4. WhatsApp es un canal más de un paso |
| **N9** Que un sistema dispare una regla | N8 | N4 | necesita una regla aprobada. Sus lecturas y borradores ya se repartieron |
| **N10** Otros sistemas | N9, KAN-476 y KAN-477 | N8 para recibir hechos. KAN-476 y KAN-477, para ir a buscarlos | recibir algo firmado no usa esos conectores |
| **N11** Otros canales | N4, N6 y N8 | N3 y N4 para el navegador y la app. Cuenta y costo de un proveedor, para SMS, teléfono y chat | el navegador no necesita proveedor pago |
| **N12** Resultados e incidencias | N9, N10 y N11 | incidencias, N2 B. Resultados, N3 B. Guardia ante caída total, el monitor de la etapa 10. El cierre, todo | cada parte usa lo suyo |

**Lo único que de verdad espera el despliegue:** el monitor que avisa cuando se cae todo (N12), la cuenta de correo propia para los resúmenes, y probar en destino WhatsApp, correo y carga. Nada de eso frena programar.

**Después de N4** se puede ir a la par con N5, N6, N8 y N9. No más de dos migraciones abiertas a la vez.

**Lo que esperan dos temas sueltos:** el historial de bajas de cuenta, el [trabajo 2](../trabajos-de-fondo/10-tareas-de-plataforma/job-02-bajas-y-retenciones-por-rabbitmq.md); el aviso de credencial por vencer, el [trabajo 10](../trabajos-de-fondo/10-tareas-de-plataforma/job-10-integraciones.md). Entran como un origen más, sin mandar dos veces.

## Cómo se trabaja

Vale para todas las etapas, así no se repite en cada una:

- **Contrato, back y front a la par.** La ruta entra con su servicio, sin respuestas 501.
- **Cada tarea** termina con su prueba dirigida y el build. Cada subida corre lo más cercano al cambio, y todo entero, una vez al cerrar la entrega, en GitHub ([qué corre](../../architecture/backend-hosting.md#22-qué-corre-el-ci)). El E2E, la galería y el recorrido, una vez, en «Verificada».
- **Cada entrega sale con sus canales,** su ayuda en es y en, su manual y sus preguntas. Sin eso no se da por terminada.
- **Se prueba romperla:** permiso quitado a mitad de camino, otra organización, el período anterior, dos copias, dos versiones, doble toque, dos pestañas, módulo apagado y organización suspendida.
- **Cada etapa de N4 en adelante se rehace** contra el código cuando le toca, como se hizo con las primeras cuatro. Hasta entonces, sus archivos y nombres son una previsión.
- **Al cerrar,** lo que quedó andando pasa a la [ficha](../../features/notificaciones.md) y al manual, y la carpeta de la etapa se borra.

## Qué regla cumple cada tarea

Son las del proyecto, con la prueba que ya las cuida. Acá va dónde pesan en Notificaciones. Al cerrar una entrega se recorre la tabla contra la [condición de cierre](../../guides/condicion-de-cierre.md), y otro agente la recorre sin leer esa conclusión.

| Regla | Dónde se cumple |
|---|---|
| Arquitectura y capas | la regla vive en Domain o en el servicio: N0 B1 · N1 B3 · N2 B1, B7 y B8 · N3 B1 y B2. El controller solo traduce. Un módulo y el núcleo se hablan por puertos, y cada uno tiene su turno: N2 B2 y B10 |
| SOLID y tamaños | `NotificationService` está en su tope, así que la lista sale a un `Builder` (N1 B1). Decidir una aprobación no crece: la novedad y las esperas van en `FormApprovalNoticeIssuer` (N1 B7, N2 B9). El plazo y los topes, en su propio método: los de hoy están en su tope (N1 B9) |
| Patrones y piezas compartidas | cada tarea dice de qué archivo copia: la forma, no el bloque, que cien tokens iguales no pasan. A qué correo se escribe, en una sola pieza (N3 B3). Solo sufijos de la lista cerrada. Los puertos nuevos, en `Interfaces/Integrations/Notifications/` |
| Guardado, errores y validación | una transacción por método. Editar lleva `version` y crear, su clave. Dos copias, doble toque y corte a la mitad: AV-01D, AV-02A, AV-02B, AV-03A |
| Organizaciones, permisos y datos personales | AV-00I, AV-00J, AV-01B, AV-02C, AV-02F, AV-03E y AV-03F. N0 B4 y B5, N1 B8, N2 B11, N3 B3 y B5 |
| Paginado y volumen | toda lista va por cursor (N1 B5 · N2 B4, B7 y B8 · N3 B5), y una corta declara su tope. Lo que crece lleva `IGrowsWithoutBound` y quién lo limpia. Lo vencido, de a tandas (N2 B2) |
| Textos y traducciones | es y en, en los recursos de cada área, desde N1 B1. El núcleo no nombra módulos. La palabra de Automatizaciones, en N2 B6 |
| Fechas y formatos | completas, sin «hoy» ni «ayer», también en el chat. La zona se elige o es la de la organización, con la hora que no existe y la repetida (N2 B1). El correo, con `DisplayFormatter` (N3 B3). No hay montos ni teléfonos |
| Asistente, WhatsApp y MCP | [la matriz](spec-parte-canales.md), y N1 B1, B2 y B10 · N2 B5 y B12 · N3 B8 |
| Pantallas y diseño | las F de cada etapa contra su tablero: 1440 y 390, las cuatro marcas y teclado |
| Módulos que se apagan o se quitan | Formularios apagado, N1 B5 y F2. Automatizaciones, N2 B6 y B13, con AV-02E |
| Trabajos de fondo, caché y cuotas | los tres turnos (N2 B2 y B10, N3 B2): dos copias, dos versiones, cola borrada con la marca viva y RabbitMQ caído. El tope de resúmenes (N3 B3). Sin caché nueva. Las rutas cuentan en las cuotas generales |
| Base de datos y migraciones | N0 B2 · N1 B4 y B9 · N2 B1, B2, B6 y B10 · N3 B1, B2 y B5. El reparto, el índice y la restricción, cada uno en su migración. Se agrega y nunca se quita. Volver atrás no pide nada |
| Registros | cada método público va en `OperationLog`. Una fuente rota deja rastro (N1 B1), sin asuntos, nombres ni correos |
| Carpetas con su `AGENTS.md` y `CLAUDE.md` | las nuevas, en el código y en las pruebas, y su fila en el mapa: `Domain/Notifications/` (N1 B3), las de Automatizaciones (N2 B6 y F4) y la de Plataforma (N3 F4) |
| Resumen en cada archivo | todas: una o dos líneas arriba que dicen para qué existe y por qué |
| Documentación | «Manual», en la verificación de cada etapa, con su «Para probar», y la ficha |
| Pruebas | cada tarea nombra la suya. No sube ninguna línea base |

## Dónde mirar con más cuidado

- **N2 y N3** son las etapas que más cambiaron en la última revisión, y esas correcciones no las volvió a revisar nadie. N0 se puede empezar igual.
- Lo más serio que ya apareció, para probarlo de nuevo con el código: recordatorios que no se reponen si se pierde la cola, un control del correo que frenaba todos los resúmenes y un solo permiso con el que se deducía qué pasaba en Formularios.
- Los planes todavía no se probaron andando: no hay código.

## Qué necesito de otros

| De quién | Qué | Para |
|---|---|---|
| Base de IA | sus entregas E1a (declarar y preguntar), E1b (el control), E2 (WhatsApp) y E3 (el botón). Mis dos pedidos ya están en su plan: el requisito `Self`, para «mi recordatorio», y una pantalla por acceso, para «mis avisos» | los canales de cada entrega |
| Base de IA | saber que toco lo suyo en dos lugares: N0 borra las conversaciones de quien se va, que también pidió Soporte, y N1 suma el punto de retorno por fuente, que sirve a toda lectura que junte áreas | 1 y 2 |
| Quien arregle errores sueltos | [dos errores](spec-parte-canales.md#dos-errores-de-hoy) de los pendientes cuando hay una aprobación esperando, en el Asistente y por MCP. La base no los arregla del todo | ya |
| Carpetas y K1 | nada: ya están en `main`. El menú, el marco y los avisos en vivo se tocan sobre lo que dejaron | — |
| Módulos | cómo se declara un módulo para poder venderlo. No frena | entrega 5 |
| Coordinador | `etapas.mjs`: **N0 es el período de membresía,** así que la fila `MEMBRESIA` sobra; N1 y Soporte S1 esperan N0, y lo demás, lo de la tabla de arriba. `plan-de-desarrollo.md` y los enlaces a lo que se retiró | que el conductor acepte los planes |

**Lo que dejo:** el período a Soporte S1; dónde guardar una novedad a Módulos y Soporte. `my_notices`, que la base usa de ejemplo, la escribo yo en B1.

## Dónde se puede chocar

| Archivos | Con quién | Cómo se evita |
|---|---|---|
| `Member.cs` y sus altas; el repositorio de conversaciones del Asistente | nadie hoy; la base de IA, en E1a | N0 va primero y solo |
| `NotificationService.cs`, `LiveNotice.cs` | K1, Módulos y Soporte, que suman su tipo | los valores nuevos, al final. K1 antes |
| `FormApprovalService.cs`, las lecturas y el reporte de respuestas | Carpetas y la Base de IA (E1b suma lecturas de Formularios) | después de Carpetas; avisarse con la base |
| Las dos funciones de la cola (`messaging.route_message` y `hold_turn`) | los trabajos en curso y Soporte, que suma su cola | una migración por turno (N2 A, N2 B y N3 A), que parte de la última. La que entra segunda se rehace |
| `EmailChannelSender.cs` y `PlatformTenantNotifier.cs` | Marca, por los correos con logo | N3 B3 avisa antes |
| Menú: `navigation/business.ts`, «Más» | todos | una entrada: «Avisos» |
| `PlatformSettings` | Módulos (su segunda entrega), Paneles, Marca y Soporte | un dueño por vez. El plazo entra con N1 y los topes, con N2 A |
| Migraciones y su foto del modelo | todos | dos abiertas como mucho. La segunda se rehace |

## Riesgos

- **Que el historial quede vacío** donde no se usan aprobaciones. Se mira a la semana de usarlo, y se suman las novedades que ya están dibujadas.
- **Que las reglas aburran.** Un aviso por solicitud y persona, y pausar a mano.
- **Que se pierda la cola con algo pendiente.** Se repone al arrancar una copia. Se prueba borrándola sin tocar la base.
- **Tickets de otras áreas sobre lo mismo.** Mirarlos al arrancar N3 y N7: KAN-81 (telemetría), 531 (aviso al equipo), 760 y 761 (relectura), 764 (vaciado), 825 (reactivación), 826 (presupuesto), 830 y 849 (aprobación y demora) y 860 (carga de WhatsApp).

## Decisiones de Ezequiel

**Contestó las tres el 26/12: «sí a las tres, como lo recomendás».** No queda ninguna por preguntar para N0, N1 ni N2. Están en [decisiones](spec-parte-decisiones.md#26-de-diciembre).

1. La pantalla de Avisos queda como en [`NT1-Avisos`](diseno.md#lo-que-aprobó-el-2612).
2. Quien aprueba o ve las respuestas puede pedir «avisame si se demora» para sí ([`NT2-Demora`](diseno.md#lo-que-aprobó-el-2612)).
3. El historial se guarda 90 días, y Plataforma lo puede cambiar, de 30 a 365.

El mismo día decidió, además, que «Reanudar» va en el ⋮ de la fila (N2).

[N4](etapas/n04-politicas/plan.md#antes-de-programarla), [N5](etapas/n05-plataforma/plan.md#antes-de-programarla) y [N6](etapas/n06-clientes/plan.md#antes-de-programarla) tienen anotado lo que falta cerrar antes de programarlas.

## Qué pasó con los 41 documentos

Eran 118.054 palabras. Una de cada cuatro, en las etapas, estaba repetida palabra por palabra.

| Antes | Ahora |
|---|---|
| `plan-maestro.md` | este plan y [decisiones](spec-parte-decisiones.md) |
| `contratos.md` | [spec](spec.md). Lo general ya está en `docs/rules/` |
| `trazabilidad.md` | [decisiones](spec-parte-decisiones.md) |
| `reglas-y-avisos.md` | D4 a D7 en [decisiones](spec-parte-decisiones.md). D3 y los orígenes, en [N8](etapas/n08-secuencias/spec-parte-armador-y-origenes.md). D1 y D2, en [N12](etapas/n12-operacion/spec-parte-guardia-e-incidencias.md) |
| `creacion-asistida.md` | [canales](spec-parte-canales.md) y la base común de IA |
| `entrega-programada.md` | [spec](spec.md#datos) y la regla de [trabajos de fondo](../../rules/trabajos-de-fondo.md) |
| `revision-integral.md` y `revision-transversal.md` | retiradas: eran fotos del 16 y el 17/12. Sus casos están en cada etapa y sus circuitos, en el Estudio |
| `verificacion.md` | los casos ya estaban en cada etapa. Los nueve del cierre y la prueba de carga, en [N12](etapas/n12-operacion/spec-parte-guardia-e-incidencias.md#los-nueve-casos-del-cierre) |
| `diseno/`, cinco archivos | [diseño](diseno.md) |
| N0 a N3 | rehechas |
| N4 a N12 | igual en lo decidido, sin lo repetido y con lo que esperan de verdad |

**Lo que falta para bajar a la mitad otra vez.** Los nueve `plan.md` de N4 a N12 no sirven hasta que les toque: nombran archivos y pruebas de hace un mes. No tienen ninguna decisión que no esté en su spec. No los borro porque `planes.test.mjs` y `alinear-etapas` exigen las trece parejas. Si el coordinador deja que una etapa lejana tenga solo su spec, se retiran. Lo mismo con las tres fichas que cuentan lo que todavía no existe (`notificaciones-comunicaciones`, `-integracion` y `-entrega`, 12.600 palabras): las nombra el menú del sitio.


## 1. Qué es

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Qué resuelve y para quién](../../rules/documentacion.md) | Sí | T1 · N1 a N3 · Que cada persona se entere de lo que le importa, lo encuentre después y elija cómo recibirlo. | `NoticeHistoryService.cs` | AV-01A, AV-02A y AV-03D, cada uno con su resultado exigido. |  |
| ★ [Qué queda afuera](../../rules/capas-y-flujo.md) | Sí | T2 · K0 de cada etapa · N4 a N12 quedan fuera de este corte. Tampoco hay correos reales sin la cuenta propia. | `NoticeReadSource.cs` | Ninguna ruta, pantalla ni ayuda ofrece algo de N4 a N12. |  |
| ★ [Qué puede fallar](../../rules/result-y-errores.md) | Sí | T3 · N1 B1 y B6, N2 B2 y N3 B3 · Una fuente rota, la cola perdida y un envío dudoso. | `NoticeHistoryBuilder.cs` | AV-01E, AV-02A con la cola borrada y AV-03A tras un corte. |  |

## 2. Módulo

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Va en el núcleo o es un módulo](../../rules/modulos.md) | Sí | T4 · N1, N2 A y preferencias en el núcleo. N2 B6 crea el módulo Automatizaciones para demoras, resumen y entregas. | `NotificationsRegistration.cs` | ModuleIsolationTests impide que el núcleo nombre a un módulo. |  |
| ★ [Se quita sin romper nada](../../rules/modulos.md) | Sí | T5 · N2 B13 · Guía para quitar Automatizaciones, con la campana, el historial y los recordatorios intactos. | `FormDecisionNoticeHistorySource.cs` | AV-02E con el módulo apagado y fuera del código. |  |
| ★ [A quién necesita y quién lo necesita](../../rules/modulos.md) | Sí | T6 · N1 B4 · Usa el período de N0. Deja a Módulos, Soporte y Formularios dónde guardar una novedad. | `INoticeHistoryWriter.cs` | Una escritura desde un pedido y otra desde un trabajo de fondo dejan una novedad cada una. |  |
| ☆ [Se prende por organización](../../rules/modulos-habilitados.md) | Sí | T7 · N2 B6 · Automatizaciones arranca apagado y lo prende Plataforma. Historial y recordatorios no dependen de eso. | `FormDecisionNoticeHistorySource.cs` | Con el módulo apagado sus rutas dan 404 y los recordatorios llegan. |  |
| ☆ [Podría separarse como servicio](../../rules/capas-y-flujo.md) | No | La novedad y el hecho se confirman en la misma transacción. Separarlos permitiría uno sin el otro. |  |  |  |

## 3. Datos y seguridad

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [De quién es cada dato](../../rules/multitenancy.md) | Sí | T8 · N1 B4, N2 B1 y B7, N3 B1 · Lo propio lleva organización y período. Las reglas de la organización van en otras tablas. | `NoticeEntryConfiguration.cs` | AV-01B y AV-02C. Lo ajeno da 404 y lo propio no aparece en vistas de la organización. |  |
| ★ [Permisos](../../rules/permisos.md) | Sí | T9 · N2 B7 y B11, N3 B5 · Lo propio pide la sesión. Lo de la organización pide su permiso y el del área. | `FormDecisionNoticeHistorySource.cs` | AV-02F. Con automations.read solo, 403 en todo. |  |
| ★ [Base y migración, con dos versiones a la vez](../../rules/persistencia-ef.md) | Sí | T10 · N1 B4 y B9, N2 B1, B2 y B6, N3 B1 y B2 · Se agrega antes de borrar y cada mensaje nuevo se lee antes de emitirse. | `MembershipPeriodMigrationTests.cs` | Ida y vuelta de cada migración. La versión anterior sigue leyendo la campana. |  |
| ★ [Datos personales, exportar, baja de la cuenta y fin de la membresía](../../rules/datos-personales.md) | Sí | T11 · N1 B8, N2 B4 y B8, N3 B1 · Cada tabla con período se borra al salir o dar de baja. | `NoticeEntriesMembershipEndParticipant.cs` | PersonalDataPurgeTests y una salida real que deja cero filas del período. |  |
| ★ [Auditoría](../../rules/auditoria.md) | Sí | T12 · N1 B9, N2 B7 · Se auditan el plazo y las reglas de la organización. Lo propio no, porque lo vería la organización. | `PlatformSettingsService.cs` | Cambiar el plazo deja un solo registro con el valor anterior y el nuevo. |  |
| ★ [Crecimiento e históricos a diez años](../../rules/ciclo-de-vida.md) | Sí | T13 · N1 B4, B5 y B8 · Crecimiento ilimitado de novedades, 1.000 diarias de 600 B por fila con índices y sin adjuntos · Escala 10 años, 3.650.000 escritas y 90.000 vivas por organización con 90 días · Operación campana y lista por cursor · Historia la misma tabla hasta su vencimiento · Índices organización, período, fecha e Id, y vencimiento · Retención de 30 a 365 días fijada por Plataforma, borrado por tandas de 1.000 · Aislamiento RLS, período de la sesión y limpieza por organización | `NoticeHistoryReader.cs` | Volumen con 90.000 novedades vivas en una organización. La primera página hace la misma cantidad de consultas que con diez y usa el índice. Una organización con muchas vencidas no frena la limpieza de otra. |  |

## 4. Reglas del negocio

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Validaciones y errores](../../rules/validacion.md) | Sí | T14 · N1 B5 y B9, N2 B4, N3 B1 · Cursor, fechas, plazos y topes con sus errores de Result. | `ListNoticeEntriesRequestValidator.cs` | Plazo de 20 o 400 días rechazado. Un recordatorio en el pasado da 422. |  |
| ★ [Dos personas a la vez y no repetir](../../rules/concurrencia.md) | Sí | T15 · N1 B4 y B7, N2 B2 y B10, N3 B2 · Clave única por efecto y bloqueo de miembros en orden. | `NoticeHistoryRepository.cs` | Dos copias deciden a la vez y queda una novedad. Dos decisiones cruzadas terminan las dos. |  |
| ☆ [Fechas, montos, monedas, teléfonos e identificación fiscal](../../rules/fechas-y-zonas.md) | Sí | T16 · N2 B1, N3 B2 · Instantes UTC y zona elegida por la persona, con la hora que no existe corrida y avisada. No hay montos. | `NoticeEntry.cs` | TimeZoneServiceTests con una hora que no existe y otra repetida. |  |
| ☆ [Límites que se cambian en pantalla](../../rules/validacion.md) | Sí | T17 · N1 B9 y F4, N2 B4, B6 y F3 · Plazo del historial, topes de recordatorios y de reglas. | `PlatformSettingsPage.tsx` | AV-01G. Bajar un tope no borra lo que ya está. |  |

## 5. Pantallas

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Diseño aprobado](../../rules/documentacion.md) | Sí | T18 · N1 F1 y F2, N2 F1 a F6, N3 F1 a F4 · Tableros aprobados, con los ajustes de diseno.md. | `NoticeHistoryList.tsx` | Comparar con el tablero en computadora y celular. |  |
| ★ [Textos y traducciones](../../rules/textos-y-traducciones.md) | Sí | T19 · N1 B1, N2 B3 y N3 B3 · El servidor arma el texto en español e inglés desde los recursos de cada área. | `NotificationListBuilder.cs` | ResourceParityTests y una consulta en cada idioma. |  |
| ★ [Paginado, búsqueda y filtros](../../rules/paginado-y-busqueda.md) | Sí | T20 · N1 B5, N2 B4 y N3 B5 · Todas las listas van por cursor con desempate por identificador. | `NoticeHistoryReader.cs` | Dos novedades de la misma hora aparecen una sola vez al pasar de página. |  |
| ★ [Celular y accesibilidad](../../rules/tests.md) | Sí | T21 · N1 F2, N2 F1 y F2, N3 F1 · Teclado, foco y lectura en 390 y 1440. | `NoticeDetail.tsx` | NotificationsPage.test.tsx abre por teclado y vuelve a la fila. |  |
| ☆ [Marca](../../rules/integrarse-con-lo-comun.md) | Sí | T22 · N1 F2 · Colores y tonos del sistema. El correo de N3 usa el logo que deje Marca. | `NoticeDetail.tsx` | Mirar Avisos en las cuatro marcas. |  |
| ☆ [Inicio](../../rules/integrarse-con-lo-comun.md) | No | Se entra por el menú y por la campana. Las tarjetas de Inicio siguen como están. |  |  |  |
| ☆ [Ver cambios sin recargar](../../rules/concurrencia.md) | Sí | T23 · N1 B8 · Señal por cuenta y período, que solo recibe la sesión de esa organización. | `NoticeHistoryLiveNoticeGuard.cs` | La sesión de otra organización de la misma cuenta no recibe la señal. |  |

## 6. Avisos

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Campana y «Para resolver»](../../rules/integrarse-con-lo-comun.md) | Sí | T24 · N1 B6 · Primero lo que espera y después las novedades, hasta 50. | `NoticeHistoryNotificationSource.cs` | NotificationServiceTests con pendientes y novedades juntos. |  |
| ☆ [Correo](../../rules/emails.md) | Sí | T25 · N3 B2 y B3 · Un resumen por día, apagado hasta tener la cuenta propia. | `EmailChannelSender.cs` | AV-03D y AV-03F con correo local. |  |
| ☆ [WhatsApp](../../rules/integrarse-con-lo-comun.md) | Después | N7 · Avisar por el WhatsApp de la organización, fuera de este corte. |  |  |  |
| ☆ [Recordatorios y demoras](../../rules/trabajos-de-fondo.md) | Sí | T26 · N2 B1 a B13 · Recordatorios propios y avisos de aprobaciones demoradas. | `FormActionTurnWriter.cs` | AV-02A y AV-02B con reloj controlado. |  |

## 7. IA

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Preguntar](../../rules/capas-y-flujo.md) | Sí | T27 · N1 B2 y B10, N2 B5 y B12, N3 B8 · Cada etapa sale con sus lecturas. | `NoticeReadSource.cs` | Las preguntas de canales, con y sin permiso. Preguntar no marca leído. |  |
| ★ [Pedir que lo haga](../../rules/capas-y-flujo.md) | Sí | T28 · N2 B5 y B12, N3 B8 · Crear y cambiar lo propio con botón de confirmación. En N1 solo se consulta. | `RoleActionSource.cs` | Dos toques guardan una vez y el segundo dice que ya está hecho. |  |
| ★ [Ícono en la pantalla](../../rules/capas-y-flujo.md) | Sí | T29 · N1 B10, N2 F7 · Avisos, recordatorios y reglas declaran su pantalla. | `NotificationScreenSource.cs` | Preguntar parado en Avisos responde sobre Avisos. |  |
| ★ [Usarlo desde Claude u otra IA](../../rules/integrarse-con-lo-comun.md) | Sí | T30 · N2 B12 y N3 B8 · Solo reglas y entregas de la organización, con vista genérica. Lo propio no, porque la credencial no representa a la persona. | `ReadCapabilityCatalogTests.cs` | Una credencial no encuentra lo propio ni puede activar una regla. |  |
| ★ [Ayuda](../../rules/documentacion.md) | Sí | T31 · N1 B10, N2 B5 y B12, N3 B8 · Artículo de Avisos ampliado en cada entrega. | `notices.es.md` | Preguntar cómo encontrar una novedad lleva a la guía. |  |
| ★ [MCP](../../rules/api-http.md) | Sí | T32 · N2 B12, N3 B8 · Lecturas de la organización y borradores, con permiso del área. | `ReadCapabilityCatalogTests.cs` | my_notice_history no se lista y llamarla responde como inexistente. |  |
| ☆ [Por WhatsApp](../../rules/permisos.md) | Sí | T33 · N1 B10, N2 B5 · El empleado identificado consulta y crea lo suyo con los mismos permisos. | `ModuleChannelQuestionsTests.cs` | El mismo dato que en el Asistente, y nada sin permiso. |  |
| ☆ [Reportes](../../rules/paginado-y-busqueda.md) | Sí | T34 · N2 B12 y N3 B8 · automation_waits y notice_deliveries, solo de la organización. | `FormSubmissionDatasetSource.cs` | El total coincide con la pantalla y no cuenta nada propio. |  |

## 8. Por detrás

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ☆ [RabbitMQ](../../rules/rabbitmq.md) | Sí | T35 · N2 B2 y B10, N3 B2 · Un turno por organización, nunca a más de un día y repuesto al arrancar. | `FormActionTurnWriter.cs` | Borrar la cola con algo pendiente y reiniciar. Llega una vez. |  |
| ☆ [Hangfire](../../rules/trabajos-de-fondo.md) | Sí | T36 · N1 B8, N2 B10 · Limpieza diaria de lo vencido, solo donde hay algo. | `NotificationReadCleanupJob.cs` | Borra la vencida y conserva la vigente, también con la organización suspendida. |  |
| ☆ [Caché en Redis](../../rules/cache.md) | No | Cada lectura revisa lo que la persona puede ver ahora. Redis solo reparte la señal en vivo. |  |  |  |
| ☆ [Cuotas](../../rules/cuotas.md) | Sí | T37 · K1 de cada etapa · Cuotas generales de la API, y un tope de resúmenes por día en N3 B3. | `NoticeEntriesController.cs` | AV-03D. Un código de ingreso sale aunque se agoten los resúmenes. |  |
| ☆ [Archivos](../../rules/archivos.md) | Sí | T38 · N3 B6 · La descarga de entregas usa StoredFiles y vuelve a revisar el permiso. | `IStoredFileService.cs` | AV-03B. Con un permiso menos no baja. |  |
| ☆ [Formularios](../../rules/integrarse-con-lo-comun.md) | Sí | T39 · N1 B7, N2 B3 y B9 · Formularios informa decisiones y esperas por puertos del núcleo. | `FormApprovalNoticeIssuer.cs` | AV-01D y AV-02B. |  |
| ★ [Paneles de Plataforma, si hay trabajos](../../rules/trabajos-de-fondo.md) | Sí | T40 · N1 B8, N2 B2 y B10, N3 B2 · Cada trabajo y cada turno figura con su nombre. | `NotificationReadCleanupJob.cs` | El panel muestra la corrida y su falla sin avisos privados. |  |
| ★ [Registros](../../rules/logs.md) | Sí | T41 · N1 B5, N2 B3, N3 B3 · Operación y cantidad, nunca textos, correos ni enlaces. | `NoticeHistoryService.cs` | OperationLogTests y una fuente caída que deja rastro. |  |
| ★ [Volumen y varias copias](../../rules/rendimiento.md) | Sí | T42 · N1 B5 y B8, N2 B2, N3 B2 · Cursor, tandas y turnos por organización. | `NoticeEntryCleanupRepository.cs` | Mil vencidos de una organización no frenan a otra. |  |

## 9. Código

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Capas](../../rules/capas-y-flujo.md) | Sí | T43 · N1 B5 y las equivalentes de N2 y N3 · Controlador, servicio, puerto y lector. | `NoticeHistoryService.cs` | LayerDependencyTests y ControllerServiceRepositoryTests. |  |
| ★ [SOLID y responsabilidades](../../rules/capas-y-flujo.md) | Sí | T44 · N1 B5 · Armar la lista, escribir la novedad y marcarla son piezas distintas. | `NoticeHistoryBuilder.cs` | ServiceDependencyCountTests y MethodSizeTests. |  |
| ★ [Patrones y piezas que ya existen](../../rules/duplicacion.md) | Sí | T45 · N1 B5, N2 B2 y N3 B3 · Reutilizar cursor, turnos por organización y política de correo. | `CursorRequestValidator.cs` | DuplicateCodeTests sin subir la línea base. |  |
| ★ [Inyección de dependencias](../../rules/capas-y-flujo.md) | Sí | T46 · N1 B5, N2 B6 · Cada capa registra lo suyo y cada módulo el suyo. | `NotificationsRegistration.cs` | La app arranca y resuelve los servicios con y sin el módulo. |  |
| ☆ [Librería antes que código propio](../../rules/duplicacion.md) | No | Cursor, turnos, correo y trabajos programados ya están resueltos en el proyecto con sus librerías. |  |  |  |

## 10. Cierre

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Pruebas que pueden fallar](../../rules/tests.md) | Sí | T47 · Todas las tareas · Cada regla con su prueba antes del código. | `NoticeHistoryWriterTests.cs` | Cada caso AV tiene una prueba que falla si se quita la regla. |  |
| ★ [Manual y documentación](../../rules/documentacion.md) | Sí | T48 · N1 F2, N2 y N3 · Avisos, Configuración y la página nueva de Automatizaciones con su «Para probar». | `avisos.mdx` | El control de manual de GitHub en cada commit. |  |
| ★ [Qué se le muestra a Ezequiel](../../rules/tests.md) | Sí | T49 · Cierre de cada etapa · Aprobar desde otra sesión, recordar, demorar y recibir el resumen en correo local. | `avisos.mdx` | Lista de casos paso por paso, al final y todos juntos. |  |
