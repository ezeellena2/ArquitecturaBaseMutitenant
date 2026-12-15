# E10 · Mensajería por eventos

**Estado:** en curso · M1. Se retira al completar el traspaso, llevando las reglas a las fichas vivas. [Hoja de ruta](2026-09-27-plan-de-desarrollo.md) · [ADR 0083](../decisions/0083-transporte-rabbitmq.md) · [Arranque y copias](2026-10-16-etapa-10-arranque-y-copias.md) · [Almacenamiento híbrido](2026-12-12-etapa-10-almacenamiento-hibrido.md).

## Forma de trabajo y contrato

Modo rápido. Contrato interno, back, revisión, correcciones y verificación. Sin front, cambios HTTP ni permisos nuevos en M1. El contrato sale de `QueuedMessageDefinition` y los contribuidores instalados, incluidos tipos históricos. Con todos los módulos hay 27 identidades en 10 colas, cinco de Plataforma. La identidad y la versión lógica seleccionan un tipo permitido. El lector contrasta cola, versión y organización del sobre con el contrato y el cuerpo. Fallar cerrado ante discrepancia. Un contrato futuro se difiere con límite y diagnóstico sin gastar el presupuesto del negocio.

En `messaging` de cada base operativa, el titular se identifica por origen, linaje y generación. Evento con ID, identidad y versión, revisión, clave estable del efecto, organización opcional, clave de reparto obligatoria, cuerpo, fechas UTC de alta, entrega y reintento, estado de publicación y cuarentena. Unicidad por origen, efecto y revisión. Una entrega técnica puede repetirse. El historial por efecto registra reserva, token de intento, vencimiento y cierre independiente de la publicación. Conservar la obligación durante una reentrega concurrente. Las tablas técnicas quedan fuera del modelo de negocio. Sin acceso directo de `mt_app` a datos de otras organizaciones. El rol dueño migra. Los permisos del transporte se habilitan únicamente para operaciones probadas.

## Tareas del back

| Paso | Cambio | Verificación previa al cierre |
|---|---|---|
| K0 | Revisar 0076, 0080, 0081, catálogo, coste y prototipos locales. | Hecha. La medida del transporte en reposo no representa toda la API. |
| M1.1 | Formalizar decisión, contrato y pruebas. | ADR 0083 e índice. Wolverine sigue activo. |
| M1.2 | Migración aditiva de Infrastructure, propiedad, eventos, historial, señal al insertar. | Up y Down vacío, rechazo del Down con datos, permisos, rollback sin aviso, identidad y aislamiento. |
| M1.3 | Adaptador de lectura en Queues y paridad de catálogo y DI. | Probar 27 contratos y módulos ausentes, identidad futura, ámbito y cuerpo incoherentes, enrutamiento, versiones y límites. |
| M1.4 | Selección y confirmación con titularidad. | Plataforma sola y mezclada, 33, 64, 65 y 129 organizaciones con carga sostenida, 50.000 reintentos futuros con uno y con miles de listos, cierre de 1 de 64 y titular obsoleto. |
| M1.5 | Transporte y consumidor desactivados por defecto. | Aviso al tomar propiedad, inactividad sin sondeo, corte TCP silencioso sin cierre forzado, reconexión, saturación, confirmaciones parciales y caídas. Entrega repetida con reserva viva, caída de su dueño y recuperación durable. Cuatro rechazos seguidos deben cerrar el negocio o dejar revisión recuperable. |
| M1.6 | Paridad, telemetría y convivencia. | Pruebas dirigidas de `BackgroundCatalogTests`, `MessageQueueOutboxTests`, `QueuedMessageRunnerTests`, `MessagingSchemaDriftTests` y `QueuedMessageRetryJitterTests`. Verificar llavero, interruptores, terminales, cuatro trabajos simultáneos con límite cuatro, N/N+1 y reversión. |
| M2–M4 | Traspasar primero archivos y Formularios, luego las familias restantes por dependencia. | Antes de cada corte, comprobar 101 acciones, continuidad de turnos Redis, productor sin drenaje local, reactivación de WhatsApp, recuperación de respuesta pagada y pausa de difusiones vencidas según corresponda. |
| J1–J3, I1–I2 y R1–R3 | Sustituir despertares por eventos, medir en despliegue, retirar estructuras anteriores al final. | Mantener limpiezas, medir reposo, latencia, recuperación y costo. B7 ya asigna 35 conexiones durante convivencia. Presupuestar toda sesión y pool adicional antes de activarlos. |

## Escala, revisión y verificación

Completar una vuelta de organizaciones antes de repetir. Evitar que la última página concentre el caudal. Medir planes con altas y reintentos vencidos mezclados y limitar el lote. No retener una transacción SQL durante AMQP o HTTP. La concurrencia efectiva se mide aparte del prefetch. Mantener los contadores operativos sin búsquedas periódicas. Separar los estados encolado, aceptado y entregado. El vencimiento efectivo de difusión es el menor entre el plazo de campaña si existe y el máximo de Plataforma. Pausar lo pendiente para decisión del operador.

**Contrato.** Verificá la paridad contra los contribuidores y el aislamiento antes de implementar. No cambies OpenAPI ni el front.

**Back.** Implementá M1 por tarea con prueba dirigida primero y build de solución. No registres productores alternativos activos. Usá solo bases descartables y proveedores simulados. Ante un fallo mantené el dueño anterior.

**Revisión.** Contrastá el diff con ADR 0083, la matriz anterior y las reglas de migración, RLS, concurrencia y trabajos de fondo. Diferenciá lo ejecutado de lo pendiente. No declarar el traspaso hasta verificar convivencia y recuperación por efecto.
