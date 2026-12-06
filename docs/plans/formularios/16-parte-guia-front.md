# E16 · Datos de las personas: guía por tarea del front (spec, parte)

**Estado:** cerrado · se cerró el 2026-12-06, con el código listo, con la [spec de la E16](16-datos-de-las-personas.md), de la que es parte; ella dice cómo se cerró y qué falta verificar. Tiene las tareas del front del plan, que se retiró al cerrar y queda en la historia de git, con sus archivos, sus tableros, su test y lo que no se hace. Lo común está en la [guía del back](16-parte-guia-por-tarea.md#lo-que-vale-para-todas): cómo se trabaja, los bloques, el orden con lo que espera de la E14 y la E15, y las premisas.

## Guía por tarea del front

**Para todas:**
- Todo va en `F/src/modules/forms/`, con i18n es y en, los tipos generados, TanStack Query y axe. Fuera del módulo, solo las pestañas de la ficha (F3) y `SendFormDialog.tsx` (F6).
- **Lo que se elige de un catálogo usa `CatalogCombo.tsx`** [E13], sin otro selector (lección 5).
- **Cada pantalla copia su tablero aprobado** (`F/docs/design/lienzo/<Tablero>.dc.html`), con los estados de la spec: cargando, vacío y error, más los propios.
- Cada tarea corre `node scripts/verificar.mjs --archivos <tests>`, `npx tsc -b` y `npx oxlint` sobre lo que tocó.

#### F1 · Tipos y llamadas

**Qué pasa.** El front no tiene los tipos ni las llamadas de los datos de las personas. Prioridad alta. Espera a K1 commiteado.

**Cómo verlo.** No existe `api/personData.ts`.

**Dónde está.** `api/personData.ts`, y las dos rutas de catálogos en `api/catalogs.ts` [E12]. Copia la API de la E15.

**Qué hacer.** Corré `npm run contracts` y usá solo los tipos generados.

**Qué no hacer.** Ningún tipo a mano.

**Cómo se comprueba.** zod estricto con los ejemplos exportados.

#### F2 · «Datos de las personas»

**Qué pasa.** No hay pantalla para definir los datos ni para ver quién los tiene. Prioridad alta. Espera al F4 de la E14.

**Cómo verlo.** `registration.ts` no tiene `/org/datos-de-las-personas`.

**Dónde está.**
- `pages/PersonDataPage.tsx`;
- `registration.ts`: `formpersondata.manage` en sus permisos, la ruta `/org/datos-de-las-personas` en Administración, con ese permiso y la feature, y sus recursos;
- `CatalogCombo.tsx` [E13 y E14] recibe la fuente, `GET /person-data/catalogs`.

Tableros: `FRM-Datos-Personas` y `M-FRM-Datos-Personas`.

**Qué hacer.**
- Dos secciones: «Datos», con «+ Agregar dato», y «Personas», con el resumen («6 personas · 2 sin Zona», precisión 8).
- El tipo, en la pieza (262); Tipo y Catálogo, cada uno en su columna, y en el teléfono ningún dato junto a otro con «·» (263).
- Las dos tablas ordenan, y «Personas» también por un dato, con `sortAttributeId` (264).
- El ⋮ de cada fila, sin ✎ (261). Sin `users.manage`, el de una persona no ofrece editar; sin `users.read`, una línea lo dice.
- «De baja» va en la columna «Estado», nunca debajo del nombre (206).
- El tope de 20, con su motivo, que en el teléfono se abre con un toque (211). Un dato en uso queda grisado, y borrar valores se confirma.

**Qué no hacer.** No armes otro selector de catálogo.

**Cómo se comprueba.** El combo sin `formcatalogs.read`; el tipo en la pieza; las columnas; los dos órdenes; sin `users.read`; el ⋮; «De baja»; el tope; en uso; confirmar el borrado; buscar y ninguna coincide; axe.

#### F3 · La pestaña «Datos» de la ficha

**Qué pasa.** La ficha del usuario no tiene pestañas, y ningún módulo puede aportarle una. Prioridad alta. No espera a la E14 ni a la E15.

**Cómo verlo.** `F/src/shared/modules/types.ts` no tiene `userDetailTabs`.

**Dónde está.**
- `tabs/MemberDataTab.tsx` y `useMemberData.ts`;
- `userDetailTabs` en `F/src/shared/modules/types.ts` y su lectura en `useModules.ts` (registro neutral, como `notifications`);
- las pestañas en `UserDetailPage.tsx`, con `Page`.

Tableros: `FRM-Usuario-Datos` y `M-FRM-Usuario-Datos`.

**Qué hacer.** Sin un módulo que aporte, la ficha queda como hoy. «Datos» se ve con `users.manage` y se guarda aparte del acceso, solo si cambió. Salir con cambios pregunta. Un error queda en la pestaña.

**Qué no hacer.** El núcleo no nombra Forms.

**Cómo se comprueba.** Sin un módulo, sin pestañas; el permiso; guarda aparte y solo si cambió; salir con cambios; el error; «De baja» en una opción dada de baja; `composition`.

#### F4 · «Papel» y los motivos de borrar

**Qué pasa.** Un campo de catálogo no tiene «Papel», y borrar una opción no dice por qué no se puede. Prioridad media. Espera al F7 de la E14.

**Cómo verlo.** `CatalogFieldsDialog.tsx` no tiene «Papel».

**Dónde está.** `CatalogFieldsDialog.tsx` [E13], y `OptionsSection.tsx` y `OptionsDialog.tsx` [E12]. Tableros: `FRM-Catalogo-16` y `M-FRM-Catalogo-16`.

**Qué hacer.** «Papel» en la pieza, con «Dato» y «Filtro» (262), y su ayuda en la (i). En la lista, el tipo y el papel van cada uno en su columna (263). Debajo de la opción, los motivos `forms` y `people`, como el de la E14.

**Qué no hacer.** Nunca «De un catálogo · Filtro» en una celda.

**Cómo se comprueba.** En uso, el motivo debajo; «Papel» en la pieza; las columnas; los dos motivos nuevos.

#### F5 · «Qué opciones ve cada persona»

**Qué pasa.** Una pregunta de catálogo no puede filtrar sus opciones. Prioridad alta. Espera al F4 de la E14.

**Cómo verlo.** `CatalogQuestionFields.tsx` [E14] no tiene «Agregar filtro».

**Dónde está.** `CatalogQuestionFields.tsx` [E14]. Tableros: `FRM-Editor-16` y `M-FRM-Editor-16`.

**Qué hacer.**
- Una zona plegada, con lo configurado en su banda, que se abre sola con un error o un aviso (145).
- Un solo «Agregar filtro ▾», con «Según quien lo recibe» y «Filtro fijo» y sus motivos; cada filtro, en la pieza (262).
- La vista previa en dos columnas (138); el máximo y las personas sin el dato se actualizan solos.
- «Cargar los datos» aparece solo con `formpersondata.manage` y `users.manage` (269).

**Qué no hacer.** Guardar un filtro sin completar no se manda: marca solo lo que falta (O16). Sin `formcatalogs.read`, no hay vista previa.

**Cómo se comprueba.** El menú; la pieza; O16; la zona; la vista previa; sin `formcatalogs.read`; «Cargar los datos».

#### F6 · Publicar, enviar y «Columnas»

**Qué pasa.** Publicar no muestra avisos, mandar no dice por qué no se puede y la planilla muestra las subcolumnas de los filtros. Prioridad media. Espera al F5 y al F8 de la E14 y al F3 de la E15.

**Cómo verlo.** `PublishDialog.tsx` [E14] no tiene la zona «Avisos».

**Dónde está.** `PublishDialog.tsx` y `SendFormDialog.tsx` [E14], y `FormRecordsPage.tsx` [E15]. Tableros: `FRM-Publicar-16`, `WA-Chats-Formulario-16`, `M-WA-Chats-Formulario-16`, `FRM-Respuestas-16` y `M-FRM-Respuestas-16`.

**Qué hacer.** La zona «Avisos», entre «Problemas» y «Qué se publica» (112), que no frena. El máximo, solo si no entra o da cero (157). Al mandar, el motivo con el dato. Las subcolumnas de un filtro, apagadas por defecto.

**Qué no hacer.** En el teléfono no hay «Columnas».

**Cómo se comprueba.** Los avisos no frenan; el máximo; el motivo al mandar; las subcolumnas apagadas; el teléfono.

#### F7 · Las propuestas del asistente

**Qué pasa.** Las acciones de B13 no tienen dónde mostrarse. Prioridad media. Las rutas de B13 van con MSW mientras tanto.

**Cómo verlo.** `PersonDataPage.tsx` no usa `useAssistantProposal`.

**Dónde está.** `useAssistantProposal` (`F/src/shared/assistant-actions/`) en `PersonDataPage.tsx`, para el diálogo del dato, y en `MemberDataTab.tsx`; el adaptador en `F/src/app/assistantActionComposition.ts`. Copia el adaptador de Roles.

**Qué hacer.** Todo lo propuesto se ve, y se manda lo que se ve.

**Qué no hacer.** La propuesta nunca confirma el borrado de valores.

**Cómo se comprueba.** Lo propuesto se ve completo y se manda igual.
