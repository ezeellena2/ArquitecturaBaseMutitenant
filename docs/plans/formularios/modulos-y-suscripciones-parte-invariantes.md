# Módulos y suscripciones · continuidad y aceptación

**Estado:** pendiente · parte normativa de la [spec](modulos-y-suscripciones.md). Completa [datos y contrato](modulos-y-suscripciones-parte-datos-y-contrato.md) y [pasos](modulos-y-suscripciones-parte-pasos-y-verificar.md). D1–D7 aprobadas el 16/12. Las siguientes decisiones técnicas quedan para implementar y probar. Las claves MS enlazan al [diagnóstico original](../2026-12-16-revision-modulos-suscripciones.md).

## Contrato de disponibilidad

Mantener el catálogo de features instalado como origen de claves. Comercializar solo el alcance Business. Cada módulo aporta límites, propiedad de datos, exportación, purga, eventos y capacidades por contratos del núcleo. El núcleo compone por DI, sin referencias a módulos opcionales. Si un módulo carece de datos debe declararlo y pasar la misma prueba de retiro. Rechazar claves repetidas y bloquear la publicación de una oferta incompleta.

| Caso y permiso | Dueño y operación | Respuesta observable | Prueba |
| --- | --- | --- | --- |
| Administrador de organización con `modules.manage` | Núcleo, O01–O11 | Oferta actual más obligaciones propias. Nunca elegir organización desde el cuerpo. | Cambiar a Personal y a otra empresa. Rechazar datos ajenos con 404. |
| Miembro que usa un módulo | Módulo y permiso funcional de organización o empresa | 404 apagado, 403 disponible sin permiso. Una persona que puede comprar no adquiere permisos de operación. | Probar menú, URL, adjunto, SSE, consumidor y reporte. |
| Operador de Plataforma | Núcleo, P01–P19 y editor manual existente | Motivo, prueba reciente cuando corresponda y evento de seguridad. Ante acceso operativo registrar antes de entrar al alcance. | Probar lectura sin gestión, versión vieja y rechazo cruzado de permisos. |
| Asistente y credencial técnica | B13, sobre lectores del núcleo | D7 exige acceso y autorización efectivos en cada uso. | Revocar entre descubrir e invocar. |
| Proveedor y procesos | T01, acuses y reservas | El receptor enlaza únicamente a recursos locales verificados. | Repetición, orden inverso, cambio de ambiente y pérdida de señal. |

### MS-07 · Fuentes y concurrencia

El origen de una fila comercial es inmutable. `Plan` queda legible para compatibilidad. `Manual` y `Trial` de Plataforma son concesiones administrativas. `SelfTrial` identifica la prueba comercial respaldada por la fila única de `ModuleTrials`. `Approved` y `Subscription` se vinculan respectivamente a pedido y contratación. `PlatformFeatureSource` queda cerrado a sus fuentes actuales. Nunca traducir `SelfTrial` a una cortesía ni aceptar fuentes comerciales por el PUT administrativo.

En P12 devolver por origen `source, state, version, expiresOn, expiresAtUtc, graceUntilUtc, suspendedAtUtc, editable`. Conservar el resumen legado. El PUT existente identifica la concesión administrativa por origen y versión. Si el cliente viejo resulta ambiguo, devolver conflicto y recargar. No crear un segundo origen por cambiar un selector heredado. Mantener la ruta histórica única al migrar. Bloqueo común por organización y clave antes de leer, en orden estable para lotes. B4 calcula transición efectiva, nuevas generaciones y trabajo durable dentro de la escritura.

**Prueba.** Coinciden alta comercial, prueba manual y segunda solicitud de prueba en dos hosts. Resultan una prueba consumida, una cortesía intacta y un conflicto. Vencerlas por separado, incluso con `Plan` heredado. Renombrar, copiar, asignar y editar roles con concesiones ocultas y probar delegación efectiva al reactivar.

### MS-08 y MS-09 · Cuatro preguntas independientes

1. **¿Se ofrece?** Instalado, compatible, ofertado y acción de alta permitida. D2 permite consultar o cancelar un pedido pendiente. Si se retira la oferta, impedir nuevas concesiones por aprobación hasta restablecerla. Conservar rechazo y salida.
2. **¿Puede usarse?** Una fila vigente alcanza. Sin filas usar el valor inicial del módulo. Combinar con políticas del acceso, organización y disponibilidad técnica. Separar emergencia, traslado y mantenimiento de la pérdida comercial. La pérdida de la última fuente comercial abre la retención aunque el worker aún no haya llegado.
3. **¿Qué debe gestionar la organización?** Devolver estado contractual incluso si el uso sigue por otra fuente. Priorizar incidencia o conciliación, baja programada, gracia, contrato vigente, pedido y prueba según el caso. Mostrar el próximo hito y orígenes independientes. Recalcular `can[]` en cada operación. El módulo retirado conserva el mínimo de gestión de deuda, baja y exportación mientras se mantenga el vínculo.
4. **¿Cuál es el límite?** Aplicar el menor entre máximo de Plataforma y el primer valor vigente de excepción, plan aplicable o máximo. Respetar tipo, unidad, mínimo y elección local. El plan rige durante período cubierto y gracia, hasta su fin. Si solo queda cortesía o pedido aprobado, aplicar excepción vigente o máximo. Nunca transformar importe en cantidad ni mezclar monedas. Un descenso conserva datos y bloquea nuevas reservas excedidas.

**Prueba.** Pasar de excepción 800 a plan 500 bajo máximo 2.000, reducir el máximo a 350 y verificar lecturas individuales y en lote. Disputar la última unidad con caché caliente y Redis cortado solo en A. PostgreSQL conserva la unicidad. B sigue operando, A jamás autoriza por una generación vieja. Repetir al cambiar el primario si existe. Un Redis único solo acredita ese perfil.

## Libro de cobros y contrato de proveedor

Las siguientes columnas y estructuras completan las tablas de B3. Todos los identificadores de recursos remotos se acotan por proveedor, modo y referencia de cuenta. Las credenciales de una revisión se protegen por el mecanismo vigente y se retiran cuando ya no hay operaciones dependientes. Conservar las referencias de conciliación, sin guardar tarjeta, token, enlace de checkout, correo del pagador ni cuerpos crudos.

| Registro central | Campos y garantías adicionales |
| --- | --- |
| `ModuleSubscriptions` | `AccountRef, Mode, SettingsRevision, ExternalReference, QuoteId, ConsentRevision, FirstChargeAtUtc, BillingZone, TrialEndsAtUtc, PaidThroughUtc, GraceUntilUtc, CancellationOrigin, Revision`. Referencia externa única. Guardar consentimiento, precio, topes y texto aceptado por revisión. |
| `PaymentOperations` | `Id, TenantId, SubscriptionId, Kind, Reference, ExpectedVersion, Mode, AccountRef, State, RequestedAtUtc, NextActionAtUtc, LeaseId, LeaseUntilUtc, ResultCode`. Una intención activa por operación incompatible. Índice por estado y próximo turno. Vínculo durable del núcleo para replay. |
| `SubscriptionPeriods` | `SubscriptionId, PeriodStartUtc, PeriodEndUtc, PriceId, ExpectedAmount, Currency, AppliedPaymentId, FirstRejectionAtUtc, ReviewState, InvoiceRef`. Una fila por contratación y período. El primer pago aplicado queda referenciado aunque después se revierta. |
| `SubscriptionCharges` | Agregar `Mode, AccountRef, ProviderChargeId, PeriodId` y resultado de contracargo. Registrar cada pago remoto por su identificador. Separar intento técnico de movimiento financiero. Estado fiscal solo en el cargo aplicable. |
| `SubscriptionPriceChanges` | Única por contratación y precio, con `NoticeDueAtUtc, NoticeAcceptedAtUtc, PromisedDays, EligibleFromUtc, EffectivePeriod, ProviderConfirmedAtUtc, State, Revision`. Índice de próximos turnos. El resumen global se deriva de contratos individuales. |
| `PaymentWebhookInbox` | `Mode, AccountRef, SettingsRevision, ResourceRevision, CorrelationState`. Distinguir eventos y cambios del mismo recurso. Clave técnica estable validada en K0. Mantener entrada no resuelta, purgar solo tras el plazo de procesadas. |
| `PaymentProviderSettings` | Revisión de cuenta, ambiente y secretos protegidos. La configuración activa referencia la revisión. Rechazar desconexión que deje cobros, bajas o eventos sin conciliar. |

### MS-01 y MS-04 · Cotización y precio

Sin identificador de suscripción, O02 emite una cotización opaca con integridad verificable, acotada a organización, actor, módulo, versión de precio y prueba, plazos, cuenta y ambiente. Un GET carece de efecto comercial. O06 revalida bajo bloqueo. Al cambiar el precio o vencer la cotización limpiar aceptación, mostrar importe y fecha nuevos y pedir un nuevo consentimiento. Respetar fin civil local, zona y conversión UTC aun si cambia la configuración después. Cotizar el primer cobro para hoy o al fin de la prueba. Verificar dos organizaciones con dos y diez días restantes y otra sin prueba.

Para cada precio inmutable fijar el corte de preaviso y preparar el cambio individual antes del límite remoto. Incluir altas entre aviso y vigencia. D4 difiere al primer período con aviso completo y aplicación comprobada. Conservar precio anterior y sus topes para cuotas ya generadas, reintentos o actualización tardía. Ante importe remoto divergente bloquear nuevo intento y abrir incidencia. Al reanudar un lote, retomar solo contratos pendientes. K0 debe comprobarlo con el [procedimiento del proveedor](https://www.mercadopago.com.ar/developers/es/docs/subscriptions/subscription-management).

### MS-02, MS-03 y MS-05 · Secuencia de una operación

1. Validar el DTO y reservar intención, referencia y versión bajo una única unidad de trabajo. Asociar `DurableReference` al efecto, con verificador específico y respuesta reconstruible. Nunca guardar el cuerpo sensible en el vínculo.
2. Hacer la llamada interactiva fuera de la transacción, sin encolar enlaces ni tokens. O06 crea una intención para el checkout alojado. O07 utiliza el token de reemplazo. Tras enviarla, una respuesta perdida queda incierta. Consultar por referencia antes de repetir. Si el intento quedó inequívocamente abandonado antes del envío, cerrar esa intención antes de pedir datos nuevos.
3. Otra operación pública de escritura confirma el resultado local bajo versión, reserva y referencia vigentes. Para alta sin confirmación devolver `Pending`. O01 recupera el estado tras recarga. Solo una continuación verificada de O02 puede abrir la misma adhesión pendiente. Un regreso tardío o sin sesión no modifica derechos ni permite una segunda intención. Para cambio de tarjeta conservar la anterior hasta confirmación. Para la baja fijar primero causa y límite de acceso y encolar la cancelación recuperable.
4. En la misma transacción central guardar la transición de derecho, auditoría local, generación y trabajo pendiente. Resolver efectos entre destinos por acuse. Un fallo después de enviar nunca autoriza por sí solo un segundo cobro.

| Observación | Efecto |
| --- | --- |
| Autorizada durante prueba | `Trialing` con límite hasta fin de prueba. Sin cobro confirmado al vencer, mostrar pendiente y mantener solo fuentes independientes. |
| Pago aprobado para la cuota correcta | Aplicar una vez tras verificar importe, período, ambiente y contrato. Habilitar hasta el límite cubierto. Asociar comprobante pendiente solo en la operación fiscal correspondiente. |
| Rechazo inicial de cuota sin pagar | Gracia desde el primer rechazo confirmado y por los días sellados. Reintentos conservan el fin. Resolver al recuperar el pago válido. Suspender solo esa fuente al vencer. |
| Baja propia, incluida la confirmación remota | Respetar `PaidThroughUtc`. En prueba conservar `SelfTrial`. Sin período cubierto, finalizar el derecho de la suscripción. La baja externa independiente tiene efecto inmediato. |
| Pausa, cierre o suspensión de organización | Pausa de proveedor suspende la fuente. Cierre genera baja inmediata por contrato. Suspender la organización conserva los contratos. |
| Evento tardío o doble aprobación | Bloquear cambios por `SourceRefId` obsoleto. Mismo pago, ningún efecto adicional. Otro pago del mismo período queda `Duplicate` para devolución manual. |
| Reversión o contracargo | Conservar referencia aplicada, evidencia y factura. Marcar revisión en P09/P11 y conciliar la resolución externa. Nunca crear una devolución automática ni extender la cobertura por una reversión. |

### MS-06 y MS-16 · Entrada y ambientes

La firma, el reloj y el tamaño se comprueban antes de aceptar. Usar límites del borde para la ruta técnica y validar la asignación del perfil en K0. No suponer una cuota automática de `/api`. Ante saturación conservar reintento del proveedor y conciliación. Persistir y deduplicar antes del 200, responder sin consulta al proveedor. El consumidor vuelve a obtener el recurso, verifica cuenta y resuelve organización por referencia local. Probar antes del alta local, tras cambio de cuenta, después de una cancelación y con la base inaccesible.

Producción solo ofrece compra en Real habilitado. Exigir capacidad fiscal de Plataforma tanto al guardar como al contratar. Sin ella responder `Billing.Connection.LiveRequiresInvoicing`. La interrupción posterior del facturador conserva los cobros y su conciliación y alerta por comprobantes pendientes. Probar alta directa, rotación concurrente y aislamiento de recibos ficticios. [KAN-802](https://ezequielellena0003.atlassian.net/browse/KAN-802) queda como dependencia exclusiva de Real.

## MS-10 a MS-12 · Ubicación, exportación y recuperación

- **Central H01–H05.** Inventariar el catálogo, cobros, suscripciones, topes, bandeja, derechos y retención, incluidas extensiones de settings y las estructuras anteriores. Resolver datos operativos después de autorizar. Sin FK física, join o transacción entre bases. Los eventos de seguridad y auditoría conservan sus propietarios. Usar intención y acuse cuando los registros deban cruzar destinos.
- **Operativa H06–H09.** `ModuleDataExports` y `ModulePurgeProgress` con RLS forzado por `ITenantOwned`. Progreso único por organización, módulo, ciclo y lote, con versión de asignación, cursor estable, último acuse y resultado. Resolver ubicación al consumir. Tras un traslado rechazar versión vieja incluso si coincide `xmin`. Una base demorada no toma todos los turnos.
- **Retención.** En `ModuleDataRetentions` sellar ciclo, pérdida efectiva, plazo de guarda, días de aviso, aviso aceptado, bloqueo, autorización irreversible y fin de purga. El vencimiento efectivo es el posterior entre fin de guarda y aceptación del aviso más el plazo comprometido. Sin aceptación autorizada, bloquear y escalar. La tarea por calendario no adelanta esa fecha aunque cambien los plazos.
- **Archivo.** O09 admite una solicitud por ciclo en construcción. Validar central, admitir localmente por operación única y comprobar ciclo al publicar. Crear bytes fuera de transacción y registrar uso con `StoredFileWriter`. Sustituir vínculo solo al quedar listo. Liberar la anterior según referencias. O10 y O11 comprueban solicitante, acceso y ciclo antes y después de abrir mediante `IStoredFileService`. Retirar contenido y devolver 404 al cambiar el vínculo. Descargar desde la pantalla, sin enlaces portadores.
- **Exclusión del borrado.** Reservar corte central y cerrar admisión mientras el primer lote disputa el ciclo. Registrar primer lote confirmado en destino y acuse. Si falta el acuse, consultar progreso durable antes de levantar la barrera. Una reapertura anterior al corte cancela el trabajo sin mutar datos. Después del primer lote confirmado, mostrar `Purging` y bloquear alta hasta el acuse final. Cancelar archivos obsoletos. Un nuevo ciclo no reconoce turnos del anterior.
- **Retiro.** Para cada contribuyente enumerar datos, dependencias, archivos, exclusiones y justificación de retención. Preservar comprobantes y datos de otros accesos. Anonimización de cuenta independiente del cierre comercial. Verificar extracción sin secretos ni datos privados ajenos y retiro físico del módulo sin dejar contratos huérfanos.

| Familia lógica | Propietario y orden | Recuperación exigida |
| --- | --- | --- |
| Entrada y conciliación | Central, referencia de contratación y cuota | Releer recurso oficial, suprimir repetidos y reconciliar efectos inciertos antes de emitir. |
| Vencimientos y precios | Central, clave de derecho o contrato y revisión de hito | Reemplazar turno anterior, descartar versión vencida y retomar lotes faltantes. |
| Exportar y purgar | Origen de operación, asignación vigente y ciclo | Releer avance local y acuse antes de repetir. Limpiar bytes huérfanos. |
| Entregas y reactivación | Hecho, destinatario y canal o intervalo de suspensión | Respetar efecto aceptado, resolver incierto y aplicar [KAN-825](modulos-y-suscripciones-parte-pasos-y-verificar.md#kan-825--reactivación-de-whatsapp). |

Usar puerto común, outbox de la base de origen y señal RabbitMQ para trabajo por evento. Solo una ruta activa por familia y generación. Coordinar con el corte de Wolverine. El calendario despierta al próximo vencimiento. Cero sondeo SQL en reposo. Reserva con vencimiento, verificación de dueño al confirmar y lotes justos. H10 obliga a comprobar inventario admisible de [recuperación](../../../scripts/despliegue/recuperar-colas.sql) para cada contrato físico. Si queda fuera, añadir procedimiento con simulación y validación antes de habilitarlo. Tras restaurar, detener efectos externos hasta conciliar pagos, bajas, envíos y purgas posteriores al corte.

## MS-13 a MS-15 · Avisos, capacidades y evolución

**Avisos.** La [matriz](../2026-12-16-modulos-matriz-de-operaciones.md#avisos-y-para-resolver) fija los ocho hechos. Durante suspensión aplicar NOT-052. Solo son candidatos esenciales el rechazo con vencimiento, baja confirmada, suspensión y riesgo de borrado, además sujetos a la lista efectiva y destino autorizado. Bloquear los demás en suspensión. Ningún acceso institucional o comercial sustituye el destinatario autorizado. Sin cobertura del aumento aplicar D4. Sin cobertura del borrado aplicar D6.

Identidad estable por organización, tipo, objeto, ciclo o cuota y revisión. Entrega por destinatario, canal y versión de destino. Un intento nunca crea otro hecho. Un cambio de destino invalida trabajo viejo y nunca reenvía un efecto aceptado. Conservar propietario único por efecto al pasar de `AccountNotice` al Centro. Registrar apertura y resolución de tareas por causa, sin resolverlas por lectura. N0 registra el descriptor, N1 el historial, N2 recordatorios y N3 la migración de correo. N5–N12 aplican las fronteras de la matriz.

**D7.** Lectura `organization_modules_v1` limitada a clave opcional, disponibilidad, estado comunicable, fin vigente y límites efectivos autorizados. Dataset `organization_modules@1` con dimensión módulo y estado, conteo de módulos distintos y filtros cerrados. Sin fechas históricas inferidas. Para credenciales exigir Integraciones, mandato de lectura explícito y permiso efectivo por organización. Excluir importes, tarjetas, motivos, contactos, ids internos y exportaciones también de errores, filtros y totales. No conceder gestión por la capacidad de lectura. Solo exponer módulos habilitados en MCP. Desde el Asistente humano se admite el catálogo solicitable mediante `modules.request@1` y su diálogo. Revalidar permiso y organización al confirmar. B13 cubre siete escrituras humanas con exclusión explícita por causa. Sin elevar el máximo histórico ni delegar operaciones por MCP externo.

**Convivencia.** B1 y F1 consumen el inventario O01–T01. Publicar lectores de `SelfTrial`, nuevos estados, campos y contratos de eventos antes de activar escritores. Durante la coexistencia impedir altas de origen que la versión vieja no entiende. Mantener `Enabled` y `ExpiresAtUtc` coherentes y verificar el cliente anterior con las tres respuestas ampliadas. Probar actualización y reversión sobre datos vivos, incluido cambio de rol y generación de caché.
