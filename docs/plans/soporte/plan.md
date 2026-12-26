# Soporte · Pedidos al proveedor en siete fases

_Fecha de origen · 2026-12-16_

**Estado:** pendiente · Una etapa `soporte`, antes de ARCA, con el período de membresía entregado y sin esperar todo el Centro de avisos. [V3F aprobada el 17/12/2026](diseno-v3f.md) y [consultas de la decisión 327 del 19/12](diseno-v3f.md#listas-compactas). Programación sin iniciar.

**Spec:** [Spec de soporte](spec.md) · [H1–H9 y pruebas cruzadas X1–X5](spec-parte-contratos-y-pruebas.md) · [Matriz por operación y auditoría](spec-parte-matriz-y-auditoria.md) · [Traspaso 21](traspaso.md) · [Revisión](revision.md).

**Resultado exigido.** Una persona envía desde Empresa, sigue su caso y responde aunque Jira esté transitoriamente caído. El proveedor recibe un solo pedido en SOP. Quien participa ve solo novedades autorizadas. Cambiar de organización, perder acceso o volver con otro período nunca transfiere información ni derechos.

## Forma de trabajo

Aplicar el [conductor](../../guides/conducir-una-etapa.md) en modo rápido y la [guía de trabajo en paralelo](../../guides/etapa-en-paralelo.md). Al iniciar, comprobar cupo, actualizar ambos repos en `main` y leer «Qué leer» de la spec. Programar K0 → K1 y después dos carriles simultáneos. Cada fila espera el commit indicado de su carril. Usar respuestas de contrato mientras se completa el otro. Los archivos y tests nuevos se nombran como destinos previstos. Dividir las filas grandes en cambios coherentes antes de superar seis relevos de 80 pasos.

Por tarea, prueba dirigida que falle primero, corrección, prueba verde y build sin advertencias de la solución o `tsc -b` y lint de lo tocado. Revisar uso, entradas y escala antes del commit. Al ejecutar la etapa identificar cada commit en ambos repos con `Tarea: soporte/<id>` para el conductor y `conformidad`. (R) exige revisión adversarial de datos, permisos, efectos y aislamiento aplicables. Tras programar, revisión paralela con suites completas y detectores una vez, arreglos dirigidos, última revisión del diff y cierre. Verificar el corte mientras avanza la etapa siguiente.

## Contrato

> Chat Contrato. Ejecutá K0 y después K1 de `docs/plans/soporte/plan.md`. Contrastá la spec y sus dos partes con los dos repos actuales. Anotá diferencias antes de congelar rutas. Entregá OpenAPI, cliente, ejemplos y pruebas compatibles en ambos commits e indicá sus referencias a Back y Front. No empieces B1 ni F1.

### K0 · Lo que dejaron las etapas anteriores (R) · pendiente

De E10, Módulos y el Centro, lo único que frena K1 es el período de membresía. Del resto se confirma lo que ya esté entregado. Las demás filas conservan su condición.

| Confirmar en código, pruebas y documentación | Condición para pasar a K1 |
|---|---|
| E10-H, 0081 y migraciones | Resolver ubicación y generación de cada organización. Localizar transacción, RLS, idempotencia, archivos, traslado reversible y recuperación en base compartida y exclusiva. |
| E10 mensajería, 0080 y 0083 | Identificar productor activo, turnos, acuses, espera, recuperación X5, compatibilidad de dos versiones y reversión por familia. Verificar límites del procedimiento SQL. |
| Módulos y suscripciones, permisos y archivos | Comprobar catálogo Business, delegación, baja y retiro, `StoredFiles`, transmisión por rangos y revocación. Identificar responsables de cuotas, secretos y configuración de Plataforma. |
| [Centro N0–N12](../notificaciones/plan-maestro.md), WhatsApp y Asistente | Confirmar autoridad de período N1, origen y episodios, N8, N11 y selector X3, guardia SSE, emisor 305, turnos H7, motor durable y catálogo MCP. Registrar diferencias en sus contratos de origen. |
| Jira de Plataforma | Inventariar SOP, tipos Error/Tarea, cuenta, permisos para historial, comentarios, archivos y transiciones, firma H2 y rotación. Probar configuración ausente, parcial y caída con dobles. Reservar acceso real para verificación autorizada. |
| H2 antes del K1 de S2 | En SOP de prueba autorizado comprobar comentario, transición y eliminación por despliegue. Probar dos instalaciones y verificar en `HelpdeskSyncTests` que una nunca recibe datos de la otra. Sin aislamiento acreditado, mantener el webhook inactivo y el control de S2 abierto hasta validar la señal mínima de H2. |
| Perfil de auditoría y licencias | Contrastar los [límites y muestras](spec-parte-matriz-y-auditoria.md#perfil-y-muestras-de-auditoría) con el motor. Identificar componentes, imágenes, versiones, avisos y dictamen aplicable al uso previsto. Asignar la medición al dueño indicado por fila. |
| Índice y Diseño H9 | Comprobar la clave `soporte`, [spec.md](spec.md), sus dos partes y el plan. Después de N0, verificar [el manifiesto y los recorridos V3F](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/92d8f23fe37a5193783a39699a02937bd1f97d7e/docs/design/estudio/V3F-Soporte/README.md). Contrastar S1–S7 con 01–18 y las 261 variantes en ambos tamaños. Usar los recorridos v3f-avisos-escritorio y v3f-avisos-telefono para los 39 cruces con el Centro y sus pantallas de origen. Validar también las [tres listas LC3](diseno-v3f.md#listas-compactas) en sus dos tamaños. |

El responsable de K0 comprueba qué documentos descubre `conformidad` y qué tableros reconoce `alinear-etapas`. Ejecutar las [pruebas de H9](spec-parte-contratos-y-pruebas.md#h9--descubrimiento-del-plan--k0) en copia, incluidas omisiones, cero resultados y colisiones. Si persiste la brecha visual, extender el detector común en K0 y exigir diagnóstico por ruta. Correr `node scripts/arneses/arnes.mjs alinear-etapas --detectar`. Antes de acreditar K0, resolver cada brecha con su responsable y confirmar cobertura positiva de S1–S7, V3F y LC3 por separado. Las 28 guías SO son históricas.

### K1 · Espera K0 (R) · pendiente

Cruzar cada fila de la matriz con la ruta, el actor, la acción, la clave, los permisos, los límites y el test. Publicar el [contrato íntegro de la spec](spec.md) y H1–H8. Aplicar los [cuerpos de referencia](traspaso.md#contrato-de-referencia-para-back-y-front) donde coincidan. Crear `Api/Modules/Helpdesk`, contratos, validaciones de Application, permisos y recursos es/en siguiendo `BusinessFormCatalogsController` y `PlatformFormSettingsController`. Actualizar `docs/contracts/openapi.json`, generar con `npm run contracts` y comprobar `npm run contracts:check`. Entregar ejemplos de éxito, vacío, límites, conflicto y error en ambos idiomas. Toda ruta provisional queda inventariada hasta retirar su 501.

| Entrega | Operaciones bajo `/api/organization/helpdesk` salvo ruta absoluta | Prueba mínima de contrato |
|---|---|---|
| S1 | GET limits, requests, detalle y captures, POST requests multipart | 200 paginado, `visibility` obligatoria, 202 local aun sin clave Jira. Capturas autorizadas desde S1. |
| S2 | GET messages, POST replies y refresh, PUT seen, POST `/webhooks/helpdesk/jira` | Cursor y acuse H5, 202 de respuesta, estado de ronda sin encolar, firma y 204 durable H2. |
| S3 | POST videos y playback, ampliar GET captures a rangos, DELETE pedido, GET/PUT `/api/platform/helpdesk/settings` | H6, 200/206/416, borrado local 204, motivo y versión. |
| S4–S5 | GET requests/similar, POST joins, representación del alta | Hasta tres resultados, adhesión 202 con versión, clasificación interna. |
| S6–S7 | POST confirmation, detalle con resolución y origen, propuesta del canal | `fixed` y explicación al reabrir, 202 o 409. D3 reutiliza el servicio autorizado. |

`RouteIsolationMatrixTests` y pruebas de contrato por operación. Business, módulo efectivo, `helpdesk.request` incluido en `helpdesk.readall` y este en `helpdesk.delete`. Exigir lectura total para `scope=all` y borrado para ajenos. Ajustes solo con `PlatformPermissions.Settings.Manage` y guardado con prueba reciente del segundo factor. Separar webhook, credencial técnica y accesos humanos según H8. Privados con `no-store`. Verificar ProblemDetails, 400/401/403, 404 indistinguible, 409, 413, 422 por clave reutilizada, 429 con espera y 503. Probar cliente anterior y claves idempotentes con multipart, sesión y período X1.

**Conciliación de B1b y B2a.** Antes de cerrar K1, identificar la operación auditada para intervenir ante un vínculo incierto. Fijar responsable, permiso individual de Plataforma y alcance, motivo, versión, autenticación reciente y exclusión de automatización. Exigir 403 sin permiso y `SecurityEvent` antes de entrar en la organización, validar despliegue y reanudar una sola vez desde la referencia persistida. Mientras falte ese contrato, retener la ambigüedad. No resolver mediante SQL manual.

Probar con `IdempotencyFilter` y `DurableIdempotencyAdapter` la autorización previa al replay y la recuperación del vínculo operativo aun sin reserva central. En respuestas privadas usar `DurableReference` y guardar solo referencias técnicas, incluso en la ruta rápida de X1. Para video y reproducción reconstruir permisos aún vigentes tras reautorizar, sin persistir URL ni cookie. Probar expiración de reserva, cambio de cuerpo y mismo objeto desde otra sesión. H2 deduplica por evento del proveedor.

Fijar el inventario X5 por operación. Despacho a Jira, sincronización y video tienen carriles separados. Vincular clasificación, avisos y chat a sus familias dueñas. Para cada una documentar contrato versionado, productor, consumidor, referencia durable, generación, clave de efecto, reintento, conciliación y recuperación E10. Probar compatibilidad antes de emitir mensajes nuevos. En B1b y B2a probar sin afinidad, arranque, reconexión, vencimiento de reserva con respuesta tardía y trabajo en dos destinos durante un traslado. Solo el dueño vigente puede cerrar el intento. La evidencia tardía se concilia por efecto. Comprobar reversión de cada familia.

## Back

> Chat Back. Desde los commits K1, ejecutá B1 a B7 de `docs/plans/soporte/plan.md` en orden. Leé la fila equivalente de Pasos y el recorrido del traspaso. Incluí migraciones, pruebas de aislamiento, capacidades de IA y documentación del área en cada entrega. Acordá en Cambios al contrato cualquier ajuste con Front antes de consumirlo.

Usar `Domain/Helpdesk` y `Modules/Helpdesk` en Application, Infrastructure y Api. Los puertos compartidos pertenecen al núcleo. Aplicar en cada fila «Entrega y recuperación» de la spec. Una transacción por escritura, bloqueo antes de releer y efecto externo fuera de ella. Tests de conducta del área y de aislamiento en `Api.IntegrationTests/Tenancy`.

| Tarea (R) | Espera | Archivos y modelo | Prueba dirigida y resultado |
|---|---|---|---|
| B1a · pendiente | K1 | Leer desde S1 los límites de alta y capturas de Plataforma, con valores iniciales de la migración y lectura por generación. S3 expone el editor sobre esos mismos datos. `HelpdeskRequest`, configuraciones y migración según Datos, `HelpdeskRequestService` y reader como `RoleService` y `FormCatalogReader`. Vínculos como `FormsFileUseContributor`. | `HelpdeskSettingsTests` comprueba que la nueva generación cambia el 429 sin reiniciar. `HelpdeskVisibilityTests`. Forzar RLS y claves compuestas. Mismo actor en A/B, privado invisible antes de contar, D5-A y X4. Incluir dos empresas de A, otra organización B y cambio Empresa ↔ Persona. Medir unión indexada de propios y seguidos. |
| B1b · pendiente | B1a | Controller, admisión e Inicio, `HelpdeskDispatchService` y adaptador Jira siguiendo `IQueuedMessageConsumer`. Reservar tras deduplicar. Persistir id externo y validar SOP, etiquetas y vínculo antes de enviar más datos. | `HelpdeskDispatchTests` y X1/X5. Dos hosts, 202 perdido, 413 y adjunto incierto. Conciliar comentario, archivo o alta antes de reintentar. Coincidencia ambigua queda retenida. |
| B2a · pendiente | B1b | `HelpdeskSyncService`, webhook como `WhatsAppWebhookController`, historial y mensajes, respuestas y acuse. H1/H2/H5. Incorporar a la retención la conciliación diaria por despliegue, sin sondeo por organización. | `HelpdeskSyncTests` y X1/X2. Un 404 suspende tanto los envíos como la purga. Recuperar permiso sin repetir. Probar eliminación acreditada, páginas incompletas, dos cambios intermedios y comentario tardío con app cerrada. |
| B2b · pendiente | B2a | Origen del Centro y guardia como `FormsLiveNoticeGuard`. Publicar solo `#cliente`, agrupar D4 y registrar `soporte_novedad` es/en en el [inventario](../../operations/whatsapp-plantillas.md). | `HelpdeskNoticeTests`, X2–X5. Una entrega por grupo, otra ante nueva respuesta. Recalcular ventana de 24 horas y plantilla aprobada al salir. Sin canal habilitado queda la bandeja. |
| B3 · pendiente | B2b | `HelpdeskVideoService`, núcleo según `StoredFileWriter` y `StoredFileResults`, ajustes como `PlatformFormSettingsController` y purga por calendario. | `HelpdeskVideoTests`, `HelpdeskSettingsTests` y `HelpdeskRetentionTests`. Guardado con motivo auditado, conflicto y caché por generación tras commit. H6 con doble no posicionable, 206 sin bajar todo, revocación entre rangos, limpieza y dos purgas. Un pendiente impide borrar. Nunca borrar Jira. |
| B4 · pendiente | B3 | `HelpdeskSimilarReader` como `FormCatalogReader` y adhesión transaccional como Roles. Releer apertura, privacidad y período bajo bloqueo. | `HelpdeskJoinTests` y X3. Prefijos y acentos, excluir privados aun con lectura total. Cierre concurrente y dos intentos producen como máximo una participación y un comentario. |
| B5 · pendiente | B4 | Puerto de clasificación y adaptador de `IAssistantDurableService`. Fijar opciones válidas, financiación, vencimiento y clave antes del modelo. | `HelpdeskClassificationTests`. Sin cupo, motor ausente, id inválido o respuesta tardía se continúa sin clasificación. Doble señal produce un ticket y como máximo un cargo. Probar caché de opciones por sitio, proyecto, tipo y cuenta. Ante 400 que rechaza solo clasificación, repetir una vez sin esos campos. Otros 400 no habilitan ese reintento. |
| B6a · pendiente | B5 | `HelpdeskResolutionService` según `RoleService` y consumidor de transición por episodio. Solo solicitante vigente, problema resuelto y en plazo. | `HelpdeskResolutionTests`. Dos resoluciones, confirmación vieja, seguidor y vencimiento. Conciliar transición ya aplicada sin repetir comentario. |
| B6b · pendiente | B6a | Captura acotada y `HelpdeskIncidentService` según `IQueuedMessageConsumer`. Huella por ámbito, topes diarios y globales, contador y reapertura única por resolución. Excluir fallas del propio circuito y del broker. | `HelpdeskIncidentTests`, H4 y X1/X2. Tormenta en A, B y Plataforma. Buscar término exclusivo del diagnóstico en cada superficie, incluso agregados. Ninguna diferencia visible. |
| B7 · pendiente | B6b | Puerto neutral con implementación apagada. Adaptadores siguiendo `PlatformWhatsAppInboundWriter` e `IWhatsAppAssistantTurnService`. Revalidar propuesta sellada y entregar intención mínima al destino vigente. | `HelpdeskChatTests`, H7 y X3/X5. Identidad sin verificar, cero/una/varias organizaciones, chat tomado, cambio de dueño, foto sola y botón viejo. Hasta cinco fotos únicas por hash, copias independientes de la purga del chat. Sin duplicar copia, alta ni acuse. Apagar Soporte conserva ingreso, Formularios y atención. |

## Front

> Chat Front. Desde K1, ejecutá F1 a F7 de `docs/plans/soporte/plan.md` con cliente generado y ejemplos. Tomá los IDs y pares móviles de [Pantallas](spec.md#pantallas-). Aplicá V3F y, para las consultas de F1, F2 y F4, las [listas de la decisión 327](diseno-v3f.md#listas-compactas). Cubrí es/en, teclado, foco, errores y cambios de acceso. Entregá con cada fila sus pruebas dirigidas y pasos del recorrido final.

Trabajar en `src/modules/helpdesk`. En cada fase, probar también cierre de sesión y cambio de acceso durante una operación. Cancelar solicitudes, vaciar borradores y enlaces temporales, detener pistas y descartar resultados tardíos. No guardar datos privados en telemetría.

| Tarea (R) | Espera | Archivos y modelo | Prueba dirigida y resultado |
|---|---|---|---|
| F1 · pendiente | K1 | `HelpdeskPage.tsx`, editor y `assistantActions.ts` como `RolesPage.tsx`, Roles y `useFileUpload.ts`. | `HelpdeskPage.test.tsx`. LC3 111–114, abrir conversación y configurar avisos. Filtros en URL, navegación entre páginas, reingreso vacío, privacidad, captura duplicada y propuesta editable. Repetir tras 429 o respuesta perdida con la misma clave para el mismo envío. |
| F2 · pendiente | F1 | `HelpdeskDetail.tsx` como `SidePanel.tsx`, Centro y `useLiveNotices.ts`. | `HelpdeskDetail.test.tsx`. LC3 115–118, abrir pedido y configurar avisos con acceso vigente. Enlace directo, respuesta fallida, permiso Jira incierto y eliminación. Dos pestañas y página fallida conservan novedades. Actualizar lista y detalle al avanzar la revisión autorizada. Un SSE duplicado no repite consultas y al reconectar se recupera el corte sin sondeo. Acusar solo lo mostrado con `seenRevision` y `receipt`. |
| F3 · pendiente | F2 | Grabador en `PrivateLayoutFrame.tsx`, visor, borrado y `PlatformHelpdeskSettingsPage.tsx` según `PlatformFormSettingsPage.tsx`. | `HelpdeskSettings.test.tsx` cubre 403, reautenticación, cancelar y recuperar conflicto sin sobrescribir. `HelpdeskVideo.test.tsx`. Negación, navegador incompatible, navegación, corte y conflicto. Bloques de 4 MiB, reanudar solo concesión vigente. Renovar con clave nueva y `previousGrantId`. Resolver 409/412 sin heredar bloques de otro objeto. |
| F4 · pendiente | F3 | `HelpdeskSimilar.tsx` en editor, selección y retorno como `FormEditorPage.tsx`. | `HelpdeskSimilar.test.tsx`. LC3 119–122, abrir solo sugerencias visibles de la organización. Pausa al escribir, respuesta fuera de orden, leer sin perder borrador, adhesión previa o cierre concurrente. |
| F5 · pendiente | F4 | Indicador en editor según revisión de `FormEditorPage.tsx`. | `HelpdeskClassification.test.tsx`. Mostrar solo la indicación prevista. Ocultar prioridad, componente y motivo incluso con fallo o demora. |
| F6 · pendiente | F5 | Aviso de falla en shell y `HelpdeskResolution.tsx` en el panel de F2. | `HelpdeskResolution.test.tsx`. Cancelar o volver al origen, código seguro, vencimiento, explicación obligatoria, resolución posterior y Sistema sin diagnóstico. |
| F7 · pendiente | F6 | Caso del agente, simulación solo de vista previa y origen en panel siguiendo `WhatsAppSettingsPage.tsx`. | `HelpdeskChat.test.tsx`. Elegir organización, privacidad, revisar, editar, confirmar o derivar. Propuesta caducada no envía. Enlace de otra organización nunca muestra datos con el acceso actual. |

## IA, reportes y MCP de la etapa

Aplicar [0068](../../decisions/0068-acciones-del-asistente.md), [0074](../../decisions/0074-ia-integral-reportes-y-mcp.md) y la [receta](../../guides/agregar-una-accion-al-asistente.md). K1 asigna a cada operación su fila H8, permiso, ejecutor, exclusión motivada y prueba. Cada par B/F entrega su capacidad con el flujo manual.

- `HelpdeskActionSource` como `RoleActionSource` y adaptador de Roles. Preparar las cinco acciones de la matriz, alta S1, respuesta S2, borrado S3, adhesión S4 y confirmación S6. Excluir el PUT de ajustes. `RecentPlatformProof` exige prueba reciente y `AssistantActionDeclarationTests` impide declararlo. Sin efectos al preparar. La persona confirma en la pantalla correspondiente. S5 clasifica internamente y S7 confirma por D3.
- `HelpdeskReadSource` y `HelpdeskDatasetSource` como `RoleReadSource` y `FormCatalogDatasetSource` desde B1. Extender con los campos de las fases siguientes. Lectura sin acuses, agregados `READ ONLY` por estado, tipo, origen y fecha, sin identidad ni contenido. Aplicar RLS, visibilidad y H4 antes de agregar.
- Inventariar lecturas, datasets y escrituras en `McpCapabilityCatalog`. B3 cubre borrado de ajenos mediante `IMcpActionWriter` con permiso propio, `integrationCall`, auditoría e idempotencia por credencial. Denegar autoría prestada, «Míos», privados sin lectura total, acuses y permisos de reproducción. Exigir `AssistantActionDeclarationTests`, `CapabilityCoverageTests` y `McpDocumentationTests`. Probar el [alcance real de cada canal](spec-parte-matriz-y-auditoria.md#controles-de-capacidades) al descubrir e invocar. El permiso de la ruta de borrado de propios no basta para una credencial.

## Revisión y cierre

El conductor contrasta la matriz con rutas reales, catálogos y manual en ambos sentidos. Probar habilitado en A y apagado en B con el mismo permiso, apagado en vuelo, reactivación sin duplicados y dependencias opcionales ausentes en ambos sentidos, siguiendo `FormsModuleOffKeepsDataTests`. Verificar `ModuleIsolationTests`, `ModuleControllersTests`, `CoreTextsNeutralTests` y `ModuleRemovalGuideTests`. Incluir baja de cuenta, anonimización y exportación autorizada sin contenido ajeno. Probar con datos ficticios que logs, errores, trazas y auditoría no revelan títulos, consultas, cuerpos ni enlaces.

El conductor revisa D1–D5, H1–H9 y X1–X5, en especial divulgación por totales o archivos, idempotencia entre períodos, traslados, retención y conciliación bajo fallas parciales. Confirmar compatibilidad, cero rutas provisionales y exclusión de secretos en logs. Back entrega `docs/features/soporte.md` con matriz vigente, Carpetas y Lo verifica, punteros de carpetas, guías de configuración, operación E10, privacidad y retiro, más fichas actualizadas de Asistente, reportes, MCP, WhatsApp y avisos. Front entrega scripts de verificación y capturas ficticias. Completar el manual en el back con «Para probar», resultado y test por repo. Actualizar menú, verificar conversión y enlaces con `node --test scripts/docs-site/build.test.mjs` y `node scripts/docs-site/build.mjs`. Al publicar las fichas y el manual comprobar CI y página de Mintlify. Plan y specs quedan fuera del sitio. Conservar reglas definitivas antes de retirar insumos.

| Hito | Estado | Salida |
|---|---|---|
| Código listo | Pendiente | Cerrar spec, actualizar hoja de ruta, trasladar la sección siguiente a `docs/backlog.md` y retirar el plan reparando enlaces. |
| Verificada | Pendiente | Informar resultado del corte y pendientes concretos por dueño. |

## Verificación de la etapa soporte

`verificar-etapa.js` trabaja en copia del corte. Ejecutar los controles del perfil de auditoría trasladados a la ficha de Soporte. Contrastar A04.2–4 en ambos repos, A11.4 con carga, A12.4 con las doce series base y Soporte por separado, A15.4 ante caída y restauración, A16.3 con recepción de alertas y A16.4 con al menos 50 operadores y costo por 1.000 solicitudes. Informar valores, unidades, metas, responsables y pendientes sin extrapolar laboratorio a producción.

En la misma copia, comprobar contrato y ejecutar `scripts/test-e2e-real-soporte.mjs` del front con tres personas, dos organizaciones y una cuenta común. Usar la [matriz de cierre](traspaso.md#adaptaciones-y-pruebas-para-cerrar-la-etapa) y las pruebas cruzadas conservadas en la ficha al retirar los insumos.

`scripts/recorrido-usuario-soporte.mjs` y `docs/design/recorridos/soporte.json` recorren S1–S7 a 1440 y 390. Crear privado desde Inicio y editor, leer y responder por páginas, grabar y recuperar un video, sumarse a un compartido, continuar sin IA, reportar y reabrir, confirmar desde chat y volver desde un aviso. Intercalar pérdida de acceso y reingreso. `scripts/galeria-etapa-soporte.mjs` y `scripts/capturas/etapa-soporte.json` contrastan los 18 pares V3F/M-V3F de [Pantallas](spec.md#pantallas-) en Genérico, Nexobyte, Tower Travel y Del Sud, es/en. Incluir 320 y comprobar el quiebre a 768. Para identificación, consulta y acciones de 01, 05 y 11 usar [LC3, pasos 111–122](spec-parte-contratos-y-pruebas.md#h9--descubrimiento-del-plan--k0) en ambos tamaños. La aprobación de esas listas corresponde a Genérico. Contrastar las otras marcas y verificar que se conservan permisos, navegación y retorno. Usar SO/M-SO solo como antecedente.

Probar dos versiones y dos hosts, ida y vuelta entre bases, Redis parcial, pérdida del broker, Jira inaccesible y restauración incierta. Quitar el módulo una vez con base vacía y comprobar build, tests e ingreso. Comparar reposo con y sin módulo durante más de dos intervalos de origen. Sin vínculos ni trabajo, cero sondeos de pendientes, llamadas a Jira y refrescos periódicos propios. Medir aparte recuperación diaria H2 de cerrados retenidos. Con cientos de organizaciones, una ruidosa y 1.000 reentregas, verificar progreso, efecto único, consultas, planes SQL, conexiones, CPU, memoria, cola y p95 por organización.

Con autorización y máquina libre, verificar Jira, Azure, IA y Meta de desarrollo con dos cuentas reales, teléfono compatible, permisos mínimos, grabación y rangos, reapertura controlada y plantilla fuera de ventana. Dejar pendiente toda comprobación real que solo cuente con simulación.

## Relación con otras etapas

**Usa de las anteriores.** El período de membresía y, según K0, lo ya entregado de [E10-H](../almacenamiento/10-almacenamiento-hibrido/plan.md), [transporte E10](../trabajos-de-fondo/10-mensajeria/plan.md), [Módulos y suscripciones](../modulos-y-suscripciones/spec.md), archivos, Asistente, WhatsApp y Centro N0–N12.

**Deja para las siguientes.** Antes de ARCA, origen privado del Centro, entrega al proveedor recuperable y pruebas de aislamiento por período reutilizables. Mantener el recorrido en la prueba integral del bloque.

## Cambios al contrato

El guardado de ajustes exige reautenticación cuando falta prueba reciente, sin propuesta del Asistente. El borrado MCP exige autoridad propia también en el catálogo. Aplicar la matriz y H1–H8. Registrar aquí en K0 y durante la ejecución cada ajuste técnico, su consumidor y prueba de compatibilidad.

## Para decidir

Ninguna decisión de producto pendiente. Rigen [304, 305 y D1–D5](../formularios/hoja-de-ruta.md#decisiones-de-soporte-d1-a-d5), incluida D5-A. Para diseño rigen los 36 tableros V3F y las [tres consultas de la decisión 327](diseno-v3f.md#listas-compactas). Para los riesgos compartidos consultar la [revisión transversal](../modernizacion-visual/revision-transversal.md).
