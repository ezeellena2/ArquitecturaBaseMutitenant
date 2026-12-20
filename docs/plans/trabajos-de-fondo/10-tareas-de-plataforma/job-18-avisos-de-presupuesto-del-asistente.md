# E10 · Job 18 · Avisos de presupuesto del Asistente

_Fecha de origen · 2026-12-18_

**Estado:** pendiente · Parte de JP4 del [plan de tareas de Plataforma](plan.md#jobs). La forma de trabajo, el contrato JP2, el front y las pruebas comunes están en el plan.

**Decisión aprobada, pendiente de implementación.** Retirar el barrido de `assistant.budget-alerts` cada diez minutos. Conservar el cálculo al cerrar el consumo, los avisos del 80 % y del 100 % y el envío inmediato por Outbox. Recuperar por eventos en la familia existente `work`. Al completar el corte, sacar el job del calendario configurable. El [Centro de avisos](../../notificaciones/reglas-y-avisos.md#inventario-de-orígenes-y-hechos) comparte el historial y los resultados de entrega.

## Defectos actuales

Están en el código y siguen pendientes. Se corrigen con el barrido activo, antes del corte.

| Defecto | Hoy |
|---|---|
| Meses cerrados | `AssistantBudgetNotifier.EnqueueAsync` toma el vencimiento solo de la vigencia del Outbox. Una alerta de un mes cerrado sin destinatarios se envía cuando aparece uno, con un tope ya vencido. `AssistantBudgetOutboxTests` hoy encola un mes cerrado y hay que invertir esa prueba. |
| Pendientes eternos | `AssistantBudgetAlertRepository.ListPendingAsync` lista todas las alertas sin encolar, sin página, sin límite de mes y sin índice parcial. Las relee 144 veces por día y nunca bajan. Una excepción en una alerta corta el recorrido de las demás. |
| Un solo sello | `AssistantBudgetAlert` tiene un único `EnqueuedAtUtc`, sin registro por destino ni ID del correo. |
| Destino y ámbito | El envío del Outbox no revalida módulo, correo verificado ni membresía antes de despachar. Verificar al implementar si el reintento desde el job encola sin `TenantId`. |

Ticket relacionado: KAN-826, una alerta pendiente puede salir después de apagar el Asistente.

## Pasos

1. **Señales transaccionales.** En `AssistantBudgetNotifier`, emitir una vez al crear una alerta sin destinatarios. Emitir también, en la transacción del cambio, al verificar el correo, activar la cuenta, cambiar de dueño, recuperar membresía u organización (incluida la que gestiona el correo), configurar soporte o reactivar el módulo. Se conservan todas porque cada una puede volver elegible a un destinatario. La señal del cambio se emite sin consultar antes si hay alertas pendientes: en `READ COMMITTED` esa consulta puede no ver una alerta que se confirma después y la señal se perdería. Usar puertos neutrales e `IModuleActivationObserver`. Registrar el contrato en `AssistantQueuedMessageContributor` y por migración en `messaging.route_message`, con validación de origen y ámbito. Un cambio en Personal o Plataforma puede afectar alertas de varias organizaciones: declarar ese caso en la lista explícita de ámbito nulo. Llevar solo referencias. Probar ambos órdenes de confirmación sin actividad posterior.
2. **Recuperación acotada.** Consultar solo pendientes del cambio por páginas con continuación y aislamiento por alerta. Reutilizar `RetryAsync`, el bloqueo por mes y la identidad por mes, financiación y umbral. Distinguir bloqueo de ausencia. Sin destinatarios, terminar la señal sin programar otra. Revalidar módulo, acceso y destino antes de encolar, y otra vez al despachar el correo: si ya no corresponde, cancelar ese mensaje sin reintento. Encolar con el ámbito explícito de la alerta. Aplicar en ambos caminos el menor vencimiento entre `AssistantBudgetMonth.EndUtc` y la vigencia configurada del Outbox. La conciliación histórica marca como vencidas, sin enviarlas, las alertas de meses cerrados, que quedan en el historial.
3. **Una tanda por umbral.** Guardar atómicamente la marca de encolado y un registro por alerta, destino y ID del correo del Outbox. Los reintentos son del Outbox, por mensaje: no agregar contadores ni próximos intentos propios ([trabajos de fondo](../../../rules/trabajos-de-fondo.md)). Consolidar con `IOutboxDeliveryObserver` después del commit y con `IOutboxRetentionParticipant` antes de que el job 1 purgue, siguiendo `FormEmailRetentionParticipant`. El observador corre después del commit y en memoria: si el proceso cae, solo el participante garantiza la consolidación. El participante lee el estado final de cada mensaje, incluido el incierto, que el observador no informa. No reenviar aceptados. Derivar inciertos y agotados a revisión visible sin repetir la tanda.
4. **Pruebas y retiro.** Ampliar `AssistantBudgetOutboxTests`, `AssistantBudgetOutboxValidityTests` y las pruebas de transporte. Con el barrido apagado, dos réplicas, Personas y dos organizaciones, probar:
   - el último cambio de destinatario en ambos órdenes de confirmación, sin actividad posterior;
   - más de una página y una alerta que falla sin frenar a las demás;
   - revocación entre el encolado y el envío;
   - cambio y cierre de mes;
   - caída después del commit y antes del observador;
   - interrupción, pérdida del broker y reentrega;
   - con tres destinatarios, uno aceptado, uno incierto y uno fallido, con la purga del job 1 en el medio.

   Contar envíos por destino en correo simulado, incluida aceptación sin respuesta. Desplegar lectores compatibles antes de emitir, conciliar una vez los pendientes históricos y probar reversión. Medir con `EXPLAIN` el índice parcial de pendientes si el listado sobrevive al corte. Exigir cero búsquedas periódicas y cero duplicados antes de retirar registro, cron persistido, clase y listado global.
