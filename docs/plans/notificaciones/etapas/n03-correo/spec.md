# N3 · Correo, resúmenes y diagnóstico (spec)

_Consolidación · 2026-12-20 · Clave `n3-correo`_

**Estado:** pendiente · [Plan de ejecución](plan.md) · [Programa de notificaciones](../../plan-maestro.md)

## Qué leer

1. [N2 · Recordatorios y escalamientos](../n02-escalamientos/spec.md). Confirmar las capacidades usadas en K0.
2. Leer el [contrato común](../../contratos.md), las [decisiones aprobadas](../../plan-maestro.md#decisiones-y-alcance) y [orígenes e integraciones](../../../../features/notificaciones-integracion.md).
3. Fichas específicas para las tareas de esta etapa. [trabajos-de-fondo](../../../../rules/trabajos-de-fondo.md), [idempotencia](../../../../rules/idempotencia.md), [emails](../../../../rules/emails.md), [numeros-y-moneda](../../../../rules/numeros-y-moneda.md), [cuotas](../../../../rules/cuotas.md). Aplicar además las [reglas por frontera](../../verificacion.md).
4. Referencias verificadas en el árbol del proyecto. `Application/Services/Messaging/OutboxDispatchService.cs`, `Infrastructure/Messaging/OutboxDrain.cs`, `src/modules/assistant/components/AssistantReportCard.tsx`. Las rutas de destino del plan se crean o adaptan durante la implementación.

5. [Reglas y avisos](../../reglas-y-avisos.md), [creación asistida](../../creacion-asistida.md) y [entrega programada](../../entrega-programada.md). Aplicar al alcance de N3 y a las funciones ya disponibles.

## Qué se construye

Enviar correo mínimo a miembros y un resumen diario autorizado. Distinguir rechazo comprobado, vencimiento y resultado incierto.

Un proveedor demora la respuesta mientras otro proceso intenta recuperar el trabajo.

**Condición de seguridad.** La aceptación y el mensaje se confirman en el destino receptor. Ante pérdida de respuesta, consultar la clave original. No confundir intento de transporte con nueva intención humana. El proveedor se espera fuera de toda transacción y una revisión no libera una reserva incierta.

## Pantallas

**Alcance visual del 20/12 · [AV-03C](#aceptación-de-contrato) · F1–F4.** 10–13. Distinguir resumen, entrega, diagnóstico y revisión manual. S-082 muestra tres causas autorizadas y una comunicación compatible por canal. La condición del supervisor conserva su escalamiento. Diferenciar aceptación, lectura, omisión, sustitución e incertidumbre sin mostrar el transporte interno. [Criterio de Diseño](../../diseno/general.md#variantes-compartidas).

**[NA-Revision aprobada el 20/12/2026](../../diseno/general.md#inventario-visual-aprobado).** `variantes` con `NA-Campana`, `NA-Entrega`. Cada ID incluye su par `M-` en las cuatro marcas del inventario. La evidencia del grupo no reemplaza el diagnóstico del intento.

**Presentación de base.** [V3B](../../diseno/n1-n3.md) aprobada el 17/12/2026. Pasos 10–14 de [escritorio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/4e24969db7befa02e90204ebdecc91e3a0eb398f/docs/design/recorridos/v3b-escritorio.json) y [celular](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/4e24969db7befa02e90204ebdecc91e3a0eb398f/docs/design/recorridos/v3b-telefono.json) en las cuatro marcas. Usar `V3B-Resumen`, `V3B-Entregas`, `V3B-Diagnostico`, `V3B-Revision`, `V3B-Remitentes` y sus pares con prefijo `M-` en el [manifiesto](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/4e24969db7befa02e90204ebdecc91e3a0eb398f/docs/design/estudio/V3B-Notificaciones/canvas.json). Los identificadores NT de abajo mantienen la trazabilidad con la decisión de origen.

[Seguimiento de Diseño](../../diseno/general.md). [Versión aprobada del lienzo](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/f94dcf70d804b29254cb0837c0d89e5c6d950047/docs/design/estudio/NT-Bandeja/canvas.json) (front `f94dcf70`). Recorridos de [escritorio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/f94dcf70d804b29254cb0837c0d89e5c6d950047/docs/design/recorridos/avisos-n03-escritorio.json) y [teléfono](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/f94dcf70d804b29254cb0837c0d89e5c6d950047/docs/design/recorridos/avisos-n03-telefono.json).

**Aprobación de producto del 16/12/2026.** Pantallas 10–14 en Genérico, Nexobyte, Tower Travel y Del Sud. Escritorio de 1440 × 900 y teléfono de 390 × 844. Incluye la vista principal y los casos alternativos del recorrido vinculado en cada tamaño. Quedan fuera las copias, otras marcas y revisiones posteriores. La implementación y las pruebas de aplicación siguen pendientes.

Pares aprobados en orden de recorrido · `NT-Resumen` / `M-NT-Resumen` · `NT-Entregas` / `M-NT-Entregas` · `NT-Diagnostico` / `M-NT-Diagnostico` · `NT-Revision` / `M-NT-Revision` · `Plat-NT-Remitentes` / `M-Plat-NT-Remitentes`.

| Escena | Entrada, campos y acción | Estado alternativo y móvil |
|---|---|---|
| `NT-Resumen` | Avisos de Organización → Entrega por correo. Elegir desactivado, inmediato o resumen diario, zona, hora, silencio y pausa. Mostrar próxima salida y correo verificado enmascarado. | En teléfono mostrar el efecto de cruzar medianoche y el próximo día hábil cuando corresponda a un calendario instalado. Sin correo verificado ofrecer ir a Mi cuenta. Evitar resumen vacío. |
| `NT-Entregas` | Agenda → Entregas. Filtrar por estado, canal, finalidad y período. Mostrar referencia, fecha de admisión, último resultado y próximo intento. Exportar solo con permiso vigente. | En teléfono el detalle sustituye columnas secundarias. Separar aceptación de lectura. Sin permiso de origen desaparece también de totales y descarga. |
| `NT-Diagnostico` | Desde un aviso propio, «¿Por qué no me llegó?». Mostrar elegibilidad, pausa, silencio, vencimiento o canal pendiente de verificar. Enlazar preferencias propias. | En móvil una explicación y una acción. No identificar reglas privadas, roles o decisiones de otro usuario. El administrador solo recibe una causa operacional. |
| `NT-Revision` | Desde entrega incierta, ver tiempos y evidencia segura, solicitar conciliación y registrar motivo. Solo ante fallo confirmado recuperable ofrecer reintento manual, con vista previa del efecto. | En teléfono separar revisión de reintento. Doble clic conserva la operación original. Un recibo tardío durante la confirmación invalida la acción. |
| `Plat-NT-Remitentes` | Plataforma → Canales de servicio. Separar identidad del remitente operativo, dominio, verificación, entorno, proveedor disponible, cuota y estado. Probar con dirección de control autorizada. | En teléfono ocultar material de conexión. Credencial inválida o falta de capacidad impide habilitar. Un fallo del grupo operativo no toca códigos ni invitaciones. |

### Navegación propuesta

| Referencia | Ruta o anfitrión | Componente de la tarea |
|---|---|---|
| `NT-Resumen` | `/avisos/resumen` | `F1` · `DigestPreferencesPage.tsx` |
| `NT-Entregas` | `/automatizaciones/entregas` | `F2` · `NoticeDeliveriesPage.tsx` |
| `NT-Diagnostico` | `/avisos/diagnostico/{id}` | `F3` · `MyDeliveryDiagnosisPage.tsx` |
| `NT-Revision` | `/automatizaciones/entregas/{id}/revision` | `F4` · `DeliveryReviewPage.tsx` |
| `Plat-NT-Remitentes` | `/plataforma/comunicaciones/remitentes` | `F5` · `OperationalSendersPage.tsx` |

Para crear desde una ficha con ID, el alta se abre desde su listado o editor y recibe la referencia al confirmar. En ningún caso se obtiene el acceso de la URL. Validar enlaces de retorno registrados. Si se pierde el permiso, salir sin conservar la carga en caché de otro perfil.

## Contrato

Cada fila define una operación. Leer acceso, tipos, cuota, 201, 202, concurrencia y control de integración con el [contrato común](../../contratos.md). Los campos seguidos de ? son opcionales. En una lectura, la tercera columna enumera filtros. En una escritura enumera el cuerpo. El permiso efectivo incluye siempre el del origen.

| Método y ruta | Acceso y permiso | Entrada | Respuesta | Borde |
|---|---|---|---|---|
| `GET /api/organization/automations/me/digest` | B+ · `propio` | — | 200 mode,time,zone,quietFrom?,quietTo?,pausedUntilUtc?,version | `GET` |
| `PUT /api/organization/automations/me/digest` | B+ · `propio` | `mode, time, zone, quietFrom?, quietTo?, pausedUntilUtc?, version` | 200 versión | `H` |
| `GET /api/organization/automations/me/diagnosis/{id}` | B+ · `propio` | — | 200 reason,nextAtUtc?,action? | `GET` |
| `GET /api/organization/automations/deliveries` | B+ · `automations.read` | `after?, from, to, channel?, purpose?, state?` | 200 cursor de Delivery | `GET` |
| `GET /api/organization/automations/deliveries/{id}` | B+ · `automations.read` | — | 200 Delivery,receiptSummary,version | `GET` |
| `POST /api/organization/automations/deliveries/{id}/review` | B+ · `automations.manage` | `reason, version` | 200 versión | `H` |
| `POST /api/organization/automations/deliveries/{id}/retry` | B+ · `automations.manage` | `reason, version` | 200 versión y operationId | `H` |
| `GET /api/organization/automations/delivery-operations/{id}` | B+ · `automations.read` | — | 200 state,reason,retryAtUtc? | `GET` |
| `POST /api/organization/automations/delivery-exports` | B+ · `automations.export` | `from, to, channel?, purpose?, state?, format` | 202 exportId | `H` |
| `GET /api/organization/automations/delivery-exports/{id}` | B+ · `automations.export` | — | 200 estado, vencimiento y motivo seguro | `GET` |
| `GET /api/organization/automations/delivery-exports/{id}/file` | B+ · `automations.export` | — | 200 archivo autorizado | `GET` |
| `GET /api/platform/notifications/operational-senders` | P · `platform.notifications.read` | `page` | 200 página remitentes | `GET` |
| `PUT /api/platform/notifications/operational-senders/{id}` | P · `platform.notifications.manage` | `profileRef, domainRef, limits, version, reason` | 200 versión | `P` |
| `POST /api/platform/notifications/operational-senders/{id}/test` | P · `platform.notifications.manage` | `testEndpointRef, revision` | 202 operationId | `P` |
| `GET /api/platform/notifications/operational-senders/{id}` | P · `platform.notifications.read` | — | 200 estado,perfil,version | `GET` |
| `GET /api/platform/notifications/sender-tests/{id}` | P · `platform.notifications.read` | — | 200 estado,resultado seguro | `GET` |

### Errores propios

- `Notifications.Export.NotReady` · 409 al intentar descargar antes de estar disponible
- `Notifications.Delivery.Uncertain` · 409 bloquea reenvío
- `Notifications.Delivery.Expired` · 409 al vencer
- `Notifications.Delivery.NotApplicable` · 409 sin rechazo comprobado
- `Notifications.Delivery.AcceptanceMismatch` · 409 si cambia la huella
- `Notifications.Digest.InvalidWindow` · 422 si el intervalo es ambiguo.

**Delivery.** id, channel, purpose, state, admittedAtUtc, expiresAtUtc, lastOutcome, nextAttemptAtUtc opcional, canReview, canRetry y version. El modo del resumen es apagado, inmediato o diario. Para silencio exigir ambos extremos y permitir cruce de medianoche. Antes del primer uso de un perfil operativo provisionar el registro inactivo en la configuración central, con costos y capacidad del ambiente.

## Datos

Diccionario del [contrato común](../../contratos.md). Cada fila nueva incorpora los campos comunes de su clase y los campos particulares indicados. Las referencias entre destinos son escalares y carecen de FK física.

| Clase | Tabla | Columnas específicas y tipos | Restricción y acceso principal |
|---|---|---|---|
| T | `AutomationDigests` | `MembershipPeriodId:g, Mode:k, NextDueAtUtc:t?, LocalTime:time, Zone:k, QuietFrom:time?, QuietTo:time?, PausedUntilUtc:t?` | Única por período. Índice próxima ventana |
| T | `DigestWindows` | `SubscriptionId:g, CivilDate:date, DueAtUtc:t, State:k, LastEntryId:g?` | Única suscripción y día civil. Índice vencimientos |
| T | `AutomationDeliveries` | `ObligationKey:h, EffectKey:h, SubjectRef:g, OccurrenceId:g, Channel:k, Purpose:k, State:k, AcceptanceRef:g?, ExpiresAtUtc:t, Reason:k?` | Única por efecto. Índices por obligación y por estado y vencimiento |
| T | `DeliveryAttempts` | `DeliveryId:g, AttemptId:g, ProviderRef:g?, StartedAtUtc:t, FinishedAtUtc:t?, Outcome:k, ParentAttemptId:g?` | Única por intento. No destruir evidencia abierta |
| D | `DeliveryAcceptances` | `AuthorityId:g, ScopeRef:g, EffectKey:h, PayloadDigest:h, Generation:i, MessageId:g, AcceptedAtUtc:t` | Contrato a cargo de H07. Única autoridad, ámbito y efecto. Mismo destino que outbox, sin segunda tabla si H07 ya lo resuelve |
| T | `DeliveryExports` | `MembershipPeriodId:g, ScopeDigest:h, Filters:j, CutoffUtc:t, State:k, FileRef:g?, ExpiresAtUtc:t` | Índices por período y fecha de corte y por vencimiento. Vínculo temporal a StoredFiles |
| G | `OperationalSenderProfiles` | `Purpose:k, DomainRef:g, ProfileRef:g, State:k, LimitRef:g` | Único perfil activo por entorno y finalidad. Reserva separada de identidad |

**Despliegue y reversión.** Instalar primero el lector de resultados y el comprobante de aceptación H07. Poner el canal en modo de ensayo. Comparar un día civil de ventanas. Abrir un perfil de prueba controlada. Para revertir, congelar admisión, drenar y consultar efectos existentes por clave.

**Carga y aislamiento.** Una página de referencias por resumen, sin cargar toda la historia. Devolver conexiones locales antes de esperar al proveedor. Rotar organizaciones y preservar orden por destino.

## Pasos

1. La regla de aprobación permite agregar correo verificado de un miembro elegible. Las comunicaciones opcionales admiten pausa, silencio que cruza medianoche y agrupación diaria por cuenta y organización. Una sola suscripción diaria. Resumen vacío se omite. Resolver referencias al preparar el correo y al enviar. Sin direcciones libres, adjuntos ni respuestas. URL interna canónica con pista de organización.

2. Separar «Mi diagnóstico» de los resultados organizacionales. Una cuenta consulta su propia autorización y preferencias. El administrador ve motivos operativos generales. Un resultado incierto conserva obligación y reserva hasta conciliación. Revisión humana con motivo no reenvía. Reintentar únicamente un rechazo confirmado y recuperable con nueva identidad causal.

3. Reservar presupuesto por efecto, canal y período. Proteger los cupos de códigos e invitaciones. Mantener KAN-475, prioridad Notice y vigencia original. No convertir un proveedor que aceptó el mensaje en entrega leída.

### Orden de implementación

El [plan de N3](plan.md#back) asigna archivos y pruebas por tarea. Después de K1, el orden del back comienza en `Domain/Automations/AutomationDelivery.cs` y termina la parte específica en `Application/Services/Platform/OperationalSenderService.cs`. El front trabaja sobre el contrato aprobado y sus datos de prueba, con los estados de la tabla de pantallas. El registro y la verificación de cada escena figuran en [Front](plan.md#front).

## Acciones del asistente

NT-Resumen solo admite preferencia del miembro. org_automation_delivery_status y dataset automation_deliveries por finalidad, canal, período y resultado. Cantidad de efectos distintos, sin direcciones. Exportar exige automations.export y permiso del origen. Incertidumbre, revisión y reintento son humanos.

El código de la última columna enlaza cada guardado con su propio contrato. `A` permite propuesta de la aplicación. `W` suma writer sólo para el recurso y el estado autorizados. `H` reserva la acción a una persona, `P` a Plataforma, `L` indica consulta sin efectos y `T` un borde técnico. Los GET no se publican automáticamente como herramientas. Aplicar la [matriz de exposición](../../contratos.md#asistente-reportes-y-mcp).

## Aceptación de contrato

### AV-03A · Aceptación local y efecto

Un paso tiene una obligación por sujeto, finalidad y destino lógico. Canales independientes generan obligaciones independientes. Una alternativa comparte obligación y compite por una sola admisión. Cada efecto identifica obligación, destino autorizado y versión, canal y ocurrencia. Cambiar de intento o transporte no renueva el efecto. H07 conserva aceptación y outbox en la misma transacción local de recepción. La generación valida al escritor y no integra la clave de deduplicación.

**Prueba.** Confirmar campana, cortar la respuesta del correo tras aceptar, trasladar la organización, repetir el turno desde una réplica anterior y presentar el mismo efecto con otro contenido.

**Resultado exigido.** La barrera rechaza al escritor viejo. Se recupera el comprobante original sin repetir campana ni correo. Una huella incompatible produce conflicto. Ante duda no se habilita alternativa. Un recibo tardío se concilia sin otra reserva.

### AV-03B · Exportación de entregas

El permiso automations.export se registra desde esta etapa. Exigir además lectura de entregas y autorización vigente sobre el origen, al pedir, generar, consultar y descargar. El servicio del módulo conserva corte y filtros autorizados, pagina y genera fuera de HTTP. El reporte semántico permanece agregado. El archivo temporal tiene un solo vínculo a StoredFiles y carece de direcciones, contenido, enlaces privados y credenciales.

**Prueba.** Desde la 11 exportar un rango permitido, repetir la clave, revocar acceso a un origen antes de descargar y probar otra cuenta, otro ámbito y el vencimiento.

**Resultado exigido.** Una clave produce un trabajo y un archivo. Un alcance reducido invalida la descarga completa y exige nuevo corte. 403 sin facultad propia, 404 para recurso ajeno o purgado. Liberar el vínculo al vencer. Ni el estado ni los errores filtran filas.

### AV-03C · Aviso común y entrega única

D5. Mantener trazas de coincidencia separadas del costo por efecto y de cada intento. Para el relevo de credenciales de E10 verificar alta, rotación, credenciales existentes y cambio de anticipación por evento. Reutilizar los resultados de baja de cuenta sin exigir sesión.

**Prueba y resultado exigido.** Tres condiciones compatibles, dos copias y un correo incierto dejan tres causas, una admisión y ninguna alternativa ciega. No unir dos identidades que comparten destino. Retirar una causa antes de admitir, recalcular elegibilidad y comprobar el resumen.

**Comprobación visual.** Retirar una causa y comprobar que se conservan las restantes. Si el envío es incierto no ofrecer un reenvío automático. En avisos protegidos de E10 ocultar métodos privados y limitar el diagnóstico al acceso autorizado.

## Qué verificar al arrancar

N2 y aceptación idempotente del despacho aprobada en H07. Comprobar presupuesto SMTP, contratos de vigencia y observadores de salida.

## Decisiones tomadas

Aceptación idempotente por efecto, correo operativo separado de identidad y diagnóstico propio.

Trazabilidad de los criterios en la [matriz de correcciones](../../trazabilidad.md). NOT-008, NOT-009, NOT-012, NOT-016, NOT-019, NOT-024, NOT-030, NOT-032, NOT-043, NOT-044, NOT-047, NOT-053.

## Fuera de esta etapa

Direcciones externas arbitrarias, WhatsApp y reporte nominal.

**Protección del archivo.** Registrar el uso correspondiente según [archivos](../../../../rules/archivos.md). Persistir solo el vínculo con StoredFiles. Al descargar, abrir por IStoredFileService, verificar de nuevo el permiso y la identidad después de abrir. Si cambian, cerrar el flujo y devolver 404. Liberar el uso en la transacción del dueño al caducar. El 403 indicado para falta de permiso de ruta es previo a resolver el archivo.

## Cómo se cierra

Cortar tras commit receptor, repetir recepción y verificar una obligación. Revocar correo, rol y módulo antes del despacho. Probar zona que repite hora, resumen vacío, suspensión, cuota agotada y entrega incierta sin fallback ni reintento MCP.

| Dado | Cuando | Entonces |
|---|---|---|
| Receptor confirma y se corta la respuesta | Repetir con misma clave y luego cuerpo alterado | Recuperar una aceptación y rechazar el segundo contenido |
| Horario silencioso cruza medianoche | Cambiar de zona y perder visibilidad del único ítem | Suprimir el resumen sin cobrar envío |
| Llamada externa vencida sin respuesta | Operador solicita revisión y llega recibo tardío | Conservar reserva hasta conciliación, ningún segundo mensaje |
| Caída prolongada | Recuperar varios días vencidos | Como máximo un resumen vigente por período y sin inundar el proveedor |

## Requisitos previos

K0 confirma el inventario de fuentes, destino y módulos. Diseño coteja las escenas con la versión aprobada. K1 publica el contrato y sus ejemplos. En [verificación](../../verificacion.md) se distingue lo que requiere proveedor o dispositivo real.
