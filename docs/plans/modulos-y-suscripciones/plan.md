# Módulos y suscripciones · plan por entregas

_Fecha de origen · 2026-12-16_

**Estado:** pendiente · rehecho el 26/12/2026. La entrega 1 está lista para programarse apenas el trabajo 11 entre en `main`. Ninguna tarea empezó.

**Spec:** [Módulos y suscripciones](spec.md) · [Canales y preguntas](spec-parte-canales.md) · [Datos y contrato, entregas 2 a 5](spec-parte-datos-y-contrato.md) · [Invariantes](spec-parte-invariantes.md) · [Pasos y verificar](spec-parte-pasos-y-verificar.md).

[ADR 0069](../../decisions/0069-modulos-y-suscripciones.md) · [Diseño](diseno.md) · [Hoja de ruta](../plan-de-desarrollo.md)

## Las entregas

| Entrega | Qué puede hacer la gente al terminar | Arranca con |
|---|---|---|
| **1 · Ver y pedir** | La organización ve sus módulos y pide uno. Plataforma decide | Trabajo 11 en `main` |
| **2 · Prueba, precios y topes** | Probar gratis, ver cuánto sale y qué límite rige | Entrega 1 en `main` |
| **3 · WhatsApp apagado y de vuelta** | Cortar WhatsApp de verdad en una emergencia, y revisar lo que quedó esperando al reactivarlo | B13, ya y suelta. Lo demás, con la 1 |
| **4 · Mercado Pago en Prueba** | Suscribirse, cambiar la tarjeta y darse de baja, sin plata real | Entrega 2 en `main`. K2, con la cuenta de prueba |
| **5 · Exportar y borrar** | Llevarse los datos de un módulo apagado | La decisión de KAN-573 |

Cada una es un PR del back y otro del front, con su migración. La 2 y la 3 pueden ir a la par en chats distintos: tocan archivos distintos, salvo la migración, que se rehace encima de la que entró primero. Cobrar de verdad sigue cerrado hasta KAN-802.

## Forma de trabajo

Contrato primero (K1). Después back y front a la par, con TDD donde hay lógica y la prueba dirigida de cada fila. **R** marca lo que la revisión del final mira con lupa: permisos, aislamiento, el derecho de uso y la plata. Cada commit que cambia el producto trae su prueba y su página del manual.

## Entrega 1 · Ver y pedir

El contrato, los datos y los casos VP-01 a VP-13 están en la [spec](spec.md#contrato-). Acá, quién hace qué.

### Antes de separar back y front

| Tarea | Qué hace y en qué archivos | Copia de | Prueba | Espera |
|---|---|---|---|---|
| K0 · Lo que entró antes | Confirma en `main` los dos métodos de `IModuleActivationObserver`, la última migración y que no haya una versión desplegada. Si algo difiere, lo anota en «Cambios al contrato» | — | Las cuatro filas de «Qué verificar al arrancar» | Trabajo 11 |
| K1 · R · Contrato y permisos | `Permissions.cs` y `PlatformPermissions.cs` con sus `Includes`, sus textos es y en, `ModuleRequestErrors.cs`, `Errors.resx`, los contratos HTTP, los modelos y las rutas con 501 temporal. Dos migraciones de permisos. OpenAPI y tipos del front | `OrganizationDomainsController.cs`, `PlatformRecoveriesController.cs`, `20261212141500_SystemRoleFormRulesPermissions.cs` y `20261209200112_PlatformOperatorIntegrationPermissions.cs` | `AccessDeclarationTests`, `ControllerInputContractTests`, `IdempotentActionsTests` y `PermissionInclusionTests`. La migración le suma los permisos al Dueño una vez y conserva lo demás | K0 |

### Back

| Tarea | Qué hace y en qué archivos | Copia de | Prueba | Espera |
|---|---|---|---|---|
| B1 · El nombre lo trae el módulo | `IFeatureDefinitionContributor` suma `Texts`. Los cuatro módulos dan `Module.<clave>.Name` y `.Description` en es y en desde sus recursos. `ModuleTexts.cs` los lee en la cultura que se le pida | `ReportTexts.cs` y `ReportDatasetDefinition.Texts` | Una prueba nueva falla si un módulo instalado no tiene los dos textos en los dos idiomas (VP-10). `CoreTextsNeutralTests` | K1 |
| B2 · R · Un solo escritor del derecho | `Services/Features/TenantFeatureWriter.cs`: bloquea, lee todas las filas, escribe la de su vía y avisa. `PlatformFeatureWriter` pasa a usarlo. Formularios deja de escribir en el guardado de Plataforma: `FormsModuleActivationObserver` manda `ResumeFormActivation` y `FormActivationService` arma la primera página, mirando la base y no la caché. Baja una línea de `StorageCrossings.txt` | `PlatformFeatureWriter.cs` y `WhatsAppModulePolicy.IsStoredEnabledAsync` | `TenantFeatureMultipleSourcesTests`, `FormActionFairnessTests`, `FormPublicationExecutionTests` y `StorageLocationTests` (VP-03, VP-09) | K1 |
| B3 · Qué se ofrece | `Domain/Features/ModuleOffer.cs`, su configuración, repositorio, reader y validador, `PlatformModuleService.cs` y `PlatformModulesController.cs`. La migración crea las dos tablas de una vez. Las suma al inventario como centrales, a `DataClassificationTests` y a `TableRetention.txt` | `PlatformFeatureService.cs`, `TenantFeatureConfiguration.cs` | 409 con versión vieja, motivo y segundo factor obligatorios, su evento, y el módulo sin fila como «No se ofrece». Up y Down de la migración | B1 |
| B4 · R · Consultar, pedir y cancelar | `Domain/Features/ModuleRequest.cs`, repositorio y reader por `ITenantContext`, `OrganizationModuleListBuilder.cs` (estado, fechas y `can`), `OrganizationModuleService.cs` y su controller. `TenantFeatureRow` suma cuándo cambió cada fila, opcional porque también vive en la caché. El puerto `IFeatureEmergencySwitch`, que saca de `FeatureService` si un módulo está cortado. Alta y cancelación quedan en la auditoría de la organización con `IAuditLog`, porque la tabla es global | `AccountRecoveryRequest.cs`, `TenantDomainReader.cs` y `OrganizationDomainsController.cs` | VP-01, VP-02, VP-05, VP-06 y VP-13 con dos hosts. `RouteIsolationMatrixTests`. Tres consultas con cuatro módulos y con cuarenta | B3 |
| B5 · R · Bandeja y decisión | `PlatformModuleRequestService.cs`, `PlatformModuleRequestDecisionService.cs` con `ModuleRequestDecisionWriter.cs`, y su controller. Aprobar entra con `PlatformActionGuard` y `platform.modules.manage`, y escribe por B2. `PlatformTenantStateWriter` cancela los pendientes al cerrar. Eventos `ModuleOfferChanged` y `ModuleRequestDecided`, que la organización ve sin motivo interno ni operador | `PlatformRecoveryService.cs`, `PlatformRecoveryDecisionService.cs` y `AccountRecoveryReader.cs` | VP-02, VP-05, VP-07 y VP-08. Los conteos coinciden con la lista bajo los mismos filtros. `GrowingTablePagingTests` y `SortMapTests` | B2, B4 |
| B6 · R · La ficha con todas las vías | `PlatformFeatureListBuilder.cs`, `PlatformFeatureResponse.cs`, `UpdatePlatformFeatureRequest.cs` y la rama de «Apagar» en `PlatformFeatureWriter.cs`: termina la aprobada y, si por datos viejos hubiera más de una de Plataforma, todas. Corrige `modulos-habilitados.md` y `plataforma-organizaciones.md`, que dicen que el PUT toca una sola fila | `PlatformFeatureAdministrationTests.cs` | VP-03 y VP-04. Con el cliente anterior, los campos de siempre valen lo mismo | B2 |
| B7 · R · Correo, campana y pendientes | `AccountNotice.ModuleRequestDecided` con sus plantillas es y en, `ModuleRequestNotifier.cs`, una lista por permiso en `IMemberNoticeReader`, `ModuleRequestNotificationSource.cs` y un tema nuevo al final de `LiveNoticeKind` | `PlatformTenantNotifier.cs`, `MemberDirectoryReader.Notices.cs` y `OrganizationPendingNotificationSource.cs` | VP-12 y `EmailTemplateTests`. Suena solo para quien puede resolver. Con 500 administradores, una consulta y un alta | B5 |
| B8 · R · Canales | **Consultas:** `OrganizationModuleReadSource.cs`, `PlatformModuleReadSource.cs`, `ModuleScreenSource.cs`, los dos artículos de ayuda y el ejemplo de MCP en la ficha. **Acciones:** `ModuleActionSource.cs`, `PlatformModuleActionSource.cs` y `ModuleActionWriter.cs` en la Api, para el botón de WhatsApp. Y `CapabilityCoverage/modules.tsv` con las trece preguntas | `RoleReadSource.cs`, `PlatformOrganizationReadSource.cs`, `OrganizationUserActionSource.cs` y `OrganizationUserMcpWriter.cs` | VP-10 y VP-11. `AssistantActionDeclarationTests`, `CapabilityCoverageTests` y `McpDocumentationTests`. Llamar por su nombre lo excluido no hace nada | B5, B6 y la tabla de abajo |

**Cuándo anda cada canal.** La Base de IA entra en partes, y B8 se suma a cada una. La página, el correo y Plataforma no esperan ninguna.

| Qué se puede hacer | Con qué de la Base de IA |
|---|---|
| Preguntar en el Asistente, con el ícono y por MCP | E1a |
| Las preguntas automáticas y el archivo de exclusiones | E1b |
| Preguntar por WhatsApp del empleado | E2, sin tocar nada de Módulos |
| Pedir un módulo con un botón, en la app y después por WhatsApp | E3. Se ofrece recién cuando pase su calificación con un modelo real, que lleva el visto bueno de Ezequiel |
| Preparar un cambio en Plataforma | E4 |

**Si llega mil veces.** El pedido no hace nada pesado: una fila con clave única y sin correo. El correo sale una vez, al decidir. La bandeja pagina. Ninguna tarea agrega una consulta periódica ni un mensaje nuevo a RabbitMQ.

### Front

| Tarea | Qué hace y en qué archivos | Copia de | Prueba | Espera |
|---|---|---|---|---|
| F1 · Contrato | Tipos generados, clientes en `areas/business/modules/api` y `areas/platform/modules/api`, y los textos es y en | `areas/platform/recoveries/api/recoveries.ts` | Zod estricto contra los ejemplos grabados | K1 |
| F2 · R · Módulos | `ModulesPage.tsx` con su lista compacta y su detalle, `navigation/business.ts` entre Configuración y Página pública, y la ruta `/org/modulos` | La lista de Usuarios y `RecoveriesPage.tsx` | Cada estado del tablero, solo ver, teléfono, 320 px, teclado y axe. Al cambiar de organización no queda nada de la anterior | F1 y Carpetas en `main` |
| F3 · R · Pedir y cancelar | Los diálogos de `MS-Pedir` y los adaptadores de las dos acciones | `AddDomainDialog.tsx`, `useIdempotentMutation.ts` y `users/assistantActions.ts` | Doble toque, clave conservada al reintentar, pedido de otra persona, oferta retirada y permiso perdido con el diálogo abierto | F2 |
| F4 · Catálogo | `CatalogPage.tsx`, «Cambiar oferta» con motivo y la sección «Módulos» en Gestión, con Catálogo y Pedidos | `RecoveriesPage.tsx` y `ReasonDialog.tsx` | Motivo, segundo factor, 409 con lo escrito a la vista, y solo lectura | F1 y Carpetas en `main` |
| F5 · R · Pedidos | `RequestsPage.tsx` y sus dos diálogos. Un tercer grupo en `PlatformToResolve.tsx` y el texto de la campana | `areas/platform/recoveries/` | Filtros al volver, decisión ajena, organización suspendida y cerrada, y la fecha de fin | F4 |
| F6 · R · La ficha | `OrganizationModulesTab.tsx`: las vías con sus fechas y «Apagar» con las dos versiones | Lo que ya hace esa pestaña | VP-04 desde la pantalla. Lo que aporta cada módulo a su fila sigue igual | F1, B6 |
| F7 · Qué está mirando | El ícono sale solo. Módulos y Pedidos dicen además qué registro está abierto, con `useAssistantContext`, porque se abre en un panel y no está en la dirección | La guía de Base de IA | La pregunta 3, con el detalle abierto y cerrado | F2, F5 y E1a de Base de IA |

### Quién responde por cada caso

| Caso | Tareas responsables |
|---|---|
| [VP-01](spec.md#aceptación-de-contrato) | B4, F3 |
| [VP-02](spec.md#aceptación-de-contrato) | B4, B5, F5 |
| [VP-03](spec.md#aceptación-de-contrato) | B2, B4, B6, F6 |
| [VP-04](spec.md#aceptación-de-contrato) | B6, F6 |
| [VP-05](spec.md#aceptación-de-contrato) | B3, B4, B5 |
| [VP-06](spec.md#aceptación-de-contrato) | K1, B4, F2, F3 |
| [VP-07](spec.md#aceptación-de-contrato) | B5, F5 |
| [VP-08](spec.md#aceptación-de-contrato) | B5 |
| [VP-09](spec.md#aceptación-de-contrato) | B2 |
| [VP-10](spec.md#aceptación-de-contrato) | B1, B3, B8 |
| [VP-11](spec.md#aceptación-de-contrato) | B8, F7 |
| [VP-12](spec.md#aceptación-de-contrato) | B7 |
| [VP-13](spec.md#aceptación-de-contrato) | B4, B5 |

### Textos para los chats

**Contrato y back.**

> Programá K0, K1 y B1 a B8 de la entrega 1 de `docs/plans/modulos-y-suscripciones/plan.md`, en ese orden. Leé primero la spec y su parte de canales. El derecho lo escribe una sola pieza, bajo el bloqueo por organización y módulo que ya existe. Nada escribe en tablas de un módulo dentro del guardado de Plataforma. No sumes precio, prueba, suscripción ni borrado. B8 va por partes, según la tabla de canales: usá la declaración de la Base de IA y no edites sus archivos centrales. Avisá cuando el contrato se pueda tomar.

**Front.**

> Programá F1 a F7 de la entrega 1 de `docs/plans/modulos-y-suscripciones/plan.md` del back, con el contrato de K1. Mandan los tableros de la sección «Pantallas» de la spec, sin nada de lo que figura en «Qué no aparece». Qué se puede hacer lo dice `can`, nunca una cuenta del front. El nombre y la descripción de un módulo vienen del servidor. Esperá a Carpetas para tocar el menú.

## Entrega 2 · Prueba, precios y topes

Contrato y tablas, en [datos y contrato](spec-parte-datos-y-contrato.md). Un plazo entra a Configuración con lo que lo usa: acá, los días de prueba y los de aviso de precio.

| Tarea | Qué hace | Prueba |
|---|---|---|
| B9 · R · Precios y plazos | `ModulePrices`, que nunca se edita, P02 y P04, con los topes incluidos. Los dos plazos en P16 y P17 | Fecha y moneda, dos precios futuros, uno repetido y uno que se intenta cambiar. Un plazo se lee sin poder guardarlo, y lo prometido no cambia |
| B10 · R · Prueba gratis | El registro único de `ModuleTrials`, la vía `SelfTrial` y O05. Al vencer, un mensaje con entrega diferida avisa. El corte lo hace el reloj, no el mensaje | Dos personas a la vez: una prueba. Una cortesía de Plataforma no la gasta. Con RabbitMQ caído se corta igual |
| B11 · R · Topes | `ModuleLimitResolver` mira la excepción, el plan y el máximo. P13 a P15. Cada módulo dice qué topes se muestran, con nombre y unidad | Excepción vencida, máximo que baja, dos últimas reservas a la vez y Redis cortado en una copia |
| B12 · Avisos y canales | `ModuleTrialEnded` y `ModulePriceChanging`, `org_modules@2` con precio y topes, y las acciones de la ficha | Las preguntas 1 y 9 con precio. Sin importes de cobros. El aviso de precio con cientos de organizaciones |
| F8 · Módulos con precio y prueba | Precio, topes y «Probar gratis» en la página | Prueba ya usada, precio que viene y módulo sin precio |
| F9 · Ficha y precio nuevo | `MS-Ficha` y `MS-Precio` | No se edita, y la ayuda se lee con teclado y con el dedo |
| F10 · Topes de una organización | La vista «Topes» de la ficha | Motivo, vencimiento, 409 y valor que rige |
| F11 · Plazos | Dos plazos en Configuración de Plataforma | Mínimos, máximos y lo prometido que no cambia |

Toca `PlatformSettings`: un solo dueño de esa tabla por vez, con el panel de trabajos, Marca y Soporte.

## Entrega 3 · WhatsApp apagado y de vuelta

| Tarea | Qué hace | Prueba |
|---|---|---|
| B13 · R · Apagado de emergencia | `WhatsAppModulePolicy` consulta `IFeatureEmergencySwitch`, también al leer sin caché (KAN-497). Lo que entra mientras dura se guarda y espera sin gastar intentos: nadie apagó el módulo. Si la entrega 1 todavía no entró, crea ese puerto | Con `FeatureManagement:whatsapp=false`: la cola de entrada, el webhook, el aviso de espera, las difusiones y la cola de salida no hacen nada. Al sacarlo sigue todo, una vez |
| B14 · R · Desde cuándo estuvo apagado | El escritor de B2 calcula el instante en que terminó el último derecho, también si venció solo, y lo manda al prender | Dos vías, un vencimiento sin nadie mirando y dos apagados seguidos |
| B15 · R · Lo que quedó esperando | Clasifica lo aceptado antes del corte y lo deja para una persona (KAN-825), con el [contrato aprobado](spec-parte-pasos-y-verificar.md#kan-825--reactivación-de-whatsapp) | Ninguna respuesta automática. Un formulario válido se registra una vez. Dos operadores, una resolución |
| F12 · Reactivar y pendientes | `T22R-Reactivar` y `T22R-Pendientes` | «Solo formularios», «Flow registrado», «Eco conciliado» y «Contacto nuevo», además de la revisión humana |

B13 toca la entrada de WhatsApp, igual que K1 y el trabajo 12: va después de K1 y avisa antes de empezar.

## Entrega 4 · Mercado Pago en Prueba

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

Hasta que se decida KAN-573 no se programa. Mientras tanto, un módulo apagado conserva todo y se recupera al prenderlo. Esa decisión dice qué respuestas de Formularios se exportan, se borran o se conservan, con la referencia de cliente de KAN-783 y lo que hay obligación de guardar. No es el plazo comercial ni la baja de una cuenta.

| Tarea | Qué hace | Prueba |
|---|---|---|
| B21 · R · Exportar | Un `IModuleDataExporter` por módulo y el archivo en `StoredFiles`, solo para quien lo pidió (D6) | Archivo ajeno, reemplazado o con el permiso perdido: 404 |
| B22 · R · Guardar y borrar | Plazo, aviso previo y un `IModuleDataPurger` por módulo que borra por lotes | Volver a prenderlo antes del primer lote lo cancela. Sin aviso posible no se borra |
| F16 · Exportar | `MS-Exportar` y los dos plazos que faltan | Preparando, lista, falló y borrado en curso |

## Revisión y cierre

Además de la lista de siempre, la revisión de la entrega 1 busca tres cosas:

1. Un camino por el que una organización vea, pida o cancele algo de otra.
2. Una secuencia que deje un módulo prendido después de «Apagar», o apagado con una vía vigente.
3. Un canal que conteste sin permiso, o que guarde sin que alguien toque un botón.

Los riesgos MS-01–16 y quién responde por cada uno están en la [ficha de operación](../../features/modulos-operacion.md#cobertura-de-la-revisión). La entrega 1 cierra MS-07, MS-08 y MS-14, y la parte que le toca de MS-10, MS-13 y MS-15.

**Al cerrar:** la ficha pasa a contar lo que funciona, con su matriz. Se suma `docs/manual/organizacion/modulos.mdx` y se amplía `docs/manual/plataforma/modulos.mdx`, los dos con «Para probar».

## Verificación de la entrega 1

1. **E2E real,** con dos organizaciones y un operador: ofrecer, pedir, aprobar con fecha, usar el módulo, rechazar otro, dejar de ofrecer, apagar desde la ficha y volver a pedir.
2. **Intentos de romperla:** doble envío, dos pestañas, permiso quitado a mitad de camino, organización suspendida, fecha vencida y celular.
3. **Las preguntas** de la 1 a la 13, con modelo simulado.
4. **Galería** en 1440 y 390, con las cuatro marcas y los dos idiomas: `MS-E1-Modulos`, `MS-Pedir`, `MS-E1-Catalogo`, `LC2-MS-Pedidos`, `MS-Pedidos`, `LC2-MS-Organizacion` y `MS-Mensajes`, con sus `M-`.

## Relación con las otras áreas

**Usa:** los dos avisos del trabajo 11, el marco del front con Carpetas, y la declaración de Base de IA.

**Deja:**

- **A Soporte y Automatizaciones,** cómo se vende un módulo: [los cuatro puntos](spec.md#qué-trae-un-módulo-para-poder-venderse).
- **A Notificaciones,** los [ocho hechos con su identidad](spec-parte-invariantes.md#avisos), y la lista de destinatarios por permiso.
- **A quien tome KAN-497,** el puerto que dice si un módulo está cortado por emergencia.

## Cambios al contrato

Vacía. La usan los chats que programan.

## Para decidir

Las pregunta el coordinador, de a una. Ninguna frena el back.

1. **«Ver módulos», ¿un permiso aparte?** Bruno carga formularios y pregunta hasta cuándo los tienen. **Recomiendo que sí:** de entrada lo tiene el Dueño y se lo da a quien quiera, también a una integración.
2. **¿Se puede pedir un módulo de nuevo antes de que venza?** Delta tiene Formularios hasta el 31/12 y Lucía lo pide el 20. **Recomiendo que sí,** para que no haya un corte. Con lo aprobado, recién puede pedirlo el 1 de enero, con el módulo ya apagado.
3. **Las dos listas sin precio.** Son las aprobadas, con la vigencia donde iba el importe. **Recomiendo aprobarlas así.**
