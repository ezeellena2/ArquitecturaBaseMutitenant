# Bot de desarrollo: un ticket de KAN hasta su PR, con agentes en GitHub Actions

> Premisas · 🔴 0 · 🟡 0

_Fecha de origen · 2026-11-29_

**Estado:** en curso · [KAN-809](https://ezequielellena0003.atlassian.net/browse/KAN-809). El orquestador y los tres workflows ya están publicados en main. Verificar lo pendiente de configuración remota en T5. Para T6 elegir un ticket simple todavía abierto. KAN-37 ya finalizó. La publicación de los archivos no acredita activación ni piloto.

Es la [decisión 299](../formularios/hoja-de-ruta.md): el bot que ArquitecturaBase diseñó y armó el
2026-11-29 (BD1 a BD10 y su ADR 0035), traído a este repo sin esperar sus pilotos. Las fuentes se leyeron de
`../ArquitecturaBase` con `git show origin/main` (`549f5e24`): el plan `docs/plans/herramientas/bot-de-desarrollo.md`, el ADR 0035,
la guía `bot-de-desarrollo.md`, `.github/bot/` y los workflows `bot-*.yml`. No es una etapa del producto: es una
herramienta de desarrollo.

## Cómo queda

```text
Ticket de KAN (una Tarea o un Error), lo mueven las personas y el bot
  Tareas por hacer → Para el bot → Plan por aprobar → En curso → En revisión → Finalizada
                     el usuario     el bot dejó        el usuario    el bot abrió   un chat probó la rama
                     lo pide        el plan            lo aprueba    los PR         y una persona unió el PR

Subtareas, las mueve el bot
  Tareas por hacer → En curso → En revisión → Finalizada
                     programa    revisa y       verifica
                                 arregla
```

1. **Planificar.** El usuario pasa el ticket a «Para el bot». Jira dispara `bot-planificar.yml`; el planificador lee el
   ticket, el código y las reglas, comenta el plan y crea una subtarea por corte (del back o del front, con `riesgo` si
   toca datos, permisos o efectos fuera del sistema). El ticket queda en «Plan por aprobar».
2. **Freno 1.** El usuario lo aprueba pasándolo a «En curso», o lo devuelve a «Para el bot» con un comentario.
3. **Programar.** `bot-programar.yml` corre una subtarea por corrida: programador con TDD, revisor, hasta dos vueltas
   del arreglador y verificador. Todo en la rama `bot/KAN-<n>`. Al terminar abre un PR por repo que cambió.
4. **Freno 2, la prueba a mano, antes de unir** (abajo). Si anda, sigue el freno 3; si no, el ticket vuelve a «Para el
   bot» con lo que falló.
5. **Freno 3, unir.** Con el CI del PR en verde, una persona lo revisa, lo une y pasa el ticket a «Finalizada».

## Lo que se trae igual

- **Los agentes** (BD2, BD7): cada uno es Claude Code sin pantalla (`claude -p`, versión fija), con Opus 5.5, un tope de
  turnos, sólo las herramientas de su rol y un resumen con esquema. Arrancan de cero: lo que pasa de uno a otro queda en
  la rama, el plan y Jira.
- **Los frenos 1 y 2** (BD1), las columnas «Para el bot» y «Plan por aprobar» (BD5) y las dos vueltas de arreglo (BD6).
- **La suscripción del usuario** (BD9): el token de `claude setup-token`. Las reglas de Jira disparan sólo si la tarjeta
  la movió el usuario.
- **Jira con el token del usuario** (BD10): cada comentario empieza con «[Bot de desarrollo]».
- **Ningún agente junto a una credencial** (ADR 0035 de allá): «Bot · Programar» en tres trabajos en máquinas
  distintas (`elegir`, `trabajar` y `entregar`), los sobres sellados con AES-GCM porque los registros son públicos, la
  rama como paquete de git, lo anotado aplicado sólo si la política del paso lo permite, y la App de GitHub sin el
  permiso Workflows.
- **Los topes:** hasta 8 subtareas por ticket, una corrida por subtarea y un ticket programándose por vez.

## Lo que se adapta

Decisiones técnicas; se avisan y no frenan.

| # | Tema | En ArquitecturaBase | Acá |
|---|---|---|---|
| A1 | Jira | AB, con sus ids | KAN, con los ids leídos con el conector el 2026-11-29: «Tareas por hacer» 10000, «En curso» 3, «En revisión» 10002 y «Finalizada» 10001; transiciones globales 11, 21, 31 y 41; Subtask 10002 y Error 10006. En `config.mjs` ya figuran «Para el bot» (10011) y «Plan por aprobar» (10012). Revalidar en T5 antes de cambiar nada. El estado del bot va en la propiedad `kan-bot` |
| A2 | Repos | `ArquitecturaBase` y su front | `ArquitecturaBaseMutitenant` y `ArquitecturaBaseMutitenantFront`, públicos (decisión 298). La rama se llama igual en los dos |
| A3 | El control de integración | `deploy.yml` en modo ticket, la marca `bot/suite-completa` y `bot-seguimiento.yml` | El CI de cada PR (`ci.yml`, el trabajo `build-and-test`). El del front ya prueba contra la rama del back con el mismo nombre. Sin marca propia ni seguimiento: la regla de `main` de la decisión 298 pide el PR aprobado y ese CI en verde |
| A4 | El contrato | Lo prueba la suite de los dos repos | Si el back cambia `docs/contracts/` y ninguna subtarea toca el front, el bot no abre los PR y frena con `bot-trabado`: el `contracts:check` del front de `main` quedaría en rojo. El planificador ya lo sabe al partir |
| A5 | Máquinas | Las subtareas del front en Windows, por las capturas | Todo en Ubuntu: el front no tiene capturas de referencia y su CI corre en Ubuntu |
| A6 | Verificador | Las suites rápidas enteras | Lo que pide `AGENTS.md` al terminar una tarea: el build sin advertencias, el formato y el test dirigido; en el front, `tsc -b`, el lint y `vitest related` de lo tocado. El PR selecciona pruebas. La suite completa de la rama se ejecuta aparte en GitHub según las reglas de cierre. |
| A7 | Programador | TDD y commits con la clave | Conservar revisión previa y `Jira: KAN-<n>`. Verificar por commit de producto la prueba, el manual o la justificación `QA-interno:` según [las reglas](../../../AGENTS.md) |
| A8 | Revisor | Liviano o a fondo | Liviano: las listas de los tres cazadores. A fondo, con `riesgo`: además, el adversarial de su tema (datos, permisos, efectos o aislamiento) |
| A9 | Lo que no se empuja | `.github/`, `.claude/` y cualquier `CLAUDE.md` | Además `.agents/` y el `AGENTS.md` de la raíz, que acá es lo que allá es el `CLAUDE.md`. Un `CLAUDE.md` nuevo que dice sólo `@AGENTS.md` sí entra: es el puntero que `HarnessTests` pide en cada carpeta nueva |
| A10 | Tableros | `docs/design` del front | El pedido del planificador aún remite a `docs/design/lienzo`. Antes de incluir front, contrastar el Estudio vigente y devolver lo que no tenga tablero aprobado |
| A11 | Pruebas del bot | Un paso de `deploy.yml` | Su propio workflow, `bot-pruebas.yml`, que corre `node --test .github/bot/tests/*.test.mjs` sin red ni modelo |
| A12 | Acciones de GitHub | Por etiqueta | Fijadas por commit, como en `ci.yml` |

## Lo que hace y lo que no

- **Toma tickets sueltos de KAN** (una Tarea o un Error), **nunca una etapa**: las etapas siguen con el conductor
  (`etapa.js`), como dice `AGENTS.md`. Si una tarea del plan de una etapa cubre el ticket, el planificador lo devuelve
  diciendo cuál.
- **Reserva antes del piloto.** El bot coordina su propia cola. No se comprobó que participe en la reserva local de [tickets](../../../.agents/skills/ticket/SKILL.md). Verificar responsable, rutas y PR de ambos repos antes de asignar y antes de escribir. Si otro chat lo tomó o no se puede asegurar la exclusividad, detener T6. Mantener la revisión humana del cambio completo.
- **Migraciones:** si `main` sumó una migración mientras el bot trabajaba, el PR se pone al día y la del bot se regenera
  ([migración](../../guides/migracion.md)) antes de unirlo. El piloto va con un ticket sin migración.
- **El cupo:** gasta de la misma suscripción que los chats y el bot no puede leerlo desde Actions. Antes de pasar una
  tarjeta a «Para el bot» se mira, con la regla de `AGENTS.md` (85 % y 95 %).
- **`AGENTS.md` no cambia** hasta que el bot ande: la fila de su tabla va después del piloto.

## La prueba a mano, antes de unir

Antes de E10 probar la rama antes de unir, según lo decidido el 29/11. Para T6, sin pantalla, comprobar pruebas y controles del PR y respetar el cierre vigente. Si en otra entrega hay pantalla, seguir el [paso 3 de tickets](../../../.agents/skills/ticket/SKILL.md) sobre las ramas `bot/KAN-<n>` en copia aislada. Al llegar E10 revisar la verificación en dev. La publicación del bot no habilita Azure.

## Lo que hace el usuario

Ningún secreto pasa por un agente ni queda en el repo. Qué se carga y dónde está en la
[guía](../../guides/bot-de-desarrollo.md#lo-que-necesita-para-andar). Quién lo hace:

- **El usuario:** la App de GitHub en los dos repos, los cuatro secretos y el token fino de las reglas de Jira, que pega
  él en la pantalla de Jira.
- **Con autorización**, verificar la App, las variables, la protección de rama, los estados y las reglas existentes antes de completar faltantes. Evitar duplicar columnas o disparos. Solo el titular carga secretos.
- **Antes de activar**, comprobar la configuración de T5 sin leer valores secretos. Mantener los tres frenos y el alcance de [ADR 0073](../../decisions/0073-bot-de-desarrollo-en-github-actions.md) y contrastar las [automatizaciones de Jira](../../operations/jira.md).

En T6 elegir un ticket todavía abierto sin reserva incompatible, corroborarlo al asignar y antes de escribir. Comprobar en una ejecución autorizada que el flujo usa las versiones fijadas. Para pantallas posteriores consultar primero los manifiestos del Estudio. El piloto de back no acredita el flujo de front.

### Casos de T6 tomados del piloto de origen

Contrastar la revisión final del cambio completo, la asignación a la cuenta de servicio y la reanudación con comentarios del [orquestador de origen](https://github.com/ezeellena2/ArquitecturaBase/tree/5407226e8/.github/bot) con los permisos y reglas locales. Solo tareas simples del piloto. Verificar ticket no asignado, repositorio equivocado, entrega repetida, rechazo, CI fallido y apagado. Reanudar sin repetir subtareas ni obedecer instrucciones de comentarios que amplíen el alcance. [Si cambia main](https://github.com/ezeellena2/ArquitecturaBase/commit/a2ff4949f), comprobar el conjunto actualizado y los dos contratos antes de presentar el PR. No trasladar a un chat el manejo de ramas del bot.

## Costo

El consumo de la suscripción, los minutos de Actions y el costo de referencia informado por el modelo son conceptos distintos. Antes de autorizar T6 revisar disponibilidad y límites. Medir solo lo que pueda comprobarse, sin extrapolar precios de origen.

## Tareas

| # | Qué | Quién | Estado |
|---|---|---|---|
| T1 | Este plan y el tercer freno decidido | El usuario | Hecha el 2026-11-29: probar la rama antes de unir |
| T2 | El orquestador en `.github/bot/` con sus tests, adaptado según A1 a A12 | Claude, con TDD | Hecha el 2026-11-29: 103 tests en verde |
| T3 | Los workflows `bot-planificar.yml`, `bot-programar.yml` y `bot-pruebas.yml` | Claude | Hecha el 2026-11-29 y publicada |
| T4 | La [guía](../../guides/bot-de-desarrollo.md), la [decisión 0073](../../decisions/0073-bot-de-desarrollo-en-github-actions.md) y las reglas de su carpeta | Claude | Hecha el 2026-11-29 |
| T5 | Verificar configuración remota sin leer valores ni disparar el bot | Titular y responsable autorizado | En curso. El registro del 29/11 menciona dos estados, dos variables, la App instalada en ambos repos y dos reglas de Jira guardadas deshabilitadas. Comprobar vigencia, los cuatro secretos, protección de `main` y autorización de las reglas. Al copiarse no conservaron el encabezado oculto. Si falta, el titular carga el token limitado al repositorio y al disparo de Actions. |
| T6 | El piloto con un ticket chico de KAN, del back, sin pantalla ni migración, con `bot-piloto` (frena después de cada subtarea) | El usuario y Claude | Pendiente |
| T7 | La fila del bot en `AGENTS.md` y este plan retirado | Claude, después del piloto | Pendiente |

## 1. Qué es

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Qué resuelve y para quién](../../rules/documentacion.md) | Sí | T6-alcance · Verificar un ticket simple de back hasta el PR | `steps.mjs` | Pausar tras cada subtarea y conservar aprobación humana. |  |
| ★ [Qué queda afuera](../../rules/capas-y-flujo.md) | No | Sin etapas, migraciones ni pantallas en el piloto. |  |  |  |
| ★ [Qué puede fallar](../../rules/result-y-errores.md) | Sí | T6-freno · Simular interrupción y reanudación | `steps.test.mjs` | No duplicar rama ni subtarea. |  |

## 2. Módulo

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Va en el núcleo o es un módulo](../../rules/modulos.md) | No | Es una herramienta de desarrollo fuera de la aplicación. |  |  |  |
| ★ [Se quita sin romper nada](../../rules/modulos.md) | Sí | T5-retiro · Comprobar desactivación del disparo | `workflows.test.mjs` | La vía manual sigue disponible. Nunca figura en Claude ni Asistente del producto. |  |
| ★ [A quién necesita y quién lo necesita](../../rules/modulos.md) | Sí | T5-vinculos · Confirmar repos, estados y variables | `config.mjs` | Los identificadores corresponden a KAN. |  |
| ☆ [Se prende por organización](../../rules/modulos-habilitados.md) | No | No se ofrece a organizaciones ni consume módulos. |  |  |  |
| ☆ [Podría separarse como servicio](../../rules/capas-y-flujo.md) | No | Ya se ejecuta en Actions, separado del producto. |  |  |  |

## 3. Datos y seguridad

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [De quién es cada dato](../../rules/multitenancy.md) | Sí | T5-datos · Limitar el intercambio a la tarea autorizada | `handoff.test.mjs` | Un sobre ajeno se rechaza. |  |
| ★ [Permisos](../../rules/permisos.md) | Sí | T5-acceso · Comprobar permisos de la App y acciones permitidas | `journal.test.mjs` | Denegar escritura fuera del alcance. |  |
| ★ [Base y migración, con dos versiones a la vez](../../rules/persistencia-ef.md) | No | El bot no modifica la base del producto. |  |  |  |
| ★ [Datos personales, exportar, baja de la cuenta y fin de la membresía](../../rules/datos-personales.md) | No | Sin cuentas de clientes. Usar un ticket sin datos personales. |  |  |  |
| ★ [Auditoría](../../rules/auditoria.md) | Sí | T6-rastro · Vincular ticket, rama y PR | `git.test.mjs` | Verificar la clave en cada commit. |  |

## 4. Reglas del negocio

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Validaciones y errores](../../rules/validacion.md) | Sí | T6-error · Simular plan incompleto | `steps.test.mjs` | Detener y explicar el motivo. |  |
| ★ [Dos personas a la vez y no repetir](../../rules/concurrencia.md) | Sí | T6-reserva · Descartar cruces antes de asignar y escribir | `ticket.mjs` | Una reserva incompatible impide avanzar. |  |
| ☆ [Fechas, montos, monedas, teléfonos e identificación fiscal](../../rules/fechas-y-zonas.md) | No | Sin formatos de negocio en el piloto interno. |  |  |  |
| ☆ [Límites que se cambian en pantalla](../../rules/validacion.md) | No | Topes técnicos del orquestador, sin oferta comercial. |  |  |  |

## 5. Pantallas

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Diseño aprobado](../../rules/documentacion.md) | No | Se excluyen tareas con pantalla en T6. |  |  |  |
| ★ [Textos y traducciones](../../rules/textos-y-traducciones.md) | No | Sin textos del producto en esta entrega. |  |  |  |
| ★ [Paginado, búsqueda y filtros](../../rules/paginado-y-busqueda.md) | No | No crea consultas ni listas de la aplicación. |  |  |  |
| ★ [Celular y accesibilidad](../../rules/tests.md) | No | Sin interfaz propia ni navegación móvil. |  |  |  |
| ☆ [Marca](../../rules/integrarse-con-lo-comun.md) | No | El flujo interno no utiliza marca de cliente. |  |  |  |
| ☆ [Inicio](../../rules/integrarse-con-lo-comun.md) | No | No se agrega acceso al Inicio del producto. |  |  |  |
| ☆ [Ver cambios sin recargar](../../rules/concurrencia.md) | No | El estado se consulta en Jira y GitHub. |  |  |  |

## 6. Avisos

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Campana y «Para resolver»](../../rules/integrarse-con-lo-comun.md) | No | El seguimiento corresponde al ticket, fuera del Centro. |  |  |  |
| ☆ [Correo](../../rules/emails.md) | No | Sin correo propio para la tarea. |  |  |  |
| ☆ [WhatsApp](../../rules/integrarse-con-lo-comun.md) | No | WhatsApp no es canal de control del bot. |  |  |  |
| ☆ [Recordatorios y demoras](../../rules/trabajos-de-fondo.md) | No | Sin recordatorios ni programación de avisos. |  |  |  |

## 7. IA

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Preguntar](../../rules/capas-y-flujo.md) | No | No es una fuente consultable del Asistente. |  |  |  |
| ★ [Pedir que lo haga](../../rules/capas-y-flujo.md) | No | No delegar acciones del repositorio al asistente de clientes. |  |  |  |
| ★ [Ícono en la pantalla](../../rules/capas-y-flujo.md) | No | No se incorpora un control a la interfaz. |  |  |  |
| ★ [Usarlo desde Claude u otra IA](../../rules/integrarse-con-lo-comun.md) | No | La aprobación y el disparo pertenecen al flujo interno de Jira. Ningún rol de cliente recibe vista ni herramienta. |  |  |  |
| ★ [Ayuda](../../rules/documentacion.md) | No | La guía interna cubre al equipo de desarrollo. |  |  |  |
| ★ [MCP](../../rules/api-http.md) | No | No publicar el orquestador como capacidad MCP. |  |  |  |
| ☆ [Por WhatsApp](../../rules/permisos.md) | No | No se aceptan aprobaciones del piloto por mensajería. |  |  |  |
| ☆ [Reportes](../../rules/paginado-y-busqueda.md) | No | El costo técnico del ensayo queda en la revisión interna. |  |  |  |

## 8. Por detrás

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ☆ [RabbitMQ](../../rules/rabbitmq.md) | No | El orquestador usa workflows, sin cola de aplicación. |  |  |  |
| ☆ [Hangfire](../../rules/trabajos-de-fondo.md) | No | No requiere trabajos del servidor de producto. |  |  |  |
| ☆ [Caché en Redis](../../rules/cache.md) | No | No comparte estado mediante Redis. |  |  |  |
| ☆ [Cuotas](../../rules/cuotas.md) | Sí | T6-cupo · Comprobar presupuesto antes de asignar | `config.mjs` | Respetar los límites de agentes y subtareas. |  |
| ☆ [Archivos](../../rules/archivos.md) | Sí | T6-paquete · Verificar traspaso entre pasos | `handoff.test.mjs` | Rechazar un paquete alterado. |  |
| ☆ [Formularios](../../rules/integrarse-con-lo-comun.md) | No | No se capturan respuestas de formularios. |  |  |  |
| ★ [Paneles de Plataforma, si hay trabajos](../../rules/trabajos-de-fondo.md) | No | Los trabajos se observan en GitHub Actions. |  |  |  |
| ★ [Registros](../../rules/logs.md) | Sí | T5-registros · Revisar salidas con datos ficticios | `agent.test.mjs` | No revelar secretos en registros públicos. |  |
| ★ [Volumen y varias copias](../../rules/rendimiento.md) | Sí | T6-cola · Verificar dos solicitudes simultáneas | `steps.test.mjs` | Solo un ticket se programa por vez. |  |

## 9. Código

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Capas](../../rules/capas-y-flujo.md) | No | No se modifica ninguna capa de la aplicación. |  |  |  |
| ★ [SOLID y responsabilidades](../../rules/capas-y-flujo.md) | Sí | T6-roles · Separar planificación, ejecución y revisión | `prompts.test.mjs` | Cada rol recibe su tarea. |  |
| ★ [Patrones y piezas que ya existen](../../rules/duplicacion.md) | Sí | T6-reuso · Mantener el flujo existente | `bot.mjs` | Probar con dobles de Jira y GitHub. |  |
| ★ [Inyección de dependencias](../../rules/capas-y-flujo.md) | No | No incorpora servicios al contenedor del producto. |  |  |  |
| ☆ [Librería antes que código propio](../../rules/duplicacion.md) | No | Sin dependencias nuevas para verificar el flujo publicado. |  |  |  |

## 10. Cierre

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Pruebas que pueden fallar](../../rules/tests.md) | Sí | T6-pruebas · Comprobar pausa y duplicados | `steps.test.mjs` | Ejecutar la batería local sin proveedor al iniciar T6. |  |
| ★ [Manual y documentación](../../rules/documentacion.md) | Sí | T7-guia · Tras piloto revisar guía y entrada de agentes | `bot-de-desarrollo.md` | Documentar solo el recorrido comprobado. |  |
| ★ [Qué se le muestra a Ezequiel](../../rules/tests.md) | Sí | T6-demo · Mostrar ticket, pausas y PR | `bot-programar.yml` | Sin integración automática ni credenciales visibles. |  |
