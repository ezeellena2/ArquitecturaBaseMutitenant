# Backlog de la revisión de Etapas 0 a 3c

**Estado:** en curso · lo que las revisiones dejaron para una etapa posterior.

## Observaciones de la puerta de la base de la 12

- **Un cuelgue que no se repitió.** En el recorrido del 2026-11-19, `/api/reference-data` y `/api/directory` quedaron colgados una vez en el E8-02: el país del teléfono se quedó en «Cargando…» y el idioma, vacío. No se repitió en cuatro corridas, con el corte de antes de los arreglos y con el de después. Lo que respondió no toca la base ni la caché; lo que se colgó sí. Si vuelve a pasar, mirar Redis y la conexión a la base en el entorno del recorrido. El informe está en `.local/puerta-base-12/2026-11-19/recorrido-fallo-original/`.

## Observaciones de 3c para etapas posteriores

- `InvitationPage` sincroniza el fragmento de invitación a estado local después de retirarlo de la barra de direcciones; oxlint informa `react(set-state-in-effect)`. Refactorizar ese paso manteniendo que el token no llegue a la primera consulta mientras siga en la URL. El lint termina con código 0 y el E2E real cubre el flujo; no bloquea 3c.

## Observaciones de E4 para etapas posteriores

- **73.** En la puerta de documentación a ciegas, una respuesta ubicó una guía en `docs/guides/` sin precisar el archivo. Aclarar los punteros de `AGENTS.md` cuando se amplíen las recetas; la ubicación de la carpeta fue correcta y no afecta un flujo ni la seguridad.

## Observaciones de E6 para etapas posteriores

- La maqueta de Auditoría muestra el total de eventos del período en el subtítulo. El endpoint actual usa cursor y evita contar toda la tabla append-only; la pantalla conserva un subtítulo genérico en lugar de mostrar una cantidad parcial como si fuera el total. Definir una estrategia de recuento solo si se prioriza esa cifra.

## Observaciones de 3b para etapas posteriores

- Probar las plantillas en la matriz de clientes de correo (Gmail, Outlook y otros). La 3b ya incluye el fallback sRGB equivalente al token de marca para clientes sin `oklch`; se verificó el HTML real en Chromium.
- Conciliar detalles de iconografía, interlineado y alineación de menús/toasts de Radix/Sonner con los prototipos, conservando foco y teclado. La evidencia de 3b está en el informe visual del front; no afecta sus flujos y se presenta para aprobación visual en la puerta 9.

El [panorama vigente](architecture/backend.md) describe la arquitectura; los pendientes de esta sección se conservan acá.

## Cuando una pantalla use la pieza

- **2.** DateField, DateTimeField y TimeField no se pueden completar desde el teclado de un teléfono
- **3.** MoneyField cambia la moneda sola cuando el importe queda vacío o inválido, o después de un reset
- **6.** Los instantes en query o ruta no pasan por la regla UTC: un valor sin offset entra y termina en un 500
- **24.** Controles de shared/ui con blancos táctiles menores a 44 px y con zoom de iOS al enfocar
- **26.** Los seis campos con borrador ignoran los cambios del valor que vienen del padre (reset, «Ver lo nuevo»)
- **27.** NumberField y PercentField muestran un valor redondeado y envían otro
- **28.** PhoneField y TaxIdField quedan inválidos, y nunca vuelven a null, cuando la persona vacía un campo opcional

## Etapa 9 o descartar

- **7.** La cadena real de interceptores con auditoría compartida nunca se prueba contra la base
- **8.** El diff de auditoría enmascara por nombre de propiedad, no por tipo
- **16.** NoManualFormattingTests sigue sin ver la interpolación sin formato (`$"{monto}"`) ni con alineación
- **17.** SensitiveToStringLoggingTests da verde con contratos que sí filtran datos en ToString()
- **19.** VersionedContractTests asocia contratos y entidades por el nombre, y no ve un DELETE sin cuerpo
- **21.** Nadie verifica «sin any ni @ts-ignore», aunque la ficha dice que lo hacen tsc y oxlint
- **29.** Punto 17 incompleto: el contrato no tiene el caso 0.082/«8,2 %» con parseInput y el lector del front no lo lee
- **31.** El script de importación pasa cada secreto como argumento de línea de comandos
- **32.** Respuesta pública que cambia según Accept-Language sin `Vary`, y el If-None-Match no admite listas ni ETag débiles
- **34.** La metadata de un Error puede duplicar miembros RFC (status, title, type) en el JSON del ProblemDetails
- **35.** Una excepción o un 5xx después del commit libera la clave y el reintento duplica
- **36.** El replay repone `Location`, pero pierde los demás encabezados de la respuesta original
- **37.** El texto que entra por la query no se limpia: la búsqueda recibe invisibles y NFD sin normalizar
- **38.** MoneyJsonConverter acepta importes que ni el front ni numeric(19,4) pueden representar
- **39.** Al escribir, un DateTime Unspecified sale con Z y uno Local se convierte con la zona del servidor
- **41.** Los tres secretos de PostgreSQL de E2 no están documentados ni los revisa verificar.ps1
- **42.** La API tipada de DisplayFormatter cubre 5 de los 23 formatos: fecha civil, duración, relativo, enum, id fiscal y correo siguen solo en el despachador interno
- **44.** Culture.Create rechaza separadores de miles que son espacios (NBSP/NNBSP): sumar fr-FR, pt-PT, ru-RU o pl-PL rompe el arranque
- **45.** PhoneNumber rechaza números E.164 válidos de 7 dígitos
- **48.** Una carrera con ReleaseAsync convierte un reintento legítimo en 500
- **49.** Búsqueda y cursor van como constantes SQL: un plan y una compilación de EF por cada término o cursor
- **53.** Ningún test asegura que cada zona habilitada del catálogo (IANA 2026d) exista en el runtime
- **55.** El chequeo de double/float solo mira las subclases de Entity y deja afuera 12 de las 14 entidades mapeadas
- **56.** ErrorCodeTests no detecta claves huérfanas de ArquitecturaBase ni revisa ApiErrorCodes
- **57.** Las guardas de guardado y de filtros no ven SQL crudo ni transacciones ambientales
- **58.** Documentación que contradice al código: f.money() no existe y el httpClient no reintenta solo
- **59.** Un 2xx con cuerpo no JSON produce un SyntaxError que se reintenta y se traga sin aviso
- **60.** ProblemDetails está escrito a mano aunque ya existe en generated/, y declara la nulabilidad distinta
- **61.** La guarda de formato manual no detecta toLocaleTimeString, Date.parse, Date() sin new ni toPrecision
- **62.** formatEmail valida el hostname de new URL pero devuelve el dominio crudo, con ruta, puerto o query
- **63.** Un catálogo inconsistente hace lanzar a FormatProvider fuera de toda ErrorBoundary y la app queda en blanco
- **64.** Hooks compartidos sin test, y useMediaQuery no se resincroniza al cambiar la consulta
- **68.** El nombre accesible de CountrySelect reemplaza el rótulo del FormField (MultiSelect ya no existe: lo reemplazó el Picker, decisión 262)
- **69.** EmailField con type="email" altera y rechaza correos que el contrato acepta, y no normaliza a NFC
- **70.** TaxIdField oculta y da por inválido un tipo fiscal guardado que después se deshabilitó
- **74.** `mt_app` conserva `INSERT` y `UPDATE` sobre los once catálogos globales de `platform` (KAN-23 le sacó solo el `DELETE`), porque el seed de arranque (`ReferenceDataSeeder`) los sincroniza con ese rol (ADR 0052). Cerrarlo pide sembrar con `mt_owner` en el job del bundle y que el seed de arranque solo verifique. Dónde: `RestrictRuntimeReferenceAndAuditPrivileges`, `RuntimeRoleTableGrantsTests`.

## Queda afuera de la segunda parte de la base

Lo que trajeron los traspasos 15 a 18 y la segunda parte de la base mandó a otra etapa. Lo demás de esos traspasos ya está programado y vive en sus fichas. Nada de ArquitecturaBase pasó todavía su prueba integral.

- **El 500 se puede rastrear** (N10): el exportador OTLP y la alerta de 5xx van con la E10. La persona y la organización en el scope del log y la consola en JSON fuera de desarrollo ya están ([logs](rules/logs.md)).
- **El apagado del asistente** ([ADR 0064](decisions/0064-reglas-de-toda-la-ia.md) §8): el plazo de vaciado, lo no reservado y lo reservado sin empezar (KAN-120) de vuelta a pendiente y `Assistant.Turn.Interrupted`, con su texto en el chat. Va con el apagado de la B6 de la E10.
- **Dos versiones en WhatsApp** ([ADR 0060](decisions/0060-dos-versiones-conviven.md), con la B6 de la E10): un mensaje recibido de un tipo desconocido se guarda como «Otro», y una salida que esta versión no entiende vuelve a pendiente para otra copia, hasta 10 minutos ([WhatsApp](features/whatsapp.md)).
- **El número ambiguo por WhatsApp** (207, T9) y **la respuesta de Flow** (cinco fallas y un día) van con la E14.
- **La IA fuera del Inicio** ([ADR 0064](decisions/0064-reglas-de-toda-la-ia.md)): el canal, la transcripción, los documentos, armar, `ProposalTooLarge`, los topes de lectura y los hechos del negocio van con la E23 y la E25.
- **Sin Formularios, el asistente de WhatsApp anda** (B5): al programar la E23 y la E25, pedir las capacidades `forms.*` solo si un dueño instalado las declara.
- **Borrar con el ETag del listado** (resto de N28): hoy no aplica, porque las claves son al azar. Va en el adaptador de Azure (E10) y en la E18 si alguna clave fuera determinística.
- **Quitar WhatsApp** (H22): al sumar sus tablas en la E14 a la E25, la [guía de quitar](guides/quitar-whatsapp.md) las cuenta otra vez.
- **Para decidir antes de producción: la retención de las respuestas de formularios.** ArquitecturaBase la dejó para decidir antes de producción, y acá no está en ninguna hoja.

## Lo que vio la prueba integral de ArquitecturaBase

Las observaciones de su prueba integral, del 19 al 23/11 (traspaso 16, `05-prueba-integral.md`, y traspaso 18, `03-prueba-integral.md`, en `docs/plans/` de ArquitecturaBase), anotadas como riesgos para cuando se programe cada etapa: nada de esto es una decisión. El plan de cada etapa las nombra en su lista de control.

- **E12 y E13, catálogos:** la plantilla y la exportación nombran los campos igual (O14); la comparación de una revisión lista los cambios de las opciones antes de «Usar la revisión actual» (O15).
- **E14, el Flow:** la ayuda de un número pide la coma en español, con el patrón que nombra primero la coma (`[,.]`) y sin una coma antes de `]` o `}` en ningún texto fijo (O29, 207); un número ambiguo vuelve con su pregunta marcada y nombrada en el mensaje (O30); «1.500,5», con separador de miles, lo frena Meta con su propio mensaje en inglés, coherente con la ayuda «sin separador de miles» (O42); una respuesta de Flow que se pierde no la ve nadie (la persona ve «Respuesta enviada» y la sesión queda pendiente), así que del webhook se guarda lo necesario para diagnosticarla (O49).
- **Las listas dependientes en el Flow** (94, después del bloque): el tope de 200 de Meta es por valor del campo y para la lista de valores, nunca para el total del catálogo (O31).
- **E16 y E20, las listas según otra respuesta:** guardar un filtro sin elegir la respuesta se frena en la pantalla y marca solo el combo que falta (O16).
- **E18 · O21 · KAN-664 integrado.** [Visor y regresión de fechas](plans/traspasos/22/spec.md#visor-de-respuestas).
- **E20:** el cálculo en vivo lee los números con `parseDecimal` y la cultura de la cuenta, y no muestra resultado mientras la validación marque uno como ambiguo; «Enviada» usa la misma lectura (O19). A 1024 px, «Solo en la app» entra en su tarjeta (O18).
- **E21:** «Enviada» dice el estado que quedó después de las reglas, también «Por resolver» (O23).
- **E23:** una sugerencia hacia un formulario que publicó otra versión lo nombra y dice qué hacer (O20); una sugerencia armada antes de tomar la conversación y mandada después la rechaza el servidor con un 409 claro, que la pantalla no muestra como un resultado incierto (O32); un audio que el proveedor devuelve vacío no deja a la persona sin respuesta (allá queda sin derivar); y ante un pedido que junta un formulario y otra pregunta, el motor propone solo el formulario (154).
- **E25:** después de importar en un catálogo que propuso la IA, la cabecera muestra su estado sin recargar (O24); Meta no devuelve en la respuesta el archivo precargado en un Flow, así que la copia guardada cuenta antes del mínimo de la pregunta (O38); el resumen no dice dos veces el código y la opción que salen de la misma columna (O34); «Este comprobante ya se cargó» no se dice si el primero solo se propuso (O37 y O46); el banco de origen que se ve en el logo queda sin leer (O45). Un débito con monto negativo o cero queda marcado y no carga automáticamente cuando la pregunta exige `Amount` (O47, decisión 316). Lo que no tiene la forma de su validación ya lo decide la 277.
- **Toda la app:** después de cerrar un diálogo, el primer clic en otra fila o en el menú funciona (O2); al llegar al tope de caracteres, el campo lo dice (O26); un dato que falta dice «—», nunca «?» (O9); con la Api caída, recargar no deja «Cargando…» para siempre: a los segundos dice qué pasa y ofrece «Reintentar» (O40); en desarrollo, StrictMode lee dos veces y puede chocar con una cuota (O33), así que un «Hiciste demasiadas solicitudes» ahí se mira antes de culpar al código. En el ingreso, después de un código equivocado, escribir encima reemplaza lo de las casillas (O5, a confirmar con el teclado). A 320 px, el nombre largo de un área de un rol baja de renglón sin tapar su (i) (O11).
- **No aplican acá:** O4 (allá tampoco un administrador corrige el correo de otra cuenta; si se decide, llega en el traspaso 18), O6 («Arquitectura Base» se lee bien en el asunto), O8 y O12 (eran del panel de carpetas, que se fue), O25 (el front no valida con esquemas estrictos: los tipos salen del OpenAPI y `contracts:check` los compara), O27 (ya está en [configuración](despliegue/README.md), §4) y O28 (la [ADR 0043](decisions/0043-las-pantallas-dicen-si-hay-cuenta.md) ya lo resuelve así).

## Para después de la etapa base-de-la-12-segunda-parte

- **Borrar `LongDatePattern` de `Cultures`, del generador y de la respuesta de reference-data.** Queda sin uso desde la B10, y según la 0060 se borra en un despliegue posterior. Dónde: `scripts/datos-de-referencia/cultures.source.json`, `generar.mjs`, `Domain/ReferenceData/Culture.cs`, `CultureConfiguration.cs`, `ReferenceDataHttpResponse.cs` (spec, sección Datos) (B10).
- **`InvitationAcceptanceGuard` (aceptar una invitación con la sesión abierta), `InvitationFlowContext.SignInAsync` y `GoogleMethodLinker` (vincular Google desde Mi cuenta) todavía rechazan una cuenta bloqueada.** Después de la B4, quien entró con Google estando bloqueado no puede aceptar una invitación ni vincular Google hasta que termine el bloqueo. La spec nombra solo `GoogleAccountGuard` y `ExternalLoginService`; si el bloqueo por códigos frena también estos flujos con sesión es una decisión de producto que no está escrita. Dónde: `Application/Services/Invitations/InvitationAcceptanceGuard.cs:55`, `Api/RequestContext/InvitationFlowContext.cs:89`, `Application/Services/Identity/GoogleMethodLinker.cs:23` (B4).
- **El contexto del worker (`AssistantTurnWriter.ClaimAsync` / `ListMessagesAsync`) todavía hace `Enum.Parse` del rol y el estado: si una conversación ilegible recibe un turno nuevo, el claim lanza en vez de saltear lo que no conoce.** La 0064 §6 dice que la pestaña descarta lo que no conoce. Dónde: `Application/Modules/Assistant/Services/AssistantTurnWriter.cs` (ClaimAsync) y `AssistantTurnRequester.AdmitAsync`; spec, paso 15 (B14).
- **Que `importar-desde-arquitecturabase.ps1` también copie a user-secrets el ClientId de Google y la cuenta de Gmail (UserName y FromAddress).** Hoy copia solo los seis secretos; ahorraría pasos en I1. Dónde: `scripts/secretos/importar-desde-arquitecturabase.ps1` y `docs/operations/configuracion.md` §2 (B9).
- **Que `--clase` de `verificar.mjs` acepte el nombre corto de la clase, o avise si no corrió ningún test, en vez de «0 de 0 pasaron, 1 con error».** Dónde: `scripts/arneses/verificar.mjs` (planDe y el resumen de tests) (B14).
- **Ordenar la zona horaria de las empresas por la ciudad que se ve, no por su id IANA.** Hay que unir los datos de referencia en la cultura de quien pide. Dónde: `Infrastructure/Persistence/Readers/CompanyReader.cs` (SortMap, `timeZoneId`); pantalla Empresas (B17).
- **Que la columna «Atendió» de las conversaciones de la ficha de un contacto pueda ordenar por el nombre de quien atiende.** Hoy no puede: el módulo WhatsApp no lee identidad (IdentityStorageAccessTests). Haría falta un puerto del núcleo que ordene por el nombre de una cuenta, o guardar el nombre en el chat; las dos son decisiones de arquitectura. Dónde: `Infrastructure/Modules/WhatsApp/Persistence/WhatsAppContactReader.cs` (ConversationSort) y la tabla de conversaciones de WA-Contacto (B17).
- **Que la retención de 90 días de `identity.WhatsAppMessages` (la copia global de la entrada) tome el plazo de los chats de la plataforma o quede como técnica con su motivo en el inventario.** La B18 pide que cada plazo de negocio vaya a la configuración de su dueño, y la spec no dice cuál corresponde. Dónde: `Application/Modules/WhatsApp/Services/WhatsAppMessageRetentionService.cs` y `docs/operations/configuracion.md` (inventario 270) (B18).
- **Sumar «Ordenar por» en Plantillas y Equipos de WhatsApp, o confirmar que alcanza con el encabezado.** Esas pantallas no tienen FilterBar y su tablero no dibuja una barra. Dónde: `src/modules/whatsapp/templates/pages/TemplatesPage.tsx` y `src/modules/whatsapp/teams/pages/TeamsPage.tsx` (F12).
- **Ver si el aviso de un equipo («notice») ordena por un número o por un texto.** Hoy ordena como texto; si el back ordena por minutos, le corresponde `sortAs: "number"`. Dónde: `src/modules/whatsapp/teams/columns.tsx` y `WhatsAppTeamReader.cs` (SortMap) (F12).
- **Ordenar por columnas el uso del asistente (por día, por persona y el de Plataforma por organización).** `/api/organization/assistant/usage` pagina sin `sort`. Dónde: `src/modules/assistant/usage/AssistantUsageRows.tsx` y su reader en el back (F12).
- **Ordenar por columnas el catálogo de modelos del asistente.** `/api/platform/assistant/models` pagina sin `sort`. Dónde: `src/modules/assistant/settings/ModelCatalog.tsx` y su reader en el back (F12).
- **Ordenar por columnas los números de WhatsApp.** `/api/organization/whatsapp/numbers` pagina sin `sort`. Dónde: `src/modules/whatsapp/numbers/pages/NumbersPage.tsx` y su reader en el back (F12).
- **Ordenar los dominios de una organización por Estado y por TXT.** El SortMap de `TenantDomainReader` solo tiene `domain`. Dónde: `Infrastructure/Persistence/Readers/TenantDomainReader.cs` y `src/areas/platform/tenants/tabs/OrganizationDomainTab.tsx` (F12).
- **Darle al emisor de la app autenticadora de los operadores una clave propia, o tomarlo de «Nombre y correos», antes de borrar `Email:AppName`.** El emisor de TOTP todavía lo lee; si se borra la clave, cambia el nombre que ven los autenticadores nuevos. Dónde: `Infrastructure/Security/PlatformFactorSecrets.cs:54` y el inventario de `docs/operations/configuracion.md` (B18).
- **Que el artículo de ayuda «Administrar WhatsApp» le llegue también a quien entra a Configuración de WhatsApp solo con `settings.read`.** El artículo pide `whatsapp.manage`. Dónde: `Infrastructure/Modules/Assistant/Help/Articles/index.json` (`whatsapp.admin`) (integración).
- **Sumar `dailyResetTimeZoneId` a los estados del asistente de la galería vieja de la 8b.** Si se vuelve a capturar, el cupo agotado se formatea en la zona por defecto. Dónde: `scripts/capturas/etapa-8b.json` (front) (integración).
- **Poner al día los selectores de la suite «E2E completo» después de la base 2.** El E2E real de la puerta se corrigió en `2ba6f0c9`: el ⋮ de una fila se busca en su pestaña y Legales se lee en su tabla. Varios `e2e-completo-*.mjs` todavía usan esos selectores viejos. Lo que se elige en el Picker ya está al día (`markOption`, en `scripts/e2e-pieza.mjs`), sin correr con el servidor real. No es parte de la puerta. Dónde: los `e2e-completo-*.mjs` del front (puerta).
- **Con la clave propia, que la falla del proveedor en el hilo del asistente le sume a quien puede configurar un enlace «Revisar configuración»,** como el de «Sin configurar»: por ejemplo, el Dueño ve «El proveedor rechazó la clave. Reemplazala.» y el enlace lo lleva a la configuración del asistente. Es de producto: se le pregunta al usuario y se dibuja antes, porque los tableros `Asistente-Org`, `-Personal` y `-Plat` tienen una sola falla en el hilo. Dónde: `src/modules/assistant/components/AssistantThread.tsx` y `errors.ts` (puerta, 0064 §7).
- **La lista del catálogo de modelos de Plataforma redondea una tarifa de 0,125 a «US$ 0,13», y el editor dice «US$ 0,125».** La lista usa la columna de moneda común (`type: "money"`), que formatea con los decimales de la moneda. Dónde: `src/modules/assistant/settings/ModelCatalog.tsx` (front) (puerta).
- **En `M-WA-Config-Base2`, la (i) del plazo de los chats se abre hacia arriba y tapa el título; el tablero la abre hacia abajo.** Dónde: `src/modules/whatsapp/settings/pages/WhatsAppSettingsPage.tsx` (front) (puerta).

## Para después de la etapa costuras-de-modulos

- **El E2E real y el recorrido de siempre, sin casos nuevos, corren al cierre del bloque E12–E25, en la prueba integral** (decisión del usuario del 2026-11-27, «puerta mínima por etapa»). En el corte de la etapa se cortaban en el Asistente (attachments.five-six y E8B-20-2, por `ContextTooLarge`), que arregló 77155ea9; el E2E de la puerta de acciones ya lo pasó. Dónde: `scripts/test-e2e-real-assistant.mjs` y `scripts/recorrido-usuario.mjs` (front) (puerta).
- **`WhatsAppModulePolicy` (trabajos sin sesión: la cola de entrada, el aviso de espera y, desde KAN-57, el webhook) no mira el apagado de emergencia de configuración (`FeatureManagement:whatsapp=false`), que `FeatureService` sí mira. Con el apagado puesto, esos trabajos siguen corriendo si hay una fila vigente.** La regla dice que el apagado de emergencia manda sobre todo, y es uno de los escenarios que tiene que probar el revisor. Ya pasaba antes de B2 y la spec no lo pide. Dónde: `src/ArquitecturaBaseMultitenant.Application/Modules/WhatsApp/Services/WhatsAppModulePolicy.cs`; `docs/rules/modulos-habilitados.md` (Configuración / apagado de emergencia) (B2).

## Para después de la etapa acciones-del-asistente

- **El E2E real, el recorrido y la galería de la etapa corren al cierre del bloque E12–E25, en la prueba integral** (decisión del usuario del 2026-11-27, «puerta mínima por etapa»). El E2E («Invitar usuario» con «Ya se guardó») pasó en el corte de la puerta; el recorrido se cortaba en ACC-08 a 1440, porque el paso cerraba el navegador antes de la captura, y el script ya está arreglado (2084389b), sin correr: faltan ACC-08, ACC-09 y todo a 390. Dónde: `scripts/test-e2e-real-acciones.mjs` y `scripts/recorrido-usuario-acciones.mjs` (front) (puerta).
- **A los tableros de las acciones del asistente les falta la tarjeta mientras lee y la de error con «Reintentar»:** la galería las capturó sin tablero con el que compararlas. Dónde: el lienzo, página de las acciones (v179) (puerta).
- **`read_action` no lleva página ni el valor del campo del que depende (`DependsOn`): las opciones de un Choice vienen solo en la primera página de 20, sin poder pedir, por ejemplo, los roles de la empresa elegida.** La ADR 0068 §7 dice «20 por página y con búsqueda», y `companyRoles` depende de `company`. Dónde: `docs/plans/formularios/acciones-del-asistente.md` §Contrato; `AssistantActionTools.ReadAsync` (B4).
- **Los campos de una fila de un Items llegan al modelo con su nombre como rótulo: no hay clave `Action.<id>@<versión>.Field.<item>.<campo>`.** Ninguna acción de hoy usa Items. Dónde: `AssistantActionTools.Describe`; `Application/Resources/ActionTexts.cs` (B4).
- **Contarle al modelo cómo se escriben las operaciones de un Choices al editar (`{op, value}`) en la descripción de `propose_action` o `read_action`.** Hoy está solo en `docs/features/asistente.md`. Dónde: `AssistantActionTools.cs` y `Modules/Assistant/Resources/Assistant.resx` (B6).
- **`IAssistantActionSource.ListChoicesAsync` no recibe la cultura: los nombres que `read_action` da al modelo salen en la cultura del hilo del worker.** Igual resuelve, porque la fuente acepta el nombre neutro y el código. Dónde: `AssistantActionTools.cs` (ReadAsync) e `IAssistantActionSource.cs` (B7).
- **Que la cobertura falle si una acción con confirmation `dialog` tiene un adaptador sin Dialog, o al revés.** Dónde: `src/shared/assistant-actions/coverage.test.ts` del front (F5).
- **Que el motivo de «Revisá» diga los nombres parecidos, como el tablero («Hay dos roles parecidos: Ventas y Ventas mayoristas.»).** Pide que la duda lleve parámetros: cambio de contrato en las fuentes y la tarjeta. Dónde: tableros Asistente-Org-Acciones y Usuarios-Invitar-Propuesta; `OrganizationUserActionSource`, `RoleActionSource`, `AssistantActionCard` (integración).
- **En M-Confirmar-Propuesta el tablero pone «Dar de baja» a la izquierda; la confirmación de siempre lo pone a la derecha. La lista de Roles del teléfono es la de tarjetas (263), no la del tablero.** Son piezas compartidas anteriores; cambiarlas toca todas las confirmaciones y listas (integración).

## Para después de la etapa 12-catalogos

- **Pasar `identity.json` al formato de respuestas grabadas, o dejarlo fuera de `examples/`, y sacar la excepción `fragmentExamples` de `check-contracts.mjs`.** Son trozos de pedidos, no respuestas de una corrida real. Dónde: `docs/contracts/examples/identity.json`, `IdentityContractContributor.cs` y `F/scripts/check-contracts.mjs` (F2).
- **Extender a los readers de WhatsApp y del Asistente el control de índices trigram (`ModuleSearches`).** Sus `ApplySearch` no tienen control de índice. Dónde: `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Persistence/SearchIndexTests.cs` (B2).
- **Nombrar `EditableTable` junto a `DataTable` y `List` donde se dice que «una tabla es DataTable o List».** Dónde: `F/src/shared/ui/ui-usage.test.ts` (comentario de la línea 7) y `docs/rules/pantallas-y-ui.md` del front (F4).
- **En el listado, `optionsCount` de un catálogo de miembros sigue en null; el plan pedía contar los que cumplen los filtros.** Choca con el orden por `optionsCount` en SQL y suma una consulta por fila. Dónde: `FormCatalogReader` y `FormCatalogService.ListAsync` (B4).
- **La validación del cliente marca el código repetido en las dos opciones; el tablero y el back, solo en la posterior.** Dónde: `F/src/modules/forms/hooks/useCatalogEditor.ts` (`rowErrors`), estado «Código repetido» de FRM-Catalogo-Opciones (F6).
- **Dibujar los estados que el tablero no trae: la grilla de pegar de un catálogo tipado, cada lista vacía de la revisión y «Aplicar» sin filas con error.** Dónde: tablero FRM-Catalogo-Importar (F7).
- **El motivo `ChannelUnavailable` dice «WhatsApp no está disponible.» y el tablero FRM-Catalogo-Contactos («Sin WhatsApp») dice «La organización no tiene WhatsApp.».** Dónde: `F/src/modules/forms/locales/{es,en}/enums.json` (F8).
- **Que la búsqueda de opciones use el índice de trigramas `IX_FormCatalogItems_Search_*`.** Hoy recorre el índice por catálogo (hasta 10.000 entradas) y filtra; anda, pero se puede notar con más carga. Dónde: `FormCatalogReader.ListItemsAsync` y `FormCatalogVolumeTests.cs` (B8).
- **`IsAvailableLinkAsync` deja pasar `business.forms.catalogs` con `forms` apagado.** Nada produce ese enlace todavía; si alguna herramienta lo hace, mirar también la feature. Dónde: `AssistantConversationPolicy.cs` (B10).
- **Que `Assistant.Action.Doubt.Similar` traiga los nombres de las opciones parecidas («Hay dos opciones parecidas: Venta nueva y Venta mayorista.»), como el tablero.** Dónde: `AssistantProposalValueResponse` y `useAssistantProposalDoubtReasons`; tablero FRM-Catalogo-Opciones-Propuesta (F9).
- **`FormCatalogImportAddedRow` no trae `detail`, y FRM-Catalogo-Importar muestra «Detalle» en Altas.** Dónde: el contrato de imports/previews y la revisión de `ImportDialog` (F7).
- **La fuente Contactos no publica su definición (`GET sources/contacts`); el front fija sus columnas con versión 1.** Si la versión sube en el back, hay que alinearla. Dónde: `F/src/modules/forms/hooks/useCatalogFilters.ts` (`contactsSource`) (F8).
- **Las «Opciones» de un catálogo en el teléfono no siguen el tablero M-FRM-Catalogo.** Falta el título gris con el enlace «Agregar opción» (`Section` con `action`) y la tarjeta; Exportar, la plantilla, «Ordenar por…» y los códigos que faltan van a la hoja del ⋮ de la barra, junto a «Dar de baja el catálogo», también para quien solo lee, y los botones sm quedan de 32 px. Hay que mover el estado del diálogo de ordenar y de las descargas de `OptionsSection` a la página, un rearmado grande del teléfono. Pregunta de producto: el tablero no tiene «Buscar opción», y un catálogo puede tener 1.200 opciones; recomiendo conservar la búsqueda en el teléfono. Dónde: `F/src/modules/forms/components/catalog/OptionsSection.tsx` y `CatalogEditorPage.tsx` (`moreActions`) (revisión).
- **La revisión de importar copia la respuesta del servidor a `useState`, que datos-y-api prohíbe.** Va leer la vista previa con `useQuery`, con una clave por archivo, modo, versión y página, `keepPreviousData`, sin refetch al volver a la pestaña ni reintentos, y el «primer tab» y los rechazos derivados del estado de la consulta. Con una mutación, TanStack vacía `data` al volver a pedir, así que «refreshing» necesita la copia; pasarlo a una consulta que sube un archivo de hasta 10 MiB es un rearmado de `useCatalogImport` con riesgo. Dónde: `F/src/modules/forms/hooks/useCatalogImport.ts:65` y `:97` (revisión).
- **El valor de una opción de un catálogo de fecha se escribe en un `Input` de texto, no en `DateField`.** Va `DateField` en el modal y en la celda, convirtiendo entre el borrador (texto en la región) y el ISO de `DateField` sin perder lo escrito a medias; hay que decidir cómo conservar una fecha inválida a medio escribir y qué error se ve. Dónde: `F/src/modules/forms/components/catalog/OptionsDialog.tsx` (valor tipado) y `OptionsSection.tsx` (columna `value`) (revisión).
- **`formatDecimalText` no tiene casos en `format-cases.json`.** Van casos `decimalText` (es-AR, en-US, 18 dígitos) en el contrato y en el `DisplayFormatter` del back: hoy solo lo prueba `formatters.test.ts` del front, y la paridad pide que el back lo formatee igual (E14 o la exportación). Dónde: `docs/contracts/format-cases.json` y `DisplayFormatter` (revisión).
- **El nombre y la descripción con `maxLength` cortan en silencio un texto pegado más largo, y no avisan que se llegó al tope.** Va un contador o aviso de tope en `Input` y `Textarea` con `maxLength`. No es solo de la E12: es la convención de toda la app, Roles incluida (`RoleEditorPage`), y cambiarla es transversal. Dónde: `F/src/shared/ui/input.tsx`, `textarea.tsx` y `FormField` (revisión).
- **La renovación de la barrera atrapa solo `NpgsqlException` y `TimeoutException`.** Otra excepción deja `_renewal` con error, y `DisposeAsync` la relanza en `await _renewal` antes de soltar la barrera: la barrera queda hasta vencer y el pedido responde 500. Es poco probable, porque Npgsql envuelve casi todo en `NpgsqlException`. Recomiendo que `DisposeAsync` no dependa de cómo terminó la renovación. Dónde: `FormWorkLeaseStore.Lease.RenewAsync` (última revisión).
- **Para probar a mano en la prueba integral del bloque:** Para probar a mano: con un número real conectado a Meta, un contacto nuevo que escribe sin nombre toma el nombre de su perfil de WhatsApp (C14). La spec lo deja para la I1 de la 10. El E2E lo prueba solo con el webhook firmado de la fixture.
- **Para probar a mano en la prueba integral del bloque:** La suite de integración del back no corrió acá, como pide el paso: ya corrió completa en la revisión del código listo (fase 2 de etapa.js). Lo que rompan los arreglos lo encuentran el E2E y el recorrido.
- **Para probar a mano en la prueba integral del bloque:** contracts:check solo compara el esquema TypeScript generado y los ejemplos exportados contra el OpenAPI del front. No prueba la conducta de las rutas, que queda para el E2E real.

## Verificación de la etapa 12-catalogos

Lo que recorre la verificación de esta etapa, el segundo hito, después del código listo ([conducir una etapa](guides/conducir-una-etapa.md)). La conducta está en la ficha [Formularios](features/formularios.md#catálogos). **Se recorre en la prueba integral del cierre de la E12 a la E25, no antes** (decisión 313 de la [hoja de ruta de formularios](plans/formularios/hoja-de-ruta.md), del 2026-12-07, por el cupo de la semana); de la segunda pasada del 2026-11-28 faltan 3 casos de la galería, un paso del recorrido a 390 y 24 de las 64 diferencias con el tablero.

- **E2E real** (`F/scripts/test-e2e-real-forms.mjs`, nuevo, con sus casos en `test-e2e-real.test.mjs`): los cinco casos, habilitando antes `forms` en la organización:
  1. **a mano:** «Proveedores» pegando desde una planilla, y «Recargo por zona», decimal, con el valor en su columna;
  2. **carga de una vez:** importar una planilla real de unas 1.000 filas, con algunas bajas, y exportarla de nuevo sin diferencias;
  3. **miembros:** un catálogo con filtros y su vista previa con una persona de ejemplo, vacío y con opciones, con «Sin incluir a quien lo recibe»;
  4. **contactos:** un catálogo de los contactos de Clientes, filtrado por etiqueta, sin teléfonos a la vista; un contacto nuevo que escribe sin nombre aparece con el de su perfil;
  5. **volumen:** 10.000 opciones: buscar, guardar una y exportar, con EXPLAIN.
- **Recorrido** (`F/scripts/recorrido-usuario-forms.mjs`, nuevo): `armar-un-catalogo` y `catalogo-con-filtros`.
- **Galería** (`F/scripts/capturas/etapa-12.json`), a 1440, 390 y 320: los tableros de la etapa: `FRM-Catalogos` y `M-FRM-Catalogos`, `FRM-Catalogo` y `M-FRM-Catalogo`, `FRM-Catalogo-Filtros`, `FRM-Catalogo-Contactos`, `FRM-Catalogo-Importar`, `FRM-Catalogo-Opciones` y `M-FRM-Catalogo-Opciones`, y `FRM-Catalogo-Ordenar` con su teléfono (sin `FRM-Catalogo-Nuevo` ni `FRM-Catalogo-Tipo`, que se fueron), y la propuesta con su teléfono.
- El retiro del módulo no se prueba en esta etapa (C13).

## Para después de la etapa arreglos-revision

Vienen de la sección «Para después» del plan, que se retiró con el código listo del 2026-11-28 (el detalle de cada hallazgo, en `.local/antigravity/verificacion/00-verificacion.md`, fuera de git), y de la revisión y los arreglos de la etapa:
- **Escala, antes de pasar de unas 50 organizaciones:** Legal sin caché en cada pedido (T03-01), el Outbox secuencial sin señal (el resto de T03-03), los sondeos del front (T09-04, T04-17), la cola de entrada (T03-10) y los índices (T03-13).
- **Meta:** un primer país sin tarifa (T05-06).
- **El PIN del número de Plataforma que se crea desde la configuración:** `WhatsAppChannel.Disconnect` ya conserva el PIN (KAN-287). Queda que el número de Plataforma que se crea desde la configuración tampoco tiene PIN. Hay que decidir si se le pide el PIN a quien lo conecta. Dónde: `WhatsAppChannelBootstrapService` (KAN-42).
- **Meta en la respuesta de conectar y desconectar:** la suscripción y la baja de la WABA van después del commit, pero suman la latencia de Meta a la respuesta; sacarla pide una cola o un trabajo de fondo. Dónde: `WhatsAppNumberService.ConnectAsync` y `DisconnectAsync`, `PlatformWhatsAppNumberService.ConnectAsync` (KAN-107).
- **Decisión de producto:** reconectar un número sin empresa lo deja atendiendo a toda la organización, aunque antes atendiera a una empresa. Dónde: `WhatsAppChannel.Reconnect` (KAN-42).
- **Una difusión cancelada justo cuando sale un mensaje:** el que ya pasó el control al mandar todavía sale; la ventana es de milisegundos. Dónde: `WhatsAppCloudClient` (Tanda 17-Back, segunda ronda del #36).
- **Un `TokenInvalid` tardío puede marcar para reconectar un número ya reconectado:** el del outbox y el del estado 0/190 del webhook. Hace falta que `OutboxDeliveryReceipt` lleve una marca de la credencial usada (por ejemplo, un hash del `EncryptedToken`) para comparar, como ya hace la sincronización de plantillas. Dónde: `OutboxDeliveryReceipt` y `WhatsAppChannelUsageWriter` (Tanda 17-Back, segunda ronda del #36).
- **La restricción que termina borra la falta de pago:** `ApplyPayment` la ignora mientras hay una restricción. Se corrige sola con el próximo envío rechazado o con «Comprobar». Dónde: `WhatsAppChannel.ApplyPayment` (Tanda 17-Back, segunda ronda del #36).
- **Una consulta por clave primaria por cada mensaje de difusión al mandar:** medirla si se sube el ritmo. Dónde: `WhatsAppCloudClient` (Tanda 17-Back, segunda ronda del #36).
- **Una pausa con un plan viejo:** `ApplyAsync` puede pausar una difusión con lo que vio antes del lock, si el número se recuperó en el medio, y después hay que reanudarla a mano. `WithdrawAsync` ya vuelve a mirar la regla bajo el lock. Dónde: `WhatsAppBroadcastDispatchService.ApplyAsync` (Tanda 17-Back, tercera ronda del #36, CodeRabbit 4774410653).
- **Mensajes atados a un número bloqueado:** lo encolado en un número bloqueado queda postergado aunque la difusión siga por otro número sano, y no se mueve; esos destinatarios figuran como enviados y la difusión no se pausa. Dónde: `WhatsAppBroadcastDispatchService` y `WhatsAppCloudClient` (Tanda 17-Back, tercera ronda del #36, CodeRabbit 4774410665).
- **El freno que muestra el detalle de una pausa:** si lo que frena hoy es la aprobación de la plantilla en otra cuenta, el detalle sigue mostrando el número y el motivo guardados, y «Reanudar» falla por la plantilla. Dónde: `WhatsAppBroadcastService` (Tanda 17-Back, tercera ronda del #36, CodeRabbit 4774410677).
- **Pantallas:** el hilo de más de 100 mensajes (T04-10, T09-03), los avisos pegados del chat (T04-15), el Bot que guarda con la versión viva (T09-02), el asistente con `DailyReached` (T04-16) y la `Idempotency-Key` de Catálogos después de un 400 (T09-06).
- **Módulos:** el resto de T01-02 (falta el retiro de prueba de WhatsApp con la guía nueva; sin el Asistente, la proyección de permisos de empresa y, con los dos módulos afuera, el control de `ModuleLimitArchitectureTests` se quedan sin caso) y los pares Organización y Plataforma de bots, números y plantillas de WhatsApp (el resto de T01-03: las conversaciones y los equipos ya comparten editor desde KAN-61).
- **Lo que KAN-82 no suelta:** si después de suspender una cuenta falla la liberación de sus chats tomados (en una organización o al leer sus organizaciones), queda en el log, la suspensión responde bien igual y no se reintenta (el chat se pasa a mano); y una cuenta con la baja pedida conserva sus chats tomados hasta que la baja se ejecuta. Dónde: `WhatsAppAccountSuspensionObserver` y `WhatsAppAccountDeletionParticipant.OnRequestedAsync` (revisión de la auditoría KAN).
- **Bajos:** los de la verificación que ninguna tarea arregla de paso.
- **Decisiones de producto pendientes:** una WABA en dos organizaciones (T02-09), una conversación guardada que nombra a alguien dado de baja (T06-10), el tope del asistente en Personal antes de prenderlo (T06-04), la escala de escritorio al 75 % (T09-11) y el arnés de punteros (T01-08).
- **Que el conductor no lance una tarea del plan que ya está tomando otra sesión en main.** B1 la programaron a la vez un carril y la sesión de KAN-12, y la copia del carril quedó con dos commits que no se pueden entregar (con B2 y B3 pasó lo mismo). Dónde: `scripts/arneses/carril.mjs` o el workflow `etapa.js`: mirar `git log --grep "Tarea: <plan>/<id>"` y los cambios sin commitear de main antes de lanzar y antes de entregar (B1).
- **`RemoveByAccountAndPhoneAsync` sigue cambiando `app.tenant_id` con `set_config` dentro de la transacción de quitar un teléfono, porque no hay una forma limpia dentro de las reglas sin perder algo** (revisado en KAN-13). Entra al espacio personal y a cada organización vinculada, lee `tenant.WhatsAppChats` por SQL y deja la auditoría del vínculo en cada parte. No va con `ITenantScope.Enter`: quitar el teléfono corre en la única transacción de identidad, con la cuenta bloqueada, y `TenantContext` rechaza entrar con la transacción abierta; ningún alcance ve a la vez los vínculos de la persona y los chats de las organizaciones (el vínculo no guarda el número del cliente), y el interceptor de auditoría rechaza una entidad de otra parte. Está acotado: `set_config(…, true)` vale solo para esa transacción, la RLS sigue forzada (cada paso ve solo las filas de la parte en la que entró), las organizaciones salen de los vínculos de la propia persona y el método restaura `app.tenant_id` al salir; [guardado](rules/guardado.md) ya lo declara y lo prueba `WhatsAppPhoneLinkObserverTests`. Las dos salidas, para decidir: escribirlo como excepción en [multitenancy](rules/multitenancy.md), o guardar el número en el vínculo (columna nueva, que se lee un despliegue antes de escribirse) y borrar los vínculos después del commit con un trabajo de fondo por organización, que pierde la atomicidad con la baja del teléfono. Dónde: `src/ArquitecturaBaseMultitenant.Infrastructure/Modules/WhatsApp/Persistence/WhatsAppConversationLinkRepository.cs` (commit 2b4b7db7); `docs/rules/multitenancy.md` (B3).
- **Revisar el nombre `SpreadsheetScanner`.** El plan pedía un sufijo de la lista cerrada de capas-y-flujo, y «Scanner» no está; ningún test lo controla en Infrastructure. Dónde: `src/ArquitecturaBaseMultitenant.Infrastructure/Spreadsheets/SpreadsheetScanner.cs`; `docs/rules/capas-y-flujo.md` (B2).
- **Un PDF con un stream `LZWDecode` o `Crypt`, o con un filtro que el medidor no conoce, se rechaza como `Assistant.Provider.ContextTooLarge` aunque sea chico.** La persona lee «demasiado grande» por un archivo chico; hay que ver si esos filtros se cuentan por su largo crudo o si el rechazo se queda así a propósito. Dónde: `src/ArquitecturaBaseMultitenant.Infrastructure/Modules/Assistant/AssistantTurnContextGuard.Pdf.cs` (`PdfFilter.Unsupported`) (B7).
- **Que el armado de los datos del pendiente deje de comparar el de WhatsApp con los textos fijos `"whatsapp"` y `"numberPaymentMissing"` (y los otros tres), o que un test de contrato compruebe que siguen iguales a las constantes del módulo.** El núcleo no puede referenciar el módulo y copia los textos a mano: si el módulo renombra `Area` o `Kind`, `org_pending` vuelve a cortar el turno con `QuickQueryNotAvailable` sin que falle ningún build. Dónde: `src/ArquitecturaBaseMultitenant.Application/Modules/Assistant/Tools/AssistantToolDataBuilder.cs:99` (B8; antes `OrganizationPendingTool`, que KAN-335 borró).
- **Que los contratos generados dejen de aparecer como modificados después de cada build:** `docs/contracts/*.json text eol=lf` en `.gitattributes`, o que el generador escriba con el fin de línea del repo. Con `core.autocrlf=true`, el build reescribe `assistant-actions.json` y `openapi.json` con LF sin cambio de contenido; eso frena `carril.mjs preparar` y confunde a las sesiones sobre de quién son esos cambios. Dónde: `.gitattributes` y el generador de `docs/contracts` (B11).
- **Tomar, Responder y Mandar plantilla en un chat de la organización no toman el lock de la persona ni vuelven a mirar adentro de la transacción si quien toma puede atender esa bandeja; «Transferir» sí, desde 6c563251.** Es la misma carrera de B12: si en ese momento se edita el rol o se suspende a la persona, el observador no encuentra chats que liberar y enseguida el Take confirma. La ventana es corta. No es un arreglo chico: el lock va antes de `GetForUpdateAsync` en los tres caminos (después invierte el orden contra Transferir y puede trabar las dos transacciones), suma un lock a cada envío y hay que elegir qué error ve la persona. Dónde: `src/ArquitecturaBaseMultitenant.Application/Modules/WhatsApp/Services/WhatsAppConversationService.cs` (`TakeAsync`, `SendAsync`, `SendTemplateAsync` y el `TakeAsync` privado); también `WhatsAppAccountDataRemover.ForgetOrganizationAuthorAsync`, que libera chats sin `LockAssigneesAsync` (última revisión).
- **La búsqueda bajo la RLS no usa los índices de trigramas:** el `LIKE` sobre `f_unaccent(lower("Name"))` no es *leakproof*, así que con la política activa PostgreSQL no lo lleva a `IX_PublicPages_Search_Name` y cada búsqueda del directorio recorre toda `public_site.PublicPages` (89,5 ms y 200.001 filas con 200.000 fichas; sin RLS, una fila por el índice). Lo mismo pasa con los `IX_*_Search_*` de las tablas `tenant`, aunque ahí el recorrido queda acotado a las filas de la organización. Dónde: `Infrastructure/Persistence/Readers/DirectoryReader.cs`, `ApplySearch` en `Persistence/Extensions/QueryableExtensions.cs` y la migración `20261007144408_PublicDirectoryIndexes` (Tanda 11A-A, KAN-123; ticket KAN-277, descartado el 2026-12-05 hasta que una medición real lo pida: 163 ms con 200.000 fichas, y el arreglo es una excepción `SECURITY DEFINER` a la RLS).
- **Índices por `StorageKey` para la limpieza del asistente:** `(TenantId, StorageKey)` en `tenant."AssistantAttachments"` y `(StorageKey)` en `platform."PlatformAssistantAttachments"`; hoy `AssistantRetentionRepository.ListReferencedStorageKeysAsync` recorre los adjuntos de cada organización (Tanda 11A-A, KAN-18).
- **Un índice parcial, creado con `CONCURRENTLY`, para el `NOT EXISTS` de la reserva de la cola de entrada** (KAN-187): `ClaimNextAsync` busca, por cada candidata, otra entrada o eco sin procesar del mismo contacto en el mismo número, y hoy lo resuelve con `IX_WhatsAppMessages_ContactId`, que recorre todas las filas del contacto, también las ya procesadas, que se conservan para deduplicar. Va un índice sobre `identity."WhatsAppMessages"` (`PhoneNumberId`, `ContactId`, `ReceivedAtUtc`, `OccurredAtUtc`, `Id`) con el filtro `"ProcessedAtUtc" IS NULL AND "NextAttemptAtUtc" IS NOT NULL`, en una migración con `CREATE INDEX CONCURRENTLY` sin transacción ([migración](guides/migracion.md)). Dónde: `src/ArquitecturaBaseMultitenant.Infrastructure/Modules/WhatsApp/Persistence/WhatsAppMessageRepository.cs` (`ClaimNextAsync`) y `WhatsAppMessageConfiguration.cs`.
- **Anotar en `docs/rules/tests.md` la convención de `ManualJobsFixture` y `ManualJobsGroup`** (un host sin trabajos de fondo para las pruebas que corren a mano un worker que barre toda la base), y revisar si otras pruebas que hacen eso sobre la `ApiFactory` compartida tienen el mismo riesgo que KAN-275 (Tanda 11A-A).
- **El filtro de contactos por etiqueta no tiene índice bajo la RLS:** con `FORCE ROW LEVEL SECURITY`, PostgreSQL lleva al índice solo las condiciones *leakproof*, y ni `&&` sobre arreglos ni un GIN de expresión lo son; un GIN en minúsculas para `Tags` no se usaría nunca con `mt_app` (por eso KAN-118 lo sacó). Hoy el filtro queda acotado por `(TenantId, …)` y descarta en memoria del plan: 20 ms con 20.000 contactos de una organización (medido el 2026-12-05). Además compara con `tag.ToLower()`, así que el GIN de `Tags` tampoco le serviría sin la RLS. Si hace falta que escale, la salida que sirve con la RLS es una tabla de etiquetas normalizada con un B-tree `(TenantId, TagLower, CustomerId)`, agregada en un despliegue y usada en el siguiente. Dónde: `WhatsAppContactReader.ListStructuredAsync` (Tanda 11A-B, KAN-118; ticket KAN-277).

## Verificación de la etapa arreglos-revision

Lo que recorre la verificación de esta etapa, el segundo hito, después del código listo ([conducir una etapa](guides/conducir-una-etapa.md)). Viene del plan, que era también su spec y se retiró con el código listo del 2026-11-28; lo que trajo está en las fichas de [Identidad](features/identidad.md), [WhatsApp](features/whatsapp.md), [Organizaciones](features/organizaciones.md) y [Asistente](features/asistente.md). **Se recorre en la prueba integral del cierre de la E12 a la E25, no antes** (decisión 313 de la [hoja de ruta de formularios](plans/formularios/hoja-de-ruta.md), del 2026-12-07).

**El código listo** (2026-11-28):

| Paso | Resultado |
| --- | --- |
| Back: build y tests enteros, con Docker (copia de `638371b7`) | Build sin advertencias; 4364 de 4367: dos vencimientos por carga que pasan solos y tres fallas reales a los arreglos: `InvitedLoginCodeTests` (68449e94), `RouteIsolationMatrixTests` (el `transfer` respondía 400 a un id ajeno) y `ValidationMessageTests`, que viene de 95972ccf y queda en «Para después» |
| Front: build, lint y tests enteros (copia de `5c9fb39b`) | Build y lint en verde (las 11 advertencias que ya estaban); 4171 de 4171, con lo que venció por carga repetido solo; `contracts:check`, en verde después de los arreglos |
| Revisión | 41 revisores y los tests enteros: 24 hallazgos (7 repetidos juntados). Back: 15 arreglados y 7 descartados de 23; front: 1 descartado. La última revisión dejó 1 al backlog |
| Contrato | `WhatsAppChatMessageResponse` suma `sentFromPhone` (boolean, no requerido, false por defecto; opcional en el front), y `POST /api/organization/whatsapp/phone-imports` declara el 429 `WhatsApp.PhoneImport.DailyLimit`, con `retryAfter` y `Retry-After`, y el 400 `WhatsApp.PhoneImport.TooManyInvitations` |

- **Galería:** suma solo el chat con un mensaje «Enviado desde el celular» (F3), contra el tablero del chat de siempre: el texto va donde va el autor.
- **E2E real y recorrido de las áreas tocadas:**
  - el ingreso y las dos altas;
  - la importación de contactos con su ejemplo;
  - un chat de WhatsApp con su vínculo en «Mensajes»;
  - una difusión;
  - un turno del asistente con un PDF;
  - el editor de catálogos con dos páginas editadas;
  - «Cargar teléfonos» pasado el tope;
  - un eco desde el celular por el webhook de prueba;
  - la respuesta a una plantilla de un operador;
  - suspender a alguien con chats tomados.
- **A mano:** un eco real desde la app del celular, cuando haya un número en coexistencia (la I1 de la 10). El ingreso con Google lo cubren los tests de integración.
- **Para la I1 de la 10:** el eco real de la B10; los ajustes de despliegue están en la B7 de su [plan](plans/despliegue/10-despliegue/plan.md).

## Para después de la etapa 13-campos

- **Para probar en la prueba integral del bloque:** los tres pasos de Catálogos (FRM-01 a FRM-03) a 390 no corrieron en la verificación: el recorrido entero se cortó antes, en E11-09 y después en B12B-12. Con el recorrido por etapa alcanza `node scripts/recorrido-usuario.mjs --no-build --width=390 --etapa=13-campos`. Es lo que falta de KAN-261 y va al cerrar KAN-260. El arreglo del front que lo frenaba (en el teléfono, «Agregar condición» no se apagaba mientras cargaban las columnas de `sources/members` y FRM-02 se pasaba de tiempo en la pieza «Columna») ya entró con KAN-261.
- **B12B-12 a 390 («Una invitación en cada estado de entrega»):** se pasó de tiempo en un clic (`locator.click`, 30 s) en la repetición del 2026-11-28; a 1440 pasa. Mirarlo en la prueba integral del bloque, que corre el recorrido entero. Dónde: `F/scripts/recorrido-usuario-base12b.mjs`.
- **Para probar a mano:** la entrega por Meta Cloud (estado delivered) de WhatsApp, y el CUIT en la descripción de WhatsApp (FRM-07) en un teléfono real. El E2E lo comprueba con el canal privado de Testing y el teléfono de la fixture.
- **Exportar un catálogo con muchas fuentes:** cada fuente «De un catálogo» cuesta hasta tres lecturas, más las tandas de la fuente entera si pasa el umbral; con 20 fuentes conviene una consulta para todas. Lo mismo al aplicar una importación con muchas fuentes grandes, que lee hasta 20 × 11 tandas dentro de la transacción (acotado por los topes). Dónde: `FormCatalogImportService.AddExportTextsAsync` e `ImportOptionsAsync` (Tanda 13, KAN-168).
- **Buscar el texto de una opción por índice:** hoy `ListOptionsByTextsAsync` recorre la fuente (unos 14 ms cada 10.000 opciones). Una columna `TextNormalized` con índice `(TenantId, CatalogId, TextNormalized)`, como `CodeNormalized`, lo resolvería por índice exacto; pide una migración en dos despliegues (ADR 0060). Dónde: `FormCatalogReader.ListOptionsByTextsAsync` (Tanda 13).
- **Los índices de trigramas de las opciones no llevan `TenantId`:** `IX_FormCatalogItems_Search_Text` y `IX_FormCatalogItems_Search_Code` cubren todas las organizaciones, y con textos comunes cada búsqueda cuesta según la tabla entera (4,8 a 7,5 ms y 300 a 700 buffers con 220.000 filas). Afecta a `ListItemCandidatesAsync` del asistente y a la búsqueda de `ListItemsAsync` (Tanda 13).
- **Anotar en `docs/rules/paginado-y-busqueda.md`** que resolver el nombre de una opción (`ListOptionsByTextsAsync`) compara el texto en SQL con `upper` y no pasa por `ApplySearch`: es resolver un nombre, no una búsqueda (Tanda 13).

## De los traspasos 19 y 20 (tanda 1)

Lo que el usuario decidió el 2026-11-29 (decisiones 290 a 292 de la [hoja de ruta de formularios](plans/formularios/hoja-de-ruta.md)) y lo técnico que trajeron los traspasos. Va antes de la E14 o con ella, como tareas sueltas; lo que cambia una pantalla espera su tablero.

- **La tarjeta de las fuentes del asistente (TC4-A, decisión 291) pide back:** hoy un mensaje del asistente guarda solo los enlaces de sus fuentes, y para mostrar sus datos y «Consultado …» en el pie tiene que guardar también las filas de cada fuente y cuándo se consultó.
- **Dos toques en «Crear» desde una propuesta del asistente:** en ArquitecturaBase el segundo toque encontraba el nombre del borrador que acababa de guardar el primero y respondía 400 `NameTaken`. Allá, con el nombre en uso, se vuelve a buscar lo que creó la propuesta y se rechaza solo si no hay nada. Revisar si pasa acá con las acciones que crean (`roles` y las de la E12).
- **Tests más rápidos** (sin cambio de producción):
  - en el front, los plazos de `src/test/setup.ts` (10 s para `findBy` y 20 s para cada test y gancho; hoy `asyncUtilTimeout: 3000`), `maxWorkers: "50%"` y cerrar los avisos de Sonner con sus temporizadores al terminar cada test;
  - los tests de plan de consulta (`WhatsAppIndexQueryPlanTests` y los de volumen de catálogos) siembran sus datos en la transacción que se deshace, así el `EXPLAIN` no depende de lo que dejaron otros tests.

## De los traspasos 19 y 20 (tanda 2)

- **Un conflicto no ofrece «Copiar código»** (O53 de ArquitecturaBase): el aviso de un 409 de revisión dice solo qué hacer («Revisar valores actuales»), y copiar el código queda para un 5xx. Hoy `toastGenericError` de `F/src/shared/api/queryClient.ts` lo ofrece ante cualquier error con `traceId` que llegue al aviso genérico, que no sea de red ni un 429. Hay que revisar qué 4xx llegan ahí y dejarlo solo para los 5xx, con su test.

## De los traspasos 19 y 20 (tanda 4)

- **El asistente de la web no le habla a la persona de sus límites técnicos** (O59 de ArquitecturaBase): revisar si alguna herramienta con tope (una lista que se corta, una lectura parcial) llega al modelo de modo que lo cuente («La consulta devolvió una lista parcial…»). Si pasa, el resultado le indica que pregunte cuál quiere o que pida acotar, con un caso en la batería del asistente.

## De los traspasos 19 y 20 (tanda 5)

- **Evaluar el alta embebida v5** (Meta la sacó el 2026-10-20; [versiones](https://developers.facebook.com/documentation/business-messaging/whatsapp/embedded-signup/versions)): el front usa la v4, que es la que atiende Meta cuando un pedido no dice la versión. En la v5 la versión va en `extras` (`version: "v5"`) y el alta de un número de la app WhatsApp Business viene prendida, y se apaga con `features`. Decidir si se pasa antes de la E10, con su tablero si cambia algo en pantalla. Dónde: `F/src/modules/whatsapp/numbers/signup/embeddedSignup.ts`.

## Para después de la etapa 14-formularios

- **En las pruebas de integración, el `FormPublicationWorker` de un host de prueba procesa las publicaciones de otras clases que corren a la vez (misma base, otra organización), y lo hace con su propio canal falso. Si una publicación ajena en estado `Accepted` entra en la iteración del paso 2 de la prueba de dos actores, puede gastar `NextPublishAsync` o `NextPublish` y marcar `inChannel`.** El filtro de f251a992 evita el falso rojo de las aserciones, pero no aísla del todo al worker: es una fuente de pruebas inestables en CI, donde las clases corren en paralelo. Arreglarlo bien pide que el canal falso responda solo por las publicaciones de su organización, o que el worker de prueba filtre por organización; ese cambio en la infraestructura de pruebas afecta a todas las clases del worker y no es chico. Dónde: `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Forms/FormPublicationsTests.cs` (`FakeFormChannel`, `RunWorkerIterationAsync`, `CreateHost`) (ultima-revision).
- **El 409 de «Enviar formulario» por `TooManyOptions` no dice el tope.** La oferta ya publica `maxOptions` (282227e4), pero si el envío lo rechaza, `OfferProblemError` arma un `Error.Conflict` con el código solo, y el front vuelve a deducir el tope de la cantidad, como antes. Pasa solo si el formulario cambió entre la oferta y el envío. Arreglarlo pide llevar `maxOptions` (y `minSelections`) a la extensión del ProblemDetails y leerlo en `SendFormDialog`. Dónde: `WhatsAppFormSendService.OfferProblemError` y `SendFormDialog.tsx` en el front (revision).
- **Los títulos de sección tienen tres topes distintos.** El dominio corta en 40 (`FormDraft.MaxTitles`), el contrato publica `maxItems: 50` (`FormLimits.MaxSectionTitles`) y el front fija 40 en `formLimits.titles`, sin leerlo del contrato. Hoy nadie llega a 41 desde la pantalla, pero un cliente que confíe en el contrato recibe un 400 entre 41 y 50. Arreglarlo es dejar una sola constante (la del dominio) para el validador y el contrato, y que el front la lea de `validationConstraints`. Dónde: `Domain/Forms/FormDraft.cs`, `Application/Modules/Forms/Models/FormLimits.cs`, `FormsContractContributor.cs` y `src/modules/forms/lib/formLimits.ts` del front (revision).
- **El writer de los mensajes entrantes de una organización abre con `Unprotect`, que tira, el nombre de perfil y el texto.** El caso es una clave perdida o una base restaurada sin el certificado. La transacción del mensaje cae en cada reintento, en vez de leer vacío lo que el anillo no abre, como pide el ADR 0065 §6. El arreglo de CodeRabbit en la respuesta de Flow (197a5301) ya suma `IPayloadProtector.TryUnprotect(string)` sin alcance; falta usarlo acá, con su test. Viene de la E8 y la E12, no de la E14. Dónde: `Application/Modules/WhatsApp/Services/WhatsAppOrganizationInboundWriter.cs`, líneas 53 y 98 (revision).
- **Una resolución «Salió» cortada entre el commit de WhatsApp y el de Formularios no deja rastro.** El canal guarda su decisión antes que Formularios ([el circuito de la publicación](features/formularios.md#formularios-y-publicación)): si la resolución se corta en el medio, Formularios sigue en «Necesita revisión», como si nadie hubiera decidido, y un «No salió» después deja la publicación Fallida con los bindings que marcó el «Salió» publicados. Hoy no hace daño: cada publicación sella una versión nueva y los bindings se leen solo por la versión activa (envío, cuentas sin el Flow, vista oficial). La carrera de dos decisiones a la vez ya la cierra el lugar de `FormPublicationChannelGuard` (35aab8a4). Para que una resolución cortada se distinga, hay que guardar la decisión en `FormPublication` antes de llamar al canal y terminarla en la próxima: columna nueva, migración y dos versiones que conviven. Viene del commit partido de la E14 (CodeRabbit, PR #49). Dónde: `FormPublicationService.ResolveAsync` y `WhatsAppFlowPublicationService.ResolveAsync` (revision).
- **Si el canal tira al publicar, la publicación queda en «Preparing» para siempre.** `FormPublicationWorker` registra la excepción y no toca la publicación; cuando vence el lease (2 minutos) la retoma, vuelve a llamar a `PublishAsync` y tira otra vez. La pantalla sigue en «Publicando la versión N» y no deja publicar otra versión (`InProgress`). Un error pasajero se resuelve en el reintento, pero uno que se repite, como un error de programación, no tiene salida: así se vio en la verificación de la E14, con la cuenta del número de prueba de 33 caracteres, que hacía tirar a `WhatsAppFlowBinding.Create` (arreglado en `3469b628`). Arreglarlo pide contar los intentos de cada publicación y, pasado un tope, cerrarla como fallida con un código, con su test. Dónde: `Infrastructure/Modules/Forms/FormPublicationWorker.cs` (`RunIterationAsync`) y `FormPublicationService.ClaimCoreAsync` (verificacion).

- **Para probar a mano en la prueba integral del bloque:** Para probar a mano (I1 de la etapa 10): con el número de una organización conectado a Meta, publicar «Visita a cliente» por la API de Flows y mandarlo desde el chat. Después, abrirlo y responderlo en un Android y en un iPhone: los siete tipos, la ayuda del número, el «hasta N», Sí/No y el botón final. La respuesta tiene que verse con su número en el chat.
- **Para probar a mano en la prueba integral del bloque:** Para probar a mano: la vista oficial real de Meta. Abrir «Ver vista oficial» y recorrer el formulario dentro del marco de WhatsApp (el E2E y el recorrido la simulan con page.route sobre facebook.com). Incluye el estado «Lista» de la galería, que necesita el marco de Meta.
- **Para probar a mano en la prueba integral del bloque:** Para probar a mano con Meta real: el resto de los [controles con Meta real pendientes](#controles-con-meta-real-pendientes). Son el envío a una cuenta en inglés con los textos del sistema de WhatsApp en inglés, una opción del catálogo dada de baja antes de responder y la publicación con la red cortada contra la API real de Flows.
- **MigrationSqlTests.Migrations_after_cutoff_use_non_blocking_ddl_and_lock_timeout en la corrida del retiro (no estaba en la lista).** Lo descartó el arreglo de la verificación: Falla por la migración DropForms que se generó en la copia de la verificación (el Down no tiene la guarda de lock_timeout). La guía ya pide generarla siguiendo docs/guides/migracion.md, así que no le falta nada a la guía. Lo cuento solo para que se sepa. (back).

## Para después de la etapa 15-respuestas

Lo menor de la revisión de CodeRabbit del back-3 (#52), que no rompe nada hoy:
- **El tablero lee en varias consultas que pueden ver momentos distintos.** `ListDashboardAsync` trae las respondidas y las filas visibles, y `ListDashboardBreakdownAsync` trae «Otras» y sus sumas, cada una con varias consultas en `ReadCommitted`. Si se guardan respuestas mientras tanto, «Otras» o las sumas pueden contar alguna que «Respondidas» no. Se arregla leyendo todo en una transacción de solo lectura `RepeatableRead`.
- **Las opciones del tablero vuelven todas.** La consulta de opciones agrupa cada opción respondida de cada pregunta, y `FormDashboardBuilder` se queda con las cinco primeras. Con miles de opciones distintas viajan miles de filas. Se arregla limitando en SQL con el mismo orden: cantidad, última recibida, `BoolValue` y `ChoiceId`, más una fila para saber si hay «Otras».
- **La lista de formularios une con las respuestas aunque quien la pide no las vea.** Sin `formrecords.read`, `FormListBuilder` saca el orden y los campos de respuestas, pero el join sigue. Habría que omitirlo en esa rama.
- **Un guardado de los ajustes del tablero en vuelo puede quedar después de la baja de la cuenta.** El `PUT` toma el candado de la cuenta y el formulario, no el del ciclo de la cuenta. Si el pedido ya pasó la autorización cuando se programa la baja, puede dejar una fila con el id de la cuenta borrada, solo con tarjetas ocultas y conteos. Se arregla volviendo a mirar la cuenta dentro de la transacción del guardado.
- **Tres pruebas que podrían frenar más.** En `FormRecordsTests.Routes`, la ruta con Formularios apagado usa ids de otra organización, así que el 404 puede salir del aislamiento: habría que sembrar un formulario propio. Y la página fuera de rango no compara `totalCount` con el total real. En `FormRecordsVolumeTests`, `DistinctBy(read => read.Sql)` mira el plan de una sola tanda del Excel, y no las siguientes.
- **Buscar por nombre en «Cargó» y «Empresa» lee todos los ids distintos que aparecen en las respuestas del formulario, sin tope (`ListFacetIdsAsync`). Los pasa como un arreglo a los lectores de cuentas, empresas y contactos, y después de vuelta como `OnlyIds`/`OnlyContactIds` a la consulta de opciones.** El arreglo 5a08c42d sacó el tope de 100 para no perder a quien cargó cuando muchos se llaman igual, y eso está bien. El costo es que, si un formulario tiene decenas de miles de clientes distintos, cada búsqueda (con debounce) arma y manda un arreglo de ese tamaño a tres consultas. `FormRecordsVolumeTests` mide 10.000 respuestas, pero no un volumen grande de personas distintas. No es grave: no rompe datos ni aislamiento, solo puede quedar lento a gran escala. Dónde: `Infrastructure/Modules/Forms/Persistence/Readers/FormRecordReader.Facets.cs` (`ListFacetIdsAsync`), `Application/Modules/Forms/Services/FormRecordFacetsBuilder.cs` (`CompaniesAsync` y `RespondentsAsync`), `MemberDirectoryReader.ListAccountsMatchingAsync` y `ListCompaniesMatchingAsync`, y `WhatsAppContactReader.ListStructuredNamesMatchingAsync` (ultima-revision).
- **Para probar a mano en la prueba integral del bloque:** Para probar a mano: abrir en Excel de escritorio el .xlsx que baja «Exportar a Excel» (de la planilla filtrada y de la completa de «Pedido de repuesto») y confirmar que abre sin pedir reparación, con la hoja «Respuestas», la columna «Proveedor · CUIT» al lado de «Proveedor», las fallas de «elegir varias» separadas por «; » y la opcional vacía en blanco. El recorrido y el E2E solo leen el paquete con Node (estructura, partes y celdas).

## Para después de la etapa catalogo-y-reportes

- **Actualizar la guía «agregar una herramienta al asistente» y las menciones a `IAssistantTool` o a las `*Tool`: skill arquitectura-ia, contexto de las ADR 0068 y 0074, y el punto de `OrganizationPendingTool` de este backlog (ahora `AssistantToolDataBuilder.PendingAsync`).** Todavía describen el mecanismo que B2 borró. Dónde: `docs/guides/agregar-una-herramienta-al-asistente.md`, `.agents/skills/arquitectura-ia/SKILL.md`, `docs/backlog.md` (B2).
- **Un `format` nulo en `POST reports/{id}/export` hoy descarga xlsx en vez de responder 400.** El contrato de K1 dejó `Format` como opcional en `AssistantReportExportHttpRequest`, pero la spec lo da como obligatorio (xlsx o csv). Dónde: `src/ArquitecturaBaseMultitenant.Api/Modules/Assistant/Contracts/AssistantReportExportHttpRequest.cs` (B5).
- **`verificar.mjs --proyecto ArchitectureTests --clase <Clase>` sale con 0 tests (código 8); con `dotnet test --filter-class` y el nombre completo de la clase sí corre.** El test dirigido que piden las tareas no corre por el camino recomendado. Dónde: `scripts/arneses/verificar.mjs` (el armado de `--filter-class`) (B6).
- **Si al leer la tarjeta la consulta pasa los 5 s (`Reports.Query.Timeout`, 503), la tarjeta dice el genérico «No se pudo cargar» con un «Reintentar» que repite la misma consulta, sin decir que hay que acotar el filtro, como ya dicen el turno y la descarga.** `68eea984` sumó `assistantReportErrorMessage` solo para la descarga; la rama `query.isError` de la tarjeta sigue con `reportCard.failed`. Dónde: `../ArquitecturaBaseMutitenantFront/src/modules/assistant/components/AssistantReportCard.tsx` (rama `if (query.isError)`) (última revisión).
- **Un reporte ordenado por una dimensión uuid (persona, rol, empresa, equipo) se ordena por el id y no por el nombre que se muestra en la tarjeta y la planilla.** El orden se aplica en la base, antes de que `NameAsync` cambie el id por el nombre; la persona ve un orden que parece desordenado. Es menor y no pierde datos. Dónde: `src/ArquitecturaBaseMultitenant.Infrastructure/Reports/SemanticReportExecutor.Query.cs` (`GroupAsync`) y `ReportDatasetQuery.cs` (`NameAsync`) (última revisión).
- **Para probar a mano en la prueba integral del bloque:** Corrida con el modelo de IA real que elija el usuario, pidiendo los cuatro reportes, con su visto bueno y la máquina sin suites del back
- **Para probar a mano en la prueba integral del bloque:** Para probar a mano: la corrida con un modelo real (el que elija el usuario, con su visto bueno y la máquina sin suites del back). Se piden en lenguaje natural los cuatro reportes (miembros, auditoría, chats de WhatsApp y catálogos), se mira cada tarjeta con sus filas y se descargan el Excel y el CSV. Está en reportesManualChecks del recorrido; nada de esto se corrió.

## Para después de la etapa 16-datos-de-las-personas

- **Sacar de `NotReachableYet` las entradas de `RecipientFilterInvalid` y `RecipientFilterForCustomers` de `POST /forms`, `PUT /{id}/draft` y `POST /{id}/publications`, con su ejemplo en `forms.json`.** B7 no grabó el ejemplo de `questions.{i}.recipientFilters.{j}`. Dónde: `tests/ArquitecturaBaseMultitenant.ArchitectureTests/Modules/Forms/FormsContractExamplesCoverageTests.cs` (K1, B9).
- **Grabar un ejemplo real de `publication-checks` con `warnings` llenos.** El test de los ejemplos no arma datos de las personas ni un campo «Filtro»; la cobertura pasa con `warnings` vacío. Dónde: `FormsContractExamplesTests.RecordFormPublicationExamplesAsync` (B10).
- **Publicar con un filtro «según quien lo recibe» en un catálogo de más de 200 revisa la presentación solo en las primeras 200.** Más allá frena al mandar con `PresentationInvalid`. Dónde: `FormPublicationPolicy.CheckManualCatalogQuestionAsync` (B10).
- **Qué mostrar en la tabla de valores para una invitada sin cuenta: hoy sale con el nombre vacío.** Es de producto. Dónde: `FormPersonDataReader.ListValuesAsync` (B4).
- **Ver si «catálogo» (sin «De un») debería resolver el tipo sin «Revisá».** Dónde: `FormPersonDataActionSource.cs` (`TypeNamed`) (B13).
- **«Datos de las personas» dentro de «Gestión de usuarios», como en el tablero.** La navegación del núcleo no deja que un módulo sume enlaces a una sección base. Dónde: `../ArquitecturaBaseMutitenantFront/src/layouts/navigation/useNavigation.ts` (F2).
- **Dibujar los estados que faltan en el lienzo:** el «+» apagado con 20 datos en `M-FRM-Datos-Personas`, y «Datos» sin datos activos y cargando en `FRM-Usuario-Datos` y su teléfono (F2, F3).
- **Ver en un navegador real por qué el clic en el ⋮ de la tabla «Datos» a veces no abría el menú en jsdom.** Dónde: `PersonDataPage.tsx` y `src/shared/ui/RowActions.tsx` (F2).
- **El conflicto lado a lado no muestra un cambio de papel.** Dónde: `CatalogConflictDialog.tsx` (`fieldSummary`) y `lib/catalogConflict.ts` (F4).
- **Mostrar `RecipientFilterForCustomers` en la zona «Qué opciones ve cada persona» y abrirla con él.** Hoy sale bajo el texto de la pregunta porque `FormFieldError` no lleva el código. Dónde: `src/modules/forms/errors.ts` y `RecipientFiltersZone.tsx` (F5).
- **Un 409 de oferta al mandar con `fieldId`, para mostrar el motivo en la fila de su pregunta y no bajo «En WhatsApp».** Dónde: `SendFormDialog.tsx` (`rejectedOfferProblem`) y `POST …/conversations/{id}/forms` (F6).
- **Para probar a mano en la prueba integral del bloque:** La prueba con Meta real (dos zonas, una persona sin el dato y una de dos organizaciones) va en la I1 de la E10, no en esta verificación
- **Para probar a mano en la prueba integral del bloque:** Para probar a mano, en la I1 de la etapa 10, con el Meta real y un teléfono real: dos zonas, una persona sin el dato y una que está en dos organizaciones. El formulario tiene que llegar al teléfono solo con las opciones de su zona, y a quien no tiene «Zona» no se le tiene que poder mandar. No se corrió: usa Meta y un teléfono reales.

## Para después de la etapa 17-ciclo-de-vida

- **Sin formularios activos pero con dados de baja, la tabla dice «Todavía no hay formularios.».** La barra con «Estado» queda a la vista y desde el filtro se llega a los dados de baja, pero el texto confunde; ningún tablero dibuja este estado. Dónde: `FRM-Formularios-17` y `FormsPage.tsx` (F2).
- **Índice parcial en `WhatsAppFlowSessions` sobre `(TenantId, BindingId)` con `State = 'Pending'`.** `ListOpenSessionsAsync` filtra por `BindingId` sin índice; las sesiones no contestadas quedan `Pending` para siempre, y la usan cada reserva del retiro y cada carga de la lista de formularios. Dónde: la configuración de `WhatsAppFlowSession` en `Infrastructure/Modules/WhatsApp/Persistence` y su migración (B9, B12).
- **Los formularios no están en ninguna categoría de `OrganizationAuditCategories`, y `OrganizationAuditReader` no sabe poner el nombre en «Dio de baja el formulario {0}».** La entrada se guarda, pero en la auditoría de la organización puede salir sin categoría ni nombre: el lector del núcleo no lee formularios, que son un módulo. Dónde: `Application/Models/Auditing/OrganizationAuditCategories.cs` y `Infrastructure/Persistence/Readers/OrganizationAuditReader.cs` (B3).
- **Decidir si la ⓘ de la baja y la de la E14 («Necesita revisión» o cuenta no disponible) van juntas al reactivar.** El tablero dibuja una sola, la de la baja; el código muestra las dos. Dónde: `FRM-Editor-Baja` y `PublicationBand.tsx` (F5).
- **El ⋮ de la banda en la compu va a la izquierda de las acciones y el tablero lo dibuja a la derecha.** Lo decide `Page` para toda la app. Dónde: `src/shared/ui/Page.tsx` y `FRM-Editor-Baja` (F5).
- **Sacar el 501 que quedó documentado en las rutas de la E14 (`GET {id}`, `draft`, `publications`, `preview`, `used-by`) y su entrada en `FormsPending`.** Ya están implementadas, pero llevan `[ProducesProblem(501)]` y «Responde 501» en el contrato. Dónde: `BusinessFormsController.cs`, `FormsContractContributor.Forms.cs` (`IsConnected`) y `RouteIsolationMatrixTests.cs` (B12).
- **Un enlace «Ver el formulario» en la tarjeta aplicada de dar de baja.** El formulario dado de baja se sigue viendo; hoy la tarjeta queda sin enlace, como la baja de un rol. Dónde: `src/modules/forms/registration.ts` (`appliedHref` de `forms.deactivate@1`) y `assistant.json` (F6).
- **Un Flow sin confirmar de una publicación que falló o se descartó termina en «No se pudo deprecar» si Meta contesta otra cosa que `PUBLISHED`, `DEPRECATED` o `DRAFT`** (un 404 porque lo borraron a mano, otro dueño u otro nombre, o una WABA sin token legible). La consulta da `Other`, cuenta como rechazo y a los cuatro intentos queda `NeedsAttention`: una alarma falsa sin efecto en Meta. Con `ConfirmedPublished` en falso, un Flow que ya no existe se podría tomar como «nada que retirar», igual que `DRAFT`. Dónde: `WhatsAppFlowDeprecationService.cs` (`CallMetaAsync`, caso `Other`) y `WhatsAppFlowClient.cs` (`CheckDeprecationAsync`, `read.Flow` null) (última revisión).
- **`PlatformAuditOrganizationsTests` falla en `main` sin relación con la E17: registrarse da 500 porque `LegalConsentRecorder` no encuentra el documento legal vigente.** Falla igual corrido solo y en `HEAD` sin la E17 (`Periods_use_the_operator_day_and_the_same_rolling_boundaries_as_the_list`). Dónde: `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Platform/PlatformAuditOrganizationsTests.cs` y `src/ArquitecturaBaseMultitenant.Application/Services/Identity/LegalConsentRecorder.cs` (tests enteros).
- **Para probar a mano en la prueba integral del bloque:** Prueba con Meta de la spec (los cuatro pasos de «Cómo se cierra»), con el número de una organización de prueba: va en la I1 de la etapa 10, no en esta verificación.
- **Para probar a mano en la prueba integral del bloque:** Con Meta real, en la I1 de la etapa 10: dar de baja «Relevamiento de obra» con un envío abierto y responderlo desde un teléfono; cuando venzan los envíos, comprobar en el administrador de Meta que sus Flows quedaron deprecados (y la ⓘ dice «Deprecados el …»).
- **Para probar a mano en la prueba integral del bloque:** Con Meta real, en la I1 de la etapa 10: reactivarlo con una versión nueva y comprobar que se crea un Flow nuevo en Meta y que la respuesta siguiente toma la numeración que sigue.
- **Para probar a mano en la prueba integral del bloque:** Con Meta real, en la I1 de la etapa 10: borrar un borrador y un publicado sin respuestas, y comprobar en Meta que los Flows del publicado se deprecan.
- **Para probar a mano en la prueba integral del bloque:** Con Meta real, en la I1 de la etapa 10: copiar un formulario con un catálogo y un filtro, publicar la copia y responderla desde un teléfono.
- **Para probar a mano en la prueba integral del bloque:** WhatsApp real con la entrega de Meta Cloud: el runner termina con «Meta Cloud/delivered pendiente», así que la confirmación de entrega de Meta queda para probar a mano.

## De la pieza de archivos (ADR 0075)

- **Los adjuntos del Asistente pasan a la pieza común de archivos, después de la E18** ([0075](decisions/0075-archivos-en-el-nucleo.md)): `AssistantAttachment` y su par de Plataforma guardan solo el vínculo con el `FileId`, y se van `AssistantFileCleanup`, su limpieza y `AssistantFileResults`. Queda afuera de la E18 porque esa etapa ya cambia mucho y los adjuntos andan; hasta entonces, `StoredFileArchitectureTests` los tiene en su lista de excepción.

## Verificación de la etapa 2026-12-07-base-wolverine-hangfire

Corre sobre una copia del corte, mientras se programa la E18 (`verificar-etapa.js`). No hay pantallas nuevas, así que no hay galería ni pasos de recorrido.

- **El contrato:** `openapi.json` sin cambios.
- **El E2E real:** el de hoy sigue en verde, con Wolverine levantado en `Testing`.
- **El tablero,** con la app levantada en Development y en el Chrome del usuario (lo hace el agente):
  - un operador con `platform.audit.read` entra a `https://localtest.me:5174/ops/hangfire` (el host exacto del origen público; en otro host da 404) y ve «Servers» con su copia y «Recurring jobs» vacío;
  - una cuenta de empresa va a `/plataforma`;
  - un operador sin el permiso ve el 404.
- **En reposo, 10 minutos** con `pg_stat_statements`:
  - las consultas por minuto de `messaging` y de `hangfire` se anotan en la tabla del cierre de la [ADR 0076](decisions/0076-mensajeria-y-trabajos-programados.md), sin umbral, porque lo fija la E10 B7;
  - un mensaje de test llega en menos de 200 ms desde el commit.
- **Dos copias de verdad** van en la I1 de la E10, con el despliegue: acá las cubren `ScheduledJobClusterTests` y el modo `Solo` de los tests.

## Para después de la etapa 2026-12-07-base-wolverine-hangfire

- **La lista «Failed» de Hangfire no vence mientras sigan fallando corridas.** `SkipWhenRunningAttribute.OnStateApplied` llama a `ExpireSet("failed", 14 días)`, y Hangfire vence el conjunto entero, no cada miembro: cada falla nueva corre el vencimiento de todas las anteriores. Las corridas (`hangfire.job` y sus estados) sí vencen a los 14 días, así que un recurrente que falla todos los días deja en `hangfire.set` filas de corridas que ya no existen, y el contador «Failed» de `/ops/hangfire` crece. Son filas chicas: baja. Arreglo: sacar del conjunto los miembros cuya corrida ya venció, por ejemplo en la limpieza de KAN-399. Revisión de Claude de `563cf404`, 2026-12-07.
- **Una copia que muere con el lock de la sincronización del catálogo tomado traba el arranque de las demás.** `ScheduledJobCatalogSync.StartAsync` toma el lock distribuido de Hangfire `mt:scheduled-job-catalog-sync` con 15 s de espera. Si una copia muere justo durante la sincronización (dura milisegundos), el lock queda hasta que vence (`DistributedLockTimeout`, 10 minutos por defecto), y las copias que arrancan en ese lapso fallan al iniciar y reinician en bucle. Es rara: baja. Arreglo: en el arranque, ante `DistributedLockTimeoutException`, loguear y seguir sin sincronizar, porque la sincroniza la próxima copia que arranque o pare. Revisión de Claude de `563cf404`, 2026-12-07.
- **`ScheduledJobClusterTests` puede salir intermitente con la PC cargada.** `A_run_longer_than_the_hangfire_lock_timeout_still_skips_the_next_occurrence` falló una vez por tiempo (el segundo disparo no llegó a un estado terminal en 15 s) y arrastró a `Running_jobs_on_every_worker...`, porque el lock seguía tomado (Deleted en lugar de Succeeded); sola, la clase pasa entera. Usa esperas fijas (2,5 s de demora y 15 s para el estado terminal) y deja tomado el trabajo bloqueante si falla antes de soltarlo. Dónde: `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Hosting/ScheduledJobClusterTests.cs` (líneas 74-100 y `WaitForTerminalStateAsync`): soltar `ReleaseBlocking` en un `finally` o en el `Dispose` del nodo, y llevar la espera a `WaitTimeout`.

## Costuras previas a la E18

- Parte 1 · Núcleo, cuotas y Redis. **Verificada el 2026-12-09**.
- Parte 2 · Outbox, vigencia y despertadores. **Verificada el 2026-12-09**.
- [Parte 3 · Rendimiento y avisos SSE](features/inicio.md). **Verificada el 2026-12-09**.

Quedan `KAN-460` y `KAN-469` en la E18, `KAN-461` antes de la E23, el resto de `KAN-462` en la B6 de la E10, y en paralelo con Diseño / post-`KAN-341`: `KAN-476` (`MCP-Cliente`, [ADR 0079](decisions/0079-conexiones-mcp-salientes-del-asistente.md)) y `KAN-477` (Spike `K0` de [Bases externas por túnel](plans/integraciones/bases-externas-por-tunel/plan.md)).

- **`KAN-461` · Unificar criterios y tablas de cuotas/contadores por ventana y hashers HMAC (para antes de sumar contadores en E23/E25):**
   - Hoy conviven 6 mecanismos/tablas de contadores (`platform.RateLimitCounters`, `WhatsAppBroadcastPacer`, `identity.MessageQuotaBuckets`, `identity.WhatsAppCodeQuotas`/`WhatsAppCodeQuotaIps`, `platform.FormMetaCallCounters` y `Assistant*DailyQuota`) más 3 hashers HMAC de IP casi idénticos (`RateLimitIpHasher`, `MessageQuotaKeyHasher`, `WhatsAppQuotaIpHasher`). Unificar en 1 o 2 piezas/tablas del núcleo (ventanas fijas en Redis + respaldo PostgreSQL y contadores diarios/horarios por sujeto y zona + un único `IPrivacyKeyHasher` con separación de propósito) para no seguir creando tablas por módulo como `WhatsAppAssistantCounters` (E23) y `FormDocumentCounters` (E25).

## Verificación de la etapa 2026-12-07-migracion-trabajos-de-fondo

Corre sobre una copia del corte, mientras se programa la siguiente, las costuras previas a la E18 · Parte 1 (`verificar-etapa.js`). No hay pantallas nuevas, así que no hay galería ni pasos de recorrido. El cierre, con los tests enteros y la revisión, está en la [ADR 0076](decisions/0076-mensajeria-y-trabajos-programados.md).

- **El contrato:** `openapi.json` sin cambios.
- **El E2E real:** el de hoy en verde, y el de WhatsApp con los falsos ([e2e-whatsapp](guides/e2e-whatsapp.md)): un mensaje entra, el flujo responde y la respuesta sale por el drenaje.
- **El correo del código de ingreso** sale en menos de 1 s desde el commit del pedido, medido entre el log del commit y el del envío.
- **`/ops/hangfire`,** con la app en Development y el Chrome del usuario (lo hace el agente): «Recurring jobs» lista los 22 recurrentes con su cron (la lista cerrada K1 del plan retirado: `git show 57b21507:docs/plans/2026-12-07-migracion-trabajos-de-fondo.md`).
- **En reposo, 10 minutos,** con `pg_stat_statements`: antes de la etapa se estimaban 920 consultas por minuto por copia (unas 3.000 sentencias). Quedan el sondeo de Wolverine (tres colas, respaldo de 30 s, agendados y durabilidad), el de Hangfire (cola, agendados, latido y los 8 trabajos por minuto) y las consultas de los trabajos por minuto, una por trabajo y no una por organización. La meta es menos de 300 sentencias por minuto con la base del recorrido, y el número va a la tabla del cierre de la ADR 0076. Que no crezca con las organizaciones lo prueba el test de B14 con 50.

## Para después de la etapa 2026-12-07-migracion-trabajos-de-fondo

- **`FormVersionCreator` reprograma y encola el chequeo de publicaciones que ya existen** (el #5 de la revisión, real y de gravedad baja). Un `Creator` crea un agregado nuevo ([capas-y-flujo](rules/capas-y-flujo.md)), pero este ya editaba un estado existente desde la E17 (`Activate`), y el caso no ocurre hoy: `ResolveCoreAsync` completa o falla el trabajo y nunca deja la fila lista. No se arregló en la revisión porque `FormPublicationService` está en el tope de 8 dependencias de `ServiceDependencyCountTests`: hay que partirlo en la parte de la persona (`CheckPublication`, `Resolve` y `Discard`) y la del trabajo (`Claim`, `RenewLease`, `Complete` y `Recover`), con el aplicar del resultado compartido, y llevar `Activate` y `ScheduleNextCheckAsync` a un `FormPublicationEditor`. Dónde: `Application/Modules/Forms/Services/FormVersionCreator.cs` (B11, `036e685b`) y `FormPublicationService.cs`.
- **Declarar el plazo de ejecución (unos 2 min) en las señales `messaging.drain-outbox` y `whatsapp.drain-inbound`,** como se hizo con los turnos y las publicaciones en `fc0e21e9`. Un pase del drenaje puede pasar los 60 s de Wolverine: el corte de 30 s, una espera corta de hasta 10 s y una entrega que empieza sin control de corte (hasta 15 s, más 10 s de cierre). Wolverine cancela el token y la señal se reintenta a los 5 s con un registro de falla; el envío en curso usa su propio token, así que no hay doble envío. Queda una falla ruidosa y una demora: baja. Dónde: `Application/Services/Messaging/MessagingQueuedMessageContributor.cs`, `Application/Modules/WhatsApp/Services/WhatsAppQueuedMessageContributor.cs` y `BackgroundCatalogTests`. Última revisión del 2026-12-08.
- **`QueuedMessageBacklog` puede abrir su conexión en otro pool que el de Wolverine.** Usa `new NpgsqlConnection(connections.Messaging)`, que toma el pool global de Npgsql: si Wolverine arma su propio `NpgsqlDataSource` con la misma cadena, el rescate de cada minuto deja una conexión ociosa fuera de las 21 por copia que fija `ConnectionBudgetTests`. Es poco, porque corre en una sola copia por minuto: baja. Arreglo: usar el data source de Wolverine o una conexión sin pool. Dónde: `Infrastructure/Queues/QueuedMessageBacklog.cs` y `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Hosting/ConnectionBudgetTests.cs`. Última revisión del 2026-12-08.
- **Lo que la etapa dejó a propósito** (está en la [ADR 0076](decisions/0076-mensajeria-y-trabajos-programados.md)): borrar `ExclusiveCycle` y la ranura de las plantillas en la primera etapa después del primer despliegue con esta (KAN-418); el canal de Plataforma en `SharedCache`, en dos despliegues (KAN-425), y el filtro «solo equipos con espera» de KAN-419. Los disparos agendados (KAN-440) y el filtro de KAN-413 (KAN-456) van en la Parte 1 de las costuras previas a la E18, y el disparo al prender Formularios (KAN-427) y el vigía de la cola de muertos (KAN-428), en la Parte 2.

## Para después de la etapa 2026-12-08-outbox-vigencia-y-despertadores

- **Rearmar el aviso de espera al vaciar un equipo en la misma transacción.** El despertador revisa el estado confirmado al tomar o responder un chat. Si entra otro chat entre el vaciado y la ejecución del despertador, el consumidor puede observar un equipo que ya quedó ocupado de nuevo y mantener el aviso del ciclo anterior. Para eliminar esa ventana, registrar el cambio de ciclo con el mismo lock que protege el aviso en `WhatsAppWaitingNoticeService`.
- **Acotar las publicaciones que se despiertan al habilitar Formularios.** `FormsModuleActivationObserver` encola todos los trabajos abiertos de la organización dentro de la edición de la funcionalidad. Si quedaron muchas publicaciones pendientes, paginar con cursor para reducir el tiempo de la transacción de Plataforma.

## Verificación de KAN-341

| Comprobación | Resultado |
|---|---|
| Código listo | Build del back sin advertencias. Pruebas de KAN-341, lint y contrato verificados. La suite general señaló un caso de telemetría de Wolverine anterior a la etapa. |
| Aplicación y SDK | Once casos del plan recorridos con el SDK oficial contra la app aislada. |
| Diseño F0 | 66 comparaciones a 1440, 390 y 320 px. |
| Recorrido de usuario | 3 pasos a 1440 y 3 a 390 px, aprobados. |
| Actualización de Plataforma | Concesión inicial auditada a administradores de operadores. Se comprobó que una revocación posterior se conserva al reiniciar. |

- **Retención a gran escala.** El borrado usa lotes de 1.000 por organización. Si se acumula un gran volumen de comentarios, medir y acotar también el descubrimiento inicial de organizaciones con filas vencidas.
- **Métricas de Wolverine.** La suite general detectó la etiqueta interna `tenant.id` con valor `*DEFAULT*`. La instrumentación y la versión de Wolverine son anteriores a KAN-341. Revisar la eliminación de esa dimensión en la exportación y comprobarla con `MetricTagsTests`.

## Verificación de KAN-475

| Comprobación | Resultado |
|---|---|
| Back | Build limpio, configuración de Plataforma y plazos del outbox comprobados con PostgreSQL. |
| Front | Contrato, TypeScript, lint y pruebas de Configuración. |
| Diseño | 25 comparaciones con los tableros aprobados a 1440, 390 y 320 px. |
| Aplicación | Recorrido real de los cinco campos, guardado con motivo, Auditoría y recuperación de un 409. Tres pasos en cada ancho, 1440 y 390 px. |

## Verificación de la etapa 18-fotos-y-documentos

**Verificada en main.** Las pruebas de navegador y de instalación corrieron en copias aisladas del corte.

| Comprobación | Resultado |
|---|---|
| Contrato y compilación | El OpenAPI regenerado coincide con el publicado y el front valida los 376 ejemplos. El back compiló con cero advertencias tras restaurar con la auditoría de NuGet activa. |
| E2E | Respuesta con fotos y PDF, opcional vacía, visor y descarga íntegra. Pasaron el rechazo y reenvío sin hueco de numeración, un solo reenvío ante dos avisos `131052` y los adjuntos del chat. |
| Galería | 122 comparaciones contra los tableros locales a 1440, 390 y 320 px. Verificados los arreglos de ayuda, reenvío móvil y vista previa al adjuntar. |
| Recorrido | 20 de 20 pasos automatizados a 1440 y 390 px, con el entorno apagado al terminar. |
| Retiro de Formularios | Instalación vacía, migración y reversión verificadas. Ingreso A2/A8 aprobado. WhatsApp conserva la descarga del PNG y el chat devuelve `available: false` para formularios. |
| Retiro de WhatsApp | Instalación vacía, migración y reversión verificadas. Ingreso A8 aprobado y se conservan las piezas de Formularios y de archivos del núcleo. |

La recepción con Meta real y el almacenamiento en la nube se prueban en la E10.

## Para después de la etapa 18-fotos-y-documentos

- **Despliegue E10:** instalar el almacenamiento de nube y comprobar que Formularios y WhatsApp solo habiliten archivos cuando esté disponible. Incluir la inspección antivirus y verificar que en producción ninguna ruta de archivos use disco local como respaldo.
- **Adjuntos grandes en E10:** medir con Meta el envío de un documento de 100 MB y el efecto sobre códigos de ingreso simultáneos. El plazo actual de entrega de 15 s cubre `/media` y `/messages`. Si hace falta ampliarlo, comprobar juntos el plazo de confirmación, el lease y el apagado del host. Evaluar preparar `/media` fuera del drenaje compartido si el ensayo afecta a los demás avisos.
- **Avisos `131052` en E10:** guardar un ejemplo firmado de Meta y contrastar `recipient_id` y BSUID con la decisión 300. El consumidor resuelve por número conocido. Verificar también el caso de pérdida en el mismo segundo del envío. Con una marca de tiempo sin fracciones, hoy solo se reenvían sesiones inequívocamente anteriores.
- **Carga y degradación:** medir el consumidor `131052` con más de 1.000 sesiones abiertas y un envío manual simultáneo. El descubrimiento ya pagina; una transacción sostiene los locks hasta confirmar el reenvío. Probar asimismo dos copias con Redis caído. PostgreSQL evita duplicar el archivo persistido; dos copias pueden repetir la lectura del medio.

## Para después de la etapa 19-condiciones-calculos-y-lineas

- **I1 de la E10 con Meta real.** Usar el número de una organización de prueba. Recorrer las variantes de la spec desde un celular, incluidos el bloque al final, la visibilidad condicional y el salto de una pantalla de archivo. Probar la recepción íntegra de una respuesta de unos 40 KB.

## Después de E20

- **KAN-667 integrado.** Conservar la regresión de correlación del envío tras un corte al ampliar el envío por plantilla de la [decisión 321](plans/traspasos/22/spec.md#secuencia-de-implementación).

## Para después de la etapa 20-cargar-desde-la-web

- **Android físico:** en la carga, tomar una foto con la cámara, completar dos ítems en sus recuadros y tomar la ubicación. El recorrido usa [la guía para probar en el celular](guides/probar-en-el-celular.md). La geolocalización en navegador y el ancho móvil ya se verificaron en el corte aislado.
- **Meta real (I1 de E10):** comprobar el pedido y la recepción de la ubicación de WhatsApp con un número de prueba, antes de habilitar el canal.

## Para después de la etapa 21-reglas-y-aprobacion

- **Meta real (I1 de E10).** Aprobar y mandar una plantilla con documento a un número de prueba y verificar el aviso recibido en un teléfono.
- **Presentación del editor de reglas.** «Guardar reglas» y el resumen en pasos con íconos (138) ya siguen el tablero. Siguen distintos, a decidir: el título de la caja («Reglas» frente a «Cuando llega una respuesta»), los textos de los eventos («Al recibirla» frente a «Se recibe una respuesta») y el encabezado «Regla N» frente al número a la izquierda. «Diseño del PDF», que el tablero no tiene, queda en el encabezado porque es el único acceso desde esta pantalla.
- **Otras diferencias con el tablero que vio la galería de la revisión** (`a04e1a04` del front), a decidir: a 1440 el selector «Por aprobar | Por resolver | Todas» se parte en varias líneas; en el teléfono, el 403 del editor de reglas queda fuera de vista después de guardar; el panel de la campana está en otro lugar y con otro orden de columnas; una respuesta vacía dice «Sin respuesta» donde el tablero muestra «—». Falta el tablero del Excel con el chip «Por resolver», y el enlace «Exportar a Excel» de `FRM-Respuestas-21` apunta a `FRM-Respuestas-Anular.dc.html`, que no existe.
- **Sin probar en el entorno aislado:** el aviso fuera de las 24 horas (punto 5) y el recordatorio de una aprobación anulada (punto 8), porque ahí no se puede adelantar el reloj.

## Verificación de la etapa 22-biblioteca

**Verificada el 2026-12-12.** Pasaron los 765 ejemplos de contrato, la prueba de publicación, uso y retiro con canal simulado, los 17 pasos del recorrido en cada ancho y las 45 capturas de la galería. La vista móvil de Plataforma muestra fecha, operadora y motivo en cada versión publicada.

- **E2E real** (casos en `F/scripts/test-e2e-real-biblioteca.mjs`): el operador crea una plantilla con un catálogo a mano con un campo extra y reglas de ejemplo, y la publica con motivo; una organización la usa, elige los roles, guarda las reglas y publica el formulario con el canal de prueba; la plataforma la retira y la copia sigue igual; un segundo uso en la misma organización no suma, y uno en otra, sí.
- **Recorrido:** `armar-una-plantilla` y `usar-una-plantilla`, en `F/scripts/recorrido-usuario-biblioteca.mjs`.
- **Galería** (`F/scripts/capturas/etapa-22.json`), a 1440, 390 y 320, con las pantallas nuevas: `Plat-FRM-Biblioteca`, `Plat-FRM-Plantilla-Nueva`, `Plat-FRM-Plantilla` con sus pestañas, `Plat-FRM-Plantilla-Reglas`, `Plat-FRM-Pdf`, `Plat-FRM-Publicar`, `Plat-FRM-Retirar`, `Plat-FRM-Categorias`, `FRM-Formularios-22`, `FRM-Biblioteca`, `FRM-Plantilla`, `FRM-Plantilla-Usar`, `FRM-Editor-Reglas-Plantilla` y `Cuenta-Plat`.

## Para después de la etapa 22-biblioteca

- **Meta real (I1 de E10).** Publicar una copia en el número de la organización, enviarla desde Internos y responderla en un teléfono.
- **De la segunda revisión del 2026-12-12:** se arreglaron los P2 y los P3 (back `22627c46` y `dba0d7fa`, front `670bd623` y `15018bf7`, con el recorrido que arma la plantilla por la pantalla). Queda:
  - usar la plantilla del peor caso (40 catálogos de 200 opciones) tarda entre 4,5 y 7 s (medido el 2026-12-12 con Docker local). Armar la copia en memoria lleva menos de 0,5 s; el resto es el commit. Como el catálogo nace en la misma transacción, el trigger de conteo de E12 (`sync_form_catalog_option_counts`) hace un `UPDATE` del catálogo por cada opción que se inserta: son 8.000 updates, y cada uno dispara `apply_form_catalog_option_counts_on_flush`. Bajarlo pide contar por sentencia, con tablas de transición, y así se toca el conteo compartido de los catálogos de E12.

## Verificación de la etapa 23-asistente

| Comprobación | Resultado |
| --- | --- |
| Contrato del corte | Tipos generados y 810 ejemplos aprobados. |
| E2E local y recorrido | Ocho pasos a 1440 y a 390 con PostgreSQL, WhatsApp e IA simulados. Se midió el tiempo de texto y audio hasta el despacho en ambos anchos. |
| Galería | 90 comparaciones con el lienzo, incluidas las variantes a 320 px. |
| Proveedores reales | La prueba con Meta corresponde a I1 de E10. La calificación con el proveedor de IA se ejecuta con la clave y autorización de la corrida real. |

## Verificación de la etapa 24-varios-asistentes

| Comprobación | Resultado |
| --- | --- |
| Contrato del corte | Tipos generados, errores bilingües y 837 ejemplos verificados. |
| E2E local y recorrido | Cinco pasos a 1440 px y cinco a 390 px con PostgreSQL y Redis. Con WhatsApp y el modelo simulados, Soporte contesta tras la elección en el menú, Ventas conserva el historial al recibir el chat y el principal atiende sin equipo y tras la baja del secundario. |
| Galería | 23 comparaciones con los tableros vigentes, incluidas variantes a 320 px. La lista, la cabecera, el hilo y el detalle identifican al asistente que respondió. |
| Proveedores reales | La recepción y el envío con Meta real y la prueba del modelo real quedan en I1 de E10. |

## Verificación de la etapa 25-documentos

| Comprobación | Resultado |
| --- | --- |
| Contrato y calificación local | OpenAPI, tipos del front y 932 ejemplos verificados. La lectura y el armado se prueban con fixtures y respuestas simuladas. |
| E2E local y recorrido | Pasaron 4 de 4 a 1440 px y 4 de 4 a 390 px con PostgreSQL, Redis, la app y proveedores simulados. Se verificaron el original precargado, un documento sin reconocer, un catálogo desde un Excel y la revisión de un borrador por chat. |
| Galería | 106 escenas comparadas a 1440, 390 y 320 px. Las dos pantallas de Meta en el celular se prueban en I1. |
| I1 de E10 | Calificar los perfiles de leer y armar con IA real y confirmar el Flow r14 con Meta en el celular, incluida la respuesta que omite el original (O38). Probar almacenamiento en la nube y antivirus. |

La revisión de arquitectura y la integral E12–E25 cerraron localmente (KAN-274). Excel de escritorio y teléfono físico diferidos. Meta y nube quedan en E10. Seguir el [orden vigente](plans/plan-de-desarrollo.md#orden-aprobado-del-traspaso-22) para las ampliaciones.

## De la revisión de seguridad del borde (2026-12-12)

- **Passkeys (WebAuthn) como método de ingreso.** Lo más resistente al phishing; se suma a código y Google sin sacar ninguno. Dónde: `docs/features/identidad.md`, ADR 0033 y una etapa propia.
- **Segundo factor opcional para dueños de empresas, y aviso por correo de un ingreso desde un dispositivo nuevo.** Hoy el TOTP es solo de Plataforma. Dónde: `docs/features/identidad.md`.

## De la revisión del plan de la Etapa 10 contra el código (2026-12-12)

- **KAN-825 · decisión 323 aprobada, implementación pendiente.** KAN-57 descarta mensajes y ecos recibidos durante el apagado y conserva la conciliación de estados. Lo pendiente es la entrada aceptada **antes** de perder el último derecho. Al reactivar, revisar mensajes comunes vigentes, vencer los demás con motivo y registrar una sola vez los Flows aceptados con derecho vigente que sigan siendo válidos. Sin respuesta automática retroactiva. [Criterios en Módulos](plans/modulos-y-suscripciones/spec-parte-pasos-y-verificar.md#kan-825--reactivación-de-whatsapp) · [Pares aprobados de la decisión 323](plans/traspasos/22/spec.md#diseño-aprobado-del-traspaso-22).
- **Las cuentas por copia que quedan como degradación aceptada:** la pausa de difusiones de WhatsApp (`WhatsAppBroadcastLimitGuard.cs`, hasta 3×N vueltas tarde con N copias) y el estado del número de Plataforma (hasta 30 s viejo en las otras copias). Revisarlas si se pasa de dos copias.

## Controles con Meta real pendientes

Para la prueba con Meta real del despliegue (I1 de la E10), con el número de una organización de prueba y abriendo cada variante en un celular. La referencia está en [Lo que exige Meta en un Flow](features/whatsapp.md#lo-que-exige-meta-en-un-flow).

- **Formularios por WhatsApp:**
  - Al habilitar las [ampliaciones 317 y 321](plans/traspasos/22/spec.md) con sus [recorridos aprobados](plans/traspasos/22/spec.md#diseño-aprobado-del-traspaso-22), comprobar modo por versión, corrección y confirmación única, plantilla aprobada para el Flow exacto fuera de ventana y reanudación solo tras entrada válida. Usar el piloto autorizado de I1 o la habilitación posterior del canal.
  1. un formulario con los siete tipos, «elegir varias» de 1 a 3 y un título de sección (`TextSubheading`): Meta confirma `PUBLISHED`, un solo Flow, llamado como «Visita a cliente · v1 · ab63a1f9» en el administrador de WhatsApp;
  2. mandarlo a una cuenta en inglés: el formulario llega como se escribió, y el mensaje sin texto del operador, el botón, la ayuda de los números y «Elegí hasta N», en inglés; abrirlo en Android y en iPhone;
  3. completar dejando vacía una opcional, con `12.50` en el número y dos opciones marcadas: el número de la respuesta aparece tras recargar y las opciones quedan en su orden;
  4. mirar qué manda Meta para una opcional vacía y para «elegir varias» sin marcar, y que `12.50` y `12,50` se guardan iguales;
  5. una WABA sin medio de pago, si se puede: queda `AccountUnavailable` visible, no «Sin confirmar» para siempre;
  6. un catálogo a mano, con y sin detalle: la respuesta guarda el texto, el detalle, el código y el catálogo, y se ven igual tras recargar;
  7. «elegir varias» con un catálogo, de 1 a 3: se marcan dos y quedan en su orden;
  8. un catálogo de miembros con filtros, vacío y con opciones, con «Sin incluir a quien lo recibe», y uno de contactos para elegir a un cliente;
  9. una opción dada de baja después de mandar: la respuesta se rechaza sin número, y «Mandar de nuevo» da el número siguiente, sin saltos;
  10. un catálogo de 200 opciones con detalle viaja y vuelve con los ids intactos;
  11. un catálogo con el CUIT en la descripción y una pregunta con presentación propia se ven así en el celular; lo respondido queda sellado aunque cambie el catálogo;
  12. un `Dropdown` con datos y sin endpoint, y un mensaje de unos 35 KB con 331 opciones, en preguntas de catálogo de hasta 200;
  13. el `flow_token` de 128, el cuerpo de 1024 y mandar un formulario por su `flow_name` en lugar de su `flow_id`;
  14. un cliente que vinculó su cuenta ve la tarjeta de su respuesta en «Mensajes»;
  15. «Ver vista oficial» abre la versión publicada en su diálogo, cada catálogo trae sus primeras 20 opciones, una opción con `%` («2 4 D 100%») se ve bien y el marco carga con la política de seguridad de la Api.
- **Plantillas con documento:** la prueba de [Plantillas con documento](operations/whatsapp-plantillas.md#plantillas-con-documento) (alta con PDF en el encabezado, envío y el código de una variable con salto de línea); después se prende `WhatsApp:EnableDocumentTemplateCreation`.

## Rediseño (V7B a V7H)

Lo que falta de las pantallas rediseñadas (decisiones 325 a 335). Las claves son las parejas de la [tabla del front](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/docs/design/estudio/V7A/README.md). Qué se probó está en el [resultado del cierre](plans/modernizacion-visual/README.md#resultado-del-cierre).

- **Control en un teléfono físico,** con TalkBack o VoiceOver y el zoom nativo, para V7B a V7G. La emulación del navegador no lo reemplaza.
- **Con Meta y con IA reales no se probó nada del rediseño.** Va en la I1 de la E10, con los [controles con Meta real](#controles-con-meta-real-pendientes).

| Parejas | Qué falta | Qué espera |
|---|---|---|
| D57–D64 | Tareas automáticas de Plataforma: lista, horario, ejecución e historial | [JP5](plans/trabajos-de-fondo/10-tareas-de-plataforma/plan.md) |
| E26, situaciones 25 a 36 | Exportar mis datos desde Mi cuenta | [KAN-65](plans/despliegue/10-despliegue/exportar-mis-datos.md) |
| F114–F116 | Revisar, responder o descartar lo que quedó sin atender con WhatsApp apagado | [Decisión 323](plans/modulos-y-suscripciones/spec-parte-pasos-y-verificar.md#kan-825--reactivación-de-whatsapp), en Módulos y suscripciones |
| F141 y F142 | Asistencia de Plataforma a una organización con hora de fin, y página de avisos de vencimiento de credenciales. Hoy el vencimiento lo avisa la campana | Son funciones nuevas: que el usuario las pida |
| F143 y F144 | Permisos de conexiones salientes en el rol y en la cuenta de Plataforma. Los permisos de hoy ya están | [KAN-476](decisions/0079-conexiones-mcp-salientes-del-asistente.md) y F141 |
| F145 y F146 | Elegir proveedor y calificar modelos por finalidad. La configuración y el uso de hoy ya están rediseñados | Decisión 318 y [P2](plans/inteligencia-artificial/etapas/ia-p2-proveedores/spec.md) |
| G002–G007 | Carpetas de formularios y catálogos | [E26](plans/formularios/etapas/26-carpetas/spec.md) |
| G033 | **Probar lectura** con un documento de muestra | Un ticket propio: necesita servidor y gasta IA |
| G041 y G051–G053 | Elegir la modalidad y cargar por conversación | [Decisión 317](plans/traspasos/22/spec.md#conversación-y-ventana) |
| G090 y G094–G096 | Crear y editar una plantilla oficial desde el celular. En la computadora ya se puede | Que el contrato [reciba el motivo](features/formularios-diseno.md#biblioteca-de-plantillas) |

G035 y G056 no tienen trabajo: en el celular son pantallas de WhatsApp.

- **Del Asistente no se programaron** el buscador del historial, el diálogo previo a descargar un reporte ni la edición de una transcripción (front #75).
- **En el detalle de un caso, un formulario que no entra en los primeros que se leen sale sin nombre.** El servidor manda solo su identificador. Dónde: `AgentCaseFields.tsx` (front #74).
- **Al responder, el selector no tiene el ⋮ para consultar una opción sin elegirla** (G046). Hoy su detalle se lee en la misma fila. Decidir si alcanza. Dónde: `EntryField.tsx`.
- **En el celular, volver de una respuesta por aprobar lleva a la primera página de la lista.** Ya pasaba antes del rediseño. Dónde: `ApprovalQueue.tsx` (front #74).
- **Si la sesión se cierra mientras alguien carga o corrige una respuesta, pierde lo escrito.** El navegador pregunta si quiere salir y, aunque elija quedarse, lo lleva al ingreso. Pasa solo cuando la sesión termina de verdad. Decidir si se avisa sin sacar la pantalla. Dónde: `onSessionExpired`, en `src/auth/AuthProvider.tsx` (front).
- **Una corrección que se guardó sin que llegara la respuesta, y que la persona cambia antes de repetirla, dice «Otra persona cambió esto mientras lo editabas.» aunque fue ella.** Pide que el servidor diga quién la reemplazó. Dónde: `RecordCorrection.tsx` (front).
- **Si a quien corrige desde la planilla le sacan solo el permiso de aprobar, la pantalla se vuelve a armar y pierde lo escrito.** Dónde: `FormRecordsPage.tsx`, que elige entre la cola y la planilla (front).
- **Tres casos en que la pantalla cambia sin explicar qué pasó con lo escrito** (front). Si alguien corrige la respuesta mientras otra persona escribe el motivo de un rechazo, el diálogo se cierra. Si a quien corrige le sacan también el permiso de ver respuestas, queda «No tenés permiso» sin decir que la corrección no se guardó. Y «Corregir», desde «Por aprobar», sobre una respuesta que otra persona corrigió hace segundos lleva a «Todas» con los datos viejos. Dónde: `Workflow.tsx`, `RecordCorrection.tsx` y `QuickView.tsx`.
- **Al revisar un documento, un número que no entra no dice en qué pregunta está.** Dónde: `FormDocumentReviewService.Prepare`, la salida por `InvalidFieldIds`.
- **Un país sin WhatsApp se explica con dos textos.** El tablero Cuenta-Agregar dice «Todavía no mandamos códigos a números de ese país.» y el servidor, «WhatsApp no está habilitado para ese país.». Elegir uno.
- **La propuesta de formulario del Asistente queda angosta a 768 con las conversaciones abiertas:** hay que desplazar la tabla para ver «Opciones». Además, «Nueva» va debajo del nombre de la pregunta, contra la decisión 263. Pide un diseño. Dónde: `ProposalPreviewBody.tsx` (front).
- **En el teléfono, cinco listas no ofrecen «Ordenar por» y Dueños sí:** Módulos y Dominio de una organización, las organizaciones de una cuenta, los catálogos de una plantilla y «Cómo viene leyendo». Decidir si se suma.
- **En Chats, el ofrecimiento de vincular la cuenta puede salir antes que la bienvenida** (3 de 150 veces, con WhatsApp simulado). Dónde: `WhatsAppAttentionBotWriter.cs`.
- **Detalles chicos** (front). Al entrar con Tab al contenido de una pestaña, el panel toma el foco sin contorno (`tabs.tsx`). La Biblioteca de la organización ordena los catálogos de una plantilla solo por nombre, y en Plataforma también por cantidad de opciones (`TemplatePage.tsx`). Volver a una respuesta del Asistente que está en camino tardó una vez casi 9 segundos en mostrar el texto, con la red lenta simulada.
