# E10 · Mensajería por eventos

**Estado:** M2 en curso. Pasó la convivencia y la reversión local entre la versión previa y M1. Wolverine conserva todo el tráfico. Se retira al completar el traspaso, llevando las reglas a las fichas vivas. [Hoja de ruta](2026-09-27-plan-de-desarrollo.md) · [ADR 0083](../decisions/0083-transporte-rabbitmq.md) · [Arranque y copias](2026-10-16-etapa-10-arranque-y-copias.md) · [Almacenamiento híbrido](2026-12-12-etapa-10-almacenamiento-hibrido.md).

## Forma de trabajo y contrato

Modo rápido. Contrato interno, back, revisión, correcciones y verificación. Sin front, cambios HTTP ni permisos nuevos en M1. El contrato sale de `QueuedMessageDefinition` y los contribuidores instalados, incluidos tipos históricos. Con todos los módulos hay 27 identidades en 10 colas, cinco de Plataforma. La identidad y la versión lógica seleccionan un tipo permitido. El lector contrasta cola, versión y organización del sobre con el contrato y el cuerpo. Fallar cerrado ante discrepancia. Un contrato futuro se difiere con límite y diagnóstico sin gastar el presupuesto del negocio.

En el esquema privado `dispatch` de cada base operativa, el titular se identifica por origen, linaje y generación. Evento con ID, identidad y versión, revisión, clave estable del efecto, organización opcional, clave de reparto obligatoria, cuerpo, fechas UTC de alta, entrega y reintento, estado de publicación y cuarentena. Unicidad por origen, efecto y revisión. Una entrega técnica puede repetirse. El historial por efecto registra reserva, token de intento, vencimiento y cierre independiente de la publicación. Conservar la obligación durante una reentrega concurrente. Las tablas técnicas quedan fuera del modelo de negocio. Sin acceso directo de `mt_app` a datos de otras organizaciones. El rol dueño migra. El validador de la versión anterior exige acceso de `mt_app` a todas las tablas de `messaging`. Mantener separadas las nuevas evita romper el arranque de N. Los permisos del transporte se habilitan únicamente para operaciones probadas.

### Contrato técnico v1

- **Ruta.** Un espacio virtual de RabbitMQ por origen operativo antes de habilitar más de una base. Las colas se llaman `dispatch.<cola>`. Cada suscripción escucha solo el origen asignado. El contrato está en `Type`, el ID del evento en `MessageId` como UUID con guiones, el linaje en `lineage` y el mismo ID en el cuerpo binario de 16 bytes según `Guid.ToByteArray()`. La entrega futura usa `x-opt-delivery-time` en milisegundos Unix. Configurar quorum queues y cola de fallidos antes de activar una familia.
- **Lectura.** El broker transporta una referencia. La sesión del origen comprueba ID, linaje, cola e identidad contra la fila guardada. La versión 1 usa JSON UTF-8 con nombres CLR, parámetros obligatorios presentes y campos aditivos permitidos. El registro del efecto y su reserva se modifican en transacciones breves. La ejecución de negocio usa los servicios y sus propias unidades de trabajo.
- **Continuidad.** Una reserva válida genera una nueva entrega diferida que se confirma antes del ACK anterior. Una reserva vencida con resultado incierto pasa a revisión. Al agotar intentos, cerrar en negocio y derivar a fallidos. El control de conexión de Npgsql durante LISTEN usa tráfico de protocolo. El suplente espera el bloqueo sin vencimiento de comando. Ninguno busca encargos por reloj.
- **Activación.** En M1 los adaptadores se construyen en pruebas. No se registran suscripciones, productores ni sesiones de transporte en la API. No hay credenciales nuevas ni interruptor que permita activarlos por accidente. Antes de transferir `files` definir permisos mínimos del emisor y receptor, escritura transaccional y topología de la primera familia. La cuenta de administración usada para simularlo en una base de pruebas queda excluida del despliegue.

## Tareas del back

| Paso | Cambio | Verificación previa al cierre |
|---|---|---|
| K0 | Revisar 0076, 0080, 0081, catálogo, coste y prototipos locales. | Hecha. La medida del transporte en reposo no representa toda la API. |
| M1.1 | Hecha. Decisión y contrato interno. | ADR 0083 e índice. Wolverine sigue activo. |
| M1.2 | Hecha. Migración aditiva de Infrastructure, propiedad, eventos, historial, señal al insertar. | Up y Down vacío, rechazo del Down con datos, permisos, rollback sin aviso, identidad y aislamiento. |
| M1.3 | Hecha. Adaptador de lectura en Queues y paridad de catálogo y DI. | 27 contratos, módulo desconocido, identidad futura, ámbito y cuerpo incoherentes, enrutamiento, versiones y límites. |
| M1.4 | Hecha. Selección y confirmación con titularidad. | Plataforma sola y mezclada, 33, 64, 65 y 129 organizaciones con carga sostenida, 50.000 reintentos futuros con uno y con miles de listos, cierre de 1 de 64 y titular obsoleto. |
| M1.5 | Implementada en local. Transporte y consumidor desactivados por defecto. | Aviso al tomar propiedad, inactividad sin sondeo, corte TCP silencioso sin cierre forzado, reconexión, saturación, confirmaciones parciales y caídas. Entrega repetida con reserva viva, caída de su dueño y recuperación durable. Cuatro rechazos seguidos deben cerrar el negocio o dejar revisión recuperable. |
| M1.6 | Verificación local de paridad, telemetría y convivencia. | Pruebas dirigidas de `BackgroundCatalogTests`, `MessageQueueOutboxTests`, `QueuedMessageRunnerTests`, `MessagingSchemaDriftTests` y `QueuedMessageRetryJitterTests`. Llavero, interruptores, terminales, cuatro trabajos simultáneos con límite cuatro, contrato futuro y reversión de esquema. Convivencia local comprobada en M2.0. |
| M2.0 | Hecha en local. API anterior y M1 con Wolverine sobre la misma base. | Ambas arrancan con el esquema ampliado. Borrados programados en ambos sentidos, también tras caída abrupta sin otra réplica. La reversión conserva el esquema y los eventos privados pendientes. |
| M2.1 | Pendiente. Preparar el cambio de productor de `files` por base y familia dentro de la transacción. | Retirar copias que ignoran la barrera. Ensayar ida y vuelta con generaciones nuevas y un solo productor por efecto. Conciliar por ID y dejar que cada transporte termine lo que ya aceptó. |
| M2–M4 | Traspasar archivos, Formularios y las familias restantes por dependencia. | Antes de cada corte, comprobar 101 acciones, continuidad de turnos Redis, productor sin drenaje local, reactivación de WhatsApp, recuperación de respuesta pagada y pausa de difusiones vencidas según corresponda. |
| J1–J3, I1–I2 y R1–R3 | Sustituir despertares por eventos, medir en despliegue, retirar estructuras anteriores al final. | Mantener limpiezas, medir reposo, latencia, recuperación y costo. B7 ya asigna 35 conexiones durante convivencia. Presupuestar toda sesión y pool adicional antes de activarlos. |

## Alcance de las comprobaciones de M1

- PostgreSQL y RabbitMQ descartables. La prueba de transporte ejecuta un mensaje de archivos sin archivos reales. Con dos publicadores se confirmó una fila sin aviso visible al titular. Al cancelar esa instancia el suplente tomó la siguiente generación y publicó una sola entrega con el mismo ID. El caso de reserva abandonada simula el registro de quien murió. El caso de saturación incluye una fila que ya lleva cuatro intentos. La prueba de pérdida silenciosa descarta la respuesta de la conexión al titular, sin provocar un cierre desde el simulador.
- La inactividad se observó en la sesión del publicador local, con keepalive acortado en la prueba. No extrapolar a todo el producto. La señal perdida después del commit sin fallo detectable sigue requiriendo un nuevo aviso, reconexión o recuperación explícita.
- El publicador confirma de a una entrega dentro de cada lote de hasta 64. Medir caudal y costo de esta implementación antes del corte. Las cifras de los prototipos que publicaban varias a la vez no sirven para dimensionarla.
- En el inventario puntual de `files`, revisar también `messaging.wolverine_incoming_envelopes` por identidad, estado y fecha. Un borrado diferido puede figurar como `Scheduled` con las dos tablas de la cola vacías. Separar los `Handled` de los pendientes y conciliar salida, entrada, cola, fallidos y efectos antes del corte.
- Antes de habilitar una ruta faltan la reversión entre transportes, las pruebas operativas en destino, la conciliación de efectos externos y la restauración. El retiro de Wolverine y de los rescates de Hangfire sigue pendiente.

## Escala, revisión y verificación

Completar una vuelta de organizaciones antes de repetir. Evitar que la última página concentre el caudal. Medir planes con altas y reintentos vencidos mezclados y limitar el lote. No retener una transacción SQL durante AMQP o HTTP. La concurrencia efectiva se mide aparte del prefetch. Mantener los contadores operativos sin búsquedas periódicas. Separar los estados encolado, aceptado y entregado. El vencimiento efectivo de difusión es el menor entre el plazo de campaña si existe y el máximo de Plataforma. Pausar lo pendiente para decisión del operador.

**Contrato.** Verificá la paridad contra los contribuidores y el aislamiento antes de implementar. No cambies OpenAPI ni el front.

**Back.** Prepará M2.1 con prueba dirigida primero y build de solución. Mantené Wolverine como único productor activo hasta verificar el corte y la vuelta atrás en laboratorio. Usá solo bases descartables y proveedores simulados. Ante un fallo mantené el dueño anterior.

**Revisión.** Contrastá el diff con ADR 0083, la matriz anterior y las reglas de migración, RLS, concurrencia y trabajos de fondo. Diferenciá lo ejecutado de lo pendiente. No declarar el traspaso hasta verificar convivencia y recuperación por efecto.
