# Notificaciones · Plan

**Estado:** pendiente · 26/12/2026. El código arranca cuando avise el coordinador · [spec](spec.md)

**Spec:** [Notificaciones](spec.md) · [Canales](spec-parte-canales.md) · [Decisiones](spec-parte-decisiones.md)

Esta página dice el orden, qué espera de verdad cada etapa y qué falta de otros. Las tareas, con sus archivos y pruebas, están en el plan de cada una: juntos, los cuatro primeros no llegan a 3.000 palabras.

## Qué se entrega primero

| # | Entrega | Qué queda andando | Espera | Migración |
|---|---|---|---|---|
| 1 | [N0 · Período de membresía](etapas/n00-cimientos/plan.md) | quien vuelve a una organización empieza de cero. Lo usan Soporte y la separación de bases | nada | sí, chica |
| 2 | [N1 · Preguntar](etapas/n01-bandeja/plan.md) (B1 y B2) | «¿qué avisos tengo?» y «¿qué quedó sin aprobar?» | la primera entrega de la base común de IA | no |
| 3 | [N1 · Historial](etapas/n01-bandeja/plan.md) (B3 a B9, F1 a F3) | «se aprobó tu solicitud», y encontrarla después | 1, Carpetas y K1 en `main`, y el tablero aprobado | sí |
| 4 | [N2 A · Recordatorios](etapas/n02-escalamientos/plan.md) | «recordame mañana a las 9» | 3 | sí |
| 5 | [N2 B · Demoras](etapas/n02-escalamientos/plan.md) | «avisame si una aprobación se demora dos horas» | 3 | sí |
| 6 | [N3 A · Cómo lo recibo](etapas/n03-correo/plan.md) | un correo por día y «¿por qué no me llegó?» | 5 | sí |
| 7 | [N3 B · Qué salió](etapas/n03-correo/plan.md) | entregas, revisión y remitentes | 6 | sí |

**La primera entrega es 1 y 3,** con 2 apenas esté la base. La 1 puede salir ya y no choca con nadie. La 4 y la 5 van a la par, con dos chats. Con eso se contestan las tres preguntas que pidió Ezequiel.

## Qué espera de verdad cada etapa

| Etapa | Estaba escrito | Espera de verdad | Por qué |
|---|---|---|---|
| **N0** Período | etapa 10 y Módulos | **nada** | es una columna en una tabla que existe. No manda nada ni usa la nube |
| **N1** Historial | N0 entera y H01 a H07 | N0 | cada novedad se guarda con su período. H01 ya está hecho; H02 a H09 son para tener dos bases y hoy hay una |
| **N2 A** Recordatorios | N1 y el catálogo de Módulos | N1 | un recordatorio vencido es una novedad. Los mensajes con fecha futura ya funcionan |
| **N2 B** Demoras | ídem | N1 | prender un módulo por organización ya existe. El precio y el cobro no hacen falta para usarlo |
| **N3** Correo | N2 y H07 | N2 B, por el módulo | H07 es el comprobante entre dos bases. Con una, el correo y su registro se guardan juntos |
| **N4** Plantillas, aprobación y aviso al equipo | N3 | N2 B. Solo la parte de correo, N3 | el aviso puntual sale por la campana. Escribir y aprobar no usa correo |
| **N5** Comunicados de Plataforma | N4 y mantenimiento de la etapa 10 | N4, y N3 para el correo | usa sus plantillas y su aprobación. Un comunicado lo escribe una persona: no espera el despliegue |
| **N6** Clientes y campañas | N5 y H09 | N4 y N3 | no usa nada de N5. H09 es compatibilidad entre dos bases |
| **N7** WhatsApp de la organización | N6, medir consumo en la etapa 10 y los trabajos 11 y 12 | los trabajos 11 y 12, y N2 B. Las campañas, N6. Mandar de verdad, la aprobación de Meta | tocan los mismos envíos. Medir hace falta para habilitar, no para programar |
| **N8** Varios pasos y empresas | N7 | N4 | amplía las reglas de N2 y usa la aprobación de N4. WhatsApp es un canal más de un paso |
| **N9** Que un sistema dispare una regla | N8 | N4 | necesita una regla aprobada. Sus lecturas y borradores ya se repartieron |
| **N10** Otros sistemas | N9, KAN-476 y KAN-477 | N8 para recibir hechos. KAN-476 y KAN-477, para ir a buscarlos | recibir algo firmado no usa esos conectores |
| **N11** Otros canales | N4, N6 y N8 | N3 y N4 para el navegador y la app. Cuenta y costo de un proveedor, para SMS, teléfono y chat | el navegador no necesita proveedor pago |
| **N12** Resultados e incidencias | N9, N10 y N11 | incidencias, N2 B. Resultados, N3 B. Guardia ante caída total, el monitor de la etapa 10. El cierre, todo | cada parte usa lo suyo |

**Lo único que de verdad espera el despliegue:** el monitor que avisa cuando se cae todo (N12), y probar en destino WhatsApp, correo y carga. Nada de eso frena programar.

**Después de N4** se puede ir a la par con N5, N6, N8 y N9. No más de dos migraciones abiertas a la vez.

**Lo que esperan dos temas sueltos:** el historial de bajas de cuenta, el [trabajo 2](../trabajos-de-fondo/10-tareas-de-plataforma/job-02-bajas-y-retenciones-por-rabbitmq.md); el aviso de credencial por vencer, el [trabajo 10](../trabajos-de-fondo/10-tareas-de-plataforma/job-10-integraciones.md). Entran como un origen más, sin mandar dos veces.

## Cómo se trabaja

Vale para todas las etapas, así no se repite en cada una:

- **Contrato, back y front a la par.** La ruta entra con su servicio, sin respuestas 501.
- **Cada tarea** termina con su prueba dirigida y el build. Las suites, una vez, en la revisión de «Código listo». El E2E, la galería y el recorrido, una vez, en «Verificada».
- **Cada tabla:** filtro, RLS, retención, inventario de almacenamiento, guarda de datos personales y una sola migración por entrega.
- **Cada entrega sale con sus canales,** su ayuda en es y en, y sus preguntas. Sin eso no se da por terminada.
- **Se prueba romperla:** permiso quitado a mitad de camino, otra organización, el período anterior, dos copias, dos versiones, doble toque, dos pestañas, módulo apagado y organización suspendida.
- **Cada etapa de N4 en adelante se rehace** contra el código cuando le toca, como se hizo con las primeras cuatro. Hasta entonces, sus archivos y nombres son una previsión.
- **Al cerrar,** lo que quedó andando pasa a la [ficha](../../features/notificaciones.md) y al manual, y la carpeta de la etapa se borra.

## Qué necesito de otros

| De quién | Qué | Para |
|---|---|---|
| Base de IA | un requisito para acciones **de la propia persona en Empresa, sin permiso**. Hoy `AssistantActionRequirement` tiene Personal, Organización, Empresa y Plataforma, y ninguna sirve para «mi recordatorio» | los botones de N2 y N3 |
| Base de IA | que una lectura que vale en los tres accesos pueda nombrar una pantalla por acceso | `my_notices` |
| Quien arregle errores sueltos | [el Asistente no contesta los pendientes](spec-parte-canales.md#un-error-de-hoy) si hay una aprobación esperando | ya |
| Carpetas y K1 | estar en `main`: tocan el menú, el marco y los avisos en vivo | entrega 3 |
| Módulos | cómo se declara un módulo para poder venderlo. No frena | entrega 5 |
| Coordinador | `etapas.mjs`: **N0 es el período de membresía,** así que la fila `MEMBRESIA` sobra; N1 y Soporte S1 esperan N0, y lo demás, lo de la tabla de arriba. `plan-de-desarrollo.md` y los enlaces a lo que se retiró | que el conductor acepte los planes |

**Lo que dejo:** el período a Soporte S1 y a H07; dónde guardar una novedad a Módulos y Soporte. `my_notices`, que la base usa de ejemplo, la escribo yo en B1.

## Dónde se puede chocar

| Archivos | Con quién | Cómo se evita |
|---|---|---|
| `Member.cs` y sus altas | nadie hoy | va primero y solo |
| `NotificationService.cs`, `LiveNotice.cs` | K1, Módulos y Soporte, que suman su tipo | los valores nuevos, al final. K1 antes |
| `FormApprovalService.cs` y el reporte de respuestas | Carpetas | después de Carpetas |
| Menú: `navigation/business.ts`, «Más» | todos | una entrada: «Avisos» |
| `PlatformSettings` | Módulos primero | los 90 días pasan ahí después |
| Migraciones y su foto del modelo | todos | dos abiertas como mucho. La segunda se rehace |

## Riesgos

- **Que el historial quede vacío** donde no se usan aprobaciones. Se mira a la semana de usarlo, y se suman las novedades que ya están dibujadas.
- **Que las reglas aburran.** Un aviso por solicitud y persona, y pausar a mano.
- **Que la demora máxima de RabbitMQ no llegue a un año.** Se prueba en N2 antes de escribir.
- **Tickets de otras áreas sobre lo mismo.** Mirarlos al arrancar N3 y N7: KAN-81 (telemetría), 531 (aviso al equipo), 760 y 761 (relectura), 764 (vaciado), 825 (reactivación), 826 (presupuesto), 830 y 849 (aprobación y demora) y 860 (carga de WhatsApp).

## Decisiones para Ezequiel

Las pregunta el coordinador, de a una. Ninguna frena.

1. **¿La pantalla de Avisos queda así?** Es la aprobada en diciembre, con el menú de hoy y solo lo que va a existir en la primera entrega. Hay que mirar [`NT1-Avisos`](diseno.md#lo-que-hay-que-aprobar) y su par de celular. **Recomiendo que sí.**
2. **¿Cada uno puede pedir «avisame si se demora» para sí?** Martín lo pide desde Mis recordatorios o por el chat, sin pasar por quien administra. Avisarle a un equipo sigue siendo de quien administra. Hay que mirar [`NT2-Demora`](diseno.md#lo-que-hay-que-aprobar). **Recomiendo que sí.** Es para la segunda etapa.
3. **¿Cuánto se guarda el historial?** Lucía busca en mayo una aprobación de diciembre. Con 90 días ya no está en Avisos, aunque la solicitud sigue en Formularios. **Recomiendo 90 días,** que es lo que dura hoy la marca de leído. Después se cambia desde Plataforma.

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
| `verificacion.md` | los casos ya estaban en cada etapa. Los diez del cierre y la prueba de carga, en [N12](etapas/n12-operacion/spec-parte-guardia-e-incidencias.md#los-diez-casos-del-cierre) |
| `diseno/`, cinco archivos | [diseño](diseno.md) |
| N0 a N3 | rehechas |
| N4 a N12 | igual en lo decidido, sin lo repetido y con lo que esperan de verdad |

**Lo que falta para bajar a la mitad otra vez.** Los nueve `plan.md` de N4 a N12 no sirven hasta que les toque: nombran archivos y pruebas de hace un mes. No tienen ninguna decisión que no esté en su spec. No los borro porque `planes.test.mjs` y `alinear-etapas` exigen las trece parejas. Si el coordinador deja que una etapa lejana tenga solo su spec, se retiran. Lo mismo con las tres fichas que cuentan lo que todavía no existe (`notificaciones-comunicaciones`, `-integracion` y `-entrega`, 12.600 palabras): las nombra el menú del sitio.
