---
title: "ADR 0083 · Transición a RabbitMQ por familia de mensajes"
sidebarTitle: "Transición a RabbitMQ por familia de mensajes"
---

<Info>
**Estado:** vigente · **Programada:** parcial (E10) · **Aceptada:** 2026-12-15
</Info>

Implementación por etapas en [E10](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/2026-12-15-etapa-10-mensajeria.md). Enmienda [0076](/decisions/0076-mensajeria-y-trabajos-programados) solo para las familias transferidas. Las diez familias usan RabbitMQ desde R3. Los trabajos por calendario siguen con Hangfire.

## Enmienda R3 · 17/12/2026

Se retira la dependencia de Wolverine. Las migraciones históricas se conservan para bases de versiones anteriores. Antes de actualizar hay que drenar los sobres pendientes y archivos históricos con una versión compatible. El arranque local verifica el inventario. Una ruta pausada rechaza la escritura que intenta encolar. Una recuperación con una versión anterior exige detener las nuevas copias, conservar PostgreSQL y el broker y conciliar ambos inventarios antes de cambiar el productor. Ver [operación de RabbitMQ](/architecture/rabbitmq).

## Contexto

El transporte anterior consultaba PostgreSQL periódicamente aunque las colas estuvieran vacías. Se decidió usar RabbitMQ para distribución, entrega diferida, confirmaciones y reentregas, sin construir otro planificador ni buscar pendientes por reloj. Deben sobrevivir los contratos históricos, los turnos por organización (0080), dos versiones simultáneas (0060), el aislamiento y la ubicación de los datos (0081).

## Decisión

1. Un único productor por efecto y familia. En M1 solo producía Wolverine. Se despliegan primero lectores compatibles y estructura aditiva sin conexiones nuevas en reposo. Cada transferencia posterior exige cercar al productor anterior, conocer los pendientes, reconciliar por identidad estable y poder invertir el corte. Queda prohibido publicar por ambos caminos para comparar.
2. Guardar el evento en la transacción que cambia el negocio, en la misma base operativa. El outbox técnico no reemplaza los registros de entrega a personas ni sus estados inciertos. Identidad de efecto estable entre restauraciones, revisión y entregas. Origen, linaje de base y generación identifican al titular. Al restaurar hay que aislar el origen anterior, renovar linaje y conciliar antes de habilitar salidas.
3. Cada copia habilitada activa LISTEN en su sesión directa de PostgreSQL antes de revisar el outbox al iniciar y al reconectar. La escritura emite una señal transaccional sin datos sensibles. En reposo esperar eventos. Solo se permite un temporizador para un reintento técnico ya identificado. Una señal omitida en una sesión sana puede dejar trabajo pendiente hasta otro aviso, reconexión o recuperación explícita. El silencio por sí solo no demuestra que la cola esté vacía.
   - Cada aviso despierta a las copias. Solo si hay pendientes listos se conecta el canal AMQP y se pide el turno exclusivo del origen. Con el turno adquirido se vuelve a leer en una sentencia nueva, porque otra copia pudo confirmar el trabajo. Solo una página no vacía toma una generación. Se libera el turno al guardar el resultado de hasta 64 eventos o al encontrar la página vacía. El cierre físico de la sesión también libera el turno. Quien esperaba puede continuar sin otro aviso.
   - La exclusión de la recuperación administrativa usa un bloqueo compartido de sesión independiente (`dispatch-online:` por origen). Los scripts comprueban también el bloqueo original, compatible con el publicador anterior.
4. El publicador de Infrastructure envía mensajes persistentes con ruta obligatoria y confirmación individual. Solo registra éxito confirmado con linaje y generación vigentes. Diferenciar pérdida de titularidad, cierre parcial, rechazo transitorio y contrato inválido. Fallo de conexión antes de publicar no consume intentos de negocio. Una generación no impide duplicados ya enviados. Mantener `reject-publish` en quorum queues con transferencia al menos una vez a la cola de fallidos.
5. El ámbito de seguridad y la clave de reparto son independientes. Plataforma conserva organización nula. El ámbito autorizado se valida contra el catálogo y el cuerpo antes de entrar al scope. Ningún nombre CLR recibido decide qué instanciar. Mantener los límites de concurrencia, orden por turno, reintentos por contrato, llavero, versiones desconocidas y cierre de fallidos. Un ACK requiere conclusión durable o continuación recuperable. El vencimiento de una reserva no comprueba que el proveedor no actuó. Conciliar los intentos externos inciertos antes de repetirlos.
6. Separar la observación del despacho. Contadores de señales, confirmaciones, reentregas, fallidos y cambios de propietario sin datos personales. Diagnóstico SQL explícito a pedido. Sin sondeo de pendientes por cron, salud o métricas. Mantener limpiezas con retención definida. No borrar obligaciones abiertas.

### Turnos y señales durante el cambio de ruta

Enmienda de [0080](/decisions/0080-turno-por-organizacion-en-las-colas) para las familias con origen asignado. La marca que decide si crear un turno vive en `dispatch.turn_reservations`, una fila por contrato, organización y carril. Antes del primer corte se conserva Redis para convivir con lectores anteriores. Después del corte Redis sigue limitando ejecuciones simultáneas. El cambio inverso de ruta conserva la marca de PostgreSQL para todos los productores y consumidores compatibles.

La razón es la concurrencia entre dos productores. Una marca externa a la transacción permite que el primero aborte después de que el segundo haya omitido su aviso. El conflicto de inserción en PostgreSQL espera al primero y bloquea la fila hasta el commit del segundo incluso si este omite su aviso. El consumidor libera por identificador antes de consultar el siguiente vencimiento. Desde M4.3, con la reserva de PostgreSQL, confirma juntos esa liberación y el sucesor en el mismo carril si hay trabajo. Si el relevo se interrumpe, la reserva anterior sigue vigente. La transacción excluye el procesamiento del tramo y las llamadas externas. Si otra copia ocupa el lugar de ejecución, antes del corte se mantiene la liberación en Redis de 0080. Cuando PostgreSQL administra la reserva, el duplicado conserva el token para que el titular pueda completar el relevo y el transporte controla la reentrega. Un turno nuevo puede adelantar uno futuro. Un id anterior no puede borrar al sucesor.

Se puede recuperar una reserva abandonada del transporte para un borrado idempotente, un turno o una señal de drenaje. Cada ítem conserva su propia reserva y sus reglas de incertidumbre. En los demás casos, el intento de resultado desconocido pasa a revisión. En RabbitMQ el turno agotado dispone de una única recuperación adicional sobre el mismo evento. Si también falla o se interrumpe, queda en revisión. Para reponer colas perdidas se exige [un inventario explícito y conciliación por contrato](/despliegue/base-de-datos#recuperación-manual-de-las-nueve-colas-adicionales). La clave técnica de los sobres generales identifica una entrega. Los efectos externos aún dependen de la deduplicación del módulo.

## Consecuencias

La garantía es al menos una vez con idempotencia por efecto. Una caída entre confirmación y registro puede duplicar una entrega. Se conserva el catálogo de Application y se limita el código específico a Infrastructure. RabbitMQ agrega operación, conexiones y almacenamiento que se miden antes del despliegue. M1 no autoriza contratar recursos, cambiar el tráfico, retirar rescates existentes ni modificar los plazos que ve el usuario.
