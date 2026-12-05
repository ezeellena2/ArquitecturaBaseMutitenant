# E14 · Formularios: guía por tarea del front (spec, parte)

**Estado:** cerrado · se cerró el 2026-12-04, con el código listo, con la [spec de la E14](14-formularios.md), de la que es parte; ella dice cómo se cerró y qué falta verificar. Es la §19: las tareas del front del plan, que se retiró al cerrar y queda en la historia de git y las tres sueltas del backlog que van antes de F2, con sus archivos, su molde, su test y lo que no se hace. Lo común (cómo se trabaja, el orden y las premisas con el test que las frena) está en la [§18](14-parte-guia-por-tarea.md#181-lo-que-vale-para-todas).

## 19. Guía por tarea del front

#### P1 · Sin permiso, la pantalla se ve dentro de la app (decisión 290)

**Qué pasa.** Sin el permiso de una pantalla, hoy se va a `/sin-permiso`. La 290 pide que se vea dentro de la app, con su nombre, su marco y su «volver». Las pantallas nuevas de la E14 heredan la conducta. Prioridad media, front.

**Cómo verlo.** Entrá a `/org/formularios/catalogos` sin `formcatalogs.read`: la ruta cambia a `/sin-permiso`.

**Dónde está.**
- `F/src/app/RequirePermission.tsx`, `F/src/auth/AccessRoute.tsx` y `F/src/app/routes.tsx`;
- `F/src/shared/ui/ForbiddenPage.tsx` y `F/src/shared/api/queryClient.ts`;
- `/sin-permiso` en `docs/contracts/frontend-routes.json` (back) y su test;
- `F/src/shared/ui/app/PhoneHomeSheet.tsx`, la pieza que suma: la cabecera de color y la hoja de M-Inicio, que comparten Inicio y «Sin permiso en Inicio» en el teléfono (`M-Error-Org`).

Tableros: `Error-Org` y `M-Error-Org` (v191).

**Qué hacer.** Los cuatro puntos del backlog (sección «De los traspasos 19 y 20 (tanda 1)»).

**Qué no hacer.** Un recurso de otra organización sigue respondiendo 404, sin decir si existe.

**Cómo se comprueba.** Los tests de `routes` y `RequirePermission`, y un 403 al guardar que vuelve a leer la pantalla.

#### P2 · Una sola pieza de etiqueta y valor (decisión 291)

**Qué pasa.** Los pares de etiqueta y valor van hoy en `DetailGrid` y en `<dl>` sueltos (nueve archivos cada uno). La 291 pide una sola pieza, y las tarjetas de la E14 (respuesta, «Lo usan») ya están dibujadas con ella en el lienzo v191. Prioridad media, front. Va antes de F7 y F8.

**Dónde está.**
- `F/src/shared/ui/DetailGrid.tsx` y los lugares que lista el backlog: la vista previa del correo, la invitación, la tarjeta de propuesta, los campos y las opciones de un catálogo, los contadores de una difusión y `ListRow`;
- el tablero `Criterio-Tablas` (v191).

**Qué hacer.** Una tabla de dos columnas, con el dato en la columna teñida y de borde a borde dentro de un marco. Reemplaza a `DetailGrid` y a los `<dl>`, y la tarjeta de propuesta pierde el resumen gris y suma su pie.

**Qué no hacer.** Lo prellenado de las tarjetas del asistente (307) no entra.

**Cómo se comprueba.** El test de la pieza (como `DetailGrid.test.tsx`, con axe, en la compu y en el teléfono) y los de cada pantalla que la usa.

#### P3 · Contraer el menú con un panel abierto (decisión 292)

**Qué pasa.** Con un panel abierto no se puede contraer el menú. Prioridad baja, front.

**Cómo verlo.** `F/src/layouts/components/Sidebar.tsx:37` esconde la flecha con `anyPanelOpen`.

**Qué hacer.** «⋘» en el renglón de Inicio para contraer, y «⋙» contraído para expandir. Se ven con o sin un panel abierto y reemplazan a la flecha redonda. La flecha del panel sigue cerrando solo el panel, y en el teléfono no cambia nada. Tablero: `Criterio-Menus` (v191).

**Cómo se comprueba.** El test del `Sidebar`, con un panel abierto y sin él.

#### F1 · Tipos, API y textos del front

**Qué pasa.** El front no tiene los tipos ni el cliente de las rutas de la E14. Prioridad alta: bloquea de F2 a F9.

**Dónde está.**
- `npm run contracts`;
- `F/src/modules/forms/api/forms.ts` (nuevo) y `errors.ts`;
- `F/src/modules/forms/locales/{es,en}/forms.json` y `enums.json`;
- en WhatsApp, `F/src/modules/whatsapp/chats/api/chats.ts` y `personal/api/messages.ts`.

Copia `F/src/modules/forms/api/catalogs.ts`.

**Cómo se comprueba.** zod estricto con los ejemplos exportados, la paridad es y en, y `errors.test.ts`.

#### F2 · Navegación, lista «Formularios» y pestañas

**Qué pasa.** No existe la lista «Formularios» en «Gestión de formularios».

**Dónde está.**
- `F/src/modules/forms/registration.ts`: `/org/formularios`, `/org/formularios/nuevo` y `/org/formularios/:id` con `forms.read`, «Formularios» en el panel en dos grupos (275) y los cinco permisos, que muestra `Rol`;
- `pages/FormsPage.tsx`;
- `pages/FormPage.tsx`, con `Page tabs` desde `lib/formTabs.ts` (con una sola pestaña no hay barra, 193).

Tableros: `FRM-Formularios` y `M-FRM-Formularios`.

**Cómo se comprueba.**
- Los permisos;
- el filtro en la pieza, sin cantidades (262);
- cada columna ordena (264);
- el nombre abre el editor (275);
- vacío y 320;
- `registration.test.ts` y `navigation.test.ts`.

#### F3 · El editor del formulario

**Qué pasa.** No hay pantalla para crear ni editar un formulario. Prioridad alta.

**Dónde está.**
- `pages/FormEditorPage.tsx` y `components/QuestionEditor.tsx`;
- los títulos (88), «Para quién es» y el prefijo;
- `components/FormPreviewPhone.tsx`, que suma su entrada a `F/src/shared/ui/picker-usage.test.ts` si dibuja radios o un select;
- «Otra persona guardó», lado a lado (138).

Tableros: `FRM-Editor` y `M-FRM-Editor`. Copia `CatalogEditorPage.tsx` y `useEditForm`.

**Qué hacer.** Un corte al guardar relee y compara solo el contenido. Esa excepción a concurrencia va en `F/docs/rules/formularios.md`, y las preguntas que se abren en el lugar, en `F/docs/rules/paginado-y-listados.md`.

**Cómo se comprueba.**
- Cada estado de la §9 y los botones (43 y 115);
- el corte;
- el tipo y «Obligatoria» en sus columnas (263);
- lo que se elige, en la pieza (262).

#### F4 · La pregunta «De un catálogo»

**Dónde está.**
- `components/CatalogQuestionFields.tsx`, con `PresentationEditor.tsx` (E13), «Permitir elegir varias» y «En WhatsApp» plegada (145);
- `CatalogCombo.tsx`: suma el origen, el estado (`status=all`) y la consulta como parámetros, con lo que no se puede usar apagado y su `unusableReason`.

**Cómo se comprueba.** Los tres orígenes y lo apagado; la zona se abre sola con un error; sin `formcatalogs.read`, apagada.

#### F5 · Publicar y cómo termina la publicación

**Qué pasa.** No se puede publicar ni ver en qué quedó. Prioridad alta.

**Dónde está.**
- `components/PublishDialog.tsx`: las zonas de la 112, con «Ir a la pregunta» e «Ir al título»;
- `components/PublicationBand.tsx`: la etiqueta de la 175, «Consultar publicación», «Repetir el mismo intento» con la misma clave, «Salió» y «No salió» con su confirmación, y «Descartar esta publicación» con la suya (225). El motivo de lo apagado va en un tooltip, también en el pie fijo del teléfono (211).

Tableros: `FRM-Publicar`, `FRM-Publicando` y `M-FRM-Editor`.

**Cómo se comprueba.** Cada estado, dónde va «Descartar esta publicación», y que un corte relee y repite con la misma clave.

#### F6 · La vista oficial

**Dónde está.** `components/OfficialPreviewDialog.tsx`: el marco de 480 × 840, achicado; cargando, lista, vencida y con error; «Abrir en otra pestaña». Cerrar cancela el pedido. Tableros: `FRM-Vista-Oficial` y `M-FRM-Vista-Oficial`.

**Cómo se comprueba.** La medida a 1440, 390 y 320, y que cerrar cancela el pedido.

#### F7 · «Lo usan» en los catálogos

**Dónde está.** `CatalogsPage`, `CatalogEditorPage` y `CatalogFieldsDialog`:
- la columna «Lo usan»;
- la banda y la sección con `used-by`;
- «Quitar «…»» con «Ir a la pregunta»;
- la opción que eligió una respuesta;
- la advertencia de la baja.

Tableros: `FRM-Catalogos-14`, `FRM-Catalogo-14`, `M-FRM-Catalogos-14` y `M-FRM-Catalogo-14`. Va después de P2.

**Cómo se comprueba.** Con y sin `forms.read`.

#### F8 · «Enviar formulario» y la tarjeta de respuesta en el chat

**Qué pasa.** En el chat no se puede mandar un formulario ni ver su respuesta. Prioridad alta.

**Dónde está.** En `F/src/modules/whatsapp/chats/`:
- el botón, solo en las bandejas de la organización, en `ChatComposer.tsx` y en el ⋮ del teléfono;
- `components/SendFormDialog.tsx`, que abre sin uno elegido (285) y propone el mensaje sin pisar lo escrito;
- `components/FormMessageCard.tsx` en `MessageThread.tsx`, con «Código», «Detalle» y «Catálogo» en sus renglones (263 y 285) y «Mandar de nuevo»;
- `lastForm` en `ConversationItem.tsx`.

Copia `chats/components/TemplateDialog.tsx`. Tableros: `WA-Chats-Formulario`, `WA-Chats-Formulario-Cliente` y `WA-Chats-Respuesta`, con sus teléfonos. Va después de P2.

**Cómo se comprueba.**
- Cada estado, también «Sin confirmar» y su revisión, que no reenvía (240, ADR 0066);
- no aparece en Plataforma;
- un corte al mandar repite con la misma clave;
- «Enviar» no llama a Meta.

#### F9 · «Mensajes», la campana, el tiempo para contestar y la galería

**Dónde está.**
- La tarjeta en `F/src/modules/whatsapp/personal/pages/MessagesPage.tsx`, con «Vos: Respondiste …»;
- `notifications: [{ kind: "formPublicationFailed", describe }]` en `F/src/modules/forms/registration.ts`, con el tipo `ModuleNotificationKind`;
- «Tiempo para contestar un formulario» en `whatsapp/settings/pages/WhatsAppSettingsPage.tsx`, y su máximo en `whatsapp/settings/components/PlatformWhatsAppSettingsPart.tsx` (270);
- `F/scripts/capturas/etapa-14.json`, con lo nuevo o cambiado.

Tableros: `WA-Mensajes-14`, `M-WA-Mensaje-14`, `Campana-14`, `M-Campana-14`, `WA-Config-Base2` y `Config-Plat-Base2`.

**Qué no hacer.** El aviso no va en `F/src/layouts/notifications/kinds.ts`, que es del núcleo.

**Cómo se comprueba.** La tarjeta en «Mensajes», el aviso con su enlace, el tiempo para contestar con su 409 y axe.
