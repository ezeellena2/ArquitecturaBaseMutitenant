# Trabajos de Plataforma (spec)

**Estado:** pendiente · Un solo desarrollo para los dos paneles, el de trabajos automáticos ([decisión 319](../../formularios/hoja-de-ruta.md#decisiones-del-traspaso-22)) y el de colas. Contrastada con `main` `1b65a1791` el 27/12/2026. Los pasos están en el [plan](plan.md).

Sigue en cuatro partes:
- [catálogo](spec-parte-catalogo.md): el nombre y el para qué de cada trabajo y cada función;
- [canales](spec-parte-canales.md): qué se puede pedir por cada uno, con quién, y las preguntas con que se cierra;
- [contrato y datos](spec-parte-contrato.md): ejemplos, campos, errores y tablas;
- [casos de una organización](spec-parte-casos.md): las entregas 3 y 4.

## En una mirada

Un operador entra a **Administración → Trabajos** y encuentra dos vistas.

| Vista | Qué contesta |
|---|---|
| **Horarios** | Qué corre solo, cómo terminó la última vez y cuándo vuelve a correr |
| **Qué está trabado** | Qué se frenó, desde cuándo, a cuántos les pega y qué hacer |

| Entrega | Qué se puede hacer | Espera |
|---|---|---|
| **1 · Ver** | Las dos vistas y las mismas preguntas en el Asistente de Plataforma. No cambia qué corre ni cuándo | El punto 7 cerrado. K1 y Carpetas ya están en `main` |
| **2 · Cambiar** | Cambiar el horario de los trabajos 7, 8 y 14, frenarlos y correrlos ahora. Los demás se suman de a uno | La 1 |
| **3 · Casos de una organización** | Elegir una organización con un motivo y ver qué tiene trabado | La 1 y el trabajo 12 en `main` |
| **4 · Intervenir** | Tomar un caso, conciliar un resultado dudoso y volver a pedir un borrado | La 3 |

**Por WhatsApp y desde su propio Claude, un operador todavía no recibe respuesta:** queda preparado, y lo habilita la Base de IA solo para preguntar.

## Qué leer

1. **Lo que ya existe:** [Hangfire](../../../architecture/hangfire.md), [RabbitMQ](../../../architecture/rabbitmq.md), el [inventario de trabajos](../../../architecture/trabajos-de-fondo.md) y las [limpiezas](../../../architecture/limpiezas-y-retencion.md).
2. **Decisiones:** [0042](../../../decisions/0042-operadores-de-plataforma.md) (operadores), [0060](../../../decisions/0060-dos-versiones-conviven.md) (dos versiones), [0061](../../../decisions/0061-nadie-da-lo-que-no-tiene.md) (nadie da lo que no tiene), [0068](../../../decisions/0068-acciones-del-asistente.md) y [0074](../../../decisions/0074-ia-integral-reportes-y-mcp.md) (IA), [0076](../../../decisions/0076-mensajeria-y-trabajos-programados.md) y [0083](../../../decisions/0083-transporte-rabbitmq.md) (trabajos y mensajes).
3. **Fichas:** [trabajos de fondo](../../../rules/trabajos-de-fondo.md), [permisos](../../../rules/permisos.md), [persistencia](../../../rules/persistencia-ef.md), [módulos](../../../rules/modulos.md), [fechas](../../../rules/fechas-y-zonas.md), [rendimiento](../../../rules/rendimiento.md) y [textos](../../../rules/textos-y-traducciones.md). En la 2, además, [guardado](../../../rules/guardado.md), [concurrencia](../../../rules/concurrencia.md) e [idempotencia](../../../rules/idempotencia.md).
4. **Código para copiar:** `PlatformAuditController` y `PlatformAuditService`, `PlatformSecurityReadSource`, la migración `PlatformOperatorIntegrationPermissions` y, en el front, `SecurityAuditPage.tsx`.
5. **Cómo declara un área lo suyo para la IA:** `ia-base-comun/spec-parte-declaracion.md`, de la Base de IA. Las consultas y el ícono esperan su E1. El reporte y el cambio preparado, su E4.
6. **Referencia:** `ScheduledJobsSettingsService` de ArquitecturaBase, para guardar por revisión y ejecutar aparte.

## Qué se construye

### Un solo lugar

Una entrada en el menú, **Administración → Trabajos**, y adentro el selector de dos vistas que ya usa la app en Chats («Clientes | Internos»). Las pantallas de Horarios son las 13 parejas JP1 aprobadas, con [unos cambios](#pantallas). El tablero técnico `/ops/hangfire` sigue de solo lectura.

Las dos vistas dicen lo mismo arriba: «1 trabajo y 3 funciones requieren atención». Así se sabe a la mañana si salió todo bien. En Inicio, «Para resolver» suma arriba el grupo Trabajos, con un renglón: lo más urgente y cuántas cosas más hay. Sin nada, desaparece.

### Permisos

| Permiso | Qué deja hacer | Nace en | Segundo factor |
|---|---|---|---|
| `platform.jobs.read` | Ver las dos vistas, el historial y el detalle técnico | 1 | No |
| `platform.jobs.manage` | Cambiar el horario y frenar. Incluye ver | 2 | Sí |
| `platform.jobs.run` | Correr ahora. Incluye ver | 2 | Sí |
| `platform.jobs.inspect` | Entrar al caso de una organización, con motivo. Incluye ver | 3 | No, pero deja su evento |

**Uno solo para ver.** Un trabajo y su cola son la misma pregunta: con dos permisos, alguien vería la mitad. Ninguna vista muestra organizaciones, personas ni contenido. Con una sola organización en WhatsApp se deduce cuál es: se acepta, porque quien mira es un operador.

**Quién lo recibe el primer día.** Ver, quien hoy ve Auditoría, que ya abre el tablero técnico, y quien administra operadores. Los otros tres, solo quien administra operadores, que después los reparte. Cada permiso nace con su primera ruta, nunca antes.

**Cambiar alcanza, en los hechos, para correr:** quien guarda un horario puede ponerlo para dentro de un minuto. Se acepta y queda en Auditoría.

### Las mismas palabras

Una sola lista para las dos vistas, el Asistente y el manual. Ninguna otra palabra nombra un estado.

| Palabra | Qué quiere decir | En un trabajo | En una función | ¿Se arregla solo? |
|---|---|---|---|---|
| **Completada** | Terminó y no quedó nada afuera | sin fallas ni restos | — | — |
| **Al día** | No encontramos nada esperando de más | — | nada fuera de plazo | — |
| **Pedida** | Se pidió y todavía no empezó. Solo en la 2 | un «Correr ahora» que espera | — | Sí |
| **En curso** | Está corriendo ahora | tiene su bloqueo tomado | — | — |
| **Reintentando** | Falló y el sistema vuelve a probar | — | espera su próximo intento | Sí |
| **Parcial** | Una parte falló o no entró en el tiempo | falló una organización o se agotó el tiempo | — | Sí, la próxima vez |
| **Omitida** | No corrió, y dice por qué | la anterior seguía, el proceso está apagado en esta copia o las claves de esta copia no coinciden | — | Salvo que no coincidan las claves |
| **Demorada** | Tendría que haber pasado y no pasó | no corrió a su hora, o espera hace 10 minutos | no salió, nadie la tomó, se cortó o quedó en pausa | A veces |
| **Falló** | Terminó con error o se acabaron los intentos | la corrida entera | sin más intentos, o no se pudo leer | No |
| **A revisar** | No se sabe si llegó a hacerse. Alguien tiene que comprobarlo | — | resultado dudoso | No |
| **Sin datos** | No hay registro. No quiere decir que esté bien | corrió antes de guardar historial, o sin anotarse | — | — |

**Requieren atención** A revisar, Falló, Demorada, Parcial, lo Omitido porque las claves de esta copia no coinciden y lo que lleva más de una hora En curso o Reintentando. En las dos vistas van primero, en ese orden, y el resto por nombre. Entre las funciones, antes que nada las que nota la gente: un correo que no sale va arriba de un archivo sin borrar.

### Lo que dice además de la palabra

Cada trabajo y cada función traen dos renglones, porque una palabra sola asusta o calla:

- **Mientras tanto:** qué nota la gente. «Nadie lo nota» o «3 personas no recibieron la difusión».
- **Qué hacer:** nada, a quién avisarle o dónde se arregla, con el lugar exacto. En una corrida Parcial: «Nada por ahora. A la próxima vuelve a probar. Si mañana sigue igual, avisale a quien mantiene el servicio».

### Cómo se cruza un trabajo con su cola

Por la **función**: lo que una persona reconoce, como «Archivos» o «Plantillas de WhatsApp». Cada trabajo y cada mensaje declaran la suya en su propio módulo, y una prueba exige que ninguno quede sin función ni textos. El [catálogo](spec-parte-catalogo.md#funciones) tiene las 17.

- La ficha de un trabajo dice de qué función es parte. Si esa función tiene cola, muestra su estado, con el enlace.
- La ficha de una función dice qué trabajo tiene en Horarios. No dice que la va a arreglar.
- Una función sin horario dice «Se hace apenas hace falta».

**La lista sale de lo instalado,** nunca de una cantidad fija. Un trabajo que sale del calendario desaparece solo de Horarios y su función sigue en la otra vista.

### Con qué se contesta «terminó bien»

**Hoy no se puede contestar.** Hangfire dice `Succeeded` cuando el trabajo no lanzó un error, y casi todos anotan en el log la falla de una organización y siguen (`TenantJobRunner.RunEachAsync`). También figura así lo que no hizo nada, por ejemplo con WhatsApp apagado. Y borra las corridas exitosas al día.

**Cada trabajo dice cómo terminó, y se guarda.** `IScheduledJob.RunAsync` pasa a devolver un resultado: cuántas organizaciones o partes fallaron, si quedó trabajo sin hacer, cuánto se procesó y, si no corrió, por qué. Sin eso no compila, así que un trabajo nuevo no puede callarse. Solo es **Completada** si nada falló y nada quedó pendiente.

- Se anota el comienzo y el final, con un tope de 3 segundos. Si no se puede, el trabajo corre igual: la limpieza importa más que el registro.
- Si la copia se apaga a la mitad, la corrida queda abierta. Se ve «En curso» mientras PostgreSQL tenga tomado su bloqueo, y «Falló, se cortó» cuando ya no.
- El calendario adelanta la próxima vez al encolar, no al correr. Por eso se mira si lo encolado empezó: a los 10 minutos es Demorada.
- Una Omitida queda en el historial y reemplaza a la última salvo si esa corrida está en curso o falló. Así se ve cuando las claves de esta copia no coinciden.
- Una corrida con alguna falla queda en rojo también en `/ops/hangfire`, que la guarda 14 días en vez de uno.
- Se guarda **en cuántas** organizaciones falló, nunca en cuáles. Cuál fue queda solo en los registros del servidor, junto al número de la corrida.
- Lo que corrió antes, o en una copia de la versión anterior, dice «Sin datos» con su fecha.

### Qué está trabado

Una fila por cada función que tiene cola: su estado, cuántos, de cuántas organizaciones, desde cuándo y qué hacer. Toma el estado más grave de lo que tiene. Al entrar se ve «Requieren atención». «Todas» suma las que están al día.

- **Cuenta desde cuándo tocaba, no desde cuándo se pidió.** Una baja que vence a los 30 días se pidió hace un mes y toca hoy. Se mira lo de los últimos 30 días. Lo más viejo sin resolver se cuenta al pie: nunca desaparece en silencio.
- **Cada mensaje declara con qué se da por resuelto:** él mismo, otro posterior de su organización, su turno, su difusión o sus archivos. Sin esto, un pedido que ya se rehízo por otro camino seguiría en rojo un mes.
- **Cuatro funciones leen además lo suyo,** porque una cola al día puede tapar un problema: Correos y mensajes, Archivos, Difusiones y Avisos del tope de IA. Si el servidor de correo rechaza la clave, los correos esperan en su tabla y el pedido termina bien. Las otras tres las aprobó Ezequiel el 20/12.
- **En las demás, «Al día» habla de los pedidos,** no de si cada uno llegó a buen fin. La ficha lo dice.
- **Lo resuelto no se guarda,** y se dice.
- **Lo que no se mide se dice:** cuántos mensajes tiene RabbitMQ en cada cola y si otra copia está escuchando.

**El detalle técnico** es para quien mantiene el servicio: qué copia contestó y desde cuándo está prendida, qué colas escucha y una fila por mensaje con problemas, con su función y desde cuándo. El motivo de cada falla está en los registros, y lo dice.

### Cambiar un horario (entrega 2)

Vale lo aprobado para la 319: guardar no ejecuta, y correr ahora es otra acción con otro permiso.

- **Qué se puede.** Los trabajos 7, 8 y 14: todos los días o algunos, a una hora y en una zona. El 7, además, solo a pedido o apagado sin fecha. **El 8 y el 14, una pausa de hasta siete días,** como el 16. Los controles de los demás están en la [matriz por tarea](../../despliegue/10-contrato/plan.md#matriz-por-tarea) y se habilitan de a uno.
- **Por qué no se apagan.** El 8 borra al día la respuesta entera de cada pedido, y ahí van textos de chats sin cifrar. El 14 borra ubicaciones. Apagados sin fecha quedarían para siempre, también los de quien se dio de baja.
- **Manda lo guardado, no el código.** Hoy cada copia repone el horario del código al arrancar y al apagarse (`ScheduledJobCatalogSync`). Por eso primero se publica una versión que **lee** el horario guardado, y en la siguiente se permite **escribirlo**.
- **Cuándo le toca.** El despachador corre si hay un pedido, o si pasó una hora del horario guardado desde la última corrida que terminó. Si no, esa vuelta queda Omitida y el horario se corrige.
- **Antes de guardar** se ven las tres próximas veces. Una hora que se repite corre una vez. Una que no existe corre en la primera hora válida que sigue.
- **Correr ahora** pide motivo y confirmación. El pedido y su mensaje se guardan juntos: si la copia se cae, sale igual. Vence a los 10 minutos. Al empezar se vuelve a mirar que el operador siga activo y con permiso. Si ya estaba corriendo, el pedido queda unido a esa corrida.
- **Todo queda en Auditoría:** quién, cuándo, qué había, qué quedó y por qué.

## Pantallas

| Tablero | Estado | Qué muestra |
|---|---|---|
| `JP1-Tareas`, `JP1-Historial` y otras 11 parejas | Aprobadas el 23/12 en Genérico | Horarios. En la 1 se usan el estado «Solo consulta» y el historial. El resto, en la 2 |
| `ARQ-Horarios` | Aprobado el 26/12 | Horarios en su lugar nuevo, con los cambios de abajo (1) |
| `ARQ-Resumen` | Aprobado el 26/12 | Qué está trabado, para todo el servicio (1) |
| `ARQ-Diagnostico` | Aprobado el 26/12 | Detalle técnico (1) |
| `ARQ-Inicio` | Aprobado el 26/12 | El renglón en Inicio (1) |
| `ARQ-Colas`, `ARQ-Operacion`, `ARQ-Salidas` | Aprobados el 26/12 | Una organización, un caso y los envíos de una difusión (3) |
| `ARQ-Revisar`, `ARQ-Confirmar` | Dibujados, para después | Intervenir (4) |

Cada uno tiene su par `M-` de teléfono, en `docs/design/estudio/ARQ-Trabajos` del front. La aprobación es en Genérico.

**Qué cambia sobre JP1:**
- el lugar y el título: «Trabajos», antes «Tareas automáticas»;
- los nombres, que ahora dicen qué hace cada uno: «Claves de idempotencia» pasa a «Limpieza de respuestas guardadas»;
- el orden;
- una columna con el resultado de la última vez;
- «Falló» donde el historial decía «Fallida»;
- sin candado ni menú ⋮ mientras solo se consulta. En la 2 vuelven, con la columna del modo.

**Estados dibujados:** con problemas, correo caído, todo al día, cargando, error, sin permiso, sin coincidencias y sin datos. Se leen sin depender del color.

## Contrato

Contrato propio de este desarrollo: no espera el K1 de almacenamiento, que no agrega rutas, permisos ni tablas. Todas las rutas son `[Access(Platform)]` con `[HasPlatformPermission]`.

| Ruta | Permiso | Devuelve | Entrega |
|---|---|---|---|
| `GET /api/platform/scheduled-jobs` | read | Todos los trabajos instalados: es un catálogo cerrado y va entero | 1 |
| `GET /api/platform/scheduled-jobs/{id}` | read | Uno, con su para qué, por qué no se puede tocar y su función | 1 |
| `GET /api/platform/scheduled-jobs/runs` | read | Historial por cursor. Filtros `jobId`, `number` y `attention` | 1 |
| `GET /api/platform/stuck-work` | read | Una fila por función | 1 |
| `GET /api/platform/stuck-work/technical` | read | La copia, sus escuchas y lo que tiene problemas, por mensaje | 1 |
| `GET /api/platform/scheduled-jobs/{id}/next-runs` | read | Las tres próximas veces de un horario sin guardar | 2 |
| `PUT /api/platform/scheduled-jobs/{id}` | manage | El horario guardado, su versión y la próxima vez | 2 |
| `POST /api/platform/scheduled-jobs/{id}/runs` | run | 202 con el número de la corrida. `[Idempotent]` | 2 |

Los ejemplos, los campos y los errores están en [contrato y datos](spec-parte-contrato.md). Lo que decide cómo se ve:

- **Si falla una consulta, falla la vista entera.** Nunca se muestra «al día» porque una fuente no contestó.
- **Se actualiza al abrir o con «Actualizar».** Sin refresco automático.
- **Las horas van en la zona de la cuenta de quien mira,** también en el Asistente.

## Datos

Dos tablas nuevas en la base central, esquema `platform`: el historial de corridas (`ScheduledJobRuns`), en la 1, y el horario guardado (`ScheduledJobPolicies`), en la 2. Lo trabado se lee de lo que ya existe.

Ninguna guarda datos personales ni de organizaciones: quién cambió o pidió algo queda en el `SecurityEvent`. Son unas 37 corridas por día y se guardan 90 días. No suma consultas periódicas. Las columnas, los índices y las tres funciones de PostgreSQL están en [contrato y datos](spec-parte-contrato.md#datos).

## Pasos

Están en el [plan](plan.md#entrega-1--ver): contrato, y después back y front a la par.

## Aceptación de contrato

### TR-01 · Terminó a medias

**Cambio.** Agregado

**Prueba.** Tres organizaciones con contadores vencidos y una que falla. Correr el trabajo.

**Resultado exigido.** Las otras dos quedan limpias. La corrida dice Parcial, en 1 organización, en la pantalla, en Inicio, en el Asistente y en rojo en `/ops/hangfire`. No se muestra cuál fue.

### TR-02 · No hizo nada

**Cambio.** Agregado

**Prueba.** Ejecutá la revisión de plantillas con el proceso de WhatsApp apagado en esta copia y, por separado, con claves que no coinciden. Probá sin cuentas pendientes, con varias y con una que falla al pasar a la cola. Ejecutá también un trabajo mientras su corrida anterior sigue en curso.

**Resultado exigido.** Cuando otra copia puede hacer la revisión, se deja un aviso por cuenta pendiente. La corrida queda Omitida con el motivo y la cantidad que pasó a la cola, incluso cero. De las omisiones solo requiere atención la de las claves. Si no se pudieron derivar todas, queda Parcial y dice cuántas fallaron y cuántas se derivaron. La superpuesta queda Omitida por la corrida anterior. Una omisión no tapa una corrida en curso ni una fallida.

### TR-03 · Se cortó o no arrancó

**Cambio.** Agregado

**Prueba.** Con dos copias, matar la que está corriendo. Consultar antes y después de la corrida siguiente. Aparte, colgar todos los hilos y dejar que llegue la hora de otro trabajo.

**Resultado exigido.** La primera pasa de «En curso» a «Falló, se cortó» sin esperar a la próxima vez, y la siguiente queda aparte. El que no arrancó se ve Demorada a los 10 minutos.

### TR-04 · Nadie de afuera

**Cambio.** Agregado

**Prueba.** Pedir cada ruta y llamar por su nombre a cada lectura, reporte, acción, ayuda y pantalla como persona, como dueño de una organización, como empleado por WhatsApp, con una credencial MCP y como operador sin el permiso. Quitar el permiso con la pantalla abierta y entre que el Asistente consulta y contesta.

**Resultado exigido.** 403 en las rutas. Lo demás no aparece, y llamarlo da lo mismo que una clave inventada. Después de quitarlo, no se entrega el resultado.

### TR-05 · Trabado de verdad

**Cambio.** Agregado

**Prueba.** Apagar el publicador; apagar una escucha dos días; agotar los intentos; vencer una reserva; dejar un pedido que no se puede leer; un diferido para mañana y otro pedido hace 40 días que tocaba ayer. Aparte, hacer que el servidor de correo rechace la clave, y apagar WhatsApp y el Asistente en una organización con una difusión en pausa y un aviso sin salir. Después, resolver cada uno.

**Resultado exigido.** Demorada, Demorada, Falló, Demorada, Falló, nada y Demorada. Correos y mensajes requiere atención aunque su cola esté al día. Lo resuelto deja de contar, también si se rehízo por otro camino. Lo de la organización con el módulo apagado no cuenta, y vuelve al prenderlo. Con cada caso solo cambia su función.

### TR-06 · Lo instalado manda

**Cambio.** Agregado

**Prueba.** Agregar un trabajo y un mensaje de prueba. Quitar un módulo. Convivir con una copia que no los conoce.

**Resultado exigido.** Aparecen y desaparecen sin tocar la pantalla ni un texto del núcleo. Sin función o sin textos, no compila o falla la prueba de arquitectura. Lo que esta copia no conoce se cuenta en «Otros».

### TR-07 · El horario guardado sobrevive

**Cambio.** Modificado

**Prueba.** Con dos copias que ya leen lo guardado y traen horarios de código distintos: guardar «domingos a las 4» y arrancar y apagar la más vieja, en los dos órdenes. Repetir con el trabajo frenado, y con una copia que se apaga a la mitad de la corrida.

**Resultado exigido.** Corre solo el domingo a las 4, o nunca si está frenado. Lo que disparó la copia vieja queda Omitido y el horario se corrige. La corrida cortada se retoma y no se pierde hasta la próxima vez.

### TR-08 · Un solo efecto

**Cambio.** Agregado

**Prueba.** Doble clic en «Correr ahora», respuesta perdida, copia que se cae apenas guarda el pedido, pedido que coincide con la hora y permiso quitado antes de empezar. Dos operadores que cambian el mismo horario. Cada trabajo protegido, con `PUT` y con `POST`.

**Resultado exigido.** Una sola corrida y un número que se puede consultar. Sin permiso o pasados 10 minutos, queda Omitida. El segundo operador recibe un 409 y no pierde lo que escribió. Los protegidos dan 422 y no corre nada.

## Qué verificar al arrancar

| Marca | Qué confirmar | Qué asume esta spec |
|---|---|---|
| Punto 7 | Qué trabajos quedaron, con qué horario y cuáles se partieron | Quedan 14 por reloj. El 13 y el 18 salieron el 25/12/2026, y el 2, el 4, el 11 y el 12, el 26 |
| Archivos | Si un borrado agotado queda en `failed` y si otra tarea lo vuelve a pedir | El 9 ya no los rescata cada hora |
| Descubrimientos | Si se retiran las políticas para contar en todas las organizaciones | Las dos funciones crean la suya |
| Base de IA | Que su E1 esté en `main` | Si no está, la pantalla sale igual |
| Carpetas, en `main` desde el 26/12 | El menú, Inicio y el marco del front | Se suma una sola entrada |

## Decisiones tomadas

**De Ezequiel.** La 319: solo lo declarado configurable, guardar no ejecuta y el tablero técnico queda en lectura. El 20/12: ver Difusiones, Presupuesto de IA y Archivos, con un resumen global y una organización por vez; revisar, conciliar y recuperar, después; pausar una cola, sin decidir. El 23/12: las 13 parejas JP1. El 26/12: no espera la etapa 10 y funciona también desde el Asistente, WhatsApp y MCP. **Eso reemplaza la prohibición de Asistente y MCP de los dos planes, solo para el operador.** También el 26/12: lo delicado abre la pantalla completa, y un cambio de Plataforma siempre lo es.

**Nuestras, técnicas.** Un solo permiso para ver. La lista única de palabras. El cruce por función. Que cada trabajo devuelva cómo terminó y se guarde desde la primera entrega. Que Correos y mensajes lea lo suyo.

**También de Ezequiel, el 26/12, que dijo que sí a las cuatro:**
- las pantallas de consulta y los nombres nuevos;
- un renglón en Inicio cuando algo requiere atención, con su dibujo;
- operadores por WhatsApp y desde su propio Claude, solo para preguntar. Lo hace la Base de IA;
- que el 8 y el 14 se pausen hasta siete días, en vez de poder apagarse sin fecha.

## Fuera de esta etapa

- Reconocer a un operador por WhatsApp o MCP: es una pieza común a toda Plataforma.
- Avisar por correo o WhatsApp cuando algo falla: es del Centro de avisos.
- Los plazos de conservación y sus simuladores: siguen en Configuración.
- Las bandejas de los trabajos 15 y 16: son de WhatsApp. Cuando existan, acá se suma cuántos hay.
- Contestarle a una organización por lo suyo («¿por qué no salió mi difusión?»): son lecturas de cada módulo, que hoy faltan.
- Pausar una cola, ver un mensaje, reenviar en masa y administrar RabbitMQ.
- La prueba en destino: va con la etapa 10.

## Cómo se cierra

Cada entrega cierra sola: sus casos TR, sus preguntas, la [ficha](plan.md#documentos-de-cada-entrega) con esta matriz, el manual con «Para probar» y la galería contra los tableros en las cuatro marcas. La medición va con 100.000 mensajes y dos copias: tres consultas en Horarios, cinco en Qué está trabado y ninguna con la pantalla cerrada o quieta.

## Requisitos previos

El punto 7 cerrado. K1 y Carpetas ya están en `main`. La E1 de la Base de IA, para registrar las lecturas. La aprobación de los tableros frena solo el front de su vista.
