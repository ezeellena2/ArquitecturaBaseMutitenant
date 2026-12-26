# Centro de avisos y comunicaciones · programa de desarrollo

_Fecha de origen · 2026-12-15_

**Estado:** pendiente · Planificación de N0–N12. Producto cerrado el 20/12/2026 sobre lo confirmado el 16/12. No se ha iniciado implementación de estas etapas. La [hoja de ruta](../plan-de-desarrollo.md) conserva el orden general. La [campana actual](../../features/notificaciones.md) sigue siendo la referencia de lo implementado.

La propuesta permite que Plataforma informe a sus clientes por organización, que cada organización automatice trabajo interno y se comunique con sus clientes y que una persona controle lo que recibe. Un área futura aporta el hecho, la autorización y sus campos. El sistema común programa, elige destinos habilitados, registra cada resultado y explica lo ocurrido sin entregar acceso al recurso de origen.

| Necesito | Documento de trabajo |
|---|---|
| Recorrer las 61 parejas modernizadas y revisar los cruces antes de implementar | [Revisión transversal e integraciones](revision-transversal.md) |
| Ver cómo lo usa cada persona y quién controla cada opción | [Comunicaciones y pantallas](../../features/notificaciones-comunicaciones.md) |
| Revisar los lienzos | [Seguimiento, mapa de pantallas y escenas](diseno/general.md) |
| Integrar un área nueva, el Asistente o un sistema externo | [Orígenes e integraciones](../../features/notificaciones-integracion.md) |
| Implementar con contratos consistentes | [API, registros y autoridades](contratos.md) |
| Dimensionar réplicas y recuperar trabajo | [Entrega y recuperación](../../features/notificaciones-entrega.md) |
| Elegir entre respuesta directa y cola, combinar destinos y probar fallos | [RabbitMQ y distribución por canal](../../features/notificaciones-entrega.md#rabbitmq-y-operaciones-directas) |
| Preparar el inicio | [Revisión integral y condiciones de avance](revision-integral.md) |
| Comprobar el resultado | [Reglas, pruebas y condiciones de salida](verificacion.md) |

## Consolidación documental de fase 4

**Contratos y criterios de aceptación incorporados el 16/12/2026.** Los 27 casos originales de la [matriz de verificación](verificacion.md#aceptación-por-etapa) cubren los cuatro controles técnicos de N0 y los 23 hallazgos de N1–N12. Se mantienen las 61 pantallas y las decisiones NOT-048 a NOT-054. El [informe de revisión](revision-integral.md) conserva el punto de partida. Para implementar mandan las specs consolidadas y el [inventario actual](contratos.md#inventario-para-k1).

La fase 4 llegó a 242 operaciones. El [inventario vigente](contratos.md#inventario-para-k1) suma 38 para avisos internos de organización y empresa, reglas de guardia e incidencias. Las 280 combinaciones incluyen rutas ya existentes. Se proyectan 84 registros de datos distintos, contando una sola vez la revisión de reglas extendida en N8. H07 define el comprobante del receptor. Los nombres, rutas y estructuras se contrastan en K1 de cada etapa. No hay publicación de API en este corte.

**Siguiente condición.** Entregar el período de membresía, solo y primero. N0 no espera E10 ni Módulos. Al cerrar su contrato comprobar lectura, cierre, herramientas y autoridad por origen. Antes de habilitar emisión exigir también el ensayo del transporte de la familia, su recuperación y los límites operativos. Las tareas y ambos hitos continúan pendientes.

## Decisiones y alcance

### Las cinco decisiones de la revisión

1. **Empaquetado.** Bandeja, novedades internas, preferencias y recordatorios propios en el núcleo. Automatizaciones, escalamientos, resúmenes y envío externo configurable de la organización en **Automatizaciones y campañas** (`automations`), quitable y sujeto a [módulos y suscripciones](../modulos-y-suscripciones/spec.md). Recibir comunicaciones esenciales de Plataforma y retirar autorizaciones sigue disponible sin suscripción.
2. **Alcance.** Administración por organización al inicio. Probar por recurso el permiso de origen incluso al simular. El filtro de una empresa no demuestra la propiedad del dato. N8 especifica la delegación empresarial como ampliación separada, solo para orígenes con autoridad de empresa comprobable.
3. **Recordatorios propios.** Personal y Organización independientes, por campana en N2. Sin textos libres ni correo personal arbitrario. El correo de N3 se limita al circuito de miembros elegibles.
4. **WhatsApp.** N3 cierra primero la entrega por correo. N7 incorpora el número propio de la organización, sus plantillas aprobadas y la conciliación del módulo. El consumo se mide antes de habilitarlo, sin frenar el código. El número de Plataforma sigue reservado. En la etapa de Soporte se usará para el ingreso explícito y los avisos de servicio según [D3 y D4](../formularios/hoja-de-ruta.md#decisiones-de-soporte-d1-a-d5). N7 no habilita su uso para campañas. El [plan de Soporte](../soporte/plan.md) asigna a S2 el origen, la agrupación y la salida y a S7 el ingreso. N1 mantiene la bandeja y el período. N8 aporta el silencio por recurso y N11 la preferencia de canal. La adhesión de S4 gobierna la participación. Ver [pruebas de precedencia](../soporte/spec-parte-contratos-y-pruebas.md#pruebas-cruzadas-de-las-siete-fases).
5. **Orden.** Sin esperar E10 ni Módulos, según las [tandas de la hoja de ruta](../plan-de-desarrollo.md#seis-desarrollos-en-tandas). El período de membresía va solo y primero, y habilita N1 y Soporte, que avanzan en paralelo. ARCA va después. Los casos de negocio de Soporte y ARCA pertenecen a sus propias etapas.

### Ampliaciones confirmadas

- Comunicaciones operativas, internas, comerciales y de servicio. Plataforma elige organizaciones por tema. Cada organización designa responsables autorizados y un canal institucional verificado.
- Para clientes se admiten cuentas vinculadas y contactos externos con autorización para esa organización, finalidad y canal. Las preferencias y la evidencia de retiro sobreviven a una importación repetida.
- Confirmación propia reforzada o aprobación independiente según riesgo. Plataforma fija mínimos y cada organización puede endurecerlos. Ninguna aprobación se hereda al ampliar el público.
- Catálogo extensible de campana, correo, WhatsApp, mensajes dentro de la app, push web y móvil, SMS, webhooks y chat. Plataforma habilita y cada organización configura lo suyo.
- Asistente e integraciones pueden consultar información autorizada, preparar borradores y disparar reglas aprobadas. Toda ampliación de audiencia vuelve a una persona. Los contactos, credenciales, mínimos y autorizaciones de terceros están fuera de ese mandato.

### Decisiones de la segunda revisión

| ID | Decisión confirmada | Prueba que la protege |
|---|---|---|
| NOT-048 | Automatizaciones y campañas es el módulo quitable `Automations`, clave `automations`. Notificaciones mantiene la experiencia básica. | Retirar Automations, ingresar y abrir avisos, acuses, recordatorios y bajas. |
| NOT-049 | Confirmación propia explícita sobre la revisión y controles adicionales según riesgo. Alto riesgo requiere evidencia reciente admitida o revisión independiente. Plataforma conserva su prueba de operador. | Una frase escrita sin evidencia no habilita el modo propio de alto riesgo. Otra sesión del mismo autor tampoco cuenta como revisor. |
| NOT-050 | Interfaz y contenido base del sistema es/en. La organización redacta en el idioma que elija. Variantes voluntarias, con los requisitos del canal. | Publicar contenido propio en un idioma y comprobar que cambiar la interfaz no lo traduce. |
| NOT-051 | Forms decide sus acciones inmediatas y WhatsApp conserva su transporte. El nuevo módulo agrega tiempos, secuencias y campañas usando puertos. | Una comunicación abierta desde dos pantallas mantiene la misma identidad de efecto. |
| NOT-052 | Durante suspensión solo salen avisos esenciales a destinos autorizados. No hay excepción general del operador. | Probar tema esencial y promoción, con canal verificado y sin él. |
| NOT-053 | Aislar códigos e invitaciones, correo transaccional y campañas. Verificar remitente y presupuestos por organización. | Saturar la campaña de prueba y mantener la capacidad reservada de ingreso. |
| NOT-054 | Al volver a contratar, recuperar dentro de retención y en pausa. Reautorizar antes de reanudar. Cero envíos retroactivos. | Una baja durante la suspensión prevalece al reanudar. Las fechas pasadas se omiten. |

Las decisiones son locales a este programa. No se cambia la política de confirmación de Mi cuenta ni se extienden los poderes de una credencial. La [trazabilidad](trazabilidad.md) asigna los 54 puntos a una etapa y un resultado comprobable. Los nombres de archivos, rutas previstas y tableros son contratos de planificación. K0 los compara con el corte real antes de implementar.

### Cierre de producto del 20 de diciembre

Ezequiel aprobó la opción B para D1–D7, incluida la conducta de D7 al reducir un plazo. Se conservan NOT-001–054 y las 61 parejas visuales de referencia. Las [ampliaciones visuales](diseno/general.md#ampliaciones-del-20-de-diciembre) quedaron aprobadas por diferencia el 20/12/2026. Los 13 casos adicionales llevan la [matriz](verificacion.md#aceptación-por-etapa) a 40.

[Reglas, incidencias y avisos](reglas-y-avisos.md) · [Creación asistida y permisos](creacion-asistida.md) · [RabbitMQ 4.4 y bajas de E10](entrega-programada.md)

| Decisión aprobada | Qué puede hacer el usuario | Qué debe demostrar la prueba |
|---|---|---|
| D1 · B · Alertas internas configurables de Plataforma, N12 | Crear, simular, versionar, activar, pausar y revisar reglas de operación y seguridad sobre señales certificadas. Seleccionar guardia, prioridad, ventanas, campana de operador, correo institucional verificado y escalamiento. | Una degradación sostenida alerta al equipo autorizado. La recuperación detiene la escalada. Un comunicado externo nace como borrador N5 y exige aprobación separada. |
| D2 · B · Centro de incidencias de Plataforma y B2B, N12 | Elegir por regla entre aviso informativo e incidencia compartida. Reconocer, tomar, asignar, seguir y comprobar el cierre en el origen. | Leer no asigna. Dos personas compiten por tomar el caso y ven un único responsable. Revocar su acceso libera la asignación. Un aviso informativo no genera trabajo. |
| D3 · B · Constructor dinámico controlado, N8 y reutilización en N12 | Combinar eventos y campos autorizados, cambios, acumulación, umbrales, duración, ausencia, calendario, recuperación y salidas sin código. | El mismo ejemplo produce la misma decisión en simulación y ejecución. Cobertura incompleta da desconocido. Se agrega un origen mediante registro, sin cambiar el evaluador. |
| D4 · B · Propiedad institucional | Conservar las reglas de Plataforma, organización o empresa al cambiar su autor. Mantener los recordatorios personales separados. | Al retirar al autor, una regla institucional con autorización vigente sigue operativa. Sin autoridad suficiente queda pausada y visible para su revisión. |
| D5 · B · Agrupación por incidencia | Unir avisos compatibles del mismo episodio, destinatario y finalidad. Conservar reglas, motivos y escalamientos. | Tres reglas compatibles generan una comunicación por canal acumulativo autorizado y tres causas trazables. Otra empresa, finalidad o episodio permanece separado. |
| D6 · B · Aviso puntual | Desde el Centro, un recurso autorizado o la IA, crear y enviar ahora o programar una comunicación interna sin crear una regla. | El borrador no despacha. Tras aprobación, comprobar entrega y acuse por separado. Convertirlo en plantilla o regla no lo reenvía. |
| D7 · B · Impacto al publicar | Elegir solo casos nuevos, opción inicial, o incluir pendientes compatibles tras simular el impacto. | Si al acortar el plazo un pendiente quedaría vencido, conserva su horario anterior hasta una decisión explícita y autorizada sobre ese grupo. Sin envío automático al publicar. Quedan excluidas las bajas de cuenta ya acordadas. |

El alcance aprobado excluye un sistema completo de tickets, la publicación automática a clientes a partir de señales técnicas y la ejecución de código arbitrario. La entrada por WhatsApp interno para gestionar alertas es independiente del número emisor. El número de WhatsApp de Plataforma se reserva según la [decisión 4 del programa](#las-cinco-decisiones-de-la-revisión) y Soporte D3/D4. NOT-051 conserva el transporte de WhatsApp y las acciones inmediatas de Forms. No se propone habilitarlo para guardias ni campañas.

**Creación con IA.** En cada ABM o configuración, incluir ayuda contextual, recomendación, ajuste, simulación cuando corresponda, confirmación, guardado y relectura por canal habilitado. En alertas y avisos, el Asistente, WhatsApp interno y MCP personal desde Codex o Claude pueden crear un borrador inactivo según identidad y permisos. La aprobación y el envío conservan su trámite. N0 verifica la cobertura y N9 certifica cada entrada con IA.

**Entrega y cuentas.** Registrar el trabajo inmediato o con fecha individual conocida en outbox transaccional y entregarlo por suscripción de RabbitMQ 4.4. Reservar Hangfire para recurrencias y lotes justificados. E10 gobierna plazos, política y simulador de bajas. El Centro gestiona mensajes, evidencia y la alerta interna opcional ante error de eliminación.

## Entregas y estado

**Aprobación visual del 20/12/2026.** Ezequiel aprobó las siete vistas nuevas y los ajustes de [NA-Revision](diseno/general.md#inventario-visual-aprobado). Las 61 vistas de base y las siete nuevas suman 68 vistas funcionales. N4 incorpora tres de avisos puntuales que N8 reutiliza por empresa. N12 incorpora dos de guardia y dos de incidencias. Al separar las incidencias por acceso se obtienen nueve parejas nuevas. Las otras dieciséis parejas del conjunto son variantes. La [trazabilidad](trazabilidad.md#recorridos-visuales-acordados) identifica las tareas y pruebas. El estado de las etapas sigue pendiente.

| Etapa | Insumos directos | Especificación | Plan | Operaciones HTTP | Escenas base | Vistas nuevas | Estado |
|---|---|---|---|---:|---:|---:|---|
| N0 · Preparación, identidad y contratos de extensión | Ninguno | [Spec](etapas/n00-cimientos/spec.md) | [Plan N0](etapas/n00-cimientos/plan.md) | 0 | 0 | 0 | Pendiente |
| N1 · Bandeja e historial del núcleo | N0 y período de membresía | [Spec](etapas/n01-bandeja/spec.md) | [Plan N1](etapas/n01-bandeja/plan.md) | 12 | 3 | 0 | Pendiente |
| N2 · Recordatorios y escalamientos | N1 | [Spec](etapas/n02-escalamientos/spec.md) | [Plan N2](etapas/n02-escalamientos/plan.md) | 20 | 6 | 0 | Pendiente |
| N3 · Correo, resúmenes y diagnóstico | N2 | [Spec](etapas/n03-correo/spec.md) | [Plan N3](etapas/n03-correo/plan.md) | 16 | 5 | 0 | Pendiente |
| N4 · Políticas, plantillas y aprobaciones | N3 | [Spec](etapas/n04-politicas/spec.md) | [Plan N4](etapas/n04-politicas/plan.md) | 46 | 8 | 3 | Pendiente |
| N5 · Plataforma comunica a organizaciones | N4 | [Spec](etapas/n05-plataforma/spec.md) | [Plan N5](etapas/n05-plataforma/plan.md) | 22 | 5 | 0 | Pendiente |
| N6 · Clientes, consentimientos y campañas | N5 | [Spec](etapas/n06-clientes/spec.md) | [Plan N6](etapas/n06-clientes/plan.md) | 37 | 8 | 0 | Pendiente |
| N7 · WhatsApp y conversaciones | N6 | [Spec](etapas/n07-whatsapp/spec.md) | [Plan N7](etapas/n07-whatsapp/plan.md) | 6 | 3 | 0 | Pendiente |
| N8 · Catálogo de eventos, empresas y secuencias | N7 | [Spec](etapas/n08-secuencias/spec.md) | [Plan N8](etapas/n08-secuencias/plan.md) | 33 | 6 | 0 | Pendiente |
| N9 · Asistente y servidor MCP | N8 | [Spec](etapas/n09-asistente-mcp/spec.md) | [Plan N9](etapas/n09-asistente-mcp/plan.md) | 8 | 3 | 0 | Pendiente |
| N10 · MCP saliente y bases externas | N9 | [Spec](etapas/n10-fuentes-externas/spec.md) | [Plan N10](etapas/n10-fuentes-externas/plan.md) | 19 | 4 | 0 | Pendiente |
| N11 · Push, SMS, avisos internos, webhooks y chat | N4, N6, N8 | [Spec](etapas/n11-canales/spec.md) | [Plan N11](etapas/n11-canales/plan.md) | 28 | 6 | 0 | Pendiente |
| N12 · Resultados, operación y cierre integral | N9, N10, N11 | [Spec](etapas/n12-operacion/spec.md) | [Plan N12](etapas/n12-operacion/plan.md) | 33 | 4 | 4 | Pendiente |

**Preparación, N0.** Las trece parejas deben ser identificables por el lector de contrato. Comprobar claves N, cierre, validación de etapas, catálogo de orígenes y autoridad por dato. La lectura de una spec no prueba por sí sola que la etapa esté alineada con el código. Los ajustes de arneses, identidad y contratos internos se programan en sus etapas. El conteo incluye operaciones vigentes reutilizadas y distingue variantes por acceso. Una escena puede ser un diálogo o componente.

**Primera salida, N1–N3.** Lucía envía una solicitud. Si sigue pendiente, el equipo autorizado recibe el escalamiento. La decisión se ve en la bandeja aun después de salir del resumen. Si la autorización cambia, el correo se suprime. Esta salida es útil sin campañas, sin WhatsApp y sin fuentes externas.

**Segunda salida, N4–N7.** Plataforma anuncia mantenimiento y constata cobertura. Delta envía una campaña autorizada a cuentas vinculadas y contactos externos. Se prueba la baja con el lote en curso y se concilia WhatsApp sin un envío paralelo.

**Tercera salida, N8–N12.** Un origen instalado publica un hecho, una secuencia aplica el calendario y una integración consulta o solicita un disparo autorizado. Un cambio de esquema externo bloquea esa observación. Un incidente de canal se puede contener sin frenar la identidad ni los demás canales.

## Preparación y dependencias reales

| Entrada | Qué tiene que quedar demostrado | Qué se puede adelantar |
|---|---|---|
| [E10-H](../almacenamiento/10-almacenamiento-hibrido/plan.md) | H01 clasifica cada dato. H02–H06 resuelven asignación, provisión, destino, contexto y barreras. H07 confirma trabajo y aceptación por identidad. H08–H09 demuestran traslado, restauración, bajas y compatibilidad. | Todo el código sobre la base única de hoy, con cada tabla nueva en el [inventario](../almacenamiento/10-almacenamiento-hibrido/inventario.md). El traslado se prueba en E10. No dar por existente una transacción que cruza bases. |
| [Mensajería M1–M4](../trabajos-de-fondo/10-mensajeria/plan.md) | Confirmar por familia presupuesto, orden y reanudación. Las diez ya usan RabbitMQ en local. La topología de despliegue se prueba en E10. | Todo el código en local. |
| [Bajas de cuentas, job 2](entrega-programada.md#bajas-de-cuenta-de-e10) | Confirmar la política de E10, sus revisiones y los avisos protegidos con el mismo cálculo en simulación y entrega. | N0 y N1 prueban contrato y visibilidad. N3, N4, N7 y N12 verifican entregas, plantillas y alerta interna. |
| Módulos y suscripciones (MS) | Catálogo, topes efectivos, baja, período de prueba y reactivación. | Todo el código. Plataforma prende el módulo en cada organización, como [los demás](../../rules/modulos-habilitados.md), y el precio y el pedido llegan después. Mantener las funciones gratuitas separadas desde el primer diseño. |
| Formularios, WhatsApp y catálogos | El área ya declara la transición y la visibilidad. Acordar el único dueño de cada efecto existente. | Dibujar con un caso de aprobación conocido y datos ficticios. |
| [Chats esperando del job 11](../trabajos-de-fondo/10-tareas-de-plataforma/job-11-chats-esperando.md) | En N7 integrar el aviso del equipo con la identidad y recuperación por RabbitMQ de E10. Conservar un único responsable del correo. | Probar que el Centro respeta el plazo y «No avisar» sin crear otro disparo ni duplicar correos. |
| [Difusiones del job 12](../trabajos-de-fondo/10-mensajeria/plan.md#job-12--difusiones-de-whatsapp) | En N7 correlacionar la campaña existente y sus resultados. Mantener un único responsable del envío y de su recuperación por RabbitMQ. | Probar que una campaña visible desde ambas áreas conserva los destinatarios, sus estados y la pausa por vencimiento sin generar otro envío. |
| Integraciones | KAN-341 para el borde propio. KAN-476 y [KAN-477](../integraciones/bases-externas-por-tunel/plan.md) para sus respectivos conectores. | Validar con dobles. La espera por un conector no habilita un atajo por SQL o HTTP ni bloquea las entregas internas. |
| [Vencimiento de credenciales del job 10](../trabajos-de-fondo/10-tareas-de-plataforma/job-10-integraciones.md) | Integraciones aporta el vencimiento al crear o rotar. El Centro programa por RabbitMQ según la anticipación definida en Plataforma y reemplaza el aviso diario sin duplicar la campana. La limpieza de comentarios sigue en E10. | Verificar credenciales existentes, cambio de plazo, revocación y reentrega con la misma identidad del aviso. |

El orden de la tabla es una propuesta de ejecución. N11 puede trabajar con los contratos aprobados de N4, N6 y N8 mientras espera una certificación externa de N10. N12 muestra explícitamente la cobertura pendiente. Ninguna familia sin prueba se da por verificada.

## Cómo arrancar

**Punto de partida.** La campana de la ficha combina hasta 50 avisos de nueve fuentes y guarda marcas en `identity.NotificationReads`. La relectura por SSE y la marca optimista del front no acreditan un historial durable, entrega externa ni resolución. En K0 contrastar `NotificationService.cs`, `useNotifications.ts` y `useLiveNotices.ts` con el corte real.

El período de membresía se entrega solo y primero. N0 prepara los contratos sin emitir. N1 entrega el primer valor interno con historial y relectura. La primera salida N1–N3 incorpora recordatorios, escalamiento y correo. Avanzar por las dependencias de la tabla y validar cada familia antes de emitir. No ejecutar N0–N12 en bloque.

1. **Fase 2 cerrada el 16/12/2026.** Las [61 pantallas](diseno/general.md#texto-para-diseño) están aprobadas en su versión base. Conservar 06, 41 y 44. Para las diferencias del 20/12, usar los pares de NA-Revision indicados en cada spec. Antes de programar, comprobar las dependencias y la [consolidación de fase 4](#consolidación-documental-de-fase-4).
2. Abrir el texto **Contrato** del [plan N0](etapas/n00-cimientos/plan.md). Confirmar K0 contra el código del momento y cerrar K1. Los desvíos de producto vuelven al usuario. Los técnicos se anotan en el plan.
3. Con el contrato generado, usar los textos **Back** y **Front** de esa etapa en paralelo. El conductor reúne la revisión, los arreglos y el cierre. Verificar sobre el corte y repetir la secuencia para la siguiente.
4. Al cerrar, pasar conducta y pruebas a la ficha y al manual. Retirar cada plan y reemplazar sus vínculos por las fuentes vigentes. Conservar los indicadores de Código listo y Verificada por separado. Al final del bloque, revisión de arquitectura y recorrido integral con el usuario.

## Responsables y criterio de avance

| Entrega | Dueño del resultado | Antes de abrir a usuarios |
|---|---|---|
| N0 | Arquitectura, arneses y Diseño | Probar identificación de etapas, contratos de extensión y enlace a tablero separado. No abre funcionalidades al público. |
| N1–N3 | Identidad y Notificaciones, Forms y Mensajería | Verificar período laboral, bandeja compatible, retiro de módulo, recuperación de aceptación y presupuesto de conexiones. |
| N4–N7 | Plataforma, Automatizaciones, Contactos y WhatsApp | Revisar cada mínimo, control de riesgo, supresiones, remitentes, límites por emisor, protección de acceso y recorrido de acuse. |
| N8–N11 | Orígenes, Integraciones y equipos de canal | Certificar permisos por empresa, cambios de contrato, caducidad, borradores y salidas por adaptador. No reusar una autorización de chat como mandato de observación. |
| N12 | Operación y dueños de datos | Restauración ensayada, objetivos definidos contra línea base, conciliación documentada y recorrido conjunto de los tres accesos. |

La aprobación visual pertenece a Multitenant · Diseño. Este programa no marca una etapa implementada por haber creado su plan. Los estados de la primera tabla cambian tras el cierre real. Una función pendiente conserva su identificador y su prueba hasta que se complete o haya una decisión de producto expresa.
