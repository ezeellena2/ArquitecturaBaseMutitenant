# Backlog de la revisión de Etapas 0 a 3c

**Estado:** en curso · lo que las revisiones dejaron para una etapa posterior.

## Observaciones de la puerta de la base de la 12

- **Un cuelgue que no se repitió.** En el recorrido del 2026-11-19, `/api/reference-data` y `/api/directory` quedaron colgados una vez en el E8-02: el país del teléfono se quedó en «Cargando…» y el idioma, vacío. No se repitió en cuatro corridas, con el corte de antes de los arreglos y con el de después. Lo que respondió no toca la base ni la caché; lo que se colgó sí. Si vuelve a pasar, mirar Redis y la conexión a la base en el entorno del recorrido. El informe está en `.local/puerta-base-12/2026-11-19/recorrido-fallo-original/`.
- **Los listados paginados no guardan caché.** En el front, `usePagedQuery` pasa `staleTime: undefined` y eso pisa los 30 s de la app: cada listado vuelve a pedirse siempre. Hay que corregirlo con un test que cuente los pedidos al volver a una lista.

## Observaciones de 3c para etapas posteriores

- `InvitationPage` sincroniza el fragmento de invitación a estado local después de retirarlo de la barra de direcciones; oxlint informa `react(set-state-in-effect)`. Refactorizar ese paso manteniendo que el token no llegue a la primera consulta mientras siga en la URL. El lint termina con código 0 y el E2E real cubre el flujo; no bloquea 3c.

## Observaciones de E4 para etapas posteriores

- **73.** En la puerta de documentación a ciegas, una respuesta ubicó una guía en `docs/guides/` sin precisar el archivo. Aclarar los punteros de `AGENTS.md` cuando se amplíen las recetas; la ubicación de la carpeta fue correcta y no afecta un flujo ni la seguridad.

## Observaciones de E6 para etapas posteriores

- La maqueta de Auditoría muestra el total de eventos del período en el subtítulo. El endpoint actual usa cursor y evita contar toda la tabla append-only; la pantalla conserva un subtítulo genérico en lugar de mostrar una cantidad parcial como si fuera el total. Definir una estrategia de recuento solo si se prioriza esa cifra.

## Observaciones de E5 para etapas posteriores

- El comentario «El backoffice comienza en E9» en `../ArquitecturaBaseMutitenantFront/src/layouts/navigation/platform.ts` quedó desactualizado: Plataforma se implementa en E5. Corregirlo cuando se actualice esa navegación; el comentario no rompe un flujo ni cambia la autorización.

## Observaciones de 3b para etapas posteriores

- Publicación administrativa de versiones legales: usar la administración prevista para plataforma cuando nazca su pantalla. La 3b permite leer/aceptar; el E2E publica solo en su propia base y el recorrido manual tiene SQL local explícito.
- Propagar `maxLength` desde las validaciones de texto al OpenAPI para que el formulario derive límites del contrato. El límite actual de nombre se valida en ambos lados y el backend sigue siendo autoridad.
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
- **13.** Ningún test verifica que las claves de HybridCache salgan de CacheKeys
- **16.** NoManualFormattingTests sigue sin ver la interpolación sin formato (`$"{monto}"`) ni con alineación
- **17.** SensitiveToStringLoggingTests da verde con contratos que sí filtran datos en ToString()
- **19.** VersionedContractTests asocia contratos y entidades por el nombre, y no ve un DELETE sin cuerpo
- **20.** react/jsx-no-literals con la configuración por defecto no frena textos en llaves ni en atributos
- **21.** Nadie verifica «sin any ni @ts-ignore», aunque la ficha dice que lo hacen tsc y oxlint
- **29.** Punto 17 incompleto: el contrato no tiene el caso 0.082/«8,2 %» con parseInput y el lector del front no lo lee
- **31.** El script de importación pasa cada secreto como argumento de línea de comandos
- **32.** Respuesta pública que cambia según Accept-Language sin `Vary`, y el If-None-Match no admite listas ni ETag débiles
- **33.** El handler global loguea la excepción completa (mensaje incluido) que OperationLog evita loguear a propósito
- **34.** La metadata de un Error puede duplicar miembros RFC (status, title, type) en el JSON del ProblemDetails
- **35.** Una excepción o un 5xx después del commit libera la clave y el reintento duplica
- **36.** El replay pierde Location y los demás encabezados de la respuesta original
- **37.** El texto que entra por la query no se limpia: la búsqueda recibe invisibles y NFD sin normalizar
- **38.** MoneyJsonConverter acepta importes que ni el front ni numeric(19,4) pueden representar
- **39.** Al escribir, un DateTime Unspecified sale con Z y uno Local se convierte con la zona del servidor
- **40.** Money no tiene esquema OpenAPI: el conversor propio deja el esquema vacío y el front genera `unknown`
- **41.** Los tres secretos de PostgreSQL de E2 no están documentados ni los revisa verificar.ps1
- **42.** La API tipada de DisplayFormatter cubre 5 de los 23 formatos: fecha civil, duración, relativo, enum, id fiscal y correo siguen solo en el despachador interno
- **44.** Culture.Create rechaza separadores de miles que son espacios (NBSP/NNBSP): sumar fr-FR, pt-PT, ru-RU o pl-PL rompe el arranque
- **45.** PhoneNumber rechaza números E.164 válidos de 7 dígitos
- **46.** Una organización con error detiene el trabajo de todas las siguientes
- **47.** (Resto tras B2 de la E9) Ninguna guarda verifica que toda clave de caché salga de `CacheKeys`: `CacheArchitectureTests` vigila quién llena la caché, no cómo se arma la clave
- **48.** Una carrera con ReleaseAsync convierte un reintento legítimo en 500
- **49.** Búsqueda y cursor van como constantes SQL: un plan y una compilación de EF por cada término o cursor
- **53.** Ningún test asegura que cada zona habilitada del catálogo (IANA 2026d) exista en el runtime
- **54.** /health (readiness) no revisa la base aunque el doc y el comentario dicen que se sumaba en E2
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
- **65.** Los encabezados ordenables no bajan de línea y no muestran el sentido del orden
- **66.** FormField marca «obligatorio» solo a la vista
- **67.** La guarda de columnas reales va a fallar con el primer columns.tsx correcto
- **68.** El nombre accesible de CountrySelect reemplaza el rótulo del FormField, y MultiSelect no expone lo elegido
- **69.** EmailField con type="email" altera y rechaza correos que el contrato acepta, y no normaliza a NFC
- **70.** TaxIdField oculta y da por inválido un tipo fiscal guardado que después se deshabilitó
- **71.** El halo de foco de los controles no usa --foco-halo, como piden tema.md y accesibilidad.md
- **72.** renderWithProviders usa un QueryClient sin el manejo global de errores de producción
- **74.** `mt_app` conserva `INSERT` y `UPDATE` sobre los once catálogos globales de `platform` (KAN-23 le sacó solo el `DELETE`), porque el seed de arranque (`ReferenceDataSeeder`) los sincroniza con ese rol (ADR 0052). Cerrarlo pide sembrar con `mt_owner` en el job del bundle y que el seed de arranque solo verifique. Dónde: `RestrictRuntimeReferenceAndAuditPrivileges`, `RuntimeRoleTableGrantsTests`.

## Queda afuera de la segunda parte de la base

Lo que trajeron los traspasos 15 a 18 y la [segunda parte de la base](plans/formularios/base-de-la-12-segunda-parte.md) mandó a otra etapa. Lo demás de esos traspasos ya está programado y vive en sus fichas. Nada de ArquitecturaBase pasó todavía su prueba integral.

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
- **E18:** el visor de fotos muestra la fecha de cada una (O21).
- **E19:** la vista previa del formulario aplica las condiciones (O17).
- **E20:** el cálculo en vivo lee los números con `parseDecimal` y la cultura de la cuenta, y no muestra resultado mientras la validación marque uno como ambiguo; «Enviada» usa la misma lectura (O19). A 1024 px, «Solo en la app» entra en su tarjeta (O18).
- **E21:** el panel de revisar y la pantalla completa cuentan y recorren lo mismo («1 de 2 por aprobar») (O22); «Enviada» dice el estado que quedó después de las reglas, también «Por resolver» (O23).
- **E23:** una sugerencia hacia un formulario que publicó otra versión lo nombra y dice qué hacer (O20); una sugerencia armada antes de tomar la conversación y mandada después la rechaza el servidor con un 409 claro, que la pantalla no muestra como un resultado incierto (O32); un audio que el proveedor devuelve vacío no deja a la persona sin respuesta (allá queda sin derivar); y ante un pedido que junta un formulario y otra pregunta, el motor propone solo el formulario (154).
- **E25:** después de importar en un catálogo que propuso la IA, la cabecera muestra su estado sin recargar (O24); Meta no devuelve en la respuesta el archivo precargado en un Flow, así que la copia guardada cuenta antes del mínimo de la pregunta (O38); el resumen no dice dos veces el código y la opción que salen de la misma columna (O34); «Este comprobante ya se cargó» no se dice si el primero solo se propuso (O37 y O46); el banco de origen que se ve en el logo queda sin leer (O45); y el monto de un comprobante de débito llega negativo, y un negativo resta en el tablero (O47, importante, sin decidir). Lo que no tiene la forma de su validación ya lo decide la 277.
- **Toda la app:** después de cerrar un diálogo, el primer clic en otra fila o en el menú funciona (O2); al llegar al tope de caracteres, el campo lo dice (O26); un dato que falta dice «—», nunca «?» (O9); con la Api caída, recargar no deja «Cargando…» para siempre: a los segundos dice qué pasa y ofrece «Reintentar» (O40); en desarrollo, StrictMode lee dos veces y puede chocar con una cuota (O33), así que un «Hiciste demasiadas solicitudes» ahí se mira antes de culpar al código. En el ingreso, después de un código equivocado, escribir encima reemplaza lo de las casillas (O5, a confirmar con el teclado). A 320 px, el nombre largo de un área de un rol baja de renglón sin tapar su (i) (O11).
- **No aplican acá:** O4 (allá tampoco un administrador corrige el correo de otra cuenta; si se decide, llega en el traspaso 18), O6 («Arquitectura Base» se lee bien en el asunto), O8 y O12 (eran del panel de carpetas, que se fue), O25 (el front no valida con esquemas estrictos: los tipos salen del OpenAPI y `contracts:check` los compara), O27 (ya está en [configuración](operations/configuracion.md), §4) y O28 (la [ADR 0043](decisions/0043-las-pantallas-dicen-si-hay-cuenta.md) ya lo resuelve así).

## Para después de la etapa base-de-la-12-segunda-parte

- **Borrar `LongDatePattern` de `Cultures`, del generador y de la respuesta de reference-data.** Queda sin uso desde la B10, y según la 0060 se borra en un despliegue posterior. Dónde: `scripts/datos-de-referencia/cultures.source.json`, `generar.mjs`, `Domain/ReferenceData/Culture.cs`, `CultureConfiguration.cs`, `ReferenceDataHttpResponse.cs` (spec, sección Datos) (B10).
- **`InvitationAcceptanceGuard` (aceptar una invitación con la sesión abierta), `InvitationFlowContext.SignInAsync` y `GoogleMethodLinker` (vincular Google desde Mi cuenta) todavía rechazan una cuenta bloqueada.** Después de la B4, quien entró con Google estando bloqueado no puede aceptar una invitación ni vincular Google hasta que termine el bloqueo. La spec nombra solo `GoogleAccountGuard` y `ExternalLoginService`; si el bloqueo por códigos frena también estos flujos con sesión es una decisión de producto que no está escrita. Dónde: `Application/Services/Invitations/InvitationAcceptanceGuard.cs:55`, `Api/RequestContext/InvitationFlowContext.cs:89`, `Application/Services/Identity/GoogleMethodLinker.cs:23` (B4).
- **El contexto del worker (`AssistantTurnWriter.ClaimAsync` / `ListMessagesAsync`) todavía hace `Enum.Parse` del rol y el estado: si una conversación ilegible recibe un turno nuevo, el claim lanza en vez de saltear lo que no conoce.** La 0064 §6 dice que la pestaña descarta lo que no conoce. Dónde: `Application/Modules/Assistant/Services/AssistantTurnWriter.cs` (ClaimAsync) y `AssistantTurnRequester.AdmitAsync`; spec, paso 15 (B14).
- **Que `importar-desde-arquitecturabase.ps1` también copie a user-secrets el ClientId de Google y la cuenta de Gmail (UserName y FromAddress).** Hoy copia solo los seis secretos; ahorraría pasos en I1. Dónde: `scripts/secretos/importar-desde-arquitecturabase.ps1` y `docs/operations/configuracion.md` §2 (B9).
- **En la §3 de configuracion.md, la fila de `Authentication:Issuer` dice `https://localhost:5174/`, pero `appsettings.Development.json` usa `https://localtest.me:5174/`.** Dónde: `docs/operations/configuracion.md` §3 (B9).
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
- **Actualizar la confirmación «¿Guardar la configuración?» de Config-Plat para que nombre los plazos y el nombre y los correos.** Hoy dice solo cómo entran las personas y organizaciones y los límites de uso. Dónde: `src/locales/es/platformSettings.json` (confirmDescription) (F13).
- **Un texto propio para el tope de «Conversaciones del Inicio» en Asistente › Configuración de Plataforma, que nombre el máximo.** Con más de 30 días el campo dice «Ingresá un número entero mayor que cero.». Dónde: `src/modules/assistant/settings/settingsForm.ts` (integración).
- **Que el artículo de ayuda «Administrar WhatsApp» le llegue también a quien entra a Configuración de WhatsApp solo con `settings.read`.** El artículo pide `whatsapp.manage`. Dónde: `Infrastructure/Modules/Assistant/Help/Articles/index.json` (`whatsapp.admin`) (integración).
- **Sumar `dailyResetTimeZoneId` a los estados del asistente de la galería vieja de la 8b.** Si se vuelve a capturar, el cupo agotado se formatea en la zona por defecto. Dónde: `scripts/capturas/etapa-8b.json` (front) (integración).
- **Poner al día los selectores de la suite «E2E completo» después de la base 2.** El E2E real de la puerta se corrigió en `2ba6f0c9`: el ⋮ de una fila se busca en su pestaña, Legales se lee en su tabla y los roles de una invitación se eligen en el Picker (`option`, no `menuitemcheckbox`). Varios `e2e-completo-*.mjs` todavía usan los selectores viejos. No es parte de la puerta. Dónde: `scripts/e2e-completo-negocio.mjs` y los demás `e2e-completo-*.mjs` del front (puerta).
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
- **Escribir en la regla el formato de los archivos de ejemplos.** Hoy está solo en el comentario de `check-contracts.mjs`. Dónde: `docs/rules/api-http.md`, viñeta «Ejemplos de una corrida real» (F2).
- **Extender a los readers de WhatsApp y del Asistente el control de índices trigram (`ModuleSearches`).** Sus `ApplySearch` no tienen control de índice. Dónde: `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Persistence/SearchIndexTests.cs` (B2).
- **Nombrar `EditableTable` junto a `DataTable` y `List` donde se dice que «una tabla es DataTable o List».** Dónde: `F/src/shared/ui/ui-usage.test.ts` (comentario de la línea 7) y `docs/rules/pantallas-y-ui.md` del front (F4).
- **En el listado, `optionsCount` de un catálogo de miembros sigue en null; el plan pedía contar los que cumplen los filtros.** Choca con el orden por `optionsCount` en SQL y suma una consulta por fila. Dónde: `FormCatalogReader` y `FormCatalogService.ListAsync` (B4).
- **La validación del cliente marca el código repetido en las dos opciones; el tablero y el back, solo en la posterior.** Dónde: `F/src/modules/forms/hooks/useCatalogEditor.ts` (`rowErrors`), estado «Código repetido» de FRM-Catalogo-Opciones (F6).
- **Dibujar los estados que el tablero no trae: la grilla de pegar de un catálogo tipado, cada lista vacía de la revisión y «Aplicar» sin filas con error.** Dónde: tablero FRM-Catalogo-Importar (F7).
- **El motivo `ChannelUnavailable` dice «WhatsApp no está disponible.» y el tablero FRM-Catalogo-Contactos («Sin WhatsApp») dice «La organización no tiene WhatsApp.».** Dónde: `F/src/modules/forms/locales/{es,en}/enums.json` (F8).
- **Que la búsqueda de opciones use el índice de trigramas `IX_FormCatalogItems_Search_*`.** Hoy recorre el índice por catálogo (hasta 10.000 entradas) y filtra; anda, pero se puede notar con más carga. Dónde: `FormCatalogReader.ListItemsAsync` y `FormCatalogVolumeTests.cs` (B8).
- **Sacar `Forms.Catalog.ItemInUse` de `NotReachableYet` y grabar su ejemplo cuando una opción se pueda usar (E13).** Dónde: `tests/ArquitecturaBaseMultitenant.ArchitectureTests/Modules/Forms/FormsContractExamplesCoverageTests.cs` (B8).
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

Lo que recorre la verificación de esta etapa, el segundo hito, después del código listo ([conducir una etapa](guides/conducir-una-etapa.md)). Viene del plan, que se retiró con el código listo del 2026-11-27; la spec es la [de la E12](plans/formularios/12-catalogos.md).

- **E2E real** (`F/scripts/test-e2e-real-forms.mjs`, nuevo, con sus casos en `test-e2e-real.test.mjs`): los cinco casos de la §15 de la spec, habilitando antes `forms` en la organización.
- **Recorrido** (`F/scripts/recorrido-usuario-forms.mjs`, nuevo): `armar-un-catalogo` y `catalogo-con-filtros`.
- **Galería** (`F/scripts/capturas/etapa-12.json`), a 1440, 390 y 320: los quince tableros de la etapa, los trece de la §10, sin `FRM-Catalogo-Nuevo` ni `FRM-Catalogo-Tipo`, y la propuesta con su teléfono.
- El retiro del módulo no se prueba en esta etapa (C13).

## Para después de la etapa arreglos-revision

Vienen de la sección «Para después» del plan, que se retiró con el código listo del 2026-11-28 (el detalle de cada hallazgo, en `.local/antigravity/verificacion/00-verificacion.md`, fuera de git), y de la revisión y los arreglos de la etapa:
- **Escala, antes de pasar de unas 50 organizaciones:** Legal sin caché en cada pedido (T03-01), el Outbox secuencial sin señal (el resto de T03-03), los sondeos del front (T09-04, T04-17), la cola de entrada (T03-10) y los índices (T03-13).
- **Meta:** un primer país sin tarifa (T05-06).
- **El PIN de un número que se vuelve a conectar:** `WhatsAppChannel.Disconnect` borra el PIN, así que conectar el mismo número más tarde en una fila nueva lo registra con un PIN nuevo, y con la verificación en dos pasos Meta responde 133005. El número de Plataforma que se crea desde la configuración tampoco tiene PIN. Hay que decidir si se conserva el PIN o se le pide a la persona que lo resetee. Dónde: `WhatsAppChannel.Disconnect` y `WhatsAppChannelBootstrapService` (KAN-42).
- **Meta en la respuesta de conectar y desconectar:** la suscripción y la baja de la WABA van después del commit, pero suman la latencia de Meta a la respuesta; sacarla pide una cola o un trabajo de fondo. Dónde: `WhatsAppNumberService.ConnectAsync` y `DisconnectAsync`, `PlatformWhatsAppNumberService.ConnectAsync` (KAN-107).
- **Decisión de producto:** reconectar un número sin empresa lo deja atendiendo a toda la organización, aunque antes atendiera a una empresa. Dónde: `WhatsAppChannel.Reconnect` (KAN-42).
- **Una difusión cancelada justo cuando sale un mensaje:** el que ya pasó el control al mandar todavía sale; la ventana es de milisegundos. Dónde: `WhatsAppCloudClient` (Tanda 17-Back, segunda ronda del #36).
- **La cola de una cancelada que no se vacía en `CancelledQueueWindow`** (24 h, por ejemplo con el worker caído): esos mensajes quedan postergados para siempre en el outbox; falta un barrido que los termine. Dónde: `WhatsAppBroadcastDispatchService` (Tanda 17-Back, segunda ronda del #36).
- **Un `TokenInvalid` tardío puede marcar para reconectar un número ya reconectado:** el del outbox y el del estado 0/190 del webhook. Hace falta que `OutboxDeliveryReceipt` lleve una marca de la credencial usada (por ejemplo, un hash del `EncryptedToken`) para comparar, como ya hace la sincronización de plantillas. Dónde: `OutboxDeliveryReceipt` y `WhatsAppChannelUsageWriter` (Tanda 17-Back, segunda ronda del #36).
- **La restricción que termina borra la falta de pago:** `ApplyPayment` la ignora mientras hay una restricción. Se corrige sola con el próximo envío rechazado o con «Comprobar». Dónde: `WhatsAppChannel.ApplyPayment` (Tanda 17-Back, segunda ronda del #36).
- **Una consulta por clave primaria por cada mensaje de difusión al mandar:** medirla si se sube el ritmo. Dónde: `WhatsAppCloudClient` (Tanda 17-Back, segunda ronda del #36).
- **Una pausa con un plan viejo:** `ApplyAsync` puede pausar una difusión con lo que vio antes del lock, si el número se recuperó en el medio, y después hay que reanudarla a mano. `WithdrawAsync` ya vuelve a mirar la regla bajo el lock. Dónde: `WhatsAppBroadcastDispatchService.ApplyAsync` (Tanda 17-Back, tercera ronda del #36, CodeRabbit 4774410653).
- **Mensajes atados a un número bloqueado:** lo encolado en un número bloqueado queda postergado aunque la difusión siga por otro número sano, y no se mueve; esos destinatarios figuran como enviados y la difusión no se pausa. Dónde: `WhatsAppBroadcastDispatchService` y `WhatsAppCloudClient` (Tanda 17-Back, tercera ronda del #36, CodeRabbit 4774410665).
- **El freno que muestra el detalle de una pausa:** si lo que frena hoy es la aprobación de la plantilla en otra cuenta, el detalle sigue mostrando el número y el motivo guardados, y «Reanudar» falla por la plantilla. Dónde: `WhatsAppBroadcastService` (Tanda 17-Back, tercera ronda del #36, CodeRabbit 4774410677).
- **Pantallas:** el hilo de más de 100 mensajes (T04-10, T09-03), los avisos pegados del chat (T04-15), el Bot que guarda con la versión viva (T09-02), el asistente con `DailyReached` (T04-16) y la `Idempotency-Key` de Catálogos después de un 400 (T09-06).
- **Módulos:** el resto de T01-02 (Formularios no tiene guía de retiro y `ModuleRemovalGuideTests` lo tiene como pendiente; falta el retiro de prueba de WhatsApp con la guía nueva; sin el Asistente, la proyección de permisos de empresa y, con los dos módulos afuera, el control de `ModuleLimitArchitectureTests` se quedan sin caso) y los pares Organización y Plataforma de bots, números y plantillas de WhatsApp (el resto de T01-03: las conversaciones y los equipos ya comparten editor desde KAN-61).
- **Lo que KAN-82 no suelta:** si después de suspender una cuenta falla la liberación de sus chats tomados (en una organización o al leer sus organizaciones), queda en el log, la suspensión responde bien igual y no se reintenta (el chat se pasa a mano); y una cuenta con la baja pedida conserva sus chats tomados hasta que la baja se ejecuta. Dónde: `WhatsAppAccountSuspensionObserver` y `WhatsAppAccountDeletionParticipant.OnRequestedAsync` (revisión de la auditoría KAN).
- **Bajos:** los de la verificación que ninguna tarea arregla de paso.
- **Decisiones de producto pendientes:** una WABA en dos organizaciones (T02-09), una conversación guardada que nombra a alguien dado de baja (T06-10), el tope del asistente en Personal antes de prenderlo (T06-04), la escala de escritorio al 75 % (T09-11) y el arnés de punteros (T01-08).
- **Que el conductor no lance una tarea del plan que ya está tomando otra sesión en main.** B1 la programaron a la vez un carril y la sesión de KAN-12, y la copia del carril quedó con dos commits que no se pueden entregar (con B2 y B3 pasó lo mismo). Dónde: `scripts/arneses/carril.mjs` o el workflow `etapa.js`: mirar `git log --grep "Tarea: <plan>/<id>"` y los cambios sin commitear de main antes de lanzar y antes de entregar (B1).
- **`RemoveByAccountAndPhoneAsync` sigue cambiando `app.tenant_id` con `set_config` dentro de la transacción de quitar un teléfono, porque no hay una forma limpia dentro de las reglas sin perder algo** (revisado en KAN-13). Entra al espacio personal y a cada organización vinculada, lee `tenant.WhatsAppChats` por SQL y deja la auditoría del vínculo en cada parte. No va con `ITenantScope.Enter`: quitar el teléfono corre en la única transacción de identidad, con la cuenta bloqueada, y `TenantContext` rechaza entrar con la transacción abierta; ningún alcance ve a la vez los vínculos de la persona y los chats de las organizaciones (el vínculo no guarda el número del cliente), y el interceptor de auditoría rechaza una entidad de otra parte. Está acotado: `set_config(…, true)` vale solo para esa transacción, la RLS sigue forzada (cada paso ve solo las filas de la parte en la que entró), las organizaciones salen de los vínculos de la propia persona y el método restaura `app.tenant_id` al salir; [guardado](rules/guardado.md) ya lo declara y lo prueba `WhatsAppPhoneLinkObserverTests`. Las dos salidas, para decidir: escribirlo como excepción en [multitenancy](rules/multitenancy.md), o guardar el número en el vínculo (columna nueva, que se lee un despliegue antes de escribirse) y borrar los vínculos después del commit con un trabajo de fondo por organización, que pierde la atomicidad con la baja del teléfono. Dónde: `src/ArquitecturaBaseMultitenant.Infrastructure/Modules/WhatsApp/Persistence/WhatsAppConversationLinkRepository.cs` (commit 2b4b7db7); `docs/rules/multitenancy.md` (B3).
- **Revisar el nombre `SpreadsheetScanner`.** El plan pedía un sufijo de la lista cerrada de capas-y-flujo, y «Scanner» no está; ningún test lo controla en Infrastructure. Dónde: `src/ArquitecturaBaseMultitenant.Infrastructure/Spreadsheets/SpreadsheetScanner.cs`; `docs/rules/capas-y-flujo.md` (B2).
- **Un PDF con un stream `LZWDecode` o `Crypt`, o con un filtro que el medidor no conoce, se rechaza como `Assistant.Provider.ContextTooLarge` aunque sea chico.** La persona lee «demasiado grande» por un archivo chico; hay que ver si esos filtros se cuentan por su largo crudo o si el rechazo se queda así a propósito. Dónde: `src/ArquitecturaBaseMultitenant.Infrastructure/Modules/Assistant/AssistantTurnContextGuard.Pdf.cs` (`PdfFilter.Unsupported`) (B7).
- **Que `OrganizationPendingTool` deje de comparar el pendiente de WhatsApp con los textos fijos `"whatsapp"` y `"numberPaymentMissing"`, o que un test de contrato compruebe que siguen iguales a las constantes del módulo.** El núcleo no puede referenciar el módulo y copia los textos a mano: si el módulo renombra `Area` o `Kind`, `org_pending` vuelve a cortar el turno con `QuickQueryNotAvailable` sin que falle ningún build. Dónde: `src/ArquitecturaBaseMultitenant.Application/Modules/Assistant/Tools/Business/OrganizationPendingTool.cs:30` (B8).
- **Que no se pierda el motivo de un «failed» que llega por el webhook antes de que exista la fila «accepted».** `WhatsAppDeliveryObserver.RecordAcceptedAsync` aplica el estado Failed de los avisos guardados, pero esos avisos no conservan el código de error: el mensaje queda «No se pudo enviar» sin motivo. Pasa poco. Dónde: `src/ArquitecturaBaseMultitenant.Application/Modules/WhatsApp/Services/WhatsAppDeliveryObserver.cs` y `WhatsAppWebhookWriter.cs` (B5).
- **Que los contratos generados dejen de aparecer como modificados después de cada build:** `docs/contracts/*.json text eol=lf` en `.gitattributes`, o que el generador escriba con el fin de línea del repo. Con `core.autocrlf=true`, el build reescribe `assistant-actions.json` y `openapi.json` con LF sin cambio de contenido; eso frena `carril.mjs preparar` y confunde a las sesiones sobre de quién son esos cambios. Dónde: `.gitattributes` y el generador de `docs/contracts` (B11).
- **Tomar, Responder y Mandar plantilla en un chat de la organización no toman el lock de la persona ni vuelven a mirar adentro de la transacción si quien toma puede atender esa bandeja; «Transferir» sí, desde 6c563251.** Es la misma carrera de B12: si en ese momento se edita el rol o se suspende a la persona, el observador no encuentra chats que liberar y enseguida el Take confirma. La ventana es corta. No es un arreglo chico: el lock va antes de `GetForUpdateAsync` en los tres caminos (después invierte el orden contra Transferir y puede trabar las dos transacciones), suma un lock a cada envío y hay que elegir qué error ve la persona. Dónde: `src/ArquitecturaBaseMultitenant.Application/Modules/WhatsApp/Services/WhatsAppConversationService.cs` (`TakeAsync`, `SendAsync`, `SendTemplateAsync` y el `TakeAsync` privado); también `WhatsAppAccountDataRemover.ForgetOrganizationAuthorAsync`, que libera chats sin `LockAssigneesAsync` (última revisión).
- **La búsqueda bajo la RLS no usa los índices de trigramas:** el `LIKE` sobre `f_unaccent(lower("Name"))` no es *leakproof*, así que con la política activa PostgreSQL no lo lleva a `IX_PublicPages_Search_Name` y cada búsqueda del directorio recorre toda `public_site.PublicPages` (89,5 ms y 200.001 filas con 200.000 fichas; sin RLS, una fila por el índice). Lo mismo pasa con los `IX_*_Search_*` de las tablas `tenant`, aunque ahí el recorrido queda acotado a las filas de la organización. Dónde: `Infrastructure/Persistence/Readers/DirectoryReader.cs`, `ApplySearch` en `Persistence/Extensions/QueryableExtensions.cs` y la migración `20261007144408_PublicDirectoryIndexes` (Tanda 11A-A, KAN-123; ticket KAN-277).
- **Índices por `StorageKey` para la limpieza del asistente:** `(TenantId, StorageKey)` en `tenant."AssistantAttachments"` y `(StorageKey)` en `platform."PlatformAssistantAttachments"`; hoy `AssistantRetentionRepository.ListReferencedStorageKeysAsync` recorre los adjuntos de cada organización (Tanda 11A-A, KAN-18).
- **Un índice parcial, creado con `CONCURRENTLY`, para el `NOT EXISTS` de la reserva de la cola de entrada** (KAN-187): `ClaimNextAsync` busca, por cada candidata, otra entrada o eco sin procesar del mismo contacto en el mismo número, y hoy lo resuelve con `IX_WhatsAppMessages_ContactId`, que recorre todas las filas del contacto, también las ya procesadas, que se conservan para deduplicar. Va un índice sobre `identity."WhatsAppMessages"` (`PhoneNumberId`, `ContactId`, `ReceivedAtUtc`, `OccurredAtUtc`, `Id`) con el filtro `"ProcessedAtUtc" IS NULL AND "NextAttemptAtUtc" IS NOT NULL`, en una migración con `CREATE INDEX CONCURRENTLY` sin transacción ([migración](guides/migracion.md)). Dónde: `src/ArquitecturaBaseMultitenant.Infrastructure/Modules/WhatsApp/Persistence/WhatsAppMessageRepository.cs` (`ClaimNextAsync`) y `WhatsAppMessageConfiguration.cs`.
- **Un lease entre copias para `AssistantRetentionWorker` e `IdempotencyCleanupWorker`** en `PeriodicWorker` (E10, KAN-122). Mientras tanto, `SKIP LOCKED` evita que las copias se esperen y las dos pasadas son idempotentes.
- **Anotar en `docs/rules/tests.md` la convención de `ManualJobsFixture` y `ManualJobsGroup`** (un host sin trabajos de fondo para las pruebas que corren a mano un worker que barre toda la base), y revisar si otras pruebas que hacen eso sobre la `ApiFactory` compartida tienen el mismo riesgo que KAN-275 (Tanda 11A-A).
- **El filtro de contactos por etiqueta no tiene índice bajo la RLS:** con `FORCE ROW LEVEL SECURITY`, PostgreSQL lleva al índice solo las condiciones *leakproof*, y ni `&&` sobre arreglos ni un GIN de expresión lo son; un GIN en minúsculas para `Tags` no se usaría nunca con `mt_app` (por eso KAN-118 lo sacó). Hoy el filtro queda acotado por `(TenantId, …)` y descarta en memoria del plan. Si hace falta que escale, la salida que sirve con la RLS es una tabla de etiquetas normalizada con un B-tree `(TenantId, TagLower, CustomerId)`, agregada en un despliegue y usada en el siguiente. Dónde: `WhatsAppContactReader.ListStructuredAsync` (Tanda 11A-B, KAN-118; ticket KAN-277).
- **`PlatformWhatsAppChats` no tiene índice por `AssigneeUserId`:** la insignia de Plataforma cuenta la tabla entera para «Sin tomar». Dónde: la configuración de `PlatformWhatsAppChat` y `WhatsAppConversationReader.CountAsync` con bandeja nula (Tanda 11A-B).

## Verificación de la etapa arreglos-revision

Lo que recorre la verificación de esta etapa, el segundo hito, después del código listo ([conducir una etapa](guides/conducir-una-etapa.md)). Viene del plan, que era también su spec y se retiró con el código listo del 2026-11-28; lo que trajo está en las fichas de [Identidad](features/identidad.md), [WhatsApp](features/whatsapp.md), [Organizaciones](features/organizaciones.md) y [Asistente](features/asistente.md).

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
- **Para la I1 de la 10:** el eco real de la B10; los ajustes de despliegue están en la B7 de su [plan](plans/2026-10-16-etapa-10-despliegue.md).

## Para después de la etapa 13-campos

- **Para probar en la prueba integral del bloque:** los tres pasos de Catálogos (FRM-01 a FRM-03) a 390 no corrieron en la verificación: el recorrido entero se cortó antes, en E11-09 y después en B12B-12. Con el recorrido por etapa alcanza `node scripts/recorrido-usuario.mjs --no-build --width=390 --etapa=13-campos`. Es lo que falta de KAN-261 y va al cerrar KAN-260. El arreglo del front que lo frenaba (en el teléfono, «Agregar condición» no se apagaba mientras cargaban las columnas de `sources/members` y FRM-02 se pasaba de tiempo en la pieza «Columna») ya entró con KAN-261.
- **B12B-12 a 390 («Una invitación en cada estado de entrega»):** se pasó de tiempo en un clic (`locator.click`, 30 s) en la repetición del 2026-11-28; a 1440 pasa. Mirarlo en la prueba integral del bloque, que corre el recorrido entero. Dónde: `F/scripts/recorrido-usuario-base12b.mjs`.
- **Para probar a mano:** la entrega por Meta Cloud (estado delivered) de WhatsApp, y el CUIT en la descripción de WhatsApp (FRM-07) en un teléfono real. El E2E lo comprueba con el canal privado de Testing y el teléfono de la fixture.
- **Exportar un catálogo con muchas fuentes:** cada fuente «De un catálogo» cuesta hasta tres lecturas, más las tandas de la fuente entera si pasa el umbral; con 20 fuentes conviene una consulta para todas. Lo mismo al aplicar una importación con muchas fuentes grandes, que lee hasta 20 × 11 tandas dentro de la transacción (acotado por los topes). Dónde: `FormCatalogImportService.AddExportTextsAsync` e `ImportOptionsAsync` (Tanda 13, KAN-168).
- **Buscar el texto de una opción por índice:** hoy `ListOptionsByTextsAsync` recorre la fuente (unos 14 ms cada 10.000 opciones). Una columna `TextNormalized` con índice `(TenantId, CatalogId, TextNormalized)`, como `CodeNormalized`, lo resolvería por índice exacto; pide una migración en dos despliegues (ADR 0060). Dónde: `FormCatalogReader.ListOptionsByTextsAsync` (Tanda 13).
- **Los índices de trigramas de las opciones no llevan `TenantId`:** `IX_FormCatalogItems_Search_Text` y `IX_FormCatalogItems_Search_Code` cubren todas las organizaciones, y con textos comunes cada búsqueda cuesta según la tabla entera (4,8 a 7,5 ms y 300 a 700 buffers con 220.000 filas). Afecta a `ListItemCandidatesAsync` del asistente y a la búsqueda de `ListItemsAsync` (Tanda 13).
- **Anotar en `docs/rules/paginado-y-busqueda.md`** que resolver el nombre de una opción (`ListOptionsByTextsAsync`) compara el texto en SQL con `upper` y no pasa por `ApplySearch`: es resolver un nombre, no una búsqueda (Tanda 13).

## De los traspasos 19 y 20 (tanda 1)

Lo que el usuario decidió el 2026-11-29 (decisiones 290 a 292 de la [hoja de ruta de formularios](plans/2026-10-12-formularios-dinamicos-hoja-de-ruta.md)) y lo técnico que trajeron los traspasos. Va antes de la E14 o con ella, como tareas sueltas; lo que cambia una pantalla espera su tablero.

- **Sin permiso, dentro de la app (290):** `ForbiddenPage` toma el título de la pantalla y su «volver»; un 403 al guardar o al probar algo vuelve a leer la pantalla, en lugar de quedar en el formulario; se va la ruta `/sin-permiso`, también de `docs/contracts/frontend-routes.json` y de su test, y un token sin acceso válido muestra la pieza donde está. Dónde: `F/src/app/RequirePermission.tsx`, `F/src/auth/AccessRoute.tsx`, `F/src/app/routes.tsx`, `F/src/shared/ui/ForbiddenPage.tsx` y `F/src/shared/api/queryClient.ts`.
- **Una sola pieza de etiqueta y valor, y la tarjeta de propuesta (291):** reemplaza a `DetailGrid` y a los `<dl>` sueltos (la vista previa del correo, la invitación, la tarjeta de propuesta, los campos y las opciones de un catálogo, los contadores de una difusión y `ListRow`), con el dato en la columna teñida y de borde a borde dentro de un marco; la tarjeta de propuesta del asistente pierde el resumen gris y suma su pie. Los tableros quedaron aprobados (306) y están en el lienzo principal desde la v191 (versión 257, front `90ca55cb` a `fb1bc9fc`); las tarjetas del chat de la E23 muestran lo prellenado en una tabla «Dato · Prellenado con», que propuso Diseño y aprobó el usuario (307). Con la pieza se actualiza la regla de lecturas de `F/docs/rules/pantallas-y-ui.md`. **La tarjeta de las fuentes (TC4-A) pide back:** hoy un mensaje del asistente guarda solo los enlaces de sus fuentes, y para mostrar sus datos y «Consultado …» en el pie tiene que guardar también las filas de cada fuente y cuándo se consultó.
- **Contraer el menú con un panel abierto (292):** hoy `F/src/layouts/components/Sidebar.tsx` esconde la flecha con un panel abierto (`anyPanelOpen`). Los chevrones «⋘» ya están en el renglón de Inicio de todos los tableros de compu con menú, también con un panel abierto (v191).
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

## Verificación de la etapa 14-formularios

Lo que recorre la verificación de esta etapa, el segundo hito, después del código listo ([conducir una etapa](guides/conducir-una-etapa.md)). Viene de la sección «Verificación de la etapa» del plan, que se retiró con el código listo del 2026-12-04; lo que trajo la etapa y cómo se cerró su código están en la [spec](plans/formularios/14-formularios.md#15-cómo-se-cierra).

- **E2E real** (`test-e2e-real-forms.mjs`): con el Meta de B12, los casos de la fila «E2E real y recorrido» de la §10 ([archivos, tests y Meta](plans/formularios/14-parte-archivos-tests-y-meta.md)).
- **Recorrido** (`recorrido-usuario-forms.mjs`): `publicar-un-formulario`, `mandar-un-formulario` y `usar-un-catalogo`.
- **Galería** (`scripts/capturas/etapa-14.json`, de la F9), a 1440, 390 y 320: lo nuevo o cambiado.
- **Quitar Forms,** una vez y con la base vacía, con [quitar-formularios](guides/quitar-formularios.md): el núcleo, el build, los tests y el ingreso en verde.

La prueba con Meta de la §15 de la spec, con el número de una organización, en Android y en iPhone, no es de esta verificación: va en la I1 de la 10.

## Para después de la etapa 14-formularios

- **En las pruebas de integración, el `FormPublicationWorker` de un host de prueba procesa las publicaciones de otras clases que corren a la vez (misma base, otra organización), y lo hace con su propio canal falso. Si una publicación ajena en estado `Accepted` entra en la iteración del paso 2 de la prueba de dos actores, puede gastar `NextPublishAsync` o `NextPublish` y marcar `inChannel`.** El filtro de f251a992 evita el falso rojo de las aserciones, pero no aísla del todo al worker: es una fuente de pruebas inestables en CI, donde las clases corren en paralelo. Arreglarlo bien pide que el canal falso responda solo por las publicaciones de su organización, o que el worker de prueba filtre por organización; ese cambio en la infraestructura de pruebas afecta a todas las clases del worker y no es chico. Dónde: `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Forms/FormPublicationsTests.cs` (`FakeFormChannel`, `RunWorkerIterationAsync`, `CreateHost`) (ultima-revision).
- **El 409 de «Enviar formulario» por `TooManyOptions` no dice el tope.** La oferta ya publica `maxOptions` (282227e4), pero si el envío lo rechaza, `OfferProblemError` arma un `Error.Conflict` con el código solo, y el front vuelve a deducir el tope de la cantidad, como antes. Pasa solo si el formulario cambió entre la oferta y el envío. Arreglarlo pide llevar `maxOptions` (y `minSelections`) a la extensión del ProblemDetails y leerlo en `SendFormDialog`. Dónde: `WhatsAppFormSendService.OfferProblemError` y `SendFormDialog.tsx` en el front (revision).
- **Los títulos de sección tienen tres topes distintos.** El dominio corta en 40 (`FormDraft.MaxTitles`), el contrato publica `maxItems: 50` (`FormLimits.MaxSectionTitles`) y el front fija 40 en `formLimits.titles`, sin leerlo del contrato. Hoy nadie llega a 41 desde la pantalla, pero un cliente que confíe en el contrato recibe un 400 entre 41 y 50. Arreglarlo es dejar una sola constante (la del dominio) para el validador y el contrato, y que el front la lea de `validationConstraints`. Dónde: `Domain/Forms/FormDraft.cs`, `Application/Modules/Forms/Models/FormLimits.cs`, `FormsContractContributor.cs` y `src/modules/forms/lib/formLimits.ts` del front (revision).
