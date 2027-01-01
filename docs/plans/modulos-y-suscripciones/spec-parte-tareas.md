# Módulos y suscripciones · tareas de las entregas 1 y 3 a 5

**Estado:** en curso · Parte de la [spec](spec.md). La entrega 1 está integrada. Para la 2 y sus premisas usá el [plan](plan.md#entrega-2--prueba-precios-y-topes). Las demás conservan sus condiciones de arranque.

## Entrega 1 · Ver y pedir

El contrato y los datos están en la [spec](spec.md#contrato-), y los casos VP-01 a VP-14, en [su parte](spec-parte-casos.md).

### Comportamiento de la entrega 1

**En la organización, Administración → Módulos.** La página es del núcleo: anda con todos los módulos apagados.

- **Qué lista:** lo que Plataforma ofrece, y lo que la organización tiene, tuvo o pidió. Lo que nunca se ofreció ni se prendió no aparece.
- **De cada uno:** nombre, para qué sirve, si está prendido, hasta qué día, por qué vía (Plataforma, cortesía o pedido aprobado) y qué pasa mientras está apagado. «Hasta el 31/01» incluye todo ese día en la zona de la organización.
- **Con dos vías vigentes** vale la que termina más tarde. Si una no vence, no hay fecha de fin.
- **Cuando se termina** dice qué día, y si lo apagó Plataforma. Los datos siguen guardados con sus plazos de siempre.
- **Pedir:** una confirmación, sin texto libre y sin cargo. Un solo pedido pendiente por módulo, que se cancela mientras espera. Volver a pedir después de cancelar reabre el mismo.
- **Pedir para seguir (P2):** el cuadro dice hasta cuándo lo tiene hoy. Aprobar nunca acorta.
- **Seguir el pedido:** enviado, aprobado, rechazado con el motivo que escribió Plataforma, o cancelado. El último queda a la vista en el detalle. Si dejaron de ofrecerlo mientras esperaba, lo dice.
- **Quién:** «Ver módulos» consulta, y se le dice quién puede pedir. «Administrar módulos» lo incluye, y además pide y cancela. Poder pedir un módulo no da permiso para usarlo.
- **Para lo demás,** el correo de soporte que Plataforma ya carga en su configuración.

**En Plataforma, Gestión → Módulos.**

- **Catálogo:** todos los módulos instalados. De cada uno, si se ofrece, cuántas organizaciones lo usan y cuántos pedidos esperan. Al instalar no se ofrece ninguno. **En esta entrega, ofrecer es dejar que lo pidan:** separarlo tiene sentido cuando haya otra forma de tenerlo.
- **Dejar de ofrecer** pide motivo y segundo factor, y avisa cuántas lo usan y cuántos pedidos esperan. Cierra los pedidos nuevos, también para seguir. Lo prendido sigue hasta su fecha. Un pedido que esperaba no se puede aprobar hasta volver a ofrecerlo, pero sí rechazar o cancelar.
- **Pedidos:** los pendientes primero, con búsqueda por organización y filtros por estado y módulo. Cada uno muestra la dirección de la organización, porque dos pueden llamarse igual, qué tiene hoy y la respuesta anterior.
  - Aprobar pide un motivo interno y acepta un último día. Sin fecha, no vence.
  - Rechazar pide un solo texto, el que lee la organización, como en el tablero aprobado.
  - Si alguien tocó ese módulo en la ficha con el pedido abierto, la decisión no se guarda y hay que mirarlo de nuevo.
  - Con la organización suspendida no se aprueba. Al cerrarla, sus pedidos pendientes se cancelan.
- **La ficha de una organización, pestaña Módulos:** cada módulo con sus vías y sus fechas. Prender, cambiar la fecha y apagar siguen acá. Con la organización suspendida o cerrada solo se puede apagar.
- **Quién deshace.** Apagar y cambiar la fecha son de «Administrar organizaciones», como hoy. Quien solo administra módulos aprueba y rechaza.
- **Los pendientes llegan solos:** a la campana y a «Para resolver» de quien puede resolverlos.

**El correo.** Al resolver, le llega a cada persona activa con «Administrar módulos», en su idioma: a su principal verificado si no lo administra otra organización, y si no, a otro verificado. Quien no tiene ninguno lo ve en la página, y el cuadro no le promete un correo. Dice el resultado, la fecha que rige o el motivo público. Con la organización suspendida no sale. Por WhatsApp espera la plantilla de Meta.

**En los canales.** «¿Qué módulos tenemos y hasta cuándo?» y «¿en qué quedó mi pedido?» se contestan igual en el Asistente, en WhatsApp del empleado y por MCP. «Quiero Formularios» arma el pedido y se confirma con un botón. Todo está en [canales](spec-parte-canales.md).

### Antes de separar back y front

| Tarea | Qué hace y en qué archivos | Copia de | Prueba | Espera |
|---|---|---|---|---|
| K0 · Lo que entró antes | Confirma en `main` los dos métodos de `IModuleActivationObserver`, los reintentos largos del trabajo 11, la última migración y que no haya una versión desplegada. Si algo difiere, lo anota en «Cambios al contrato» | — | Las cuatro filas de «Qué verificar al arrancar» | Trabajo 11 |
| K1 · R · Contrato y permisos | `Permissions.cs` (en `OrganizationScoped`, sin darlos desde una empresa) y `PlatformPermissions.cs`, con sus `Includes`, sus textos es y en, los errores, los contratos HTTP, los modelos y las rutas. **Ninguna responde 501:** salen contestando de verdad, vacías o con su 404, hasta que su tarea las completa. Dos migraciones de permisos. OpenAPI. Las tres direcciones, en `ReturnUrls.cs` y `frontend-routes.json`. En el front, los tipos y los códigos de permiso con sus textos | `OrganizationDomainsController.cs`, `PlatformRecoveriesController.cs`, `20261212141500_SystemRoleFormRulesPermissions.cs` y `20261209200112_PlatformOperatorIntegrationPermissions.cs` | Las listas cerradas que frenan una ruta o un permiso nuevo: `ExplicitRouteInventoryTests`, `ConstantQueryRouteInventoryTests` (P05, vacía), `GrowingCollectionContractTests`, `RouteIsolationMatrixTests`, `PermissionInclusionsTests` y `PlatformOperatorAssistantUpgradeTests`. Además `AccessDeclarationTests`, `IdempotentActionsTests` y `FrontendReturnUrlTests`. En el front, `usePermissions.test.ts` y `permissionCatalog.test.tsx`. La migración le suma los permisos al Dueño una vez | K0 |

Los dos repositorios comparten el contrato y los cuatro permisos. `docs/contracts/examples/modules.json` recoge los ejemplos de las once operaciones y sus errores. El front los valida en `modules-contract.test.ts`. La migración `ModuleOffersAndRequests` incorpora las tablas y las dos columnas de vigencia. `TenantFeaturesBySourceMigrationTests` verifica el retroceso y bloquea la pérdida de actividad.

### Back

| Tarea | Qué hace y en qué archivos | Copia de | Prueba | Espera |
|---|---|---|---|---|
| B1 · Los textos los trae el módulo | `IFeatureDefinitionContributor` suma `Texts`. Los cuatro módulos dan `Module.<clave>.Name`, `.Description` y `.WhenOff` en es y en desde sus recursos. `.WhenOff` dice, en WhatsApp, que lo que escriban mientras tanto no entra, y en Asistente, que el bot deja de contestar con IA. `Resources/ModuleTexts.cs` los lee en la cultura que se le pida | `ReportTexts.cs` y `ReportDatasetDefinition.Texts` | Una prueba nueva falla si a un módulo instalado le falta un texto en algún idioma (VP-10). `CoreTextsNeutralTests` | K1 |
| B2 · R · Un solo escritor del derecho | `Services/Features/TenantFeatureWriter.cs`: bloquea, lee todas las filas, escribe la de su vía con `EnabledSinceUtc` y `EndedAtUtc`, registra `TenantFeaturesChanged` con su motivo (sin eso el guardado lanza) y avisa. `PlatformFeatureWriter` pasa a usarlo. `IModuleActivationObserver.OnModuleChangedAsync` pierde los dos datos que nadie lee. Abre la migración de la entrega; B3 y B4 le suman sus tablas, y al PR va una sola. **Formularios deja de escribir en el guardado de Plataforma:** `FormsModuleActivationObserver` manda `ResumeFormActivation` con el uuid máximo como tope, y `FormActivationService` arma la primera página con su control de siempre, `FormActionModuleGuard`, y un día de reintentos. Baja una línea de `StorageCrossings.txt` | `PlatformFeatureWriter.cs` y `WhatsAppQueuedMessageContributor.cs` del trabajo 11 | `TenantFeatureMultipleSourcesTests` y `StorageLocationTests`. `FormActionFairnessTests`, `FormPublicationExecutionTests` y `BackgroundCatalogTests.Forms.cs` miran la primera página después del consumidor y siguen exigiendo lo mismo (VP-03, VP-09) | K1 |
| B3 · Qué se ofrece | `Domain/Features/ModuleOffer.cs` con `IGlobalSecurityAudited`, su configuración, repositorio, reader y validador (en `Validation/Platform`), `PlatformModuleService.cs` y `PlatformModulesController.cs`. Cuántas organizaciones lo usan sale de `WithModule`. Suma su tabla al inventario como central, a `DataClassificationTests` y a `TableRetention.txt` | `PlatformFeatureService.cs`, `TenantFeatureConfiguration.cs` | 409 con versión vieja, motivo y segundo factor, su evento en `PlatformAuditCategories`, y el módulo sin fila como «No se ofrece». Up y Down de la migración | B1, B2 |
| B4 · R · Consultar, pedir y cancelar | `Domain/Features/ModuleRequest.cs`, su tabla, en las mismas listas que B3 y en `PersonalDataPurgeTests`, y su puerto de la organización, por `ITenantContext`. `OrganizationModuleStatePolicy.cs` calcula estado, fechas y `can` con lo que le da un `OrganizationModuleStateReader` de Infrastructure: catálogo, filas, emergencia y último pedido. La usan la página, Plataforma y las acciones del Asistente. `OrganizationModuleService.cs` y su controller. El puerto `IFeatureEmergencySwitch`, que pasan a usar `FeatureService` y `AssistantApiModule`: hoy cada uno lee la clave por su cuenta. Pedir toma la clave del cierre y la del módulo, y relee la organización. Alta y cancelación, con `IAuditLog`. Dos líneas en `McpWriteCoverage.tsv` y en su lista de rutas sin MCP, por D7, hasta que E1b las mueva | `AccountRecoveryRequest.cs`, `TenantDomainReader.cs` y `OrganizationDomainRegistrar.cs` | VP-01, VP-05, VP-06 y VP-13 con dos hosts. Prueba de arquitectura con la lista cerrada de clases que tocan las dos tablas, como `IdentityStorageAccessTests`. En la matriz, un rechazo ajeno con una marca en el motivo. La misma cantidad de consultas con cuatro módulos y con cuarenta. Una credencial recibe `can` vacío y no lanza | B3 |
| B5 · R · Bandeja y decisión | `PlatformModuleRequestService.cs`, `PlatformModuleRequestDecisionService.cs` con `ModuleRequestDecisionWriter.cs`, su puerto de Plataforma y su controller. Lista y cuenta solo módulos instalados. Las dos decisiones entran con `PlatformActionGuard` y `platform.modules.manage`; rechazar, con el motivo público. Aprobar escribe por B2. La decisión queda además en la auditoría de la organización, a nombre de Plataforma: módulo, resultado, último día y motivo público. `PlatformTenantStateWriter` cancela los pendientes al cerrar y lo cuenta en su mismo `SecurityEvent` | `PlatformRecoveryService.cs`, `PlatformRecoveryDecisionService.cs`, `AccountRecoveryReader.cs` y `PlatformPublicSiteWriter.cs` | VP-02, VP-05, VP-07, VP-08 y VP-14. Los conteos coinciden con la lista. `GrowingTablePagingTests`, `SortMapTests` y `SortIndexTests`. Los eventos y la entidad, en `PlatformAuditCategories`, `OrganizationAuditCategories` y `Audit.resx`. Un motivo interno marcado no aparece en O01, la auditoría de la organización, MCP ni el correo | B2, B4 |
| B6 · R · La ficha | `PlatformFeatureListBuilder.cs`, `PlatformFeatureResponse.cs`, `UpdatePlatformFeatureRequest.cs` y `PlatformFeatureWriter.cs`. Apagar y cambiar la fecha terminan la aprobada, y todo cambio toca el pedido pendiente. Prender y cambiar la fecha dan 409 con la organización suspendida o cerrada. Corrige `modulos-habilitados.md` y `plataforma-organizaciones.md`, que dicen que el PUT toca una sola fila | `PlatformFeatureAdministrationTests.cs` | VP-02, VP-03, VP-04 y VP-07. Con el cliente anterior, los campos de siempre valen lo mismo. Una cortesía vencida y después apagada conserva su fecha | B4 |
| B7 · R · Correo, campana y pendientes | `AccountNotice.ModuleRequestDecided` con sus plantillas es y en, y el texto de [Frases que cambian](diseno.md#frases-que-cambian). `ModuleRequestNotifier.cs` calcula el vencimiento una vez y encola con `IOutbox`. `IMemberNoticeReader` suma una lista por permiso, con los correos posibles de cada persona en una consulta. Cuál se usa lo decide `NoticeEmailPolicy`: es la regla de `PlatformTenantNotifier`, que sale de ahí y la usan los dos. El canal de WhatsApp devuelve `null` para este aviso. `ModuleRequestNotificationSource.cs`, y el tema nuevo en `LiveNoticeKind` y en `LiveNoticeService`. Suena al crear, no al reabrir | `MemberDirectoryReader.Notices.cs`, que no mira quién administra cada correo, y `RecoveryRequestedNotificationSource.cs` | VP-12, `EmailTemplateTests` y `ChannelContractsTests`. Suena solo para quien puede resolver. Con 500 administradores, una consulta y un alta | B5 |
| B8 · R · Canales | **Consultas:** `OrganizationModuleReadSource.cs`, `PlatformModuleReadSource.cs`, `ModuleScreenSource.cs`, los dos artículos de ayuda y el ejemplo de MCP en la ficha. **Acciones:** `ModuleActionSource.cs`, `PlatformModuleActionSource.cs` y `ModuleActionWriter.cs` en la Api, para el botón de WhatsApp. Y `CapabilityCoverage/modules.tsv` con las catorce preguntas | `RoleReadSource.cs`, `PlatformOrganizationReadSource.cs`, `OrganizationUserActionSource.cs` y `OrganizationUserMcpWriter.cs` | VP-10 y VP-11. `AssistantActionDeclarationTests`, `CapabilityCoverageTests` y `McpDocumentationTests`. Llamar por su nombre lo excluido no hace nada | B5, B6 y la tabla de abajo |

**Cuándo anda cada canal.** La Base de IA entra en partes, y B8 se suma a cada una. La página, el correo y Plataforma no esperan ninguna.

| Qué se puede hacer | Con qué de la Base de IA |
|---|---|
| Preguntar en el Asistente, con el ícono y por MCP | E1a |
| Las preguntas automáticas y el archivo de exclusiones | E1b |
| Preguntar por WhatsApp del empleado | E2, sin tocar nada de Módulos |
| Pedir un módulo con un botón, en la app y después por WhatsApp | E3. Se ofrece recién cuando pase su calificación con un modelo real, que lleva el visto bueno de Ezequiel |
| Preparar un cambio en Plataforma | E4 |
| Que un operador consulte por WhatsApp y desde su propio Claude | E5, sin tocar nada de Módulos |

### Front

| Tarea | Qué hace y en qué archivos | Copia de | Prueba | Espera |
|---|---|---|---|---|
| F1 · Contrato | Tipos generados, clientes en `areas/business/modules/api` y `areas/platform/modules/api`, y los textos es y en. Las dos carpetas, con su `AGENTS.md`, su `CLAUDE.md` y su fila en `arbol.md` | `areas/platform/recoveries/api/recoveries.ts` | Zod estricto contra los ejemplos grabados, y `harness.test.ts` | K1 |
| F2 · R · Módulos | `ModulesPage.tsx` con su lista compacta y su detalle, el correo de soporte de `GET /api/contact`, `navigation/business.ts` después de Configuración ([el orden del menú](../plan-de-desarrollo.md#seis-desarrollos-en-tandas)), y la ruta `/org/modulos` | La lista de Usuarios y `RecoveriesPage.tsx` | Cada estado del tablero, solo ver, teléfono, 320 px, teclado y axe. Al cambiar de organización no queda nada de la anterior. `routes.test.tsx` y `navigation.test.tsx` | F1 y Carpetas en `main` |
| F3 · R · Pedir y cancelar | Los cuadros de `MS-Pedir`, también para seguir, y los adaptadores de las dos acciones | `AddDomainDialog.tsx`, `useIdempotentMutation.ts` y `users/assistantActions.ts` | Doble toque, clave conservada al reintentar, pedido de otra persona, oferta retirada y permiso perdido con el cuadro abierto | F2 |
| F4 · Catálogo | `CatalogPage.tsx`, «Cambiar oferta» y la sección «Módulos» en Gestión, con Catálogo y Pedidos. `ReasonDialog` admite un casillero | `RecoveriesPage.tsx` y `ReasonDialog.tsx` | Motivo, segundo factor, 409 con lo escrito a la vista, y solo lectura | F1 |
| F5 · R · Pedidos | `RequestsPage.tsx` y sus dos cuadros. `ReasonDialog` admite una fecha opcional. Su grupo en `PlatformToResolve.tsx`, el último, que se lee aparte: si falla, los otros siguen ([orden](../plan-de-desarrollo.md#seis-desarrollos-en-tandas)). El texto de la campana | `areas/platform/recoveries/` | Filtros al volver, decisión ajena, organización suspendida y cerrada, oferta retirada, dos con el mismo nombre y la fecha de fin | F4 |
| F6 · R · La ficha | `OrganizationModulesTab.tsx`: las vías con sus fechas, «Apagar» y «Cambiar la fecha», que reemplaza a «Extender prueba». Pasan a mirar `on` los cuatro que hoy miran `enabled`: esa pestaña, `ModuleRegistry.tsx`, `OrganizationAssistantPolicy.tsx` y `PlatformIntegrationTab.tsx` | Lo que ya hace esa pestaña | VP-04 desde la pantalla. Con un módulo prendido solo por un pedido, lo que aporta cada módulo se ve y anda | F1, B6 |

## Revisión y cierre de la entrega 1

**Primero, las reglas del proyecto, una por una,** con [cómo se cierra](spec-parte-cierre.md). Quien programó dice dónde se cumple cada ficha de `docs/rules/` que toca. Otro agente las revisa sin leer esa conclusión. Una que no se cumple se arregla, o Ezequiel acepta la excepción y queda escrita.

Además, la revisión de la entrega 1 busca tres cosas:

1. Un camino por el que una organización vea, pida o cancele algo de otra, o reciba su correo.
2. Una secuencia que deje un módulo prendido después de «Apagar», apagado con una vía vigente, o más corto después de aprobar.
3. Un canal que conteste sin permiso, o que guarde sin que alguien toque un botón.

Los riesgos MS-01–16 y quién responde por cada uno están en la [ficha de operación](../../features/modulos-operacion.md#cobertura-de-la-revisión). La entrega 1 cierra MS-07, MS-08 y MS-14, y la parte que le toca de MS-10, MS-13 y MS-15.

**Al cerrar:** la ficha pasa a contar lo que funciona, con su matriz. Se suma `docs/manual/organizacion/modulos.mdx` y se amplía `docs/manual/plataforma/modulos.mdx`, los dos con «Para probar».

## Verificación de la entrega 1

1. **E2E real,** con dos organizaciones y un operador: ofrecer, pedir, aprobar con fecha, usar el módulo, rechazar otro, dejar de ofrecer, apagar desde la ficha y volver a pedir.
2. **Intentos de romperla:** doble envío, dos pestañas, permiso quitado a mitad de camino, apagar desde la ficha con el pedido abierto, dos organizaciones con el mismo nombre, organización suspendida, fecha anterior a la que ya tiene y celular.
3. **Las catorce preguntas,** con modelo simulado.
4. **Galería** en 1440 y 390, con las cuatro marcas y los dos idiomas: `MS-E1-Modulos`, `MS-Pedir`, `MS-E1-Catalogo`, `LC2-MS-Pedidos`, `MS-Pedidos`, `LC2-MS-Organizacion` y `MS-Mensajes`, con sus `M-`. Las once [frases que cambian](diseno.md#frases-que-cambian) no son una diferencia.

## Cambios al contrato de la entrega 1

B6 · En la ficha, `rows[].since` muestra el día del operador para el instante de alta que conoce Plataforma. El vencimiento conserva el último día civil de uso en la organización.

B8 · El pedido se identifica por su ruta concreta. El comparador de altas solo admitía rutas fijas. Como excepción acotada a B8 se amplió `AssistantActionField` y `AssistantProposalBuilder` para reconocer una elección obligatoria en la ruta (`RouteParameter`) y su recibo (`ChoiceReceipt`). Si se corrige la elección, deben coincidir la ruta y el `Location` guardados para la misma persona, organización e intento. El comparador sigue siendo común y desconoce los módulos. La [ficha de operación](../../features/modulos-operacion.md#alcance-por-canal) detalla las consultas y cuándo se habilita cada acción.

B1 y F1 · P01 suma `description` para «Para qué sirve» en el detalle de `MS-E1-Catalogo`. Los dos accesos usan el mismo texto localizado del módulo, como en `MS-Entrega1/escenas.js` del front.

K0 · `fc6931873` y front `09a981ea`. `PlatformFeatureWriter` llama a `OnModuleChangedAsync` en cada escritura y a `OnModuleActivatedAsync` al activarse. WhatsApp ya reintenta hasta un día. Están `ConfirmIn`, `Exposure`, `Routes` y `Screen`. Para la pantalla ya se puede copiar `RoleScreenSource`. GitHub solo registra despliegues de `docs-site`, sin versión de la aplicación publicada. Al comenzar, la última migración era `20261227215321_AssistantMessageContext`. Con Paneles en `main` se regeneraron las dos de permisos y `20261228150806_ModuleOffersAndRequests` sobre `20261228112142_PlatformStuckWorkFunctions`.

## Entrega 3 · WhatsApp apagado y de vuelta

| Tarea | Qué hace | Prueba |
|---|---|---|
| B13 · R · Apagado de emergencia | `WhatsAppModulePolicy` consulta `IFeatureEmergencySwitch`, también al leer sin caché (KAN-497). Lo que entra mientras dura se guarda y espera sin gastar intentos: nadie apagó el módulo. Reutiliza el puerto de la entrega 1 | Con `FeatureManagement:whatsapp=false`: la cola de entrada, el webhook, el aviso de espera, las difusiones y la cola de salida no hacen nada. Al sacarlo sigue todo, una vez |
| B14 · R · Desde cuándo estuvo apagado | El escritor de B2 calcula el instante en que terminó el último derecho con `EndedAtUtc`, o con su fecha si venció solo, y lo manda al prender | Dos vías, un vencimiento sin nadie mirando y dos apagados seguidos |
| B15 · R · Lo que quedó esperando | Clasifica lo aceptado antes del corte y lo deja para una persona (KAN-825), con el [contrato aprobado](spec-parte-pasos-y-verificar.md#kan-825--reactivación-de-whatsapp) | Ninguna respuesta automática. Un formulario válido se registra una vez. Dos operadores, una resolución |
| F12 · Reactivar y pendientes | `T22R-Reactivar` y `T22R-Pendientes` | «Solo formularios», «Flow registrado», «Eco conciliado» y «Contacto nuevo», además de la revisión humana |

K1 ya está integrado. B13 requiere el sí del 3/1 y turno para la entrada de WhatsApp, compartida con el trabajo 12.

## Entrega 4 · Mercado Pago en Prueba

**Antes hay que decidir** qué pasa con el cobro de una organización suspendida. Hoy seguiría pagando: no puede entrar a darse de baja y Plataforma solo consulta. Recomiendo que Plataforma pueda darla de baja desde la ficha de la suscripción, con motivo y segundo factor. Esa misma baja es la que corta un módulo pago: «Apagar» no alcanza mientras se siga cobrando.

| Tarea | Qué hace | Prueba |
|---|---|---|
| K2 · Calificar el proveedor | La [tabla A a F](spec-parte-pasos-y-verificar.md#qué-comprobar-con-mercado-pago) con la cuenta de prueba (KAN-789). Las claves las carga Ezequiel | Lo que no se pudo comprobar queda bloqueado |
| B16 · R · Conexión | `IPaymentProvider`, su adaptador y uno simulado, claves cifradas, CSP, P18 y P19 | `SecurityHeadersTests` con los orígenes. Rotación con cobros pendientes, y Real cerrado también por llamada directa |
| B17 · R · Alta, tarjeta y baja | O02, O06 a O08: reservar, llamar afuera y confirmar en otro guardado | Respuesta perdida, doble alta, precio que cambió y baja que respeta lo pagado |
| B18 · R · Aviso firmado | `POST /webhooks/mercadopago`: comprueba la firma, guarda y contesta. Un consumidor `IQueuedMessageConsumer<T>` consulta el recurso | Repetido, desordenado, firma inválida y base caída |
| B19 · R · Conciliar | Cobros, gracia, precio por cuota y bajas, por evento o por el vencimiento de cada contrato. Sin recorrido periódico | Dos copias, contracargo, pago repetido y RabbitMQ vacío |
| B20 · Avisos | Cobro rechazado, suspensión y baja, y «Para resolver» de la organización | Un aviso por hecho y persona |
| F13 · R · Suscribirme, tarjeta y baja | `MS-Suscribir` y `MS-Confirmar` | Casilla vacía, regreso manipulado y recarga con el cobro sin confirmar |
| F14 · Suscripciones y cobros | `MS-Suscripciones`, en `/plataforma/modulos/suscripciones` | Cobro repetido y «Factura pendiente» |
| F15 · Conexión y plazos | La zona «Mercado Pago» y los días de gracia | Solo los últimos cuatro, y Real con su motivo |

## Entrega 5 · Exportar y borrar

**Decisión del 31/12 · KAN-573.** B21 y B22 pueden avanzar para el núcleo común y Formularios sin esperar el corte general. Datos ficticios únicamente. Se mantienen [los límites de Plataforma](spec-parte-datos-y-contrato.md#los-plazos) y [las garantías de ciclo y archivo](spec-parte-invariantes.md#ms-10-a-ms-12--dónde-vive-exportación-y-recuperación).

- La pérdida de la última vía inicia un ciclo. Una interrupción técnica no lo inicia. Sellar al inicio la configuración de Plataforma, por defecto 90 días de guarda y 7 de aviso. Si el aviso se acepta tarde, tomar el mayor entre el vencimiento original y la aceptación más los días de aviso. Sin aceptación no borrar. Si es imposible avisar, alertar a Plataforma.
- Reactivar antes del primer lote cancela el ciclo. Un nuevo apagado no reutiliza su aviso, archivo ni orden de borrado. Con el borrado en curso no restaurar datos parciales.
- Formularios incluye respuestas de todos los canales y por cuenta del cliente, adjuntos, historial y aprobaciones. Conservar la referencia del cliente de KAN-783 sin arrastrar su ficha. Apagar WhatsApp no afecta una respuesta recibida por ese canal. Preservar comprobantes fiscales, registros obligatorios y datos compartidos que aún usa otro módulo.
- Probar O09 a O11 con organización y membresía activas, solicitante, período, ciclo y permisos vigentes al pedir, preparar y entregar. Para Formularios comprobar lectura y exportación de respuestas y su alcance. Intercalar reemplazo o revocación al abrir el archivo y denegar sin exponerlo. Comprobar los extremos de ambos plazos, el aviso tardío e imposible y la referencia compartida con dos organizaciones.

| Tarea | Qué hace | Prueba |
|---|---|---|
| B21 · R · Exportar | Un `IModuleDataExporter` por módulo, que declara qué permiso de lectura piden sus datos, y el archivo en `StoredFiles`, solo para quien lo pidió (D6). Armarlo en segundo plano es una pieza nueva: la del Asistente lo arma en el pedido | Archivo ajeno, reemplazado o con el permiso perdido: 404. Con «Administrar módulos» y sin poder leer los chats, no se los lleva |
| B22 · R · Guardar y borrar | Plazo, aviso previo y un `IModuleDataPurger` por módulo que borra por lotes | Volver a prenderlo antes del primer lote lo cancela. Sin aviso posible no se borra |
| F16 · Exportar | `MS-Exportar` y los dos plazos que faltan | Preparando, lista, falló y borrado en curso |
