# Módulos y suscripciones · revisión integral previa al desarrollo

**Estado:** insumo · se retira cuando cada resolución figure en la spec, los contratos y las pruebas de la etapa dueña y se compruebe el cruce con N0.

**Actualización del 16/12.** D1–D7 aprobadas e incorporadas a la [ADR 0069](../decisions/0069-modulos-y-suscripciones.md). MS-01–16 tienen resolución y prueba exigida en [la spec](formularios/modulos-y-suscripciones-parte-invariantes.md) y [el plan](2026-12-16-etapa-ms-modulos-y-suscripciones.md). Lo siguiente conserva el diagnóstico previo. Implementación y validación pendientes.

**Dictamen original del 16/12/2026.** Se puede cerrar el diseño contractual y preparar la validación de Mercado Pago. La propuesta actual todavía puede adelantar un cobro, perder un derecho vigente, impedir una baja o borrar datos después de una reactivación. Mantener la programación pendiente. Los hallazgos describen riesgos del diseño y diferencias comprobadas con las piezas existentes. Ninguno representa un incidente observado en producción.

**Spec:** [Decisión aprobada](../decisions/0069-modulos-y-suscripciones.md) · [Spec](formularios/modulos-y-suscripciones.md) · [Datos y contrato](formularios/modulos-y-suscripciones-parte-datos-y-contrato.md) · [Tareas B1–B13 y F1–F9](formularios/modulos-y-suscripciones-parte-pasos-y-verificar.md) · [Matriz de operaciones, procesos, avisos y pantallas](2026-12-16-modulos-matriz-de-operaciones.md).

## Base comprobada y orden de trabajo

Corte documental y de código local del back a `1e75ecb9c` y del front a `e3da0f55`, con trabajo concurrente en el checkout. Se contrastaron contratos y fuentes, incluidos los controles del [traspaso 22](2026-12-16-traspaso-22.md). La revisión no ejecutó la aplicación, suites, migraciones, proveedores ni recorrido visual. Las pruebas de abajo son criterios para el desarrollo.

| Frente | Situación | Qué condiciona |
| --- | --- | --- |
| [Hoja de ruta](2026-09-27-plan-de-desarrollo.md) | E25 verificada el 13/12. Costuras cerradas con la puerta mínima. El circuito comercial está pendiente. | Conservar las costuras. La prueba con proveedores reales del bloque sigue en I1. |
| [E10](2026-10-16-etapa-10-despliegue.md) | Pendiente, con adelantos en arranque, conexiones y front. [E10-H](2026-12-12-etapa-10-almacenamiento-hibrido.md) es obligatorio aunque la primera instalación comparta base. | Acordar ubicaciones en H01 antes de K1. Demostrar H05–H10 para declarar compatibilidad. |
| [Mensajería](2026-12-15-etapa-10-mensajeria.md) | M1 y M2 locales, M3 parcial, M4 ensayado en local. Wolverine lleva el tráfico. Queda validación en Azure y traspaso. | Acordar el trabajo durable ahora. Habilitar cada familia por el procedimiento de E10. |
| [Notificaciones](2026-12-15-notificaciones.md) | 61 pantallas aprobadas. N0–N12 en diseño consolidado. | La hoja de ruta pide E10 **y** Módulos antes de N0. N0 prepara contratos y arneses, sin emisión. |
| [ARCA](2026-11-06-arca-hoja-de-ruta.md) | Pendiente la factura de Plataforma a la organización por cada cobro. | Bloquea dinero real. La etapa comercial se puede verificar en Prueba antes de ARCA. |

**Orden propuesto.** Adelantar en paralelo la revisión de contratos de Módulos y el inventario de E10. Recomiendo estabilizar ubicación y entrega durable de E10 antes del código comercial que depende de ellas. La hoja de ruta fija los dos antecedentes de N0 y deja margen para ordenar E10 y Módulos entre sí. Evitar que Módulos exija un lector o un canal cuya primera implementación esté asignada a N0.

**Prioridades.** P0 bloquea congelar el contrato afectado por riesgo de cobro, pérdida de datos o autorización. P1 debe quedar resuelto en contrato y probado al cerrar la entrega correspondiente. El control de modo Real se conserva hasta su propia habilitación.

## Cobro, precios y conciliación

### MS-01 · P0 · Primer cobro durante la prueba · B5, B7, B8 y F4

La spec propone un plan remoto por precio y un inicio individual. A y B contratan el mismo día y al mismo precio, con dos y diez días de prueba restantes. Con plan asociado, el inicio lo determina el plan y la API ignora la fecha individual. Un único período gratis remoto tampoco preserva ambas promesas. [Mercado Pago, suscripción con plan asociado](https://www.mercadopago.com.ar/developers/es/docs/subscriptions/integration-configuration/subscription-associated-plan).

Preservar la prueba sin tarjeta y el precio mensual local inmutable. En [KAN-789](https://ezequielellena0003.atlassian.net/browse/KAN-789) contrastar el caso anterior, alta sin prueba y alta justo al vencer. Ensayar como alternativa la [autorización sin plan asociado](https://www.mercadopago.com.ar/developers/es/docs/subscriptions/integration-configuration/subscription-no-associated-plan/authorized-payments). Exigir fecha y monto visibles antes de aceptar, fecha programada consultable y resultado del primer cobro. Verificar zona, fin de mes y cambio de día entre lectura y aceptación. Si se conserva la experiencia, enmendar 0069 y la representación de `ProviderPlanId`. Cualquier cambio de fecha prometida o necesidad de volver a ingresar la tarjeta vuelve a producto. Sin evidencia, dejar la contratación paga deshabilitada.

### MS-02 · P0 · Autorización, cuota y pago · B2, B9, B10 y F7

Separar contrato remoto, cuota programada, intentos de pago y derecho local. `processed` puede incluir impago, devolución o contracargo. Consultar el pago vinculado. [Mercado Pago, seguimiento de cobros](https://www.mercadopago.com.ar/developers/es/docs/subscriptions/integration-configuration/subscription-no-associated-plan/authorized-payments).

| Hecho comprobado | Derecho y efecto exigidos |
| --- | --- |
| Alta incierta o autorizada sin cobro y sin prueba vigente | Mantener pendiente de confirmación. Conservar otras fuentes. Conciliar por referencia estable. |
| Autorización durante prueba | Respetar el vencimiento prometido. Definir el límite temporal si al vencer todavía falta el primer resultado. Impedir un `Trialing` indefinido. |
| Primer pago válido del período | Verificar cuenta, ambiente, suscripción, período, importe y moneda. Un derecho y un cargo facturable por período. |
| Rechazo y reintentos | Abrir una sola gracia desde el primer rechazo relevante. Un rechazo anterior que llega tarde no desplaza un pago ya confirmado. |
| Gracia vencida y recuperación | Suspender esa fuente. Restablecerla solo por pago correlacionado con la suscripción vigente y compatible con su baja. |
| Segundo pago real del período | Conservar ambos identificadores, marcar duplicado y derivar a devolución manual. Repetir el mismo identificador carece de efecto adicional. |
| Reembolso, contracargo, pausa o importe inesperado | Registrar incidencia y conciliación. Definir consecuencias sobre derecho y factura antes de automatizar. Impedir que un cambio de estado libere accidentalmente la unicidad histórica del período. |

Ensayar mensajes invertidos, ausencia del webhook, dos consumidores y períodos consecutivos. Un fallo de enero recibido en marzo nunca reinicia la gracia de marzo.

### MS-03 · P0 · Baja local y confirmación remota · B4, B8 y B10

La baja de la organización cancela de inmediato en el proveedor y conserva el tiempo pagado. Una baja originada por el proveedor tiene efecto inmediato. Si llega primero la confirmación remota de nuestra baja pueden perderse días pagados. Persistir intención, actor, causa, referencia y fin comprometido antes de llamar. Correlacionar el acuse incluso si se perdió la respuesta HTTP. Conciliar pendientes de baja aunque el estado local ya parezca terminal.

Al volver a contratar se reutiliza la fila `Subscription`. Condicionar cualquier cambio a `SourceRefId` y versión de la contratación actual. Reproducir baja A, alta B, webhook tardío de A y reintento del worker viejo. B mantiene acceso. Probar por separado cierre de organización con cancelación inmediata y suspensión de organización que conserva las suscripciones. Acordar el fin aplicable si se cancela en prueba o gracia sin período pagado restante.

### MS-04 · P0 · Precio contratado y consentimiento · B5, B8, B10, B12 y F5

El proveedor conserva el monto de cuotas ya generadas y de sus reintentos. Una actualización del plan puede sobrescribir cambios individuales. [Mercado Pago, gestión de suscripciones](https://www.mercadopago.com.ar/developers/es/docs/subscriptions/subscription-management). Preparar la actualización antes del corte permitido. Verificar el efecto remoto por contrato, incluido el pausado. Una marca global `AppliedAtUtc` o `NoticeSentAtUtc` no distingue un lote parcialmente procesado.

Sellar versión de precio, topes, vigencia, zona y fecha del primer cobro, versión del texto de aceptación y actor. Ante cotización vencida, volver a mostrar y destildar consentimiento. Simular dos precios futuros, alta entre anuncio y vigencia, cobro preparado, rechazo con reintento y caída a mitad de un lote. Sin prorrateo. Registrar por suscripción el precio esperado, notificado, confirmado y efectivamente cobrado. Si falta el preaviso o la actualización es incierta, evitar el aumento automático hasta resolver la diferencia.

### MS-05 · P0 · Escrituras y datos sensibles · B1, B7–B10 y F4

B8 necesita reserva, operación externa y cierre. Respetar [guardado](../rules/guardado.md) con dos operaciones transaccionales independientes, cada una con un único límite público de escritura, coordinadas sin transacción abierta durante la red. Reservar la intención con referencia única antes del efecto. Si cae una réplica después de enviar, consultar primero el resultado remoto. Ante duda mostrar «Estamos confirmando el pago» y bloquear una segunda contratación. Aplicar el mismo criterio al cambio de tarjeta y la baja.

Verificar [idempotencia](../rules/idempotencia.md) sin persistir token, cuerpo sensible ni respuesta del proveedor en huellas reproducibles, trazas, cola, auditoría o ejemplos. Un token consumido nunca pasa a un worker. Distinguir una preparación abandonada antes de enviar de una operación incierta. Repetir clave con otro precio debe dar conflicto. Probar dos claves distintas sobre la misma suscripción y versión.

La regla actual da 422 por reutilizar la clave con otro cuerpo y 409 si sigue en curso. Un nuevo token cambia el cuerpo. La pantalla debe poder recuperar el estado de la intención original antes de volver a pedir tarjeta. El modo que libera la reserva ante 5xx por sí solo deja una ventana tras un efecto externo. Evaluar `DurableReference` con vínculo en la misma unidad de trabajo que la intención, revalidación al repetir y respuesta reconstruible. Revisar también O08, un POST que dispara la baja y avisos sin marca explícita de idempotencia en el contrato.

### MS-06 · P0 · Webhook, cuenta y ambiente · B7, B9 y F9

La bandeja propone unicidad por proveedor y evento. Aislar también modo y cuenta de cobro, conservar correlación de recurso y distinguir varios cambios del mismo recurso. Verificar en K0 el identificador estable, firma, reloj, rotación, tópicos y correo del pagador. [Notificaciones de Mercado Pago](https://www.mercadopago.com.ar/developers/es/docs/subscriptions/subscription-notifications). Aceptar solo después del commit de recepción. Si falta correlación, conservar pendiente conciliable. Resolver la organización desde el vínculo local confiable. Un evento Prueba jamás modifica Real.

La spec cita doce perfiles. El [catálogo actual](../rules/cuotas.md) tiene trece. Definir protección explícita para la ruta fuera de `/api`, tamaño, tráfico legítimo en ráfagas y recuperación tras 429. Probar firma inválida, repetición, desconexión de la base, rotación con avisos anteriores y cambio de cuenta con pendientes. Bloquear cambios de configuración que dejen contratos sin conciliar.

## Derechos, aislamiento y operación

### MS-07 · P0 · Quién puede escribir cada origen · B2–B6 y F8

[El repositorio](../../src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Repositories/TenantFeatureRepository.cs) elige la fila administrable más reciente. [El contrato de Plataforma](../../src/ArquitecturaBaseMultitenant.Application/Models/Platform/PlatformFeatureSource.cs) admite `Plan`, `Manual` y `Trial`. El [dominio](../../src/ArquitecturaBaseMultitenant.Domain/Features/TenantFeatureSource.cs) describe `Plan` como legado. La clave única incluye el origen. La nueva prueba de autoservicio comparte `Trial` con Plataforma. Cambiar el origen de una fila puede pisar una prueba o colisionar con otra fila.

Recomiendo preservar registros históricos, identificar cada concesión y su dueño y separar el registro perpetuo de prueba consumida de la habilitación temporal. Acordar si una prueba manual consume el beneficio. Coordinar por organización y módulo con el mismo bloqueo, versión y orden. Probar prueba simultánea con edición manual, aprobación contra cancelación y vencimiento con `Manual` vigente. Una fila comercial nunca se edita desde el control manual.

### MS-08 · P0 · Oferta, disponibilidad, contrato y salida · B1, B4, B11 y F2

El 404 general de «no se ofrece» impediría dar de baja o exportar. Separar catálogo de adquisición, derechos efectivos, gestión de obligaciones existentes y ventana de datos. Ocultar las altas al retirar la oferta. Conservar solo las operaciones autorizadas sobre vínculos propios, aun si el módulo está apagado. Una clave ajena sigue dando 404. Desinstalar el código requiere resolver antes los contratos vivos y los datos exportables.

[La lectura efectiva](../../src/ArquitecturaBaseMultitenant.Application/Models/Features/TenantFeatureRow.cs) usa el valor inicial sin filas y cualquier origen vigente con filas. Conservar esa semántica. Mostrar por separado uso, estado comercial, siguiente hito y `can[]`. Un rechazo puede requerir atención aunque otra fuente mantenga el uso. El apagado técnico de emergencia jamás inicia retención comercial. Probar API, menú, URL, adjuntos, SSE, tareas, asistente, MCP y regreso desde Personal.

### MS-09 · P1 · Límites y permisos latentes · B4, B5, B13 y F8

[ModuleLimitResolver](../../src/ArquitecturaBaseMultitenant.Application/Services/Features/ModuleLimitResolver.cs) descarta `organizationId` en sus dos lecturas. Incorporar la precedencia «excepción vigente, luego plan aplicable, luego máximo», siempre bajo el máximo de Plataforma. Conservar la elección propia del módulo según el tipo de límite. Explicitar el plan aplicable en gracia, baja al cierre y acceso manual tras vencer el pago. Separar límite contratado, consumo y reserva concurrente.

Ensayar máximo reducido, cero permitido por definición, excepción vencida sin escritura, `Count`, `Amount`, lectura individual y en lote, dos últimas reservas simultáneas y Redis atrasado. Confirmar conservación y delegación de permisos ocultos al renombrar, copiar y asignar roles, incluso con alcance de empresa. Revalidar al reactivar. [Regla de módulos](../rules/modulos-habilitados.md).

### MS-10 · P0 · Partición de datos y transacciones · B3, B4, B8–B12

La [ADR 0081](../decisions/0081-almacenamiento-hibrido.md) exige describir destino, integridad y recuperación además del esquema. Incorporar el inventario a H01.

| Destino propuesto | Datos y compromiso |
| --- | --- |
| Central, catálogo | `ModuleCatalogEntries`, `ModulePrices`, `PaymentProviderSettings` y extensión de `PlatformSettings`. Cifrado, versiones y cambios de operador auditados. |
| Central, organización | `ModuleRequests`, `ModuleTrials`, `ModuleSubscriptions`, `SubscriptionCharges`, `TenantLimitOverrides`, `ModuleDataRetentions` y extensión de `TenantFeatures`. Transición, derecho, generación e intención durable juntos cuando correspondan. |
| Central, entrada | `PaymentWebhookInbox`, recepción técnica y correlación confiable. Depurar solo entradas resueltas conforme a la política. |
| Operativa | `ModuleDataExports`, vínculo de archivo y datos del módulo con RLS. Aceptación local deduplicada, progreso y resultado durables. Resolver la ubicación del registro de archivos conforme a H01. |

Sin FK, joins ni transacción atómica entre bases. El alta de exportación necesita probar la ventana central, admitir el pedido una sola vez en destino y volver a comprobar vigencia al publicar y descargar. Llevar acuses por identificador de operación. Si auditoría o avisos quedan en otro destino, conservar intención en origen y recepción única en destino. Plataforma autoriza y registra el acceso antes de abrir `ITenantScope`, fuera de una transacción. Business toma la organización del claim.

H04–H09 deben probar compartida y dedicada, traslado tras el commit, escritura de una réplica con versión vieja, reversión e indisponibilidad de un solo destino. Un `xmin` reimportado jamás basta como autorización para aplicar una edición anterior al traslado. Evitar fallback a la base inicial.

### MS-11 · P0 · Exportación y purga · B11 y F3

`FileKey` e `IFileStore` directos en la spec contradicen [Archivos](../rules/archivos.md). Usar el registro único `StoredFiles`, vínculo privado, autorización del área, servicio de archivos y eliminación recuperable. Mantener la anterior hasta que la nueva quede lista. Revalidar dueño, organización, permiso, ciclo y expiración en cada descarga. Inventariar Formularios, WhatsApp, Asistente **e Integraciones**. Esta última aporta un módulo Business y no figura en la lista de exportadores. Declarar datos exportables, secretos excluidos, conservación y retiro por contribución. Aplicar la misma prueba a futuros módulos.

Sellar inicio de apagado, fecha de aviso, plazo mínimo posterior al aviso y purga efectiva por ciclo. Sin otro origen vigente, coordinar exportación, reactivación y borrado bajo la misma versión de ciclo. Antes del primer lote irreversible, reactivar cancela el borrado. Una vez iniciado, decidir qué ve quien intenta contratar durante la purga. Nunca prometer recuperación íntegra de datos parcialmente borrados. Probar aviso tardío, destinatario ausente, archivo anterior, caída entre lotes, enlaces compartidos, comprobantes preservados y reactivación seguida de otra baja.

**Datos personales.** Completar [clasificación y purga](../rules/datos-personales.md) de operadores, solicitantes, aceptaciones, últimos dígitos, referencias de pago, motivos y ZIP. Revisar la afirmación «sin datos personales» para cargos y bandeja según su posibilidad de vinculación. Registrar dueño, acceso, motivo y plazo de conservación en cada tabla. Ensayar baja de cuenta con cobros pendientes y cambio de administrador. La exportación de una organización necesita un inventario por área que excluya secretos, datos exclusivos de Personal y registros de otra organización. La baja de una cuenta, la de una suscripción y el cierre de la organización tienen efectos distintos.

### MS-12 · P0 · Mensajería, relojes y recuperación · B9–B12, E10-M y H07

Aplicar [ADR 0083](../decisions/0083-transporte-rabbitmq.md). La API lee estado y guarda decisiones directamente. El token viaja solo durante la operación interactiva. Para efectos diferidos, la transacción escribe trabajo recuperable y el transporte despierta al consumidor. Un único transporte activo por familia y generación. El mensaje referencia la operación, sin datos de tarjeta, ZIP, contactos ni credenciales. Los hechos confirmados permanecen en la base dueña.

1. Conservar próximo vencimiento, causa, versión y clave lógica. Despertar por alta, cambio de fecha, turno vencido o recuperación. Conciliar con el proveedor solo cuando corresponde. Demostrar reposo sin consultas SQL periódicas para buscar trabajo vacío.
2. Reclamar con reserva acotada, verificar vigencia al ejecutar y al cerrar. Una copia con reserva vencida pierde la facultad de confirmar. Orden por suscripción o ciclo y lotes justos entre organizaciones. Probar más concurrencia en un host y más hosts con el mismo presupuesto de conexiones.
3. Perder señal después del commit, caer después de publicar y vaciar el broker antes del acuse. El [procedimiento actual](../../scripts/despliegue/recuperar-colas.sql) filtra colas, revisión, versión, identidad del efecto y casos inciertos. Para cada familia comercial demostrar cobertura exacta o sumar recuperación con simulación previa. Evitar republicar todo el historial.
4. Tras restaurar una copia anterior, bloquear efectos externos hasta conciliar pagos, bajas, envíos ya aceptados y marcas de borrado con el estado posterior conocido. Reponer pendientes, conciliar inciertos y aislar incompatibles. Medir antigüedad del pendiente, vencidos, duplicados, resultados inciertos y saturación por destino, sin datos personales.

### MS-13 · P1 · Costura con Notificaciones · B12, N0–N3, N5 y N7

[AccountNoticeIssuer](../../src/ArquitecturaBaseMultitenant.Application/Services/Identity/AccountNoticeIssuer.cs) recorre métodos verificados y deduplica dentro de la llamada. Falta expresar para estos ocho avisos elegibilidad por organización, permiso, finalidad, canal, vigencia y revisión del contacto al entregar. Una plantilla habilitada nunca basta para elegir destinatario. Los casos de solo correo requieren restricción explícita. Véase la [matriz de ocho avisos](2026-12-16-modulos-matriz-de-operaciones.md#avisos-y-para-resolver).

El núcleo comercial afirma el hecho. La entrega resuelve cada destino con una identidad estable. Registrar versión y propietario de envío por canal al migrar desde el circuito actual. Una actualización con dos versiones en servicio, vuelta atrás incluida, debe generar un solo efecto por destino elegible. Ni instalar ni quitar Automatizaciones puede provocar un segundo aviso. El correo propio del proveedor queda fuera de esa deduplicación.

### MS-14 · P1 · Asistente y MCP · B1, B13, F1 y F3

La spec solo aprueba `modules.request@1` con confirmación humana. La [ADR 0074](../decisions/0074-ia-integral-reportes-y-mcp.md) exige clasificar también consultas, reportes y excepciones. [CapabilityCoverageTests](../../tests/ArquitecturaBaseMultitenant.ArchitectureTests/CapabilityCoverageTests.cs) limita las excepciones históricas a 105. Clasificar las siete escrituras Business una por una, incluso el pedido preparado que solo confirma una persona. Agregar cobertura específica de exclusión justificada y verificable sin elevar el límite histórico ni abrir capacidades financieras. La matriz distingue propuesta de lectura de autorización concedida.

Probar descubrimiento e invocación directa desde otra organización, usuario o credencial revocada, ámbito Personal, empresa distinta y módulo de Integraciones apagado. Retirar Asistente e Integraciones por separado y conservar gestión manual y conciliación. Un MCP externo conectado, herramienta de chat o fuente de datos externa carece de autoridad para aprobar cobros o cambiar permisos.

### MS-15 · P1 · Contrato, arneses y convivencia · B1–B3, B13 y F1

Los cuatro `201` de pedido, prueba, suscripción y precio necesitan decidir el recurso de lectura para [Location](../rules/api-http.md). Un enlace a la ficha reservada a Plataforma no sirve para Business. El contrato de topes exige versión al escribir y omite explicitarla al leer. Definir versión inicial y de reemplazo. Separar conteos de páginas, paginar cobros e historial de precios y garantizar filtros idénticos. Distinguir motivo interno de operador y texto de rechazo visible, con validación y traducciones.

El detector de alineación devolvió cero pendientes en su universo numérico. Eso deja sin acreditar la spec comercial partida y las N. Ejercitar [lector de specs](../../scripts/arneses/conformidad/etapa.mjs) con referencia explícita a principal y dos partes, rutas y campos de cada una, clave del plan y caso que falle al retirar una parte. Mantener en N0 su alcance alfanumérico. Actualizar el cierre antiguo por tarea a los dos hitos vigentes del proyecto.

Aplicar [dos versiones](../decisions/0060-dos-versiones-conviven.md) a filas, permisos, JSON, mensajes y avisos. Primero ampliar y leer, después escribir. Comprobar lector viejo con `Enabled` y `ExpiresAtUtc`, cliente estricto de settings, rollback y caché de permisos. Evitar que el escritor anterior modifique concesiones que ya tengan dueño nuevo.

### MS-16 · P1 · Separación de Prueba y Real · B7, B10 y F9

El modo Real sigue cerrado por [KAN-802](https://ezequielellena0003.atlassian.net/browse/KAN-802). Exigir capacidad de emisión de Plataforma, control en servidor al guardar y al contratar, una referencia fiscal por cobro elegible y seguimiento de errores. Separar las pruebas de los comprobantes reales. Ante indisponibilidad posterior conservar la recepción y conciliación de cobros existentes y gestionar la deuda fiscal pendiente. En producción con modo Prueba no ofrecer contratación. Probar intento directo a la API, cambio concurrente de modo y credencial inválida.

## Decisiones de producto aprobadas tras la revisión

| Escena | Recomendación aprobada |
| --- | --- |
| D1 · Ya hubo prueba otorgada por Plataforma | Registrar la prueba comercial una sola vez. Tratar una cortesía manual como concesión diferenciada y conservar su vencimiento. |
| D2 · Se deja de ofrecer un módulo con contratos o archivos | Retirar adquisición y mantener una vista de gestión hasta extinguir obligaciones y ventana de exportación. |
| D3 · Cancelación sin período pagado y primer cobro incierto | Respetar la prueba independiente hasta su fin. Sin otro origen, impedir acceso ilimitado y mostrar el estado real mientras se concilia. |
| D4 · Aumento con aviso insuficiente o cambio remoto tardío | Mantener el importe anterior para la cuota afectada y reprogramar el cambio con preaviso completo. |
| D5 · Reversión de pago o contracargo | Conservar evidencia y derivar a revisión de Plataforma, sin suspender otras fuentes ni generar una devolución automática. |
| D6 · Descarga, purga irreversible o aviso de borrado imposible | Desde el primer lote, mostrar el estado y permitir alta limpia al terminar. Escalar aviso imposible antes de borrar. Durante la guarda, limitar cada ZIP al solicitante con permiso vigente. |
| D7 · Consulta comercial por Asistente y MCP | Habilitar primero una proyección propia sin datos de pago. Exigir alcance técnico específico para abrirla a terceros. Conservar las decisiones y el consentimiento en la pantalla humana. |

## Comprobaciones documentales de esta revisión

El lector `leerSpec` abrió la cabecera explícita de este informe, la spec y sus dos partes. Reconoció `ModuleSubscriptions.ProviderSubscriptionId` y `ModuleSubscriptionWriter`. El cotejo independiente de verbo y ruta coincidió en las 31 operaciones sin duplicados. Se localizaron los ocho hechos, los trece tableros y las doce contrapartes móviles. Esto cubre el inventario. Quedan por probar la detección automática, el cierre de etapa y la conducta con datos y proveedores.

## Salida hacia N0

1. Ejecutar K0 según la spec consolidada. Trazar cada cambio visible al tablero afectado. Mantener prueba, múltiples orígenes, baja sin reembolso, límites, canales e integración completa.
2. Contrato primero. Asociar [catálogo](https://ezequielellena0003.atlassian.net/browse/KAN-786), [pedidos](https://ezequielellena0003.atlassian.net/browse/KAN-787), [límites](https://ezequielellena0003.atlassian.net/browse/KAN-788), [ciclo de cobros](https://ezequielellena0003.atlassian.net/browse/KAN-790) y [exportación](https://ezequielellena0003.atlassian.net/browse/KAN-791) a las pruebas de la matriz. Los seis tickets 786–791 figuraban en «Tareas por hacer» al consultar Jira.
3. Al implementar, cerrar «Código listo» y «Verificada» según el proyecto. Cubrir proveedor simulado, entorno de prueba con autorización, plantillas y galería. Actualizar fichas y manual de Mintlify con conducta comprobada. No presentar este informe como manual de funciones disponibles.
4. Revisar conjuntamente el cierre de E10 y Módulos. Entregar a N0 catálogo de hechos, identidad y revisión, propietarios de entrega, vigencia, cancelación, recuperación, matriz de permisos y pruebas de retiro. No exigir ARCA Real ni adelantar N1–N12 como prerrequisito.
