# ADR 0083 · Transición a RabbitMQ por familia de mensajes

**Estado:** vigente · **Programada:** parcial (E10) · **Aceptada:** 2026-12-15

Implementación por etapas en [E10](../plans/2026-12-15-etapa-10-mensajeria.md). Enmienda [0076](0076-mensajeria-y-trabajos-programados.md) solo para las familias transferidas. Hasta su traspaso siguen las reglas de Wolverine. Los trabajos por calendario siguen con Hangfire.

## Contexto

El transporte actual consulta PostgreSQL periódicamente aunque las colas estén vacías. Se decidió usar RabbitMQ para distribución, entrega diferida, confirmaciones y reentregas, sin construir otro planificador ni buscar pendientes por reloj. Deben sobrevivir los contratos históricos, los turnos por organización (0080), dos versiones simultáneas (0060), el aislamiento y la ubicación de los datos (0081).

## Decisión

1. Un único productor por efecto y familia. En M1 solo produce Wolverine. Se despliegan primero lectores compatibles y estructura aditiva sin conexiones nuevas en reposo. Cada transferencia posterior exige cercar al productor anterior, conocer los pendientes, reconciliar por identidad estable y poder invertir el corte. Queda prohibido publicar por ambos caminos para comparar.
2. Guardar el evento en la transacción que cambia el negocio, en la misma base operativa. El outbox técnico no reemplaza los registros de entrega a personas ni sus estados inciertos. Identidad de efecto estable entre restauraciones, revisión y entregas. Origen, linaje de base y generación identifican al titular. Al restaurar hay que aislar el origen anterior, renovar linaje y conciliar antes de habilitar salidas.
3. Titular único por origen, con sesión directa PostgreSQL. Activar LISTEN antes de drenar al tomar propiedad y al reconectar. La escritura emite una señal transaccional sin datos sensibles. En reposo esperar eventos. Solo se permite un temporizador para un reintento técnico ya identificado. Una señal omitida en una sesión sana puede dejar trabajo pendiente hasta otro aviso, reconexión o recuperación explícita. El silencio por sí solo no demuestra que la cola esté vacía.
4. El publicador de Infrastructure envía mensajes persistentes con ruta obligatoria y confirmación individual. Solo registra éxito confirmado con linaje y generación vigentes. Diferenciar pérdida de titularidad, cierre parcial, rechazo transitorio y contrato inválido. Fallo de conexión antes de publicar no consume intentos de negocio. Una generación no impide duplicados ya enviados. Mantener `reject-publish` en quorum queues con transferencia al menos una vez a la cola de fallidos.
5. El ámbito de seguridad y la clave de reparto son independientes. Plataforma conserva organización nula. El ámbito autorizado se valida contra el catálogo y el cuerpo antes de entrar al scope. Ningún nombre CLR recibido decide qué instanciar. Mantener los límites de concurrencia, orden por turno, reintentos por contrato, llavero, versiones desconocidas y cierre de fallidos. Un ACK requiere conclusión durable o continuación recuperable. El vencimiento de una reserva no comprueba que el proveedor no actuó. Conciliar los intentos externos inciertos antes de repetirlos.
6. Separar la observación del despacho. Contadores de señales, confirmaciones, reentregas, fallidos y cambios de propietario sin datos personales. Diagnóstico SQL explícito a pedido. Sin sondeo de pendientes por cron, salud o métricas. Mantener limpiezas con retención definida. No borrar obligaciones abiertas.

## Consecuencias

La garantía es al menos una vez con idempotencia por efecto. Una caída entre confirmación y registro puede duplicar una entrega. Se conserva el catálogo de Application y se limita el código específico a Infrastructure. RabbitMQ agrega operación, conexiones y almacenamiento que se miden antes del despliegue. M1 no autoriza contratar recursos, cambiar el tráfico, retirar rescates existentes ni modificar los plazos que ve el usuario.
