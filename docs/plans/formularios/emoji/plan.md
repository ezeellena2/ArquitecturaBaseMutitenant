# Formularios · emoji de formulario y catálogo · plan

> Premisas · 🔴 0 · 🟡 0

_Fecha de origen · 2026-12-28_

**Estado:** en curso · KAN-882. [Spec](spec.md) y [orden del traspaso](../../traspasos/23/plan.md). Ezequiel aprobó las tres parejas de escritorio y teléfono y WhatsApp simulado el 01/01/2027 a las 14:14.

## Forma de trabajo

K0 y contrato primero. Back y front en paralelo después del contrato. Prueba que falla, cambio mínimo y build por tarea. [Conductor](../../../guides/conducir-una-etapa.md) para revisión, correcciones, revisión final y cierre. Verificación en un segundo hito. Sin duplicar tickets, integración ni puerta.

## Contrato

### K0 · Hecha.

Ambas entidades tienen Version de tipo uint en el detalle. FormDefinitionState.IsDeactivated y FormCatalog.IsActive determinan la baja. Respetar borrado lógico y propuestas sin aprobar. WhatsAppOutboundMessage limita el botón de lista a 20 unidades y el título de fila a 24. B3 debe medir cada etiqueta localizada con el validador de su superficie. Reutilizar EmojiField sin cambiar Carpetas.
### K1 · Hecha.

Fijar en OpenAPI los [cuerpos, errores y permisos](spec.md#contrato-), compatibilidad de lectores y prueba de contrato en los dos repos. Revisión adversarial de permisos y versiones.
- **Texto para Contrato.** Tomá KAN-882 con la spec y reglas actuales. Comprobá K0 en el código, cerrá K1 con DTO, validación y fixtures compatibles. Registrá diferencias en Cambios al contrato antes de habilitar escritores.

## Back

### B1 · Hecha.

Agregar dato, permisos, rutas y operación común en FormDefinition.cs, FormCatalog.cs, configuraciones EF y controllers del área. Referencia FormIcon.cs y FormFolderConfiguration.cs. Primero probar migración, snapshot y dos sesiones.
### B2 · Hecha.

Publicar capacidad y lectura con revisión en FormIconActionSource.cs, FormActionTargetResolver.cs y FormIconWriteGuard.cs. Referencia FormFolderActionSource.cs. Primero probar confirmar tras cambio ajeno.
### B3 · Hecha, con el canal simulado.

Composición segura del canal tras F1 y B2 en WhatsAppFormCardBuilder.cs y adaptadores de opciones. Referencia WhatsAppFlowBuilder y validadores del canal. Primero probar límite exacto y excedido en cada idioma.

**Texto para Back.** Usá el contrato de KAN-882 y sus fixtures. Seguí las tareas B en orden, aplicá RLS y control de permisos en cada entrega y coordiná capacidades con IA. B3 queda después de F1 y de comprobar el largo del canal.

## Front

### F1 · Hecha.

Editor, quitar, conflicto y etiquetas. Listas de formularios y catálogos y selector. FolderFields.tsx y EmojiField.tsx. Teclado, 409, sin permiso.

**Texto para Front.** Implementá F1 de KAN-882 solo tras la elección individual, la confirmación visual, K1 y la asignación del coordinador. Reutilizá las parejas confirmadas y las piezas de la spec, probá revocación con pantalla abierta y controlá es/en, tsc y lint. Dejá pruebas y manual junto al cambio.

## IA, reportes y MCP

B2 y F1 cotejan [la matriz](spec.md#acciones-del-asistente-) con el inventario de E1b, identidad por canal y pruebas de cobertura. Confirmar edición de cada recurso, sin nuevo dataset ni escritura externa.

## Revisión y cierre

| Caso | Tareas responsables |
|---|---|
| [EM-01](spec.md#aceptación-de-contrato) | K1, B1, F1 |
| [EM-02](spec.md#aceptación-de-contrato) | K0, B1, B2, F1, B3 |

Controlar permisos, módulos, capas, SOLID, errores y costo con la lista del plan de T23. Actualizar docs/features/formularios-diseno.md, formularios-catalogos.md y whatsapp-flows.md y docs/manual/formularios/publicar.mdx, catalogos.mdx y por-whatsapp.mdx con opcionalidad, conflicto, quitar y omisión por longitud.

## Verificación de la etapa

Con el corte de los dos repos, recorrido Playwright de la galería del área en 1440, 390 y 320 y contraste a 768, cuatro marcas. Cubrir los dos escenarios de aceptación, retorno y teclado. En E10 I1 validar listas y botones en dispositivo con autorización expresa. Probar el retiro del módulo en base vacía.

## Relación con otras etapas

**Usa de las anteriores.** Turno de migración del coordinador. B3 espera medición en simulador y contrato de límites por superficie.

**Deja para las siguientes.** Compuesto de etiqueta acotado del canal y editor común con versión.

## Cambios al contrato

El detalle autorizado de cada recurso ya informa version. Usarlo al abrir y al reconciliar. Agregar icon opcional a listas y detalles, sin utilizar activeVersionNumber como versión de edición. K1 espera el turno de OpenAPI y lectores después de S5.

En las listas y los detalles, `iconEditingEnabled` solo permite mostrar la edición cuando vale `true` y siguen vigentes permiso y estado. Lo abre `Forms:IconEditingEnabled`, que queda en `true` en `appsettings.json` porque no hay una versión anterior desplegada que no lea la columna. En un despliegue escalonado se apaga hasta retirar las copias anteriores, también para la vuelta atrás: así quedan cerradas las dos rutas de escritura y las dos propuestas del Asistente. `Forms:IconsInWhatsApp` agrega el emoji a los mensajes y queda en `false`: la aprobación del 01/01/2027 cubre solo el canal simulado, y lo prende el recorrido aislado.

## Para decidir

Sin decisiones pendientes para la aplicación y el simulador. El uso de Meta queda fuera del alcance.


## 1. Qué es

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Qué resuelve y para quién](../../../rules/documentacion.md) | Sí | T1 · Identificar formularios y catálogos por nombre y emoji opcional | EmojiField.tsx | Elegir, cambiar y quitar sin alterar el nombre | Hecho · src/ArquitecturaBaseMultitenant.Domain/Forms/FormDefinition.cs · tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Forms/FormResourceIconTests.cs · Changing_or_removing_an_icon_preserves_the_resource_and_its_content conserva nombre y contenido |
| ★ [Qué queda afuera](../../../rules/capas-y-flujo.md) | No | Sin cambios en carpetas, PDFs, respuestas, imágenes ni publicación de Flows | — | — | Revisado · sigue vigente |
| ★ [Qué puede fallar](../../../rules/result-y-errores.md) | Sí | T2 · Reconciliar conflictos y pérdidas de respuesta | FormCatalogService.cs | EM-01 devuelve 409 sin sobrescribir | Hecho · front/src/modules/forms/components/FormIconDialog.tsx · front/src/modules/forms/components/FormIconDialog.test.tsx · el conflicto exige volver a confirmar y una respuesta perdida no reenvía |

## 2. Módulo

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Va en el núcleo o es un módulo](../../../rules/modulos.md) | Sí | T3 · El dueño es Formularios | FormDefinition.cs | Sin dependencia nueva del núcleo | Hecho · src/ArquitecturaBaseMultitenant.Application/Modules/Forms/FormsModule.cs · tests/ArquitecturaBaseMultitenant.ArchitectureTests/ModuleIsolationTests.cs · el núcleo no nombra al módulo |
| ★ [Se quita sin romper nada](../../../rules/modulos.md) | Sí | T4 · Retirar módulo y propuestas | quitar-formularios.md | Base vacía arranca sin acciones de edición |  |
| ★ [A quién necesita y quién lo necesita](../../../rules/modulos.md) | Sí | T5 · Decorar solo la oferta permitida por ambos módulos | WhatsAppOutboundMessage.cs | Sin WhatsApp se edita en la aplicación | Hecho · src/ArquitecturaBaseMultitenant.Application/Modules/WhatsApp/Services/WhatsAppFormLabelBuilder.cs · tests/ArquitecturaBaseMultitenant.Application.UnitTests/Modules/WhatsApp/WhatsAppFormLabelBuilderTests.cs · el límite de botón y de fila se respeta sin renumerar |
| ☆ [Se prende por organización](../../../rules/modulos-habilitados.md) | Sí | T6 · Respetar habilitación por organización | BusinessFormsController.cs | Apagado no permite leer ni escribir |  |
| ☆ [Podría separarse como servicio](../../../rules/capas-y-flujo.md) | No | El emoji forma parte del recurso y se guarda en la misma transacción | — | — | Revisado · sigue vigente |

## 3. Datos y seguridad

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [De quién es cada dato](../../../rules/multitenancy.md) | Sí | T7 · Dato operativo de la organización con RLS | FormCatalog.cs | EM-02 devuelve 404 para el id ajeno | Hecho · src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Migrations/20270102174207_FormResourceIcons.cs · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Forms/RouteIsolationMatrixTests.Folders.cs · el recurso ajeno responde 404 en las dos rutas |
| ★ [Permisos](../../../rules/permisos.md) | Sí | T8 · Exigir forms.manage o formcatalogs.manage según el recurso | BusinessFormCatalogsController.cs | Solo lectura o permiso de opciones no editan | Hecho · src/ArquitecturaBaseMultitenant.Api/Modules/Forms/Controllers/BusinessFormIconsController.cs · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Forms/FormResourceIconHttpTests.cs · sin el permiso del recurso responde 403 |
| ★ [Base y migración, con dos versiones a la vez](../../../rules/persistencia-ef.md) | Sí | T9 · Columna opcional por recurso y lectura previa a escritura | FormFolderConfiguration.cs | N lee sin icon y N+1 admite null | Hecho · src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Migrations/20270102174207_FormResourceIcons.cs · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Forms/FormResourceIconsMigrationTests.cs · sube con datos previos y se niega a bajar si hay emojis |
| ★ [Datos personales, exportar, baja de la cuenta y fin de la membresía](../../../rules/datos-personales.md) | Sí | T10 · Sin identidad nueva, revalidar membresía y revocación | FormDefinition.cs | EM-02 impide entrega después de baja | Hecho · src/ArquitecturaBaseMultitenant.Application/Modules/Forms/Services/FormIconService.cs · tests/ArquitecturaBaseMultitenant.Application.UnitTests/Modules/Forms/FormIconServiceTests.cs · A_revocation_after_commit_withholds_the_receipt no entrega el resultado |
| ★ [Auditoría](../../../rules/auditoria.md) | Sí | T11 · Auditar en la misma transacción solo el cambio efectivo | FormCatalog.cs | Un cambio da un evento, repetición vigente ninguno | Hecho · src/ArquitecturaBaseMultitenant.Application/Modules/Forms/Services/FormIconService.cs · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Forms/FormResourceIconHttpTests.cs · un cambio deja un evento y repetirlo no suma otro |
| ★ [Crecimiento e históricos a diez años](../../../rules/ciclo-de-vida.md) | Sí | T12 · Crecimiento limitado a 96 B de texto por recurso, sin filas nuevas por edición salvo auditoría común · Escala a 10 años con 10 altas diarias, 36500 recursos y hasta 3,51 MB de texto · Operación lectura paginada con el titular · Historia auditoría vigente sin serie analítica nueva · Índices existentes por organización y recurso, sin buscar por emoji · Retención y recuperación con el recurso y su auditoría · Aislamiento RLS y permisos por organización | FormCatalogReader.cs | Volumen con páginas llenas, consultas constantes y vecino aislado |  |

## 4. Reglas del negocio

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Validaciones y errores](../../../rules/validacion.md) | Sí | T13 · Validar un grafema con FormIcon y rechazar campos omitidos | FormIcon.cs | Vacío, dos o texto fallan y null explícito quita | Hecho · src/ArquitecturaBaseMultitenant.Application/Modules/Forms/Validation/ChangeFormIconRequestValidator.cs · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Forms/FormIconContractTests.cs · los tres valores son obligatorios y null quita |
| ★ [Dos personas a la vez y no repetir](../../../rules/concurrencia.md) | Sí | T14 · Comparar versión y valor previo bajo bloqueo | FormDefinitionService.cs | Dos copias editan y solo una guarda | Hecho · src/ArquitecturaBaseMultitenant.Application/Modules/Forms/Services/FormIconService.cs · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Forms/FormResourceIconHttpTests.cs · dos copias editan a la vez y una recibe 409 |
| ☆ [Fechas, montos, monedas, teléfonos e identificación fiscal](../../../rules/fechas-y-zonas.md) | No | No agrega fechas, montos ni identidad fiscal o telefónica | — | — | Revisado · sigue vigente |
| ☆ [Límites que se cambian en pantalla](../../../rules/validacion.md) | No | Los topes de Unicode y del transporte son técnicos | — | — | Revisado · sigue vigente |

## 5. Pantallas

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Diseño aprobado](../../../rules/documentacion.md) | Sí | T15 · Aplicar las tres parejas aprobadas el 01/01 | FormIconDialog.tsx | Comparar T23-Formulario, T23-Catalogo y T23-Canal |  |
| ★ [Textos y traducciones](../../../rules/textos-y-traducciones.md) | Sí | T16 · Traducir selector, error y conflicto | forms.json | Recorrer en español e inglés | Hecho · front/src/modules/forms/locales/en/forms.json · tests/ArquitecturaBaseMultitenant.Application.UnitTests/Modules/Forms/FormIconActionSourceTests.cs · Removal_has_a_readable_value_before_opening_the_dialog en español e inglés |
| ★ [Paginado, búsqueda y filtros](../../../rules/paginado-y-busqueda.md) | Sí | T17 · Mantener búsqueda y orden por nombre | FormsPage.tsx | Sin nuevas consultas por fila ni cambio de página |  |
| ★ [Celular y accesibilidad](../../../rules/tests.md) | Sí | T18 · Conservar texto y foco con teclado | EmojiField.tsx | 320 y 390 px sin recorte de controles |  |
| ☆ [Marca](../../../rules/integrarse-con-lo-comun.md) | Sí | T19 · Usar tokens en las cuatro marcas | CatalogsPage.tsx | Verificar contraste en escritorio y teléfono |  |
| ☆ [Inicio](../../../rules/integrarse-con-lo-comun.md) | No | La edición se inicia desde las opciones del recurso, sin acceso nuevo en Inicio | — | — | Revisado · sigue vigente |
| ☆ [Ver cambios sin recargar](../../../rules/concurrencia.md) | Sí | T20 · Refrescar lista y detalle tras confirmar | FormsPage.tsx | Otro editor debe releer ante conflicto | Hecho · front/src/modules/forms/components/FormIconDialog.tsx · front/src/modules/forms/components/FormIconDialog.test.tsx · tras el conflicto relee y muestra el valor vigente |

## 6. Avisos

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Campana y «Para resolver»](../../../rules/integrarse-con-lo-comun.md) | No | El cambio decorativo no requiere intervención de terceros | — | — | Revisado · sigue vigente |
| ☆ [Correo](../../../rules/emails.md) | No | No se avisa por correo una edición del emoji | — | — | Revisado · sigue vigente |
| ☆ [WhatsApp](../../../rules/integrarse-con-lo-comun.md) | Sí | T21 · Conservar nombre e identificador ante exceso de longitud | WhatsAppOutboundMessage.cs | Límite exacto y excedido con emoji compuesto en simulación | Hecho · src/ArquitecturaBaseMultitenant.Application/Modules/WhatsApp/Services/WhatsAppFormLabelBuilder.cs · tests/ArquitecturaBaseMultitenant.Application.UnitTests/Modules/WhatsApp/WhatsAppFormLabelBuilderTests.cs · Choice_titles_obey_their_own_limit_without_renumbering omite el emoji que no entra |
| ☆ [Recordatorios y demoras](../../../rules/trabajos-de-fondo.md) | No | La edición es inmediata, sin plazos ni recordatorios | — | — | Revisado · sigue vigente |

## 7. IA

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Preguntar](../../../rules/capas-y-flujo.md) | Sí | T22 · Descubrir solo recursos autorizados | FormFolderActionSource.cs | EM-02 oculta ajenos y apagados | Hecho · src/ArquitecturaBaseMultitenant.Application/Modules/Forms/Services/FormIconActionSource.cs · tests/ArquitecturaBaseMultitenant.Application.UnitTests/Modules/Forms/FormIconActionSourceTests.cs · Only_the_app_can_review_the_current_target |
| ★ [Pedir que lo haga](../../../rules/capas-y-flujo.md) | Sí | T23 · Proponer antes y después, confirmar y revalidar | FormFolderActionSource.cs | Una propuesta vencida no escribe | Hecho · src/ArquitecturaBaseMultitenant.Application/Modules/Forms/Services/FormIconWriteGuard.cs · tests/ArquitecturaBaseMultitenant.Application.UnitTests/Modules/Forms/FormIconActionSourceTests.cs · Only_the_owner_after_the_proposal_can_claim_the_current_revision |
| ★ [Ícono en la pantalla](../../../rules/capas-y-flujo.md) | Sí | T24 · Mantener ayuda contextual de la pantalla | FormsPage.tsx | Abrir en contexto sin transferir una selección ajena |  |
| ★ [Usarlo desde Claude u otra IA](../../../rules/integrarse-con-lo-comun.md) | No | Sin nueva vista externa para una marca decorativa, conservar lecturas autorizadas existentes | — | — | Revisado · sigue vigente |
| ★ [Ayuda](../../../rules/documentacion.md) | Sí | T25 · Explicar quitar y resolver edición concurrente | publicar.mdx | La ayuda ubica la opción correcta | Hecho · docs/manual/formularios/publicar.mdx · front/src/modules/forms/components/FormIconProposalDialog.test.tsx · la propuesta vieja pide una nueva, como dice el manual |
| ★ [MCP](../../../rules/api-http.md) | No | No ampliar MCP ni su catálogo de escrituras con edición visual | — | — | Revisado · sigue vigente |
| ☆ [Por WhatsApp](../../../rules/permisos.md) | Sí | T26 · Mostrar el nombre solo a destinatarios elegibles, sin editar por chat | WhatsAppOutboundMessage.cs | Sin permiso no hay oferta | Hecho · src/ArquitecturaBaseMultitenant.Application/Modules/Forms/Services/FormStructuredSource.cs · tests/ArquitecturaBaseMultitenant.Application.UnitTests/Modules/Forms/FormStructuredSourceTests.cs · quien no es destinatario no recibe el formulario ni su emoji |
| ☆ [Reportes](../../../rules/paginado-y-busqueda.md) | No | Sin métrica ni filtro de reportes por decoración | — | — | Revisado · sigue vigente |

## 8. Por detrás

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ☆ [RabbitMQ](../../../rules/rabbitmq.md) | No | No se encola un cambio de presentación del recurso | — | — | Revisado · sigue vigente |
| ☆ [Hangfire](../../../rules/trabajos-de-fondo.md) | No | Sin trabajo periódico ni barrido de filas | — | — | Revisado · sigue vigente |
| ☆ [Caché en Redis](../../../rules/cache.md) | Sí | T27 · Respetar generaciones de lecturas afectadas tras confirmar | FormCatalogService.cs | Probar caída de caché y segunda réplica sin permiso |  |
| ☆ [Cuotas](../../../rules/cuotas.md) | Sí | T28 · Reutilizar perfil de escritura del módulo | BusinessFormsController.cs | Sin perfil nuevo para editar |  |
| ☆ [Archivos](../../../rules/archivos.md) | No | Solo se admite texto Unicode, sin subida de archivos | — | — | Revisado · sigue vigente |
| ☆ [Formularios](../../../rules/integrarse-con-lo-comun.md) | Sí | T29 · No tocar borrador, prefijo ni revisión publicada | FormDefinition.cs | EM-01 conserva identidad y contenido | Hecho · src/ArquitecturaBaseMultitenant.Domain/Forms/FormDefinition.cs · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Forms/FormResourceIconHttpTests.cs · la versión publicada conserva nombre e identidad |
| ★ [Paneles de Plataforma, si hay trabajos](../../../rules/trabajos-de-fondo.md) | No | Sin trabajos nuevos que requieran panel operativo | — | — | Revisado · sigue vigente |
| ★ [Registros](../../../rules/logs.md) | Sí | T30 · Registrar operación sin cuerpo ni datos personales | FormDefinitionService.cs | Inspección del registro ante error | Hecho · src/ArquitecturaBaseMultitenant.Application/Modules/Forms/Services/FormIconService.cs · tests/ArquitecturaBaseMultitenant.ArchitectureTests/OperationLogTests.cs · cada método público pasa por OperationLog.RunAsync |
| ★ [Volumen y varias copias](../../../rules/rendimiento.md) | Sí | T31 · Proyectar en las lecturas actuales | FormCatalogReader.cs | Dos réplicas, mismo número de consultas por página |  |

## 9. Código

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Capas](../../../rules/capas-y-flujo.md) | Sí | T32 · Separar HTTP, caso de uso y dominio | FormDefinitionService.cs | Validar dependencias de módulos | Hecho · src/ArquitecturaBaseMultitenant.Application/Modules/Forms/Services/FormIconService.cs · tests/ArquitecturaBaseMultitenant.ArchitectureTests/LayerDependencyTests.cs · sin dependencias invertidas |
| ★ [SOLID y responsabilidades](../../../rules/capas-y-flujo.md) | Sí | T33 · Separar regla de emoji y autorización del recurso | FormIcon.cs | Prueba de dominio sin persistencia | Hecho · src/ArquitecturaBaseMultitenant.Application/Modules/Forms/Services/FormReaderAccessResolver.cs · tests/ArquitecturaBaseMultitenant.ArchitectureTests/ServiceDependencyCountTests.cs · ningún servicio pasa de ocho dependencias |
| ★ [Patrones y piezas que ya existen](../../../rules/duplicacion.md) | Sí | T34 · Reutilizar el validador de Carpetas sin su valor por defecto | FormFolder.cs | Carpeta explícita sigue siendo válida como emoji | Hecho · src/ArquitecturaBaseMultitenant.Application/Modules/Forms/Services/FormActionTargetResolver.cs · tests/ArquitecturaBaseMultitenant.ArchitectureTests/DuplicateCodeTests.cs · sin copias nuevas |
| ★ [Inyección de dependencias](../../../rules/capas-y-flujo.md) | Sí | T35 · Resolver servicios en la composición del módulo | BusinessFormsController.cs | Con Asistente ausente continúa disponible | Hecho · src/ArquitecturaBaseMultitenant.Api/Modules/Forms/FormsApiModule.cs · tests/ArquitecturaBaseMultitenant.Application.UnitTests/Modules/Forms/FormIconServiceTests.cs · Exporting_the_contract_never_enables_writes |
| ☆ [Librería antes que código propio](../../../rules/duplicacion.md) | Sí | T36 · Reutilizar el selector existente | EmojiField.tsx | Sin nuevas dependencias para buscar emojis | Hecho · front/src/modules/forms/components/FormIconDialog.tsx · front/src/modules/forms/components/FormIconDialog.test.tsx · elige en el selector común |

## 10. Cierre

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Pruebas que pueden fallar](../../../rules/tests.md) | Sí | T37 · Cubrir EM-01 y EM-02 | FormResourceIconTests.cs | Rechazar cambios inválidos sin alterar el valor anterior | Hecho · src/ArquitecturaBaseMultitenant.Domain/Forms/FormIconErrors.cs · tests/ArquitecturaBaseMultitenant.Domain.UnitTests/Forms/FormResourceIconTests.cs · An_invalid_icon_preserves_the_previous_choice |
| ★ [Manual y documentación](../../../rules/documentacion.md) | Sí | T38 · Documentar edición, conflicto y omisión en canal | catalogos.mdx | Probar los pasos con dos personas | Hecho · docs/manual/formularios/catalogos.mdx · tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Forms/FormsContractExamplesTests.Icons.cs · los errores descriptos salen de respuestas grabadas |
| ★ [Qué se le muestra a Ezequiel](../../../rules/tests.md) | Sí | T39 · Mostrar las tres parejas y el resultado del simulador | FormsPage.tsx | Comparar a 1440, 768, 390 y 320 px |  |
