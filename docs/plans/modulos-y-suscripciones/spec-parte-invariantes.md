# Módulos y suscripciones · lo que no se puede romper

**Estado:** pendiente · parte de la [spec](spec.md). Completa [datos y contrato](spec-parte-datos-y-contrato.md). D1 a D7 aprobadas el 16/12. MS-01 a MS-16 son los riesgos que encontró la revisión de ese día. Cada uno dice acá qué conducta se exige y, en la [ficha de operación](../../features/modulos-operacion.md#cobertura-de-la-revisión), quién responde.

## Disponibilidad

El catálogo de módulos instalados es el origen de las claves. Se ofrece solo lo que sirve a organizaciones. Cada módulo aporta límites, exportación, borrado y capacidades por contratos del núcleo, que compone sin referencias a módulos opcionales. Si un módulo no tiene datos, lo declara y pasa la misma prueba de retiro. Una clave repetida se rechaza. Quitar su código exige resolver antes sus contratos vivos y lo que se pueda exportar.

| Quién | Qué puede | Qué se responde | Prueba |
| --- | --- | --- | --- |
| Persona con `modules.read` o `modules.manage` | Consultar. Con el segundo, gestionar | Oferta actual más lo propio. La organización nunca sale del cuerpo | Cambiar a Personal y a otra organización. Lo ajeno da 404 |
| Miembro que usa un módulo | Lo que diga su permiso en ese módulo | 404 apagado, 403 prendido sin permiso. Poder pedir o comprar no da permiso de uso | Menú, dirección directa, adjunto, avisos en vivo, consumidor y reporte |
| Operador de Plataforma | Lo que tenga asignado, de a uno | Motivo, prueba reciente cuando corresponda y evento de seguridad, registrado antes de entrar a la organización | Lectura sin gestión, versión vieja y rechazo cruzado |
| Asistente, WhatsApp y MCP | Lo de [canales](spec-parte-canales.md) | La autorización se vuelve a mirar en cada uso | Quitar el permiso entre ofrecer y ejecutar |
| Proveedor y procesos | T01, acuses y reservas | Se enlaza solo a recursos locales verificados | Repetición, orden inverso, cambio de ambiente y señal perdida |

### MS-07 · Cada vía tiene su dueño

`Plan` se lee y no se escribe. `Manual` y `Trial` son de Plataforma y comparten una fila, que puede pasar de cortesía a manual. `Approved` se vincula a un pedido. `SelfTrial`, a la fila única de `ModuleTrials`. `Subscription`, a la contratación. Las demás no cambian de origen. La ficha **escribe** solo la de Plataforma, y **termina** además la aprobada y la prueba gratis cuando se apaga o se cambia la fecha (P3). Nunca toca una suscripción ni convierte una prueba gratis en cortesía.

El bloqueo es por organización y módulo, se toma antes de leer y en orden estable si son varios. El escritor calcula el cambio efectivo y deja el aviso en el mismo guardado.

**Prueba.** Coinciden una suscripción, una prueba manual y una segunda prueba gratis en dos copias. Quedan una prueba consumida, una cortesía intacta y un conflicto. Vencen por separado, incluso con `Plan` heredado. Renombrar, copiar, asignar y editar roles con permisos de un módulo apagado no los pierde ni regala al volver a prenderlo.

### MS-08 y MS-09 · Cuatro preguntas independientes

1. **¿Se ofrece?** Instalado y ofrecido. Al retirar la oferta se puede consultar, cancelar y rechazar un pedido, y no se concede nada nuevo hasta volver a ofrecerlo.
2. **¿Puede usarse?** Alcanza una vía vigente. Sin filas, el valor inicial del módulo. Una emergencia o un mantenimiento no son una pérdida comercial. La pérdida de la última vía abre la guarda aunque ningún proceso haya corrido todavía.
3. **¿Qué tiene que gestionar la organización?** El estado del contrato se muestra aunque el uso siga por otra vía. Primero la incidencia, después la baja programada, la gracia, el contrato, el pedido y la prueba. `can` se recalcula en cada operación. Un módulo que ya no se ofrece conserva la gestión de deuda, baja y exportación mientras quede vínculo.
4. **¿Cuál es el límite?** El menor entre el máximo de Plataforma y lo primero que esté vigente: excepción, plan o máximo. Respeta tipo, unidad, mínimo y elección propia. El plan rige durante el período cubierto y la gracia. Con solo una cortesía o un pedido aprobado vale la excepción o el máximo. Bajar un límite no borra nada: frena lo nuevo que lo pasa. Nunca se convierte un importe en cantidad ni se mezclan monedas.

**Prueba.** De excepción 800 a plan 500 con máximo 2.000, y después el máximo a 350, leyendo de a uno y en lote. Disputar la última unidad con la caché caliente y Redis cortado en una sola copia: PostgreSQL conserva el límite, la otra copia sigue y ninguna autoriza por un dato viejo.

## Cobros y contrato con el proveedor

Es de la entrega 4. Todo identificador remoto se acota por proveedor, modo y cuenta. Las credenciales de una revisión se retiran cuando ya no hay operaciones que las usen. Nunca se guardan tarjeta, token, enlace de checkout, correo del pagador ni cuerpos crudos.

| Registro central | Campos y garantías que se suman |
| --- | --- |
| `ModuleSubscriptions` | `AccountRef, Mode, SettingsRevision, ExternalReference, QuoteId, ConsentRevision, FirstChargeAtUtc, BillingZone, TrialEndsAtUtc, PaidThroughUtc, GraceUntilUtc, CancellationOrigin, Revision`. Referencia externa única. Guarda consentimiento, precio, topes y texto aceptado por revisión |
| `PaymentOperations` | `Id, TenantId, SubscriptionId, Kind, Reference, ExpectedVersion, Mode, AccountRef, State, RequestedAtUtc, NextActionAtUtc, LeaseId, LeaseUntilUtc, ResultCode`. Una intención activa por operación incompatible. Índice por estado y próximo turno |
| `SubscriptionPeriods` | `SubscriptionId, PeriodStartUtc, PeriodEndUtc, PriceId, ExpectedAmount, Currency, AppliedPaymentId, FirstRejectionAtUtc, ReviewState, InvoiceRef`. Una fila por contratación y período. El primer pago aplicado queda referenciado aunque después se revierta |
| `SubscriptionCharges` | `Mode, AccountRef, ProviderChargeId, PeriodId` y resultado de contracargo. Cada pago remoto por su identificador. El intento técnico, aparte del movimiento de plata. Estado fiscal solo en el cargo aplicable |
| `SubscriptionPriceChanges` | Única por contratación y precio, con `NoticeDueAtUtc, NoticeAcceptedAtUtc, PromisedDays, EligibleFromUtc, EffectivePeriod, ProviderConfirmedAtUtc, State, Revision`. El resumen general sale de los contratos |
| `PaymentWebhookInbox` | `Mode, AccountRef, SettingsRevision, ResourceRevision, CorrelationState`. Distingue eventos de cambios del mismo recurso. Lo que no se resolvió se conserva y se purga solo lo procesado |
| `PaymentProviderSettings` | Revisión de cuenta, ambiente y secretos. La configuración activa referencia la revisión. No se puede desconectar con cobros, bajas o avisos sin conciliar |

### MS-01 y MS-04 · Cotización y precio

O02 emite una cotización opaca, verificable y acotada a organización, actor, módulo, versión de precio y prueba, plazos, cuenta y ambiente. Un GET no tiene efecto comercial. O06 vuelve a validar bajo bloqueo. Si cambió el precio o venció, limpia la aceptación, muestra importe y fecha nuevos y pide otra. El fin civil, la zona y su conversión se respetan aunque después cambie la configuración. El primer cobro es hoy o al fin de la prueba. **Prueba:** dos organizaciones con dos y diez días restantes, y otra sin prueba.

Para cada precio se fija el corte del preaviso y se prepara el cambio de cada contrato antes del límite remoto, incluidas las altas entre el aviso y la vigencia. D4 lo difiere al primer período con aviso completo y aplicación comprobada. Las cuotas ya generadas y sus reintentos conservan precio y topes anteriores. Si el importe remoto no coincide, no se reintenta y se abre una incidencia. Un lote cortado retoma solo lo pendiente.

### MS-02, MS-03 y MS-05 · Secuencia de una operación

1. Se valida el pedido y se reserva intención, referencia y versión en un guardado. El recibo va con `DurableReference`, sin el cuerpo sensible, y la respuesta se reconstruye.
2. Se llama al proveedor fuera de la transacción, sin encolar enlaces ni tokens. Si se pierde la respuesta, la operación queda incierta y se consulta por referencia antes de repetir. Si es seguro que no se envió, se cierra la intención antes de pedir datos nuevos.
3. Otro guardado confirma el resultado bajo la versión, reserva y referencia vigentes. Un alta sin confirmar devuelve `Pending`. Solo una continuación verificada de O02 puede abrir la misma adhesión. Un regreso tardío o sin sesión no cambia derechos ni permite otra intención. La tarjeta anterior vale hasta confirmar la nueva. En la baja, primero se fija causa y límite de acceso y después se encola la cancelación.
4. Van juntos el cambio del derecho, la auditoría y el trabajo pendiente. Una falla después de enviar nunca autoriza un segundo cobro.

| Qué se ve | Qué pasa |
| --- | --- |
| Autorizada durante la prueba | `Trialing` hasta el fin de la prueba. Si vence sin cobro confirmado, queda pendiente y siguen solo las vías independientes |
| Pago aprobado de la cuota correcta | Se aplica una vez tras verificar importe, período, ambiente y contrato. Habilita hasta el límite cubierto |
| Primer rechazo de una cuota | Gracia desde ese rechazo por los días sellados. Los reintentos no la extienden. Al vencer se suspende solo esa vía |
| Baja propia, con su confirmación remota | Se respeta lo pagado y la prueba. Sin período cubierto termina el derecho de la suscripción. La baja que inicia el proveedor vale en el acto |
| Pausa, cierre o suspensión de la organización | La pausa del proveedor suspende la vía. Cerrar da de baja en el acto. Suspender la organización conserva los contratos, y falta decidir quién los puede dar de baja |
| Aviso tardío o doble aprobación | Un vínculo viejo no cambia nada. El mismo pago no tiene efecto. Otro pago del período queda `Duplicate`, para devolver a mano |
| Reversión o contracargo | Se conservan pago, evidencia y factura, y lo revisa Plataforma (D5). Nunca hay devolución automática ni más cobertura por una reversión |

**Prueba.** Avisos invertidos, un webhook que no llega, dos consumidores y dos períodos seguidos. Un rechazo de enero que llega en marzo no reinicia la gracia de marzo. Baja de A, alta de B y aviso tardío de A: B sigue con acceso. Dos claves distintas sobre la misma suscripción y versión: una gana. `authorized` y `processed` no prueban un pago aprobado.

### MS-06 y MS-16 · Entrada y ambientes

Firma, reloj y tamaño se comprueban antes de aceptar. La ruta está fuera de `/api` y no hereda una cuota: se le asigna un perfil por IP y un límite en el borde. Se guarda y se descartan repetidos antes del 200, sin consultar al proveedor. El consumidor vuelve a leer el recurso, verifica la cuenta y llega a la organización por la referencia local. Se prueba antes del alta local, tras cambiar de cuenta, después de cancelar y con la base caída.

Producción ofrece comprar solo en Real. Se exige que Plataforma pueda facturar al guardar el modo y al contratar. Si no puede, `Billing.Connection.LiveRequiresInvoicing`. Si el facturador se cae después, los cobros y su conciliación siguen, con alerta. Un aviso de Prueba jamás toca Real. [KAN-802](https://ezequielellena0003.atlassian.net/browse/KAN-802) condiciona solo a Real.

## MS-10 a MS-12 · Dónde vive, exportación y recuperación

- **Central:** catálogo, pedidos, derechos, precios, pruebas, topes, suscripciones, cobros, bandeja y guarda. Sin clave foránea, unión ni transacción con una tabla operativa.
- **Operativa** (entrega 5): `ModuleDataExports` y `ModulePurgeProgress`, con RLS forzada. El avance es único por organización, módulo, ciclo y lote, con cursor, último acuse y resultado. Una organización con mucho para borrar no ocupa todos los turnos.
- **Guarda.** `ModuleDataRetentions` sella ciclo, pérdida efectiva, plazo, días de aviso, aviso aceptado y fin. Vence lo más tarde entre el fin de la guarda y el aviso aceptado más su plazo. Sin aviso posible no se borra y se avisa a Plataforma. Cambiar un plazo no adelanta lo prometido. Con guarda y aviso en 30 días, el aviso sale enseguida y una demora corre la fecha. Un corte técnico nunca la inicia. Los comprobantes fiscales no se borran nunca.
- **Archivo.** Una solicitud por ciclo en construcción. Se genera fuera de la transacción y se registra con `StoredFileWriter`. El vínculo se reemplaza recién cuando está listo. O10 y O11 comprueban solicitante, acceso y ciclo antes y después de abrir. Se baja desde la pantalla, sin enlaces portadores. **«Administrar módulos» no da derecho a leer:** además hace falta el permiso de lectura de esos datos, aunque el módulo esté apagado. Se pide y se vuelve a mirar al bajar.
- **Borrado contra reactivación.** Volver a prenderlo antes del primer lote cancela todo sin tocar datos. Después del primer lote confirmado se muestra `Purging` y no hay alta hasta el final. Si falta el acuse, se consulta el avance guardado. Un ciclo nuevo no reconoce turnos del anterior.
- **Qué exporta y borra cada módulo.** Formularios, WhatsApp, Asistente e Integraciones declaran datos, dependencias, archivos, lo que excluyen y lo que conservan, sin secretos ni datos privados ajenos. La baja de una cuenta, la de una suscripción y el cierre de una organización tienen efectos distintos.

### Trabajo automático

Todo por el puerto común y el mensaje guardado con el cambio. Un vencimiento individual va con entrega diferida. Nada consulta la base cada tanto para buscar pendientes. Ninguna de estas tareas se ofrece por la IA ni por MCP.

| Entrega y tarea | Identidad y vencimiento | Qué falla se reproduce y qué se exige |
| --- | --- | --- |
| 2 · Una prueba que vence | Organización, módulo, vía y vencimiento | El proceso llega tarde. El reloj corta igual, y no se avisa un apagado si otra vía lo mantiene |
| 2 y 4 · Precio futuro | Precio, contrato, aviso y aplicación | Cortar a mitad de un lote y seguir sin avisar dos veces. Encontrar la contratación posterior al corte |
| 4 · Alta, tarjeta y baja | Intención local, cuenta y ambiente | Respuesta perdida: se concilia antes de otro intento. Enlace y token, fuera de la cola |
| 4 · Entrada firmada | Cuenta, ambiente, evento y recurso | Un aviso válido que llega antes que el alta espera hasta encontrar su vínculo |
| 4 · Pago, gracia y recuperación | Contratación, cuota, intento y revisión | Dos entregas del mismo pago y dos pagos distintos: no son lo mismo |
| 4 · Organización cerrada | Organización y cada contrato vivo | Cerrar con el proveedor caído deja la baja pendiente. Suspender no da de baja |
| 5 · Guarda y borrado | Último apagado, ciclo, lote y asignación | Volver a prender y a apagar descarta el turno viejo. Restaurar no revive lo borrado |
| 5 · Exportar y reemplazar | Operación, ciclo y destino | Caer tras subir y antes de publicar no pierde el último ZIP bueno |
| Todas · Avisos | Hecho, persona, canal y destino | Un canal acepta y otro queda incierto: se concilia solo el segundo |

Si se pierde RabbitMQ con vencimientos lejanos, vale el procedimiento común de recuperación, que está en diseño fuera de este plan. Cada mensaje nuevo dice si [recuperar-colas.sql](../../../scripts/despliegue/recuperar-colas.sql) lo cubre, y si no, suma el suyo con simulación. Tras restaurar una copia se frenan los efectos externos hasta conciliar pagos, bajas, envíos y borrados posteriores al corte.

## Avisos

Diez hechos: los ocho aprobados el 16/12 y los dos que se sumaron el 26/12 (P4). Cada uno se identifica una sola vez y se entrega por persona, canal y destino. Con esto Notificaciones puede tomarlos después sin repetir un envío: el dueño de cada efecto es uno solo, también con dos versiones conviviendo, al volver atrás o al quitar Automatizaciones.

| Hecho | Entrega | Qué lo identifica | Canales | Qué se comprueba antes de mandar |
| --- | --- | --- | --- | --- |
| `ModuleRequestDecided` | 1 | Pedido y decisión | Correo, y WhatsApp con `modulo_pedido_resuelto` | Una sola decisión. Nunca la nota interna |
| `ModuleTrialEnded` | 2 | Prueba y vencimiento | Correo, y WhatsApp con `modulo_prueba_terminada` | Que no haya suscripción ni otra vía |
| `ModuleAccessEnding` · P4 | 2 | Módulo y último día | Correo | Una semana antes. Que no siga por otra vía ni tenga ya otra fecha |
| `ModuleAccessEnded` · P4 | 2 | Módulo y fin | Correo | Que siga apagado. Dice si llegó su fecha o si lo apagó Plataforma |
| `ModulePriceChanging` | 2 | Precio y contrato, importe y vigencia | Correo, y WhatsApp con `modulo_precio_nuevo` | Cubrir a cada contrato, no solo a cada persona |
| `ModuleChargeRejected` | 4 | Cuota y apertura de la gracia | Correo, y WhatsApp con `modulo_cobro_rechazado` | Un aviso al abrir. Un pago posterior lo resuelve |
| `ModuleSuspended` | 4 | Vía y suspensión | Correo, y WhatsApp con `modulo_suspendido` | No anunciar apagado ni borrado si sigue otra vía |
| `ModuleSubscriptionCanceled` | 4 | Baja y fin pagado | Solo correo | Uno por baja, aunque la confirmación llegue después |
| `ModuleDataPurgeScheduled` | 5 | Ciclo y fecha de borrado | Correo, y WhatsApp con `modulo_datos_por_borrar` | Volver a prenderlo lo cancela |
| `ModuleExportReady` | 5 | Exportación y solicitante | Solo correo | Solo la vigente y a quien la pidió. Lleva a la pantalla, sin adjunto |

- **De quién:** de Plataforma, nunca con el correo ni el número de la organización.
- **A quién:** personas activas con `modules.manage`, salvo la exportación. A su correo principal verificado si no lo administra otra organización, y si no, a otro verificado. Una dirección repetida recibe uno. En su idioma, con montos y fechas por `DisplayFormatter`. Se usa la zona de la organización salvo en dos casos. El aviso de precio informa la fecha publicada a las 00:00 de Buenos Aires para todas las organizaciones. El fin de prueba muestra el último día incluido y la zona que se confirmaron al activar la prueba. Un cambio posterior de plazo o de zona no modifica esa promesa.
- **Con la organización suspendida** (NOT-052) solo son candidatos el rechazo con vencimiento, la baja confirmada, la suspensión y el riesgo de borrado.
- **Las seis plantillas de WhatsApp** son Utility, en es y en. Pedirlas a Meta necesita el permiso de Ezequiel y no frena ninguna entrega.
- **«Para resolver»:** un cobro rechazado y una suspensión le aparecen a quien tiene `modules.manage`, con `IPendingItemSource`. Leer un aviso no resuelve la deuda.
- **Un cambio de destino** invalida el envío viejo y no repite uno aceptado. El correo propio de Mercado Pago queda fuera.

## MS-14 y MS-15 · Capacidades y convivencia

**D7** está completa en [canales](spec-parte-canales.md): qué se consulta, qué se prepara y qué queda solo para una persona. Lo que no sale por un canal tampoco aparece en sus errores, filtros ni totales.

**Convivencia.** Primero se publica lo que lee un valor nuevo y después lo que lo escribe: la vía `SelfTrial`, los estados y los hechos. `Enabled` y `ExpiresAtUtc` siempre coherentes. Se prueba actualizar y volver atrás con datos vivos, incluido un cambio de rol y la caché.
