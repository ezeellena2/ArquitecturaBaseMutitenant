# E10 · Job 18 · Avisos de presupuesto del Asistente

_Fecha de origen · 2026-12-18_

**Estado:** pendiente · Parte de JP4 del [plan de tareas de Plataforma](plan.md#jobs). La forma de trabajo, el contrato JP2, el front y las pruebas comunes están en el plan.

**Decisión aprobada, pendiente de implementación.** Retirar el barrido de `assistant.budget-alerts` cada diez minutos. Conservar el cálculo al cerrar el consumo, los avisos del 80 % y del 100 % y el envío inmediato por Outbox. Recuperar por eventos en la familia existente `work`. Al completar el corte, sacar el job del calendario configurable. El [Centro de avisos](../../notificaciones/reglas-y-avisos.md#inventario-de-orígenes-y-hechos) comparte el historial y los resultados de entrega.

## Pendiente mientras siga el barrido

El barrido relee cada diez minutos las alertas del mes en curso que siguen sin destinatario o con el módulo apagado. No hay una revisión visible de los envíos inciertos y agotados.

## Pasos

1. **Señales transaccionales.** En `AssistantBudgetNotifier`, emitir una vez al crear una alerta sin destinatarios. Emitir también, en la transacción del cambio, al verificar el correo, activar la cuenta, cambiar de dueño, recuperar membresía u organización (incluida la que gestiona el correo), configurar soporte o reactivar el módulo. Se conservan todas porque cada una puede volver elegible a un destinatario. La señal del cambio se emite sin consultar antes si hay alertas pendientes: en `READ COMMITTED` esa consulta puede no ver una alerta que se confirma después y la señal se perdería. Usar puertos neutrales e `IModuleActivationObserver`. Registrar el contrato en `AssistantQueuedMessageContributor` y por migración en `messaging.route_message`, con validación de origen y ámbito. Un cambio en Personal o Plataforma puede afectar alertas de varias organizaciones: declarar ese caso en la lista explícita de ámbito nulo. Llevar solo referencias. Probar ambos órdenes de confirmación sin actividad posterior.
2. **Recuperación acotada.** Al consumir la señal, consultar solo los pendientes del cambio por páginas con continuación y aislamiento por alerta. Reutilizar `RetryAsync`, el bloqueo por mes y la identidad por mes, financiación y umbral. Distinguir bloqueo de ausencia. Sin destinatarios, terminar la señal sin programar otra.
3. **Revisión visible.** Derivar los envíos inciertos y agotados a una revisión visible, sin repetir la tanda ni reenviar los aceptados. Los reintentos siguen siendo del Outbox, por mensaje: no agregar contadores ni próximos intentos propios ([trabajos de fondo](../../../rules/trabajos-de-fondo.md)).
4. **Pruebas y retiro.** Ampliar `AssistantBudgetOutboxTests`, `AssistantBudgetOutboxValidityTests` y las pruebas de transporte. Con el barrido apagado, dos réplicas, Personas y dos organizaciones, probar:
   - el último cambio de destinatario en ambos órdenes de confirmación, sin actividad posterior;
   - más de una página y una alerta que falla sin frenar a las demás;
   - revocación entre el encolado y el envío;
   - cambio y cierre de mes;
   - caída después del commit y antes del observador;
   - interrupción, pérdida del broker y reentrega;
   - con tres destinatarios, uno aceptado, uno incierto y uno fallido, con la purga del job 1 en el medio.

   Contar envíos por destino en correo simulado, incluida aceptación sin respuesta. Desplegar lectores compatibles antes de emitir y probar reversión. Medir con `EXPLAIN` el índice parcial de pendientes si el listado sobrevive al corte. Exigir cero búsquedas periódicas y cero duplicados antes de retirar registro, cron persistido, clase y listado global.
