# Dónde vive cada dato · H01

_Fecha de origen · 2026-12-24_

**Estado:** insumo · se retira cuando H05 declare en el código la ubicación de cada tabla y H02 a H09 hayan aplicado los cortes. K1 ya aplicó los suyos.

Inventario del [plan de E10-H](plan.md) según la [ADR 0081](../../../decisions/0081-almacenamiento-hibrido.md): en qué base va a vivir cada tabla, qué operaciones tocan las dos y cómo se recuperan si se cortan a la mitad. Hoy todo sigue en una sola base y nada de esto cambia lo que hace el sistema.

El relevamiento original sobre `main` `9f1df12e5` encontró 192 tablas en el modelo y en una base migrada de cero. Para ver las tablas actuales y sus índices por familia ejecutá `StorageLocationTests.Every_table_has_a_growth_family`.

## Cómo leerlo

| Ubicación | Qué quiere decir |
|---|---|
| `central` | Una sola para toda la instalación |
| `operativa` | Vive en la base asignada a la organización y se muda con ella |
| `quien confirma` | La tabla existe en las dos. Cada fila queda en la base que guarda el cambio que la origina |
| `referencia` | Manda la central y cada operativa tiene su copia de solo lectura |

- **El esquema no decide.** Hay tablas de `tenant` que quedan centrales y tablas de `platform` que se mudan con la organización.
- **Un espacio personal no se muda.** Su destino fijo es la base que aloja la central, así que esa base también lleva las tablas operativas.
- **En `quien confirma` decide el guardado, no el alcance del pedido.** Si alguien de la empresa contrata un módulo, la suscripción es central: su clave de idempotencia, su comprobante y su auditoría van a la central aunque el pedido tenga organización.
- **Las gemelas no cruzan.** `platform.PlatformX` y `tenant.X` son la misma pieza para Plataforma y para una organización. El código elige una.
- **Obligación** es un mensaje durable que nace en el guardado de una base (`IMessageQueue`) y deja recibo en la que lo aplica.

**Una tabla nueva** se suma acá con su motivo. **Un cruce nuevo** entre las dos bases se rediseña o se suma a [StorageCrossings.txt](../../../../tests/ArquitecturaBaseMultitenant.ArchitectureTests/StorageCrossings.txt) con su corte. Sin eso falla `StorageLocationTests`. La lista solo baja.

## Tablas

La cuarta columna usa las clases de [Datos personales](#datos-personales). La última asigna una [familia de crecimiento](../10-historicos/crecimiento.md#modelo-ef). El signo **?** señala una candidata sin marca de la deuda previa de R03. Una tabla nueva se clasifica sin signo, con `IGrowsWithoutBound` si crece con la actividad. Antes de retirar H01, trasladá esta asociación y su control a la fuente que la reemplace.

### Identidad e ingreso

| Tabla | Ubicación | Motivo | Datos personales | Familia |
|---|---|---|---|---|
| `identity.AspNetUsers`, `identity.LoginMethods` | central | La cuenta y sus contactos de ingreso, únicos para todas sus organizaciones | `propio` · nombre, correo, teléfono, idioma y zona | Cuentas |
| `identity.AspNetUserClaims`, `identity.AspNetUserLogins`, `identity.AspNetUserTokens` | central | Credenciales de cuenta compartidas por todos sus accesos | `técnico` · credenciales e identificador de Google | Cuentas |
| `identity.LoginCodes`, `identity.ClosedBrowserSessions`, `identity.AccountDeletionCancelTickets` | central | Códigos, cierres y cancelaciones antes de elegir organización | `técnico` · huellas y destino del código | Códigos? |
| `identity.LoginAudits` | central | Historial de accesos de la cuenta | `propio` · método y fecha de ingreso | Ingresos |
| `identity.LegalAcceptances` | central | Prueba de aceptación de la cuenta | `propio` · versión aceptada, IP y navegador | Aceptaciones? |
| `identity.NotificationReads` | central | Lecturas de los avisos de la cuenta | `propio` · identificador de aviso y fecha de lectura | Campana? |
| `identity.ConsumerDataRetentions` | central | Plazo legal de la copia que una persona compartió: se marca junto con el reemplazo de esa copia | `técnico` · solo claves | Copias? |
| `identity.MessageQuotaBuckets` | central | Tope de códigos y correos por destino: vale entre organizaciones | `técnico` · seudónimo | Cuotas |
| `identity.UserTenantAccesses`, `identity.LoginInvitations`, `identity.MemberAccessRoles` | central | Índices de ingreso: los triggers de miembros, roles e invitaciones los actualizan en el mismo guardado | `empresa` · membresías y contacto del invitado | Acceso |
| `identity.PlatformAuthenticators`, `identity.PlatformRecoveryCodes` | central | Segundo factor del operador | `técnico` · secreto protegido y huellas | Factor |
| `identity.PlatformFactorChallenges`, `identity.PlatformFactorOperations`, `identity.PlatformSessions` | central | Desafíos, operaciones y evidencia de sesión del operador | `técnico` · secreto protegido y huellas | Sesiones? |
| `platform.AccountRecoveryRequests`, `platform.AccountRecoveryNotices` | central | Pedido público de recuperar una cuenta | `propio` · contacto anterior y nuevo | Recuperación? |

### Organización, accesos y sitio público

| Tabla | Ubicación | Motivo | Datos personales | Familia |
|---|---|---|---|---|
| `platform.Tenants` | central | Registro de organizaciones y espacios personales. Cada operativa necesita solo su **ancla** | `empresa` · quién la registró | Organizaciones |
| `platform.TenantCounters`, `platform.PendingTenantOwners` | central | Resúmenes que mantienen los triggers de miembros, empresas e invitaciones | `empresa` · contacto del Dueño invitado | Organizaciones |
| `platform.ModuleRequests` | central | Pedidos de cada organización y decisión de Plataforma sobre su derecho de uso | — | Módulos? |
| `platform.ReservedTenantSlugs`, `platform.TenantDomains` | central | Dirección pública y dominio, únicos en todo el sistema | — | Organizaciones |
| `platform.ModuleOffers` | central | Oferta global de Plataforma por módulo, con motivo y autoría | — | Oferta |
| `platform.TenantFeatures` | central | Derecho a usar cada módulo: lo decide Plataforma | — | Oferta |
| `tenant.Members` | central | El miembro mantiene los índices de ingreso y emite el [período de membresía](../../../rules/multitenancy.md#período-de-membresía). La operativa copia `PeriodId` sin clave foránea | `empresa` · vínculo con la cuenta y período vigente | Miembros |
| `tenant.Companies`, `tenant.CompanyMemberships`, `tenant.Roles`, `tenant.RoleAssignments` | central | Los accesos: actualizan los índices de ingreso en el mismo guardado (ADR 0081) | `empresa` · vínculo con la cuenta y permisos | Miembros |
| `tenant.Invitations` | central | Crea el miembro, el índice de ingreso y el envío en un solo guardado | `empresa` · correo o teléfono del invitado | Invitaciones? |
| `tenant.OrganizationBrands`, `tenant.OrganizationBrandRevisions` | central | La sesión lee la marca y la organización confirma la revisión junto con el cambio | `empresa` · autor de cada versión | Marca |
| `tenant.TenantSettings` | central | Idioma, moneda y zona: los usan el ingreso y el sitio público | `propio` en Personal · preferencias | Preferencias |
| `public_site.PublicPages` | central | El sitio público y el directorio se leen sin sesión y entre organizaciones (ADR 0081). Guarda también el logo | — | Público |

### Plataforma

| Tabla | Ubicación | Motivo | Datos personales | Familia |
|---|---|---|---|---|
| `platform.PlatformSettings` | central | Configuración general de la instalación | — | Preferencias |
| `platform.LegalDocuments`, `platform.LegalDocumentContents` | central | Textos legales vigentes y anteriores de la instalación | — | Legales? |
| `platform.JiraConnections` | central | Una conexión técnica de Plataforma independiente de Soporte, con clave protegida | `técnico` · cuenta técnica y operador del cambio | Preferencias |
| `platform.OpenRouterConnections` | central | Conexión única de Plataforma con clave protegida que se sustituye al rotar | `técnico` · operador del cambio | Preferencias |
| `platform.PlatformPermissionAssignments` | central | Permisos de los operadores | `operador` | Preferencias |
| `platform.SecurityEvents` | central | Auditoría de seguridad de Plataforma y de las cuentas. No se edita | `registro` · cuenta e IP enmascarada | Seguridad |
| `platform.OpenIddictApplications`, `platform.OpenIddictScopes` | central | Clientes y alcances de la instalación | `técnico` · identificación de la aplicación | Clientes |
| `platform.OpenIddictAuthorizations`, `platform.OpenIddictTokens` | central | Sesiones de ingreso anteriores a la elección de organización | `técnico` · sesiones de la cuenta | Tokens? |
| `platform.DataProtectionKeys` | central | Anillo de claves con el que todas las copias abren cookies, chats y secretos | `técnico` · claves | Claves? |
| `platform.ScheduledJobRuns` | central | El historial global solo guarda horarios y resultados de todas las copias del servicio | — | Trabajos |
| `platform.ScheduledJobPolicies` | central | Un horario vale para todas las copias del servicio. Una fila por trabajo que cambió un operador | — | Preferencias |
| `platform.WorkCaseFollowUps` | central | Seguimiento de Plataforma sobre un caso, con referencias técnicas. Se purga a los 90 días | `técnico` · evento de quien lo tomó | Trabajos |
| `platform.RateLimitCounters` | central | Cuotas por cuenta, IP o ruta: valen entre organizaciones | `técnico` · seudónimo | Cuotas |
| `platform.PlatformStoredFiles` | central | Archivos de los chats, del trabajo de Plataforma y de la exportación personal | `autoría` · archivos que mandó la persona. La copia de exportación se libera al vencer o al pedir la baja | Archivos? |
| `platform.DataExports` | central | Pedido de exportación de la cuenta, independiente del acceso. El JSON se guarda como archivo privado | `técnico` · cuenta, estado, fechas y referencia al archivo | Exportaciones? |

### Datos de referencia

| Tabla | Ubicación | Motivo | Datos personales | Familia |
|---|---|---|---|---|
| `platform.Currencies`, `platform.Countries`, `platform.Cultures`, `platform.TimeZones`, `platform.TaxIdTypes`, `platform.CurrencyTranslations`, `platform.CountryTranslations`, `platform.CultureTranslations`, `platform.TimeZoneTranslations`, `platform.TaxIdTypeTranslations`, `platform.TimeZoneCountries` | referencia | Se cargan del repositorio: la misma carga se repite en cada base. 41 claves foráneas de tablas que viven con la organización apuntan a monedas y zonas | — | Referencia |
| `platform.BankEntities` | referencia | Nómina de bancos del repositorio, que se consulta al numerar una respuesta | — | Referencia |

### Mensajería, auditoría y archivos

| Tabla | Ubicación | Motivo | Datos personales | Familia |
|---|---|---|---|---|
| `platform.OutboxMessages` | quien confirma | El envío nace en el guardado que lo origina: una invitación, en la central. Un mensaje de chat o un correo de formulario, en la operativa | `técnico` · destinatario y contenido cifrados | Salida? |
| `platform.IdempotencyKeys` | quien confirma | Acompaña a lo que confirma el pedido. La base sale de la ruta | `técnico` · cuenta y respuesta guardada | Idempotencia? |
| `tenant.DurableIdempotencyBindings`, `platform.PlatformDurableIdempotencyBindings` | quien confirma | Comprobante del efecto: se confirma con él, también cuando actúa un operador dentro de la organización | `técnico` · cuenta | Idempotencia? |
| `tenant.AuditEntries` | quien confirma | Se escribe en el mismo guardado que el cambio: accesos, en la central. Formularios y chats, en la operativa | `registro` · quién hizo cada cambio | Auditoría |
| `platform.CacheTagVersions` | quien confirma | Generaciones de caché. Hoy solo cambian datos centrales, pero cada base necesita su propia identidad | — | Generaciones |
| `tenant.StoredFiles`, `tenant.StoredFileLinks` | operativa | Los archivos los suben los módulos y se borran con su uso | `autoría` · lo que subió o mandó cada persona | Archivos? |
| `tenant.WindowQuotaCounters` | operativa | Topes por organización de formularios y del bot, reservados en su mismo guardado | `técnico` · seudónimo | Cuotas |

### Integraciones

| Tabla | Ubicación | Motivo | Datos personales | Familia |
|---|---|---|---|---|
| `tenant.IntegrationCredentials`, `tenant.IntegrationCredentialRoles`, `identity.IntegrationCredentialSecrets` | central | Una credencial técnica es un acceso: revocarla cambia el acceso y su clave juntos, y la clave se busca antes de saber la organización | `técnico` · huella de la clave y quién la creó | Integraciones |
| `tenant.IntegrationFeedback` | central | Comentario de una credencial: se guarda con ella bloqueada y se borra con ella | `empresa` · texto libre del cliente técnico | Devoluciones |

### Soporte

| Tabla | Ubicación | Motivo | Datos personales | Familia |
|---|---|---|---|---|
| `platform.HelpdeskChatDrafts` | central | Paso cifrado del chat y marca única de entrada, vence a las 24 horas | `autoría` · cuenta y contenido privado, purga al cumplir la baja | Soporte |
| `platform.HelpdeskTickets` | central | Bandeja por revisión, sin detalle, capturas ni autor | `autoría` · título del pedido | Soporte |
| `platform.HelpdeskIncidents` | central | Huella, diagnóstico, contador, vínculo de SOP, reserva e identificador de salida por resolución. El tope se calcula por ámbito y día de alta | `técnico` · tipo, categoría y código del servidor, sin mensaje, actor ni traza | Soporte |
| `platform.HelpdeskSettings` | central | Límites y presupuestos de Soporte compartidos por la instalación | — | Preferencias |
| `platform.PlatformClassificationOperations`, `platform.PlatformClassificationPeriods` | central | Reserva, gasto y cupo por operación, día y mes UTC de Plataforma. El origen identifica al pedido para no volver a cargarlo. No se guarda su contenido | `operador` · cuenta de Plataforma y referencia del pedido | Finanzas |
| `platform.PlatformClassificationOffers` | central | Condiciones autorizadas y comprobante original por intento para conciliar, sin texto ni opciones | `operador` · cuenta de Plataforma y referencia del pedido | Finanzas |
| `tenant.HelpdeskRequests` | operativa | El pedido y su estado se mudan con la organización. La central no guarda el detalle | `autoría` · título, descripción y contexto que comunicó la persona | Soporte |
| `tenant.HelpdeskIncidentSummaries` | operativa | Proyección de Sistema para la lectura total. Se reconstruye por id desde el incidente y se retira antes de purgarlo | `técnico` · referencia, fecha y estado, sin diagnóstico | Soporte |
| `tenant.HelpdeskMessages` | operativa | Conversación y envíos pendientes del pedido en la misma transacción | `autoría` · texto de quien responde y referencia a su período | Soporte |
| `tenant.HelpdeskFacts` | operativa | Novedades y retiros por episodio del pedido de cada organización | `técnico` · identificadores y fechas sin texto de la respuesta | Soporte |
| `tenant.HelpdeskNoticePreferences` | operativa | La elección de avisos se aplica solo al período vigente en esa organización. Se retira al terminar el período | `técnico` · cuenta, período y tres preferencias de envío | Participación |
| `tenant.HelpdeskNoticeDeliveries` | operativa | Cada hecho avisado se vincula a una participación del pedido para impedir duplicados. Se elimina con el hecho o la participación | `técnico` · referencias al hecho, al mensaje y a la participación | Soporte |
| `tenant.HelpdeskVideoGrants`, `tenant.HelpdeskVideoBlocks` | operativa | La reserva y sus partes vencen en la organización de origen. Solo el archivo saneado puede pasar al pedido | `técnico` · período de acceso y referencias privadas temporales | Cargas de video |
| `tenant.HelpdeskParticipants`, `tenant.HelpdeskRequestFiles` | operativa | Vinculan al pedido el período de la membresía y las capturas de la misma organización | `técnico` · referencias a las personas y a sus archivos | Participación |

### Formularios

| Tabla | Ubicación | Motivo | Datos personales | Familia |
|---|---|---|---|---|
| `platform.FormTemplates`, `platform.FormTemplateCategories`, `platform.FormTemplateUsages`, `platform.FormPlatformSettings` | central | Biblioteca de plantillas, su contador entre organizaciones y los topes que fija Plataforma | `operador` · autoría | Biblioteca |
| `platform.FormTemplateVersions` | central | Versiones de la biblioteca de Plataforma | `operador` · autoría | Plantillas? |
| `tenant.FormWorkLeases` | central | El tope de importaciones y exportaciones a la vez vale para toda la instalación. Ya usa su propia conexión, fuera del guardado que protege | `técnico` · cuenta, vence sola | Reservas |
| `tenant.FormDefinitions`, `tenant.FormDefinitionStates` | operativa | El formulario y las referencias a revisiones activas son de la organización | `empresa` · autoría | Definiciones |
| `tenant.FormVersions`, `tenant.FormRuleSets`, `tenant.FormSuggestionSets`, `tenant.FormSuggestionTargets`, `tenant.FormPdfDesigns` | operativa | Versiones y reglas que definen sus respuestas | `empresa` · autoría | Versiones? |
| `tenant.FormPublications`, `platform.FormPublicationWorks` | operativa | La versión, la publicación y su trabajo pendiente se guardan juntos | `empresa` · autoría | Publicaciones? |
| `platform.FormMetaCallCounters` | operativa | Tope de consultas a Meta por organización y minuto, no entre organizaciones | — | Reservas |
| `tenant.FormCatalogs`, `tenant.FormCatalogItems`, `tenant.FormCatalogReferences`, `tenant.FormCatalogFieldReferences`, `tenant.FormCatalogUses` | operativa | Las listas de la organización y los resúmenes que mantienen sus triggers | `empresa` · lo que cargue la organización | Catálogos |
| `tenant.FormCatalogHistoryKeys` | operativa | Evidencia histórica del catálogo que protege la retirada de opciones (320) | `empresa` · lo que cargue la organización | Huella? |
| `tenant.FormRecords`, `tenant.FormRecordValues`, `tenant.FormRecordRowValues` | operativa | Las respuestas y sus valores, lo que más crece | `autoría` · todo lo que respondió la persona | Respuestas |
| `tenant.FormRecordCatalogFields` | operativa | Qué campos del catálogo usa cada formulario | `autoría` · referencias de los campos | Catálogos |
| `tenant.FormRecordFiles`, `tenant.FormRecordDocuments` | operativa | Archivos y PDF de las respuestas de la organización | `autoría` · todo lo que respondió la persona | Adjuntos? |
| `tenant.FormActionExecutions`, `tenant.FormActionRecipients`, `tenant.FormActionDeliveryEvents` | operativa | Las reglas de cada respuesta generan las acciones y sus entregas | `empresa` · destinatarios, con dirección cifrada, y motivos | Acciones |
| `tenant.FormApprovalTasks` | operativa | Cada tarea nace con la respuesta que hay que aprobar | `empresa` · destinatarios, con dirección cifrada, y motivos | Aprobaciones? |
| `tenant.FormDocuments` | operativa | Documento recibido y respuesta vinculada | `autoría` · quién lo mandó y lo que leyó la IA | Documentos |
| `tenant.FormDocumentCorrections`, `tenant.FormAuthoringOutcomes` | operativa | Correcciones y resultados de creación a partir de los documentos | `autoría` · quién lo mandó y lo que leyó la IA | Correcciones? |
| `tenant.FormPersonDataDefinitions` | operativa | Datos que la organización define para filtrar opciones | `empresa` · datos de cada miembro | Definiciones |
| `tenant.FormPersonDataValues` | operativa | Valores de cada miembro que la oferta cruza con los catálogos | `empresa` · datos de cada miembro | Personas |
| `tenant.FormMissingTopics`, `tenant.FormMissingTopicReporters` | operativa | Temas pedidos en los chats de la organización | `técnico` · seudónimo de quien preguntó | Temas? |
| `tenant.FormDashboardSettings`, `tenant.FormOrganizationSettings` | operativa | Tableros y límites propios | `técnico` · preferencias | Preferencias |
| `tenant.FormFolders`, `tenant.FormFolderForms`, `tenant.FormFolderCatalogs` | operativa | Carpetas en dos niveles y sus vínculos con formularios y catálogos de la organización (E26) | `empresa` · autoría | Carpetas |

### WhatsApp

| Tabla | Ubicación | Motivo | Datos personales | Familia |
|---|---|---|---|---|
| `engagement.WhatsAppConversationLinks` | central | El vínculo es de la persona y junta varias organizaciones. Se elimina al quitar el teléfono o darse de baja | `propio` · conversaciones copiadas a «Mensajes», cifradas | Vínculo |
| `engagement.WhatsAppLinkedMessages` | central | La copia pertenece a la persona. Quitar el teléfono o darse de baja la borra en el momento | `propio` · conversaciones copiadas a «Mensajes», cifradas | Mensajes |
| `identity.WhatsAppChannels` | central | El número dice de qué organización es lo que llega: hace falta antes de elegir la base, y es único en todo el sistema | `técnico` · token y PIN cifrados | Canales |
| `identity.WhatsAppMessages` | central | Recepción durable de Meta: se acepta aunque la base de la organización no responda, y traduce el wamid al envío | `autoría` · texto cifrado, sin retirar entradas aún pendientes | Entrada |
| `identity.WhatsAppContacts` | central | Une un teléfono con su cuenta para el ingreso. El mismo teléfono puede escribirle a varias organizaciones | `propio` · teléfono y fecha del último mensaje | Contactos |
| `identity.WhatsAppChannelUsages`, `identity.WhatsAppCodeQuotas`, `identity.WhatsAppCodeQuotaIps` | central | Consumo mensual de cada número y cupo diario de códigos de ingreso: acompañan al número, que es central | `técnico` · huella de la IP | Uso? |
| `identity.WhatsAppTemplateStates`, `identity.WhatsAppTemplateRefreshes`, `tenant.WhatsAppTemplates` | central | La plantilla vale junto con su estado, que Meta informa por cuenta. La lista filtra y ordena por ese estado, y seis operaciones los guardan juntos | — | Canales |
| `platform.WhatsAppPlatformSettings` | central | Topes de la instalación | — | Preferencias |
| `platform.WhatsAppRates` | central | Tarifas históricas que fija Plataforma | — | Uso? |
| `platform.PlatformWhatsAppBots`, `platform.PlatformWhatsAppTeamNotices`, `platform.PlatformWhatsAppTeams`, `platform.PlatformWhatsAppTemplates` | central | Configuración del canal de Plataforma | `autoría` · equipos de atención y plantillas | Canales |
| `platform.PlatformWhatsAppChatFiles` | central | Adjuntos de los chats de Plataforma | `autoría` · chats con Plataforma, cifrados | Chats? |
| `platform.PlatformWhatsAppChatMessages`, `platform.PlatformWhatsAppChats` | central | La bandeja y los chats de Plataforma son gemelos de los de cada organización | `autoría` · chats con Plataforma, cifrados | Chats |
| `tenant.WhatsAppChats`, `tenant.WhatsAppChatMessages` | operativa | Bandeja y mensajes de la organización | `autoría` · teléfono, nombre, textos, audios, ubicaciones y contactos compartidos | Chats |
| `tenant.WhatsAppChatFiles` | operativa | Adjuntos de la bandeja | `autoría` · archivos y audios | Chats? |
| `tenant.WhatsAppChatModeChanges` | operativa | Historial de cambios de atención | `autoría` · quién cambió el modo | Cambios? |
| `tenant.WhatsAppCustomers` | operativa | Contactos de la organización | `autoría` · teléfono y nombre | Contactos |
| `tenant.WhatsAppMemberAssistantAccesses` | central | El permiso privado se retira con la membresía y pasa al vínculo personal cuando se crea. Ambos están en la central | `técnico` · referencia del teléfono, últimos cuatro dígitos, fecha y versión del aviso | Canales |
| `tenant.WhatsAppTeams`, `tenant.WhatsAppTeamNotices`, `tenant.WhatsAppInboxAttention`, `tenant.WhatsAppBots`, `tenant.WhatsAppOrganizationSettings` | operativa | Quién atiende, cómo contesta el bot y los plazos que elige la organización: se leen con cada mensaje | `empresa` · integrantes de cada equipo | Canales |
| `tenant.WhatsAppBroadcasts`, `tenant.WhatsAppBroadcastRecipients` | operativa | Difusiones: la tanda, sus destinatarios y sus envíos se guardan juntos | `empresa` · a qué teléfonos se mandó | Difusiones? |
| `tenant.WhatsAppFlowBindings` | operativa | Vínculo del formulario publicado en Meta con su organización | `autoría` · referencia del proveedor | Canales |
| `tenant.WhatsAppFlowSessions` | operativa | Cada oferta enviada se cierra con su respuesta | `autoría` · ubicación y datos precargados, cifrados | Ofertas? |
| `tenant.WhatsAppAssistantActions` | operativa | Decisiones del Asistente en chats de la organización | `técnico` · seudónimo de quien preguntó | Propuestas? |
| `tenant.WhatsAppUnansweredTopics`, `tenant.WhatsAppUnansweredTopicReporters` | operativa | Temas sin respuesta de esos chats | `técnico` · seudónimo de quien preguntó | Temas? |

### Asistente

| Tabla | Ubicación | Motivo | Datos personales | Familia |
|---|---|---|---|---|
| `platform.AssistantPlatformSettings`, `platform.AssistantModelPrices`, `platform.AssistantOrganizationPolicies`, `platform.AssistantPlatformProviderIssues`, `platform.AiKeyRingControls` | central | Clave, modelos, tarifas, topes y permisos que fija Plataforma para todos | `técnico` · clave cifrada | Modelos |
| `platform.AssistantNoticeAcceptances` | central | Aceptar el aviso vale para la cuenta en todos sus accesos | `propio` · versión y fecha | Avisos? |
| `platform.PlatformAssistantConversations`, `platform.PlatformAssistantConversationActivities`, `platform.PlatformAssistantMessages`, `platform.PlatformAssistantTurns` | central | Conversaciones de los operadores, gemelas de las de la organización | `operador` · texto, adjuntos y personas citadas | Conversaciones |
| `platform.PlatformAssistantProposals`, `platform.PlatformAssistantReports` | central | Cambios preparados y reportes del chat de un operador, gemelos de los de la organización | `operador` · personas citadas | Conversaciones |
| `platform.PlatformAssistantDurableOperations` | central | Recibos de las operaciones de los operadores | `operador` · texto, adjuntos y personas citadas | Operaciones? |
| `platform.PlatformAssistantAttachments`, `platform.PlatformAssistantFileCleanups` | central | Adjuntos y limpiezas de conversaciones de operadores | `operador` · texto, adjuntos y personas citadas | Artefactos? |
| `platform.PlatformAssistantUsageDaily` | central | Contador de Plataforma sin uso según el relevamiento de H01 | `operador` · consumo diario de la cuenta | Diario? |
| `platform.AssistantFinancialOperations`, `platform.AssistantFinancialCalls`, `platform.AssistantBudgetMonths`, `platform.AssistantPlatformKeyDailyQuotas` | quien confirma | Reserva, gasto y cupo se guardan con el turno que los origina para impedir pagos dobles. Personal y operadores quedan en la central | `registro` · cuenta, anonimizada en la baja | Finanzas? |
| `platform.AssistantTurnWorks`, `platform.AssistantSnapshotRetentionIndices` | quien confirma | Trabajo y vencimiento de vistas acompañan al turno que los genera | `registro` · cuenta, anonimizada en la baja | Turnos? |
| `platform.AssistantBudgetAlerts`, `platform.AssistantBudgetDeliveries` | quien confirma | El aviso del tope nace con el gasto que lo cruza y se cierra con su correo | `técnico` · cuenta y huella del correo | Alertas? |
| `tenant.AssistantConversations`, `tenant.AssistantConversationActivities`, `tenant.AssistantMessages`, `tenant.AssistantTurns` | operativa | Conversaciones de Inicio y turnos, también de cada espacio personal | `propio` en Personal, `empresa` en la organización · texto, adjuntos y personas citadas | Conversaciones |
| `tenant.AssistantDurableOperations` | operativa | Recibos de las operaciones de cada conversación | `propio` en Personal, `empresa` en la organización · texto, adjuntos y personas citadas | Operaciones? |
| `tenant.AssistantAttachments`, `tenant.AssistantFileCleanups` | operativa | Adjuntos y limpiezas de las conversaciones de Inicio | `propio` en Personal, `empresa` en la organización · texto, adjuntos y personas citadas | Artefactos? |
| `tenant.AssistantUsageFacts` | operativa | Hechos de consumo de la organización o del espacio personal | `propio` en Personal, `empresa` en la organización · texto, adjuntos y personas citadas | Consumo |
| `tenant.AssistantAudios`, `tenant.AssistantProposals`, `tenant.AssistantReports` | operativa | Grabaciones, propuestas y reportes del chat de un miembro | `empresa` · transcripción y personas citadas | Artefactos? |
| `tenant.AssistantOrganizationSettings`, `tenant.AssistantOrganizationProviderIssues` | operativa | Quién paga, modelo, topes y clave propia | `técnico` · clave cifrada y consultas por persona | Modelos |
| `tenant.AssistantOwnKeyDailyQuotas` | operativa | El cupo diario se gasta junto con el turno de la organización | `técnico` · consultas por persona | Finanzas? |
| `tenant.AssistantAgents`, `tenant.AssistantKnowledge` | operativa | Los asistentes que atienden los chats y la información del negocio | — | Agentes |
| `tenant.AssistantDocumentWorkResults` | operativa | Resultado cifrado que evita pagar dos veces la misma lectura: se guarda con su cobro | `autoría` · lo leído de un documento, 24 horas | Lecturas |
| `tenant.AssistantUsageDaily` | operativa | Contador que hoy nadie escribe ni lee. Conviene retirarlo antes que mudarlo, igual que su gemela | — | Diario? |

### Fuera del modelo de EF

| Qué | Dónde va | Qué hacer |
|---|---|---|
| `dispatch.*`, siete tablas y una vista | En ambas. El evento nace con el negocio y `unclaimed_events` conserva su clave hasta la primera toma en esa misma base | Cada base es un origen con su linaje (H07) |
| `hangfire.*`, 12 tablas | Central | Un solo calendario que recorre los destinos |
| `messaging.wolverine_*`, 29 tablas | En ninguna base nueva | Quedaron sin uso con el retiro de Wolverine. Las funciones de `messaging` que reparten el trabajo sí van en las dos |
| `__EFMigrationsHistory` | Una por base | H03 separa el historial por responsabilidad |

## Lo que se guarda junto

Estas escrituras quedan enteras en una sola base. Partirlas rompe la garantía que dan hoy.

- **Acceso** (central): miembro, roles, empresas, invitación, su envío y los índices de ingreso.
- **Credencial técnica** (central): acceso, roles y clave.
- **Turno del Asistente:** turno, mensajes, recibo, trabajo, encargo, cupo y reserva del gasto. Al cerrar, el costo, la respuesta y el resultado cifrado.
- **Respuesta de un formulario:** número, valores, adjuntos, acciones de las reglas, comprobante y envíos.
- **Publicación de un formulario:** versión, publicación, trabajo pendiente y su mensaje.
- **Chat y difusión:** mensaje, envío y quién atiende. Tanda, destinatarios y envíos.

## Operaciones mixtas

**Regla común para cuentas y permisos.** Un bloqueo vale solo dentro de su base. Bloquear la cuenta o al miembro en la central deja de proteger lo que se escribe en la operativa. En su lugar:

1. Quien escribe toma el bloqueo local de esa persona y recién después lee la central, sin caché.
2. Cuando la central cambia una cuenta o un permiso, lo confirma y deja la obligación. Quien la aplica toma el mismo bloqueo local, vuelve a leer la central y corrige.

O la escritura terminó antes y la corrección la encuentra, o ya ve el cambio y se rechaza. No hace falta guardar marcas ni revisiones. Depende de que cada sentencia lea lo último confirmado, que es lo que da el nivel `READ COMMITTED` que fija `UnitOfWork`. Ya funciona así cuando alguien revisa un tema de conversación (`ConversationTopicService`).

**Falta** señala lo que todavía no existe en el código y hay que crear.

| Operación | Qué es y dónde está | Quién manda y qué se guarda junto hoy | Cómo se parte | Si se corta a la mitad | Esfuerzo |
|---|---|---|---|---|---|
| **fin-de-membresia** | Quitar a una persona, o revocar o purgar su última invitación. `OrganizationUserService`: `RemoveAsync`, `RevokeInvitationAsync`, `RevokeCompanyInvitationAsync`. `InvitationRetentionService.PurgeExpiredAsync` | La central. En la misma transacción se quita el acceso, se borran los valores que la organización cargó de la persona (`FormPersonDataValues`) y sus conversaciones del Asistente en la organización, y se sueltan sus chats de WhatsApp. El Asistente conserva el consumo y el cupo | La central confirma la salida y deja la obligación con organización, miembro, cuenta, período que terminó y quién lo hizo. La operativa limpia los datos, frena el turno, libera los archivos y suelta los chats | Al reintentar hay que distinguir el período que terminó del nuevo ingreso. Hoy las conversaciones se borran por cuenta y organización en la misma transacción. **Falta** distinguir las conversaciones por período antes de separar las bases para que una limpieza demorada no borre las nuevas. La auditoría necesita saber quién quitó al miembro. La purga de invitaciones consulta si quedan datos cargados con el bloqueo de la persona tomado y debe seguir haciéndolo con el bloqueo local antes de confirmar la salida | medio |
| **cambio-de-acceso** | Cambiar roles o empresas, suspender a un miembro o editar un rol. `OrganizationUserService`: `UpdateAsync`, `ChangeStatusAsync`. `RoleService.UpdateAsync` | La central. El permiso nuevo y soltar los chats que esa persona ya no puede atender salen en un solo guardado | La central confirma y deja la obligación por persona. La operativa aplica la regla común y suelta lo que ya no corresponde | Aplica el permiso vigente, no el que viajó. La suspensión desde Plataforma hoy suelta los chats después de guardar y, si falla, nada lo reintenta: pasa a usar esta obligación | medio |
| **atender-chat** | Tomar, contestar, transferir o asignar un chat. `WhatsAppConversationService`, `WhatsAppAttentionService`, `WhatsAppChatUploadService`, `WhatsAppFormSendService`, `WhatsAppSuggestionService`, `WhatsAppTeamService.SaveAsync` | La central manda sobre el permiso y la operativa sobre quién tiene el chat. El bloqueo por persona (`LockAssigneesAsync`) ordena hoy las dos cosas | Regla común: el bloqueo queda en la operativa y el permiso se lee en la central después de tomarlo | Si el permiso cambió en el medio, lo corrige `cambio-de-acceso`. Un envío ya encolado sale igual, como hoy | medio |
| **guarda-de-cuenta** | Guardar algo atribuido a una cuenta que puede estar dándose de baja: turnos y adjuntos del Asistente, pedidos web de Soporte y reserva, partes y cierre de su video, respuestas, PDF y envíos con ubicación, ubicaciones y contactos de WhatsApp. `UserStatusReader.LockDeletionStatesAsync` | La central. El bloqueo compartido de la cuenta hace esperar a la baja, y por eso su limpieza encuentra todo lo que se llegó a escribir | Regla común dentro de ese método: bloqueo local compartido por cada cuenta dueña o citada. La limpieza de la baja lo toma en exclusiva | Es un solo guardado: si se corta, no quedó nada | medio |
| **aprobar** | Decidir una aprobación. `FormApprovalService.DecideAsync` | La operativa guarda la decisión y la central dice quién puede decidir. El bloqueo de la cuenta y del miembro hace esperar a quien le saca el rol | Cuenta, membresía y rol se leen en la central después de bloquear la respuesta, sin sostener bloqueos en las dos bases | La versión de la tarea impide decidir dos veces. Una decisión simultánea con la quita del rol vale como tomada un instante antes. Hay que cambiar la prueba `A_decision_waits_for_a_membership_change_in_flight…`, que hoy exige esperar | chico |
| **pedir-baja** | Pedir la baja de una cuenta. `AccountDeletionScheduler`, desde Mi cuenta o desde Plataforma | La central. El mismo guardado fija la fecha, cierra las sesiones, frena los turnos del Asistente y cancela los envíos pendientes de esa cuenta en todas las organizaciones | La central confirma lo suyo y deja una obligación por base para frenar los turnos y cancelar los envíos | Repetirla no cambia nada. Un envío que ya estaba saliendo sale igual, como si se hubiera pedido un instante después | chico |
| **baja-de-cuenta** | Ejecutar la baja de una cuenta. `AccountDeletionProcessingService`: `ProcessTenantAsync`, `CompleteAsync` | La central: el plazo, la reserva y el cierre. Por cada organización se van juntos la membresía y lo que guardan Formularios, WhatsApp, el Asistente y Soporte. En Soporte se quitan la participación y la autoría de pedidos y mensajes. El cierre global omite ese paso | Un paso por organización, con los ids de miembro en el pedido. La operativa limpia y deja su recibo. La central cierra la cuenta solo con todos los recibos. El cupo de la clave de Plataforma y los envíos pendientes pasan del cierre global al paso de cada organización | Vence la reserva de 15 minutos, que cada paso renueva, y se repite sin efecto. Una base caída o en traslado deja la baja pendiente, nunca completa. La baja entra solo a las organizaciones con algo de la persona. Lo que dejó sin ser miembro se pregunta con las funciones de `descubrimiento` en cada base, así que una caída frena las bajas hasta que responda. **Falta** el recibo por organización | medio |
| **activar-modulo** | Prender un módulo desde Plataforma. `PlatformFeatureService.UpdateAsync` | La central: el derecho y su evento de seguridad. El mismo guardado deja mensajes. Formularios comprueba la habilitación y despierta acciones y publicaciones en el consumidor, desde la primera página | La central confirma y deja la obligación con organización, módulo, ciclo e instante. La operativa arma su primer lote | Repetirla solo despierta lo que no tenía turno, y los rescates cubren una señal perdida. Al aplicarla relee el derecho. **Falta** el ciclo, el mismo que pide KAN-825 | chico |
| **entrada-whatsapp** | Pasar al chat lo que llegó por el webhook, incluidos los botones que crean un formulario o eligen un documento. `WhatsAppInboundService.ProcessAsync` | La central manda sobre qué llegó, en qué orden y para qué número. La operativa, sobre su efecto. Cerrar la entrada junto con el efecto evita contestar dos veces o perder un mensaje | `identity.WhatsAppMessages` es el encargo durable. En el menú de Plataforma, el paso cifrado de Soporte y la respuesta pendiente se confirman en la central con la entrada. Al enviar el pedido, la operativa deduplica por el borrador confirmado antes del acuse central. La central resuelve número, empresa, teléfono, cuenta y membresía. En Internos, la central crea el vínculo y traslada el permiso del teléfono en el mismo guardado, sin copiar mensajes. La operativa confirma el efecto con la referencia del chat y después se cierra la entrada. El recibo de un mensaje es (organización, wamid). Los avisos de entregado, leído y fallido pasan por la misma cola con el mismo wamid y no llevan recibo: el estado solo avanza | Vence la reserva de 120 segundos y otra copia retoma. Al retomar se comprueban la organización, la cuenta, el período, el método verificado y el permiso vigente. El recibo identifica el primer mensaje y su chat. Se conserva la fecha original y nunca se repite el alta ni se repone un permiso cortado desde Personal o Empresa. Si el mensaje ya estaba en el chat, su wamid único lo reconoce y solo se cierra. Con la organización en pausa espera sin gastar intentos (K1) | grande |
| **acuse-de-envio** | Anotar que Meta aceptó o rechazó un envío. `OutboxDispatchService.CompleteAsync` | La base del envío. Se anotan juntos el envío, la fila que traduce el wamid de Meta y la salud del número | La operativa confirma el envío y deja la obligación «aceptado» o «rechazado». La central la aplica y reproduce los estados que llegaron antes | El único de `identity.WhatsAppMessages` (número, wamid, tipo) admite repetirla. **Falta** llevar la huella del token rechazado, para no frenar un número recién reconectado | medio |
| **copia-personal** | Copiar a «Mensajes» de la persona lo que se dice en un chat vinculado. `WhatsAppConversationMessageWriter` y todo lo que escribe en el chat | La central: la copia es de la persona. Mensaje y copia salen juntos con el vínculo bloqueado, y la lista, el vencimiento y la clave foránea miran las dos partes | El vínculo guarda el teléfono del chat y el plazo de la organización, que le llega con su propia obligación cada vez que cambia (`WhatsAppSettingsService.UpdateAsync`). El chat guarda un espejo de «vinculado». Cada mensaje de un chat vinculado deja una obligación con su mismo id | La copia con el id del mensaje no se duplica. La central descarta lo posterior a desvincular o quitar el teléfono. Cuando el espejo llega al chat, la operativa manda lo dicho desde la fecha del vínculo. **Falta** usar ese id en todos los mensajes: hoy solo lo hacen los avisos de Formularios | grande |
| **quitar-telefono** | Quitar el teléfono en Mi cuenta. `LoginMethodManagementService.ChangeAsync` | La central. Un guardado quita el teléfono y borra sus vínculos y copias. Para saber cuáles son, entra a cada organización y lee el teléfono del chat | Con el teléfono guardado en el vínculo, todo el guardado es central. A cada organización viaja bajar el espejo y su auditoría | La persona queda sin las copias en el primer guardado. **Falta** completar esa columna en los vínculos que ya existen | chico |
| **respuesta-de-flow** | Guardar una sola vez la respuesta de un formulario mandado por WhatsApp. `WhatsAppFlowReplyService`: `ClaimAsync`, `CompleteAsync`, `FailAsync` | La operativa: ahí están la sesión, la oferta y la respuesta. Ya son tres pasos, cada uno con su guardado | Se reserva en la central. Reclamar, capturar y anotar quedan en la operativa. Al final se cierra la entrada en la central | Los recibos existen: wamid único, `ResponseMessageId` y `SourceKey` por organización. La decisión 323 suma organización, número, entrada y operación a la señal | medio |
| **respuesta-en-cola** | Limpiar ofertas, retirar Flows y vencer chats sin perder una respuesta que ya llegó. `WhatsAppFlowSessionQueryFilters`, `WhatsAppFlowDeprecationService`, `WhatsAppMessageRetentionService` | La operativa decide sobre sus sesiones y la central sabe si hay una respuesta esperando. Una sola consulta mira las dos, con el bloqueo del teléfono que también toma el webhook | En dos vueltas: la operativa marca candidatas y, pasado un margen, pregunta a la central y limpia las que siguen vencidas y sin respuesta | Ante la duda espera otra vuelta. Si la central no contesta, no limpia. El retiro que espera una respuesta lo despierta quien la cierra (`WhatsAppFlowReplyCompletionWriter.ReleaseAsync`), en la operativa y en el mismo guardado que cierra la sesión. **Falta** la marca de candidata | medio |
| **respuesta-perdida** | Volver a mandar un formulario cuya respuesta perdió Meta. `WhatsAppFlowReplyLossService.ConsumeAsync` | La central dice si el aviso es de una respuesta y la operativa qué sesión se reemplaza. Se apoya en que no exista el acuse de ese wamid, que se escribe en la misma base | La central manda el encargo. La operativa comprueba que el wamid no sea de un envío suyo, reemplaza la sesión y encola el reenvío | Una sesión reemplazada o respondida se saltea. **Falta** un índice para buscar un envío por `ProviderMessageId` | chico |
| **intervencion-de-soporte** | Elegir el vínculo con Jira o reanudar un pedido. `HelpdeskInterventionService.ApplyAsync` | La operativa confirma el cambio del pedido y el turno de sincronización junto con el evento de seguridad de Plataforma | Tras el bloqueo local se revalidan en la central los permisos y el segundo factor. La operativa guarda con la decisión y el turno la obligación de registrar el evento con su id, operador, motivo y evidencia | La central registra el evento una vez por id y devuelve el recibo. Si se pierde, se reintenta solo el registro, sin volver a intervenir ni encolar otro turno. **Falta** el recibo en la central | medio |
| **frenar-difusion** | Pausar una difusión porque Meta rechazó el token del número. `WhatsAppBroadcastDispatchService.DispatchNextAsync` | La central manda sobre el número y la operativa sobre la difusión | Primero se marca el número en la central, comparando el token rechazado. Después se pausa la difusión | La vuelta siguiente lee el número marcado y pausa con el mismo motivo, sin mandar nada | chico |
| **purga-de-envios** | Pasar al chat el estado final de un envío y borrar la copia técnica. `OutboxRetentionService`, `WhatsAppMessageRetentionService.ConsolidateOrganizationMessagesAsync`, `platform.purge_outbox_messages` | La operativa guarda el estado que se ve y la central es dueña de lo que dijo Meta. Purgar antes deja un chat en «Pendiente» para siempre | La central manda el último estado, la operativa lo aplica y avisa, y recién ahí la central purga. Cada base purga su propio buzón. Mirar invitaciones y operadores antes de borrar solo hace falta en la central | Un estado nunca retrocede. Lo de una base que no responde queda para la vuelta siguiente | medio |
| **autoria-por-chat** | Proponer y crear un formulario por WhatsApp en nombre de la persona vinculada. `WhatsAppAssistantDeliveryService.BeginAsync`, `WhatsAppConversationAuthoringService.RunAsync` | La central manda sobre quién es y qué puede hacer. La operativa, sobre lo que se crea. El vínculo queda bloqueado hasta guardar | Regla común: vínculo, cuenta y permiso se leen en la central después del bloqueo local. La propuesta guarda el vínculo con el que se hizo | Cada paso vuelve a leerlos, como hoy. El turno ya aplicado se reconoce por organización, chat, turno y posición | chico |
| **usar-plantilla** | Usar una plantilla de la biblioteca de Plataforma. `FormTemplateUseService.UseAsync`, `FormDocumentAuthoringService.CreateAsync` | La operativa manda sobre la copia. La central, sobre la versión publicada y el contador de organizaciones que la usan | Se lee la versión, que no cambia nunca, y la copia entera se guarda en la operativa con la obligación «plantilla usada». La central suma una sola vez | La copia se reconoce por su comprobante. **Falta** en la central el recibo por plantilla y organización, cargado con los formularios que ya existen | chico |
| **gasto-total** | Gasto del Asistente de todas las organizaciones, que ve Plataforma. `AssistantUsageReader.ListPlatformAsync` | El libro de cada organización. Es una sola consulta, que dejaría de ver las otras bases | Al cerrar una consulta, la operativa deja la obligación con los totales absolutos del mes y su revisión. La central guarda el resumen | Gana la revisión mayor y el resumen se recalcula desde el libro. Ningún tope lee ese total. **Faltan** la tabla y la revisión por mes | medio |
| **lugares-del-asistente** | Tope de consultas a la vez con la clave de Plataforma. `AssistantTurnRepository`: `CountPlacesAsync`, `LockNextPlatformKeyQueuedAsync` | La central: el tope vale para toda la instalación. Se cuenta bajo un bloqueo global, y quien termina despierta al que más espera, sea de la organización que sea | Una tabla central de lugares con vencimiento. El turno pide su lugar en la central y después se toma en su base. Al cerrar, la obligación libera el lugar y despierta al siguiente | El lugar vence solo. Sin este corte, el tope se multiplica por la cantidad de bases. **Falta** la tabla: es un diseño nuevo, sin medir | grande |
| **aviso-de-gasto** | Avisar el 80 % y el tope del mes. `AssistantBudgetNotifier`, `AssistantBudgetAlertService.RetryAsync` | El gasto y el aviso son del libro. Los Dueños con correo salen de la central | El cierre guarda la alerta. Un paso aparte lee los Dueños en la central y guarda entregas y correos en la operativa | La alerta sin correos la despierta `assistant.recheck-budget-alerts`, una señal que deja en la central el cambio que le da destinatario, y al arrancar una copia. Los únicos por mes y por destinatario impiden repetir | chico |
| **clave-propia** | Guardar la configuración del Asistente con clave propia. `AssistantSettingsService.UpdateOrganizationAsync` | La central manda sobre si se permite y quién es Dueño. La operativa, sobre los valores | Se comprueba en la central antes y se guarda en la operativa, sin el bloqueo de Dueños | Un solo guardado. Cada consulta vuelve a comprobar la política y el Dueño, y se niega si faltan | chico |

## Dependencias por cortar

Lo que cruza sin ser una operación, de menor a mayor esfuerzo. Las operaciones de arriba llevan el suyo en la última columna.

| Corte | Qué cruza | Cómo se corta | Esfuerzo | Tarea |
|---|---|---|---|---|
| **nombres** | El nombre de una persona, su rol o su empresa en listas de la operativa: `FormApprovalReader`, `FormDocumentReader`, `WhatsAppContactReader`, `WhatsAppConversationReader` | Paginar en la operativa y pedir a la central los nombres de esa página. Para ordenar por remitente o empresa, mandar antes los pares de id y nombre | chico | H05 |
| **numero** | El número de WhatsApp del chat, el bot o la difusión: dos claves foráneas y seis lectores | Sacar las claves y leer aparte, por id, los números de la organización | chico | H05 |
| **empresa-y-miembro** | Las claves foráneas de `FormDocuments` a la empresa y de `FormPersonDataValues` al miembro | Sacarlas. Una empresa no se borra y un miembro pasa a quitado. La cascada la reemplaza `fin-de-membresia` | chico | H03 |
| **archivos-sueltos** | El borrado de archivos sin confirmar del Asistente busca su fila en todas las organizaciones (`tenant.list_referenced_assistant_files`) | Buscar en todas las bases y no borrar nada si una no responde | chico | H07 |
| **propuesta-y-recibo** | El Asistente busca en `IdempotencyKeys` si una acción propuesta ya se guardó (`AssistantProposalBuilder.ReadAttemptsAsync`), sin decir la ruta. La propuesta es operativa, e invitar o crear un rol se confirman en la central | Buscar con la ruta de la acción (`SaveRoute`), que dice en qué base quedó el recibo. Si no, una acción ya hecha figura «Sin confirmar» | chico | H04 |
| **ancla** | 53 claves foráneas a `platform.Tenants` | Una fila local por organización asignada (id, versión, habilitada), también en la base inicial. Las claves pasan a apuntar a ella, y esa misma fila es la barrera de H06 | medio | H02, H03, H06 |
| **paneles** | `messaging.read_stuck_work` y `tenant.read_stuck_files` miran los archivos de Plataforma y de cada organización. `messaging.read_stuck_work` y `tenant.read_stuck_broadcasts` verifican si la organización y WhatsApp están activos. `AssistantBudgetBacklogReader` y `AssistantBudgetCaseReader` filtran los avisos del mes según la organización y el módulo. `messaging.read_scope_work` y `messaging.read_released_files` miran los pedidos y los archivos de una sola organización. Volver a pedir un borrado confirma juntos el evento, en la central, y el reclamo del archivo, en la operativa | Medir cada lado donde viven sus archivos y pedidos. Pasar desde la central las organizaciones habilitadas para difusiones y para avisos del Asistente. Combinar cantidades y fechas sin duplicar pedidos. Al recuperar, guardar primero el evento y después reclamar en la operativa, con la misma clave. Si falta una base, avisar que no se pudo medir | medio | H07 |
| **descubrimiento** | 14 funciones de la base y `FormPublicationRepository` buscan en todas las organizaciones quién tiene algo vencido, y miran módulo, número y topes. Otras once hacen lo mismo solo con tablas de la operativa, tres de ellas para saber dónde hay algo de una cuenta que se da de baja | Las 25 corren en cada base operativa. Las catorce primeras reciben los topes como parámetro y devuelven candidatas, que el servicio filtra después en la central | medio | H07 |
| **lecturas-previas** | Topes, módulo, permiso, zona, idioma, tarifa y plantilla que se leen dentro del guardado de la operativa | Leerlos antes de abrirlo, en una foto de la central. Cada lugar es chico, pero son muchos | medio | H05 |
| **bloqueos-por-base** | Los bloqueos consultivos (`pg_advisory_xact_lock`) valen dentro de una base. Los de cuenta, miembro, quien atiende, teléfono, Dueños y datos de persona hoy ordenan las dos partes | La regla común o el recibo de cada operación. Los demás quedan en la base de su dato | medio | H06 |
| **mensaje-sin-organizacion** | `assistant.execute-turn` y `forms.execute-publication` viajan sin organización: quien los recibe no sabe qué base abrir. `messaging.drain-outbox` vacía un buzón que va a existir en cada base | En los dos primeros, llenar el campo, que ya existe: primero leer las dos formas y un despliegue después escribir la nueva. La señal del buzón se manda y se atiende en la base donde se encoló el envío | medio | H04, H07 |
| **lado-de-la-fila** | En las 14 tablas que viven en las dos, la organización por sí sola no indica de qué lado está cada fila. En `OutboxMessages` conviven una invitación y un aviso de formulario de la misma organización. Al responder un aviso de Soporte, `WhatsAppMessageRepository` vincula la cita aceptada en la central con el envío de la operativa. Para el menú de Plataforma, `WhatsAppServiceRequestReader` exige la reserva de una respuesta central sin organización. Esa comprobación queda con el chat en la central | En `AuditEntries` lo dice la entidad. En las claves y los comprobantes, la ruta. En el libro del Asistente, todo lo de una organización es operativo. Antes de la segunda base hay que guardar el origen de cada envío. Con la referencia de la cita, verificar el canal y el envío en la base de origen antes de resolver el enlace | medio | H02, H08 |
| **aislamiento** | 14 tablas de `platform` van a compartir base entre organizaciones sin RLS. Cuatro no tienen una columna que diga de qué organización es la fila: `PlatformDurableIdempotencyBindings`, `CacheTagVersions`, `AssistantBudgetDeliveries` y `AssistantFinancialCalls` | Sumar organización y RLS antes de la segunda base. Mientras tanto, el traslado las encuentra por la fila de la que dependen | medio | H03, H08 |
| **auditoria** | `OrganizationAuditReader` pagina juntos los cambios y los eventos de seguridad | Pedir una página a cada base y unirlas por fecha e id | medio | H05 |
| **orden-y-filtro** | `FormPersonDataReader` filtra por datos centrales y ordena por los de la operativa. `FormCatalogReader` usa roles y empresas. `HelpdeskRequestReader`, `HelpdeskNoticeSettingsRepository` y `HelpdeskNoticeDeliveryRepository` verifican el período activo. `HelpdeskNoticeAudienceReader` comprueba además la organización y el método telefónico | La central resuelve los ids vigentes y la operativa ordena y pagina. En Soporte, comprobar cada par cuenta y período en la central. `HelpdeskNoticeSender` debe ubicar el envío en la base que lo confirmó y revalidar la autorización y el destino antes de entregar o devolver el enlace. Si no se puede comprobar, no entregar. Medir con organizaciones grandes | medio | H05 |
| **evidencia-de-catalogos** | El historial que permite borrar un catálogo queda atado a la base donde nació (`tenant.catalog_capture_revision`) | Trasladar las claves sin su firma: quedan con «historial incompleto». Si no, una organización que va y vuelve recupera una acreditación que ya no vale | medio | H08 |
| **estado-de-difusion** | `WhatsAppBroadcastReader` cuenta y filtra los destinatarios con `identity.WhatsAppMessages` | Anotar también «Enviado» y su hora en el destinatario, y completar lo viejo antes de separar | grande | H05 |
| **reportes** | `CapabilityReadOnlyScope` corre las herramientas y los reportes en una sola transacción de lectura, sea cual sea el dato | Cada fuente declara de qué lado lee. Un reporte que combine los dos hace dos consultas y une por id | grande | H05, H09 |
| **aparente** | Cruces que marca la lectura estática y no existen: la misma clase atiende a Plataforma y a la organización y escribe un solo lado, o lo que se une nace en la central, como el envío de una invitación. El pedido de copia personal y su archivo de Plataforma se quedan juntos en la central. Si se separan las bases, cada organización aporta su parte por el acceso autorizado antes de preparar la copia y el panel consulta el estado central sin copiar el contenido | Nada. Una línea nueva con este motivo pide mirar el código antes | — | — |

## Datos personales

Clasificados para la [atención manual](../../../operations/runbook.md) y para [Exportar mis datos](../../despliegue/10-despliegue/exportar-mis-datos.md) (KAN-65). Quién borra cada tabla ya lo dicen `PersonalDataPurgeTests`, `FormsPersonalDataPurgeTests` y `TableRetention.txt`.

| Clase | Qué es | Ante un pedido de la persona |
|---|---|---|
| `propio` | Su cuenta, su espacio personal y su copia de lo compartido | Se entrega |
| `autoría` | Lo que escribió o mandó, guardado por una organización o por Plataforma | Se entrega solo lo que prueba su autoría original. No alcanza con ser el dueño actual del teléfono |
| `empresa` | De una organización o de otra persona | No se entrega. Lo responde la organización |
| `operador` | Trabajo de los operadores de Plataforma | No se entrega |
| `registro` | Auditoría y gasto | No se entrega y se conserva después de la baja |
| `técnico` | Huellas, seudónimos, claves y envíos cifrados | Nunca sale |

El archivo de KAN-65 entrega los campos del [contrato de la versión 1](../../despliegue/10-despliegue/exportar-mis-datos.md#el-archivo) desde la central y el espacio Personal. Las marcas de lectura, los pedidos de recuperación, las huellas del ingreso, el índice de contactos del canal, el aviso general del Asistente y los registros técnicos de los turnos quedan fuera. Cada tabla `propio` nueva requiere declarar la fuente o el motivo de exclusión en `StorageLocationTests`.

La persona puede pedir a cada organización lo que le respondió en sus formularios o chats. La exportación personal incluye la copia vinculada de «Mensajes» y omite las tarjetas con respuestas de formularios. La atención manual de datos de `autoría` puede requerir consultar a la organización correspondiente.

**Lo que la baja de cuenta no limpia hoy:** el id de la cuenta en `FormRecords.SourceKey` de las respuestas web, la cuenta y la huella de su correo en `AssistantBudgetDeliveries`, y el nombre de una persona citada en `AssistantMessages` de otra, que solo se oculta al leer.

## Secretos y claves

| Secreto | Dónde vive |
|---|---|
| Anillo que abre todo lo cifrado | Central, `platform.DataProtectionKeys` |
| Token y PIN de cada número de WhatsApp | Central, `identity.WhatsAppChannels` |
| Clave de la cuenta técnica de Jira | Central, protegida en `platform.JiraConnections`. La rotación reemplaza la anterior |
| Clave de IA de Plataforma | Central, `platform.AssistantPlatformSettings` |
| Clave de IA de cada organización | Operativa, `tenant.AssistantOrganizationSettings` |
| Claves técnicas de Integraciones y segundo factor | Central, solo huellas o cifradas |
| Conexión a cada operativa | Central, solo la referencia y su versión (H02). El secreto, afuera de la base |

Una operativa mudada o restaurada no se puede leer sin el anillo de la central. Cuando el anillo no corresponde, el texto cifrado se lee como vacío y sin error (`ScopedProtectedText`): el traslado tiene que comprobar que descifra.

## Lo que todavía no tiene tabla

Ubicaciones que declararon las [ampliaciones del traspaso 22](../../traspasos/22/spec.md#datos-) y las que otros planes le piden a este inventario.

| Trabajo | Dónde va | Qué se guarda junto |
|---|---|---|
| 317 · carga conversacional, resumen y recibo | Operativa | Con el chat y la respuesta. Una carga activa por organización, número y conversación. Los adjuntos, en `StoredFiles` |
| 321 · formulario por plantilla fuera de la ventana | Operativa | Con el buzón de salida y su clave de efecto. Número, plantilla y estado se leen de la central |
| 320 · historial de catálogos | Operativa | Ya existe: `FormCatalogHistoryKeys` y `FormCatalogUses`. Ver `evidencia-de-catalogos` |
| KAN-476 · conexiones MCP salientes | Operativa | Conexión, herramientas aprobadas y secreto cifrado. La empresa, por id y sin clave foránea: si se retira, la conexión se suspende |
| 322 · bases externas (KAN-477, KAN-784) | Operativa | Igual que KAN-476. La copia local de un catálogo queda restringida por empresa |
| 318 · conexiones de IA por proveedor | La de la organización, operativa. La de Plataforma, central | Con la configuración que ya existe de cada lado |
| 319 · tareas de Plataforma | Política e historial, central. Recibo del efecto, en su destino | Un destino caído no frena a los demás. Los simuladores cuentan en cada base, con el permiso de la tarea, y devuelven solo totales por destino |
| 323 · entradas retenidas (KAN-825) | La entrada, central. La decisión y su resultado, operativa | Se identifica por organización, número, entrada y operación |
| Módulos y suscripciones | Oferta, precios, pedidos, cobros y límites, central. Exportación y avance de la purga, operativa | Lo que confirma la central lleva ahí su idempotencia, su comprobante y su auditoría |
| Concesiones de IA (P1) | Central | Son accesos: se revocan donde vive el permiso |
| Notificaciones | Clases C, P y G, central. T, operativa. D, `quien confirma` | El período de la membresía lo emite la central, el mismo de `fin-de-membresia` |
| E26 · carpetas de formularios | Operativa | Con sus formularios: `tenant.FormFolders`, `tenant.FormFolderForms` y `tenant.FormFolderCatalogs` |

## Qué deja a cada tarea

- **K1 · aplicado** en el [contrato](plan.md#contrato--k1-con-h01): la pausa de todo el acceso de empresa, la entrada de WhatsApp que espera sin gastar intentos y la sesión de antes que tiene que recargar. Lo que le deja a cada tarea está ahí.
- **H02.** El destino de un espacio personal es fijo. Dar de alta una organización asigna su base y deja la obligación de crear su ancla. Hasta que exista, sus módulos no operan.
- **H03.**
  - Una operativa nueva lleva las tablas operativas del inventario, las 14 que viven en las dos, las 12 de referencia y el ancla. Su identidad de caché (`p:database`) se genera en cada una y nunca se copia de otra.
  - Veintidós funciones de la base nombran tablas de los dos lados y fallarían en una que tenga solo las suyas: las 14 de `descubrimiento`, las 3 de `paneles`, `engagement.whatsapp_link_cutoffs`, `platform.purge_outbox_messages`, `dispatch.route_files`, `messaging.route_files` y `tenant.list_referenced_assistant_files`.
- **H04.** La base de un guardado `quien confirma` sale de la operación, no de `ITenantContext`. Lo mismo al buscar una clave de idempotencia: la base sale de la ruta. Las lecturas de la central con un guardado abierto usan su propio grupo de conexiones, como la caché ([ADR 0076](../../../decisions/0076-mensajeria-y-trabajos-programados.md)): en el mismo grupo, unos diez guardados a la vez se trabarían esperando la segunda conexión.
- **H05.** Empezar por una respuesta de formulario cargada en la web: guarda número, valores, adjuntos, acciones, comprobante y envío, y de la central solo necesita leer.
- **H06.** La barrera local es el ancla, bloqueada en modo compartido hasta confirmar.
- **H07.** Crear los recibos y las claves que dicen **Falta**. Una base caída no frena los trabajos de las demás.
- **H08.**
  - Copiar por el manifiesto de este inventario. En las tablas que viven en las dos, solo las filas del lado operativo (`lado-de-la-fila`). Las tablas operativas tienen 32 triggers con lógica propia que no deben volver a dispararse al copiar. Hay que saltearlos solo en la sesión del traslado: desactivarlos en la tabla le quita a las organizaciones vecinas la evidencia de sus catálogos.
  - No cobrar ni mandar dos veces: el libro de gasto, los trabajos en curso y el buzón se copian con el origen ya cerrado.
- **H09.** La matriz de prueba son las operaciones mixtas de arriba, antes y después de mudar.

## Decisiones de producto

Cada una hace falta antes de la tarea que la usa. K1 no decidió ninguna.

1. **¿Qué ve una persona en «Mensajes» mientras una empresa está en mantenimiento?** (H05)
   - **Recomendada:** sigue viendo todo lo anterior y lo nuevo aparece unos segundos después de dicho. Su copia queda en la base central, también la de una empresa con base propia.
   - Otra: cada mensaje aparece en el momento, pero las conversaciones con esa empresa desaparecen durante el mantenimiento. Darse de baja o quitar el teléfono pasa a depender de que cada base responda.
2. **Al terminar el mantenimiento, ¿el bot contesta lo que los clientes escribieron mientras tanto?** (H07)
   - **Recomendada:** sí, en orden y si sigue abierta la ventana de 24 horas. Ejemplo: escriben 10:05, el mantenimiento termina 11:00 y el bot contesta 11:01. Con K1 pasa esto mientras no se elija la otra: lo que esperó sigue por el camino de siempre.
   - Otra: los mensajes entran al chat sin respuesta y esperan a una persona.
3. **¿Se pueden borrar los catálogos que una organización ya tenía cuando se muda?** (H08)
   - **Recomendada:** no. Se dan de baja, como hoy en producción, y se explica que el historial quedó incompleto. Los que cree después se van a poder borrar cuando se habilite.
   - Otra: un operador los vuelve a acreditar durante el traslado.
4. **¿El gasto del Asistente de todas las organizaciones puede verse con un atraso corto?** (H05)
   - **Recomendada:** sí, de segundos o minutos, y la pantalla dice hasta cuándo está al día. Ningún tope usa ese total.
   - Otra: se consulta cada base al abrir la pantalla. Tarda más y queda incompleto si una no responde.

## Límites de la evidencia

- Sale de leer el código y el catálogo de una base migrada. Todavía no corrió nada con dos bases: lo que pasa ante cada corte se dedujo.
- `StorageLocationTests` compara modelo, consultas, funciones, triggers y transacciones. No ve los bloqueos consultivos, las lecturas sueltas dentro de una transacción ni lo que se une en memoria. Tampoco sabe de qué lado es una fila de las tablas que viven en las dos: `pedir-baja` se le escapa por eso. Todo eso está en las tablas de arriba y lo cuida la revisión.
- Falta medir cuántas obligaciones suma `copia-personal`, cuánto demora `lugares-del-asistente` al empezar un turno y el tamaño de las listas de `orden-y-filtro`.

[Plan de E10-H](plan.md) · [Índice del área](../README.md)
