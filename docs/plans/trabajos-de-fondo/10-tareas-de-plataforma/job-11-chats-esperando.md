# E10 · Job 11 · Chats esperando

_Fecha de origen · 2026-12-18_

**Estado:** pendiente · Parte de JP4 del [plan de tareas de Plataforma](plan.md#jobs). La forma de trabajo, el contrato JP2, el front y las pruebas comunes están en el plan. Cómo funciona hoy el aviso está en [atención](../../../features/whatsapp-atencion.md#equipos-y-atención).

Retirar el barrido de `whatsapp.waiting-notice` cada 15 minutos. Resolver la recuperación con RabbitMQ en E10, sin esperar al Centro de avisos. Mantener el plazo o «No avisar» en cada equipo. Una vez retirado, excluir el job del panel de Hangfire.

1. **Lo que hoy solo retoma el barrido.** Darle su propia señal a cada caso antes de retirarlo, sin sondeos ni cadenas sin límite:
   - el módulo Asistente se apaga, vence o se prende, y con eso cambia qué chats esperan a una persona;
   - se reactiva una organización suspendida;
   - un equipo sin nadie a quien escribirle suma un correo porque un integrante lo agrega o reactiva su cuenta;
   - un chat empieza a esperar al mismo tiempo que se acorta el plazo de su equipo, y su señal queda con el plazo largo.
2. **Intentos agotados.** Dejar visible para revisión la señal que agota sus intentos. Conciliar una entrega de correo incierta antes de reenviar.
3. **Prueba y corte.** Sumar a `WhatsAppWaitingNoticeTests`, que ya corre por la señal y su consumidor, los casos del punto 1, los eventos invertidos y el agotamiento. Conciliar una vez las esperas y marcas previas. Con dos versiones compatibles, comprobar reversión, cero correos duplicados y cero consultas periódicas en reposo. Retirar registro, cron persistido, job, consulta de descubrimiento y función SQL en orden compatible. Conservar el consumidor y la deduplicación del correo.
4. **Función de la versión anterior.** Borrar `tenant.list_whatsapp_organizations_with_due_waiting_notices` y sus líneas de `StorageCrossings.txt` en el despliegue siguiente al de `list_whatsapp_organizations_with_due_person_waits`: hasta entonces la llama la versión que convive.
