# Centro de avisos y comunicaciones · programa de desarrollo

**Estado:** pendiente · Planificación de N0–N12. Las decisiones de producto están confirmadas el 16 de diciembre de 2026. No se ha iniciado implementación de estas etapas. La [hoja de ruta](2026-09-27-plan-de-desarrollo.md) conserva el orden general. La [campana actual](../features/notificaciones.md) sigue siendo la referencia de lo implementado.

La propuesta permite que Plataforma informe a sus clientes por organización, que cada organización automatice trabajo interno y se comunique con sus clientes y que una persona controle lo que recibe. Un área futura aporta el hecho, la autorización y sus campos. El sistema común programa, elige destinos habilitados, registra cada resultado y explica lo ocurrido sin entregar acceso al recurso de origen.

| Necesito | Documento de trabajo |
|---|---|
| Recorrer las 61 parejas modernizadas y revisar los cruces antes de implementar | [Revisión transversal e integraciones](2026-12-17-notificaciones-revision-transversal.md) |
| Ver cómo lo usa cada persona y quién controla cada opción | [Comunicaciones y pantallas](../features/notificaciones-comunicaciones.md) |
| Revisar los lienzos | [Seguimiento, mapa de pantallas y escenas](2026-12-15-notificaciones-diseno.md) |
| Integrar un área nueva, el Asistente o un sistema externo | [Orígenes e integraciones](../features/notificaciones-integracion.md) |
| Implementar con contratos consistentes | [API, registros y autoridades](2026-12-15-notificaciones-contratos.md) |
| Dimensionar réplicas y recuperar trabajo | [Entrega y recuperación](../features/notificaciones-entrega.md) |
| Elegir entre respuesta directa y cola, combinar destinos y probar fallos | [RabbitMQ y distribución por canal](../features/notificaciones-entrega.md#rabbitmq-y-operaciones-directas) |
| Preparar el inicio | [Revisión integral y condiciones de avance](2026-12-16-notificaciones-revision-integral.md) |
| Comprobar el resultado | [Reglas, pruebas y condiciones de salida](2026-12-15-notificaciones-verificacion.md) |

## Consolidación documental de fase 4

**Contratos y criterios de aceptación incorporados el 16/12/2026.** Los 27 casos de la [matriz de verificación](2026-12-15-notificaciones-verificacion.md#aceptación-por-etapa) cubren los cuatro controles técnicos de N0 y los 23 hallazgos de N1–N12. Se mantienen las 61 pantallas y las decisiones NOT-048 a NOT-054. El [informe de revisión](2026-12-16-notificaciones-revision-integral.md) conserva el punto de partida. Para implementar mandan las specs consolidadas y el [inventario actual](2026-12-15-notificaciones-contratos.md#inventario-para-k1).

Las 11 operaciones adicionales cubren resolución de vínculo, exportación y descarga de entregas, consulta de desafío, alta desde un origen, consulta del mandato, ensayo entrante, detalle de instalaciones y descarga de resultados. En total hay 242 operaciones previstas. Ninguna se publica por actualizar este documento. Hay 73 registros de diseño de datos, incluida la exportación de entregas. La ampliación de revisiones de reglas se cuenta una sola vez. H07 define dónde reside el comprobante del receptor.

**Siguiente condición.** Respetar las dependencias del bloque antes de iniciar N0. Al cerrar su contrato comprobar lectura, cierre, herramientas y autoridad por origen. Antes de habilitar emisión exigir también el ensayo del transporte de la familia, su recuperación y los límites operativos. Las tareas y ambos hitos continúan pendientes.

## Decisiones y alcance

### Las cinco decisiones de la revisión

1. **Empaquetado.** Bandeja, novedades internas, preferencias y recordatorios propios en el núcleo. Automatizaciones, escalamientos, resúmenes y envío externo configurable de la organización en **Automatizaciones y campañas** (`automations`), quitable y sujeto a [módulos y suscripciones](formularios/modulos-y-suscripciones.md). Recibir comunicaciones esenciales de Plataforma y retirar autorizaciones sigue disponible sin suscripción.
2. **Alcance.** Administración por organización al inicio. Probar por recurso el permiso de origen incluso al simular. El filtro de una empresa no demuestra la propiedad del dato. N8 especifica la delegación empresarial como ampliación separada, solo para orígenes con autoridad de empresa comprobable.
3. **Recordatorios propios.** Personal y Organización independientes, por campana en N2. Sin textos libres ni correo personal arbitrario. El correo de N3 se limita al circuito de miembros elegibles.
4. **WhatsApp.** N3 cierra primero la entrega por correo. N7 incorpora el número propio de la organización, sus plantillas aprobadas y la conciliación del módulo, después de medir el consumo de E10. El número de Plataforma sigue reservado. En la etapa de Soporte se usará para el ingreso explícito y los avisos de servicio según [D3 y D4](2026-10-12-formularios-dinamicos-hoja-de-ruta.md#decisiones-de-soporte-d1-a-d5). N7 no habilita su uso para campañas. El [plan de Soporte](2026-12-16-etapa-soporte.md) asigna a S2 el origen, la agrupación y la salida y a S7 el ingreso. N1 mantiene la bandeja y el período. N8 aporta el silencio por recurso y N11 la preferencia de canal. La adhesión de S4 gobierna la participación. Ver [pruebas de precedencia](formularios/soporte-parte-contratos-y-pruebas.md#pruebas-cruzadas-de-las-siete-fases).
5. **Orden.** Después de E10 con almacenamiento y mensajería, y del catálogo comercial. Antes de Soporte y ARCA para que ambos puedan reutilizar el contrato. Sus casos de negocio pertenecen a sus propias etapas.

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

Las decisiones son locales a este programa. No se cambia la política de confirmación de Mi cuenta ni se extienden los poderes de una credencial. La [trazabilidad](2026-12-16-notificaciones-trazabilidad.md) asigna los 54 puntos a una etapa y un resultado comprobable. Los nombres de archivos, rutas previstas y tableros son contratos de planificación. K0 los compara con el corte real antes de implementar.

## Entregas y estado

| Etapa | Insumos directos | Especificación | Plan | Operaciones HTTP | Escenas | Estado |
|---|---|---|---|---:|---:|---|
| N0 · Preparación, identidad y contratos de extensión | Base vigente | [Spec](formularios/n0-cimientos.md) | [Plan N0](2026-12-16-etapa-n0-cimientos.md) | 0 | 0 | Pendiente |
| N1 · Bandeja e historial del núcleo | N0 | [Spec](formularios/n1-bandeja.md) | [Plan N1](2026-12-15-etapa-n1-bandeja.md) | 12 | 3 | Pendiente |
| N2 · Recordatorios y escalamientos | N1 | [Spec](formularios/n2-escalamientos.md) | [Plan N2](2026-12-15-etapa-n2-escalamientos.md) | 20 | 6 | Pendiente |
| N3 · Correo, resúmenes y diagnóstico | N2 | [Spec](formularios/n3-correo.md) | [Plan N3](2026-12-15-etapa-n3-correo.md) | 16 | 5 | Pendiente |
| N4 · Políticas, plantillas y aprobaciones | N3 | [Spec](formularios/n4-politicas.md) | [Plan N4](2026-12-15-etapa-n4-politicas.md) | 36 | 8 | Pendiente |
| N5 · Plataforma comunica a organizaciones | N4 | [Spec](formularios/n5-plataforma.md) | [Plan N5](2026-12-15-etapa-n5-plataforma.md) | 22 | 5 | Pendiente |
| N6 · Clientes, consentimientos y campañas | N5 | [Spec](formularios/n6-clientes.md) | [Plan N6](2026-12-15-etapa-n6-clientes.md) | 37 | 8 | Pendiente |
| N7 · WhatsApp y conversaciones | N6 | [Spec](formularios/n7-whatsapp.md) | [Plan N7](2026-12-15-etapa-n7-whatsapp.md) | 6 | 3 | Pendiente |
| N8 · Catálogo de eventos, empresas y secuencias | N7 | [Spec](formularios/n8-secuencias.md) | [Plan N8](2026-12-15-etapa-n8-secuencias.md) | 25 | 6 | Pendiente |
| N9 · Asistente y servidor MCP | N8 | [Spec](formularios/n9-asistente-mcp.md) | [Plan N9](2026-12-15-etapa-n9-asistente-mcp.md) | 8 | 3 | Pendiente |
| N10 · MCP saliente y bases externas | N9 | [Spec](formularios/n10-fuentes-externas.md) | [Plan N10](2026-12-15-etapa-n10-fuentes-externas.md) | 19 | 4 | Pendiente |
| N11 · Push, SMS, avisos internos, webhooks y chat | N4, N6, N8 | [Spec](formularios/n11-canales.md) | [Plan N11](2026-12-15-etapa-n11-canales.md) | 28 | 6 | Pendiente |
| N12 · Resultados, operación y cierre integral | N9, N10, N11 | [Spec](formularios/n12-operacion.md) | [Plan N12](2026-12-15-etapa-n12-operacion.md) | 13 | 4 | Pendiente |

**Preparación, N0.** Las trece parejas deben ser identificables por el lector de contrato. Comprobar claves N, cierre, validación de etapas, catálogo de orígenes y autoridad por dato. La lectura de una spec no prueba por sí sola que la etapa esté alineada con el código. Los ajustes de arneses, identidad y contratos internos se programan en sus etapas. El conteo incluye operaciones vigentes reutilizadas y distingue variantes por acceso. Una escena puede ser un diálogo o componente.

**Primera salida, N1–N3.** Lucía envía una solicitud. Si sigue pendiente, el equipo autorizado recibe el escalamiento. La decisión se ve en la bandeja aun después de salir del resumen. Si la autorización cambia, el correo se suprime. Esta salida es útil sin campañas, sin WhatsApp y sin fuentes externas.

**Segunda salida, N4–N7.** Plataforma anuncia mantenimiento y constata cobertura. Delta envía una campaña autorizada a cuentas vinculadas y contactos externos. Se prueba la baja con el lote en curso y se concilia WhatsApp sin un envío paralelo.

**Tercera salida, N8–N12.** Un origen instalado publica un hecho, una secuencia aplica el calendario y una integración consulta o solicita un disparo autorizado. Un cambio de esquema externo bloquea esa observación. Un incidente de canal se puede contener sin frenar la identidad ni los demás canales.

## Preparación y dependencias reales

| Entrada | Qué tiene que quedar demostrado | Qué se puede adelantar |
|---|---|---|
| [E10-H](2026-12-12-etapa-10-almacenamiento-hibrido.md) | H01 clasifica cada dato. H02–H06 resuelven asignación, provisión, destino, contexto y barreras. H07 confirma trabajo y aceptación por identidad. H08–H09 demuestran traslado, restauración, bajas y compatibilidad. | Diseño, casos de prueba y contratos. No dar por existente una transacción que cruza bases. |
| [Mensajería M1–M4](2026-12-15-etapa-10-mensajeria.md) | Confirmar por familia el transporte activo, presupuesto, orden, reanudación y topología de despliegue. Confirmar en el plan vigente lo validado en local y el corte real. M1 y M2 locales, M3 parcial y el ensayo de M4 no acreditan por sí solos la migración de cada familia. | Modelar identidad del efecto y simulación sin publicar mensajes. |
| Módulos y suscripciones | Catálogo, topes efectivos, baja, período de prueba y reactivación. | Mantener las funciones gratuitas separadas desde el primer diseño. |
| Formularios, WhatsApp y catálogos | El área ya declara la transición y la visibilidad. Acordar el único dueño de cada efecto existente. | Dibujar con un caso de aprobación conocido y datos ficticios. |
| [Chats esperando del job 11](2026-12-18-etapa-10-tareas-de-plataforma.md#jp4--job-11--chats-esperando) | En N7 integrar el aviso del equipo con la identidad y recuperación por RabbitMQ de E10. Conservar un único responsable del correo. | Probar que el Centro respeta el plazo y «No avisar» sin crear otro disparo ni duplicar correos. |
| [Difusiones del job 12](2026-12-15-etapa-10-mensajeria.md#job-12--difusiones-de-whatsapp) | En N7 correlacionar la campaña existente y sus resultados. Mantener un único responsable del envío y de su recuperación por RabbitMQ. | Probar que una campaña visible desde ambas áreas conserva los destinatarios, sus estados y la pausa por vencimiento sin generar otro envío. |
| Integraciones | KAN-341 para el borde propio. KAN-476 y [KAN-477](2026-12-07-bases-externas-por-tunel.md) para sus respectivos conectores. | Validar con dobles. La espera por un conector no habilita un atajo por SQL o HTTP ni bloquea las entregas internas. |
| [Vencimiento de credenciales del job 10](2026-12-18-etapa-10-tareas-de-plataforma.md#jp4--job-10--integraciones) | Integraciones aporta el vencimiento al crear o rotar. El Centro programa por RabbitMQ según la anticipación definida en Plataforma y reemplaza el aviso diario sin duplicar la campana. La limpieza de comentarios sigue en E10. | Verificar credenciales existentes, cambio de plazo, revocación y reentrega con la misma identidad del aviso. |

El orden de la tabla es una propuesta de ejecución. N11 puede trabajar con los contratos aprobados de N4, N6 y N8 mientras espera una certificación externa de N10. N12 muestra explícitamente la cobertura pendiente. Ninguna familia sin prueba se da por verificada.

## Cómo arrancar

1. **Fase 2 cerrada el 16/12/2026.** Las [61 pantallas](2026-12-15-notificaciones-diseno.md#texto-para-diseño) están aprobadas con las correcciones de la 06 y la 41. Conservar las versiones de cada spec. Antes de programar, comprobar las dependencias y la [consolidación de fase 4](#consolidación-documental-de-fase-4).
2. Abrir el texto **Contrato** del [plan N0](2026-12-16-etapa-n0-cimientos.md). Confirmar K0 contra el código del momento y cerrar K1. Los desvíos de producto vuelven al usuario. Los técnicos se anotan en el plan.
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
