# E10 · Job 18 · Avisos de presupuesto del Asistente

_Fecha de origen · 2026-12-18_

**Estado:** pendiente · Parte de JP4 del [plan de tareas de Plataforma](plan.md#jobs). La forma de trabajo, el contrato JP2, el front y las pruebas comunes están en el plan.

**Decisión aprobada, pendiente de implementación.** Retirar el barrido de `assistant.budget-alerts` cada diez minutos. Conservar el cálculo al cerrar el consumo, los avisos del 80 % y del 100 % y el envío inmediato por Outbox. Recuperar por eventos en la familia existente `work`. Al completar el corte, sacar el job del calendario configurable. El [Centro de avisos](../../notificaciones/reglas-y-avisos.md#inventario-de-orígenes-y-hechos) comparte el historial y los resultados de entrega.

## Defectos actuales

Los cuatro que listaba esta ficha y KAN-826 ya están corregidos en el código, con el barrido activo.

| Defecto | Cómo quedó |
|---|---|
| Meses cerrados | `AssistantBudgetNotifier.EnqueueAsync` vence la alerta de un mes terminado con `ExpiredAtUtc`, sin enviarla, y acorta la vigencia del correo al fin del mes. Lo prueban `AssistantBudgetOutboxTests` y `AssistantBudgetOutboxValidityTests`. |
| Pendientes eternos | `AssistantBudgetAlertRepository.ListPendingAsync` pagina de a 100 y deja afuera lo encolado y lo vencido, con un índice parcial. `AssistantBudgetAlertJob` abre un alcance por alerta: la que falla no frena a las demás. |
| Un solo sello | `AssistantBudgetDelivery` guarda cada entrega con su alerta, el ID del correo, el HMAC del destino y el resultado final. `AssistantBudgetDeliveryPolicy` lo consolida como observador del Outbox y, si el proceso cae antes, al purgarlo el job 1. |
| Destino y ámbito | Antes de despachar, `EmailChannelSender` vuelve a mirar con `AssistantBudgetDeliveryPolicy` el mes, la organización, el módulo y el destinatario. Si ya no corresponde, cancela el correo sin reintento. El reintento encola con la organización del mes. |
| Módulo apagado (KAN-826) | `AssistantBudgetAlertNoticeBuilder.BuildAsync` no arma el aviso de una organización con el Asistente apagado o vencido. La alerta queda pendiente y sale una sola vez si lo recupera en el mismo mes. |

Con esto ya están hechos la revalidación, el ámbito, el vencimiento y la conciliación histórica del paso 2, y el registro por entrega del paso 3. Hasta el corte, el barrido relee cada diez minutos las alertas del mes en curso que siguen sin destinatario o con el módulo apagado. Tampoco hay todavía una revisión visible de los inciertos y agotados.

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
