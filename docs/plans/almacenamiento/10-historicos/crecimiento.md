# Ciclo de vida por familia · R01

_Fecha de origen · 2026-12-31_

**Estado:** insumo · se retira cuando el modelo declare cada familia y su perfil junto con la ubicación H05, con la misma cobertura de pruebas. La [regla transversal](../../../rules/ciclo-de-vida.md) sigue vigente.

## Cómo leer el inventario

1. Buscá la tabla en [H01](../10-almacenamiento-hibrido/inventario.md#tablas). Su última columna lleva a una familia de esta página. Ubicación física, dueño y permisos son decisiones diferentes. Una empresa necesita además su filtro cuando corresponda.
2. **Acotada** tiene un tope o catálogo cerrado. **Estado** escala con cuentas, relaciones o configuración, no con cada operación. **Ventana** acumula trabajo transitorio y puede saturarse si se atrasa la limpieza. **Serie** suma filas por actividad o por tiempo, incluso con purga. Clasificar una serie no autoriza su borrado.
3. En H01, **?** al final de la familia identifica cada candidata anterior sin `IGrowsWithoutBound`. **R03** debe revisar todas, incluso si la última columna asigna otra tarea. Confirmar cómo se escribe, leer con un volumen sesgado y probar en qué momento se libera. Si es ilimitada, agregar la marca, ajustar lector y pruebas antes de quitar el signo. Si hay una cota real, documentarla y reclasificar. Empezar por versiones, resultados por respuesta, archivos, destinatarios, efectos y llamadas de IA. Las ventanas técnicas y tablas sin escrituras son hipótesis que se deben descartar o confirmar.
4. La columna de índice muestra **una clave o índice EF real por familia** en orden de propiedades. No asegura que cubra todos los filtros ni que el motor lo elija. El test `StorageLocationTests.Every_table_has_a_growth_family` imprime entidad, tabla, ubicación, familia, marca, claves e índices del modelo por tabla. Contrastar con catálogo real, índices SQL, predicados parciales y planes en R04.
5. Mandan [limpiezas vigentes](../../../architecture/limpiezas-y-retencion.md), [baja y datos personales](../../../rules/datos-personales.md), [retención de ingreso](../../../decisions/0062-retencion-de-los-datos-del-ingreso.md), [Soporte](../../../features/soporte.md) y la configuración de la instalación. La tabla resume el comportamiento sin sustituir los plazos. [TableRetentionTests](../../../../tests/ArquitecturaBaseMultitenant.ArchitectureTests/TableRetentionTests.cs) distingue las declaraciones de datos personales de [la deuda anterior](../../../../tests/ArquitecturaBaseMultitenant.ArchitectureTests/TableRetention.txt). R06 debe contrastar cada `pendiente` con su código, pruebas de baja y responsables antes de reducir ese inventario. Puede haber una limpieza parcial aunque falte la declaración.

## Modelo EF

En el corte inicial de R01, el snapshot coincide con las 212 tablas de H01. Había 35 con marca, 76 candidatas para revisar y 101 de estado, acotadas o de ventana. Había 140 declaraciones de retención pendientes. Para el estado vigente ejecutar las pruebas, sin congelar estos totales.

| Familia | Ámbito | Crecimiento | Retención actual | Acceso habitual | Índice o clave | Estrategia futura | Riesgo | Pendiente |
|---|---|---|---|---|---|---|---|---|
| Cuentas | Persona | estado | Baja anonimiza cuenta y libera contactos y credenciales | Ingreso | Type,Value | Separar identidad mínima de los vínculos | Reasignar contactos en uso | R06 |
| Códigos | Persona | serie | IdentityRetentionJob por creación, sesión cerrada y ticket vencido | Validar e invalidar | CreatedAtUtc,Id | Lotes por vencimiento | Exceso de intentos | R03 |
| Ingresos | Persona | serie | Identidad conserva último éxito por cuenta y purga antiguos | Últimos accesos | UserId,OccurredAtUtc,Id | Cursor y corte por cuenta | Perder último éxito | R04 |
| Aceptaciones | Persona | serie | Prueba legal sin IP ni navegador tras la baja | Versión aceptada | UserId,LegalDocumentId | Retener comprobante mínimo | Perder consentimiento | R03 |
| Campana | Persona | serie | Marca leída hasta limpieza o baja | Estado de lectura | UserId,NotificationId | Separar marca de hecho | Reaviso | R03 |
| Copias | Personal y empresa | serie | Hasta fecha legal de la copia compartida | Buscar vencidas | RetainUntilUtc,Id | Revalidar plazo por copia | Quitar antes de plazo | R03 |
| Cuotas | Global u organización | ventana | Contadores hasta cierre de ventana y limpieza | Reservar cupo | ExpiresAtUtc | Lotes con reparto equitativo | Contar dos veces | R04 |
| Acceso | Persona y organización | estado | Proyección sincronizada con el acceso o invitación | Resolver ingreso | UserId,TenantId | Conciliar contra miembro | Acceso vencido | R09 |
| Factor | Operador | estado | Hasta desactivar el factor | Verificar | UserId,CodeHash | Rotar con revocación | Reuso | R06 |
| Sesiones | Operador | serie | Evidencia de segundo factor y operación, sin purga general verificada | Auditar sesión | UserId,StartedAtUtc | Separar prueba y desafío | Invalidar sesión viva | R03 |
| Recuperación | Persona | serie | Baja limpia pedidos de recuperación, revisar avisos asociados | Resolver cuenta | Status,CreatedAtUtc,Id | Minimizar contacto al cierre | Exposición | R03 |
| Organizaciones | Global | estado | Registro, dominios y contadores por organización | Resolver asignación | Slug | Conservar ancla y reservas | Cruzar cuentas | R09 |
| Módulos | Organización | serie | Historial de decisiones con cuenta anonimizada | Último pedido | TenantId,FeatureKey,RequestedAtUtc,Id | Separar vigencia | Reapertura errónea | R03 |
| Oferta | Global u organización | estado | Última oferta y derechos por módulo | Autorizar | TenantId,FeatureKey,Source | Conservar estado | Permiso obsoleto | R09 |
| Miembros | Organización y empresa | estado | Se conserva miembro reducido, termina período y se retiran accesos | Lista y alcance | TenantId,CompanyId,MemberId | Cortar por período | Reactivar permiso viejo | R04 |
| Invitaciones | Organización | serie | InvitationRetentionJob conserva vigentes y excepciones de datos personales | Vencimientos | TenantId,ExpiresAtUtc,Id | Paginar pendientes por fecha | Quitar miembro con datos | R03 |
| Marca | Organización | acotada | Últimas elecciones hasta MaxRevisions por marca | Revertir | TenantId,Number | Mantener tope y secuencia | Reusar versión | R04 |
| Preferencias | Organización o plataforma | estado | Configuración vigente, reemplazo en sitio | Leer ajustes | Id | Proyectar por ámbito | Cruzar ajustes | R09 |
| Público | Organización publicada | estado | Página vigente, filtrar publicación al consultar | Directorio | Name,Id | Paginar por nombre | Exponer datos privados | R04 |
| Legales | Global | serie | Versiones ligadas a aceptaciones | Resolver vigencia | Kind,EffectiveAtUtc | Separar versión activa | Perder prueba | R03 |
| Seguridad | Plataforma | serie | Solo anexar, sin purga general | Investigar | OccurredAtUtc,Id | Evaluar rango cronológico | Alterar evidencia | R05 |
| Clientes | Plataforma | acotada | Clientes y alcances del seed | Resolver aplicación | ClientId | Mantener catálogo | Confundir sesiones | R06 |
| Tokens | Persona | serie | Poda de OpenIddict y baja, conservar revocaciones necesarias | Autorizar | CreationDate | Lotes con ventana de renovación | Reutilización | R03 |
| Claves | Plataforma | serie | Anillo persistente para abrir datos previos | Descifrar | Id | Comprobar dependencias antes del retiro | Histórico ilegible | R03 |
| Trabajos | Plataforma | serie | ScheduledJobRunRepository recorta terminadas al finalizar otra | Últimas corridas | JobId,StartedAtUtc,Number | Medir atraso y fallos | Trabajos sin cierre | R04 |
| Archivos | Plataforma u organización | serie | Liberar último vínculo, borrar por cola y rescatar fallidos | Resolver uso | TenantId,FileId,Use,ResourceId | Verificar referencias y miniaturas | Archivo compartido perdido | R03 |
| Exportaciones | Persona | serie | Vencimiento suelta archivo, baja revoca copia | Descargar | ExpiresAtUtc,Id | Separar registro y contenido | Copia revocada | R03 |
| Referencia | Global | acotada | Catálogos del repositorio | Código | Code | Conservar referencias históricas | Código inválido | R09 |
| Salida | Base que confirma | serie | OutboxRetentionJob consolida terminados y excluye pendientes | Próximo intento | Status,NextAttemptAtUtc,Id | Separar envío de comprobante | Reenvío | R03 |
| Idempotencia | Actor y ámbito | serie | IdempotencyCleanupJob con ventanas común y durable distintas | Repetición | TenantId,UserId,Key | Conservar clave hasta conciliar | Efecto doble | R03 |
| Auditoría | Organización | serie | Solo anexar, sin purga general | Cambios por período | TenantId,OccurredAtUtc,Id | Medir rango y cursor | Alterar evidencia | R05 |
| Generaciones | Base que confirma | estado | Última generación por etiqueta | Leer versión | Tag | Medir nuevas etiquetas | Reutilizar generación | R09 |
| Integraciones | Organización y empresa | estado | Credencial y permisos vigentes o revocados, secreto bajo control de identidad | Autorizar API o MCP | Prefix | Revalidar al entregar | Acceso tras revocación | R09 |
| Devoluciones | Organización | serie | Purga de integraciones y baja de credencial | Por cliente | TenantId,CredentialId,CreatedAtUtc,Id | Filtro temporal | Abuso del canal | R04 |
| Soporte | Organización y plataforma | serie | HelpdeskDailyJob por cierre conciliado o inactividad máxima, proyección y cascadas | Pedido y mensajes | TenantId,RequestId,CreatedAtUtc,Id | Cerrar proyección antes de purgar | Solicitud incompleta | R04 |
| Cargas de video | Organización | ventana | HelpdeskDailyJob retira las reservas y sus partes un día después del vencimiento | Por vencimiento y organización | TenantId,ExpiresAtUtc,Id | Liberar solo los archivos sin pedido | Perder el vínculo de un video ya enviado | R04 |
| Participación | Organización | estado | Fin de período, baja o vencimiento de pedido suelta vínculos y capturas | Participantes | TenantId,UserId,PeriodId | Verificar alcance por pedido | Miembro anterior | R06 |
| Biblioteca | Plataforma | estado | Plantilla y contador mientras exista | Listar | Name,Id | Separar versión publicada | Mostrar borrador | R04 |
| Plantillas | Plataforma | serie | Versiones de biblioteca publicadas, revisar referencias antes de retirar | Abrir versión | TemplateId,Number | Preservar revisiones selladas | Importación rota | R03 |
| Reservas | Organización | ventana | Se liberan reservas. El próximo incremento retira minutos vencidos | Admitir trabajo | TenantId,MinuteUtc | Controlar vencidas por carril | Cupo fantasma | R10 |
| Definiciones | Organización | estado | Definición vigente y referencias a revisiones activas | Abrir formulario | TenantId,Name,Id | Leer puntero actual | Mezclar versiones | R04 |
| Versiones | Organización | serie | Versiones, reglas y diseños vinculados a respuestas | Reproducir edición | TenantId,DefinitionId,Number | Sellar conjunto referenciado | Recalcular con regla nueva | R03 |
| Publicaciones | Organización | serie | Actividad de publicación y trabajo técnico conservado | Verificar entrega | Status,NextCheckAtUtc,LeaseExpiresAtUtc,Id | Separar trabajo de constancia | Repetir publicación | R03 |
| Catálogos | Organización | estado | Elementos y referencias de catálogo, conservar marca de uso | Resolver opción | TenantId,CatalogId,ValueType | Separar claves históricas | Borrar opción usada | R04 |
| Huella | Organización | serie | Prueba de origen de opciones retiradas | Validar retiro | TenantId,IsOption,ReferenceId | Preservar clave bajo concurrencia | Perder referencia | R03 |
| Respuestas | Organización y empresa | serie | Conservar respuesta y valores sellados, limpiar datos personales específicos en baja | Últimas y por campo | TenantId,DefinitionId,SubmittedAtUtc,Id | Cabecera actual y revisiones inmutables | Doble conteo | R08 |
| Adjuntos | Organización y empresa | serie | Vínculo sigue respuesta salvo retiro por ubicación en baja | Abrir PDF | TenantId,FileId,RecordId | Conciliar vínculo con archivo | Huérfanos | R03 |
| Acciones | Organización | serie | Actividad y ejecución conservadas, limpiar destinatario según baja | Estado de envío | TenantId,RecordId,AtUtc,Id | Mantener recibos por efecto | Repetir aviso | R04 |
| Aprobaciones | Organización | serie | Historial ligado a la respuesta, verificar retiro de cerradas | Bandeja pendiente | TenantId,DefinitionId,RoleId,RequestedAtUtc,Id | Separar abiertas | Doble autorización | R03 |
| Documentos | Organización y empresa | serie | Vencen descartados y sin clasificar sin respuesta, se conserva lo vinculado | Recibidos | TenantId,ReceivedAtUtc,Id | Separar documento y binario | Borrar documento aceptado | R06 |
| Correcciones | Organización | serie | Corrección y resultado de autoría, verificar cascada por documento | Historial | TenantId,DefinitionId,CorrectedAtUtc,Id | Medir por documento | Retener contenido sensible | R03 |
| Personas | Organización | serie | Valores hasta fin de membresía o baja | Opciones por miembro | TenantId,MemberId | Revalidar vínculo | Otro período | R04 |
| Temas | Organización | serie | Seudónimos y resúmenes por tema, sin purga general acreditada | Últimas preguntas | TenantId,LastAtUtc,Id | Separar contador y origen | Identificación indirecta | R03 |
| Carpetas | Organización | estado | Hasta retiro de carpeta u organización | Navegar | TenantId,ParentFolderId,Name,Id | Paginar hijos | Recorrer árbol entero | R04 |
| Vínculo | Personal y organización | estado | Hasta baja o retiro del teléfono | Listar conversaciones | ConsumerTenantId,LastMessageAtUtc,Id | Conservar partes | Cruzar personas | R09 |
| Mensajes | Personal y organización | serie | Se vacía texto al vencer el chat. Baja o retiro de teléfono borra copia | Conversación personal | LinkId,CreatedAtUtc,Id | Paginar por vínculo | Copia duplicada | R09 |
| Canales | Global u organización | estado | Número, plantillas, equipo y atención vigentes | Resolver entrada | PhoneNumberId | Aplicar desconexión | Enrutar mal | R09 |
| Entrada | Global | serie | WhatsAppMessageRetentionService purga solo terminadas, preserva reintentos | Reconocer reentrega | PhoneNumberId,Wamid,EventType | Conciliar recibo antes de retirar | Procesar dos veces | R06 |
| Contactos | Persona u organización | serie | Datos de contacto separados de textos sujetos a limpieza | Identificar contacto | WaId | Minimizar al desvincular | Unir identidades | R06 |
| Uso | Número y plataforma | serie | Consumo por período, purga de IP para días anteriores | Cuota y tarifa | ChannelId,Month | Consolidar por mes | Mezclar precios | R03 |
| Chats | Organización o plataforma | serie | Vence el contenido y se purgan adjuntos, el hecho permanece | Bandeja y conversación | TenantId,ChatId,CreatedAtUtc,Id | Cabecera y mensajes por cursor | Perder contexto | R04 |
| Cambios | Organización | serie | PurgeExpiredModeChangesAsync por fecha de cambio y plazo del chat | Línea temporal | TenantId,ChatId,ChangedAtUtc,Id | Paginar por chat | Confundir autor | R03 |
| Difusiones | Organización | serie | Historial por destinatario, verificar plazos aparte del envío | Seguimiento | TenantId,BroadcastId,Status | Resumir por estado | Reenvío | R03 |
| Ofertas | Organización | serie | Flow vacía contenido al responder o vencer salvo recepción pendiente | Buscar sesión | TenantId,ExpiresAtUtc,Id | Separar recibo y contenido | Respuesta tardía | R03 |
| Propuestas | Organización | serie | Se vacía el contenido de acciones vencidas con el chat | Última propuesta | TenantId,ChatId,DecidedAtUtc,Id | Separar efecto y oferta | Aplicación duplicada | R03 |
| Modelos | Plataforma y organización | estado | Configuración y clave vigentes por ámbito | Elegir proveedor | Provider,ProviderModelId | Revalidar política | Usar clave anterior | R09 |
| Avisos | Cuenta | serie | Prueba por versión aceptada del aviso | Verificar aceptación | OwnerUserId,NoticeVersion | Conservar constancia mínima | Acceso incorrecto | R03 |
| Conversaciones | Persona, organización o plataforma | serie | Retención por inactividad excluye guardadas, baja según dueño | Hilo y actividad | TenantId,ConversationId,CreatedAtUtc,Id | Ordenar por actividad y cursor | Borrar guardada | R04 |
| Operaciones | Persona, organización o plataforma | serie | Vaciar vistas vencidas sin confundir con recibos durables | Detectar repetición | TenantId,OwnerUserId,Access,Key | Separar comprobante y vista | Repetir acción | R03 |
| Artefactos | Persona, organización o plataforma | serie | Liberar con conversación o limpieza de sueltos según tipo | Recuperar por mensaje | TenantId,ConversationId,MessageId | Conciliar antes de soltar | Persistencia residual | R03 |
| Finanzas | Cuenta y ámbito pagador | serie | Registro de gasto anonimizado en baja, sin plazo general | Conciliar operación | OperationId,Sequence | Separar saldo y detalle | Cobro doble | R03 |
| Turnos | Ámbito pagador | serie | Trabajo de turno hasta resolver, índice de vistas por vencimiento | Recuperar trabajo | Status,LeaseExpiresAtUtc,CreatedAtUtc,Id | Distinguir reserva y vista | Reejecutar proveedor | R03 |
| Alertas | Ámbito pagador | serie | Entregas conservan resultado tras purga del correo | Por umbral | AlertId,DestinationKey | Retener comprobante mínimo | Doble aviso | R03 |
| Consumo | Organización | serie | Hechos de gasto sin plazo global, baja anonimiza cuenta | Agregar por día | TenantId,DayUtc,Funding,UserId | Conciliar por llamada | Desfase de gasto | R08 |
| Agentes | Organización | estado | Configuración y conocimiento mientras estén asociados | Resolver asistente | TenantId,NormalizedName | Versionar si cambia requisito | Exponer datos | R09 |
| Lecturas | Organización | ventana | AssistantSnapshotRetentionRepository elimina resultado cifrado vencido | Recuperar resultado | TenantId,Id | Validar expiración y liberación | Pagar dos veces | R06 |
| Diario | Organización o plataforma | serie | Gemelas sin uso identificado en H01 | Ninguno acreditado | TenantId,UserId,Day | Verificar retiro antes de reutilizar | Duplicar agregado | R03 |

## Fuera del modelo

Revisar con las migraciones SQL y [H01](../10-almacenamiento-hibrido/inventario.md#fuera-del-modelo-de-ef) en cada cambio. No hay una tabla EF general de Inbox ni una tabla por canal MCP. El control de credencial, la idempotencia y el dominio de la herramienta conservan sus propios registros. Para reentregas importan los recibos del consumidor y, en WhatsApp, la entrada durable y la clave del proveedor.

| Datos | Ámbito y crecimiento | Retención y acceso actual | Índice o clave a verificar | Estrategia, riesgo y tarea |
|---|---|---|---|---|
| `dispatch.dispatch_events`, `dispatch.dispatch_effects`, `dispatch.file_members` y vista `dispatch.file_history` | Origen, organización y efecto, serie | Despacho, deduplicación y rescate sin purga programada | Evento por origen, efecto y revisión | R06 con [B13](../../trabajos-de-fondo/10-tareas-de-plataforma/retencion-del-transporte.md). Preservar claves y miembros de lotes abiertos, sin reenvío tras restauración |
| `dispatch.unclaimed_events`, `dispatch.turn_reservations`, `dispatch.routes` y `dispatch.dispatch_owner` | Origen y carril, pendientes y estado | Hasta toma, liberación o cambio de dueño según contrato | Reserva por contrato, organización y carril | R10 medir atasco por origen sin sondeo de pendientes. R12 ensayar caída y relevo |
| Hangfire y colas fallidas RabbitMQ | Instalación, serie | Historial técnico con vencimiento propio, sin purga automática de rechazos por la aplicación | Revisar índices del proveedor por estado y vencimiento | R10 medir retraso. R12 conciliar antes de reentregar |
| Wolverine residual y `__EFMigrationsHistory` | Instalación y base, legado o una fila por migración | Sin uso nuevo de Wolverine. Conservar versión aplicada | Verificar catálogo heredado e identificador de migración | R09 excluir legado de destinos nuevos sin retirar evidencia necesaria para revertir |

Los binarios y sus miniaturas se miden aparte de `StoredFiles`. Verificar también diario de archivos sin confirmar, referencias de todos los módulos, versiones, claves de cifrado y bajas posteriores a un backup. Los scripts no miden tamaños de producción ni enumeran índices agregados manualmente. [R04, R06 y R10](plan.md) requieren muestras del entorno aislado.
