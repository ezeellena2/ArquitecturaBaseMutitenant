# V7A · Plan progresivo de modernización del front

_Fecha de origen · 2026-12-18_

**Estado:** insumo · se retira cuando las decisiones adoptadas y su verificación queden en las áreas correspondientes. Mapa del 18/12/2026 y [orden de adopción vigente](#adopción) del 19/12/2026. [Especificación](spec.md) · [Documentación del front](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/2b61f441081fb29e0d160a46b835b04415f6e692/docs/design/estudio/V7A/README.md) · [Revisión de partida](../../revision-transversal.md).

## Forma de trabajo

V7A reúne el mapa y las pruebas previstas. El orden técnico propuesto comienza con V7B. Cada entrega usa el contrato vigente y el corte de diseño anterior, sin supeditar la variante a funcionalidades futuras. Resolver primero riesgo de acceso y navegación. Usar datos ficticios. Las operaciones todavía sin contrato siguen bajo su plan de producto.

Cuando se autorice implementar, aplicar [etapa en paralelo](../../../../guides/etapa-en-paralelo.md) y [conducción](../../../../guides/conducir-una-etapa.md). Contrato antes de cambios de área. Cada tarea con su prueba dirigida y build, revisión de código y suites del alcance, arreglos, última revisión y cierre. Después, verificación sobre el corte correspondiente. No abrir chats, iniciar sesiones de trabajo, registrar la etapa ni ejecutar proveedores desde esta planificación.

## Contrato

| Tarea | Entrada y salida exigibles | Estado |
| --- | --- | --- |
| K0 · Reconocer la base | [491 parejas](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/4204720e7b19c74f17dc90fc5e144533432eceab/docs/design/estudio/V7A/tareas.md), 6004 estados por dispositivo, [118 referencias](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/4204720e7b19c74f17dc90fc5e144533432eceab/docs/design/estudio/V7A/componentes.md), 18 variantes, 24 piezas para estudiar en el piloto, T01–T72 y U01–U30. Confirmar cambios posteriores a front 76e30ad0 y back 6d97c78df antes de editar | Documentado. Renovar al comenzar |
| K1 · Fijar límites | Conservar las operaciones O1–O9, permisos, idiomas y rutas de la [spec](spec.md#contrato). Selección de tema y ancho sin efectos externos. Ubicación de acciones específica de cada pareja. Nuevas reglas ejecutables junto a la prueba de la variante | Definido para adopción |
| K2 · Cobertura del arnés | V7A es un hito visual. El [catálogo](../../../../../scripts/arneses/coordinador/etapas.mjs) distingue ese hito de V7B, etapa de interfaz en curso. Comprobar en [la prueba del programa](../../../../../scripts/arneses/coordinador/programa.test.mjs) que el plan y la spec resuelven V7B con BASE12 y V7A | Registro de V7B hecho. Verificar la resolución propia de cada entrega posterior al planificarla |

**Alternativas en K0.** Problema reproducible en la tarjeta de Usuarios y en el marco de Plataforma. React 19.3.0, React Router 8.5.3, TanStack Query 5.103.1, Tailwind 4.3.3, Vitest 5.1.2 y Playwright 1.63.0 según el lockfile del corte. El front ya comparte proveedor, shell, tabla, tarjeta, filtros, estado de edición y galería. Una variante optativa conserva contrato, orden y navegación de los consumidores anteriores. Reemplazar la grilla global arriesga 45 archivos consumidores directos y cambia también diálogos y fichas. Otra biblioteca agrega estilos, compatibilidad y foco que habría que conciliar. Se mantiene la implementación del proyecto. Reabrir esta decisión solo si el piloto con las mismas entradas no puede satisfacer acceso por teclado, retorno, reflujo y estado sin duplicar lógica.

**Criterio de escala.** Al mismo estado remoto y conjunto de datos, exigir el mismo número de operaciones por acción que en el control vigente, descontando solo correcciones de llamadas redundantes justificadas. No introducir peticiones por renderizado, marca, fila o retorno de foco del componente. Evitar árboles paralelos para escritorio y móvil. La consulta de página no depende del total de organizaciones. Comparar perfil de carga con una página, total grande y cambio rápido de búsqueda. Revisar el presupuesto vigente mediante el control de tamaño del front. Sin nuevos bloqueos, conexiones, efectos en reposo ni persistencia entre réplicas.

## Back

No se propone funcionalidad del servidor. Las tareas de contrato protegen lo existente. Acreditar un cambio de autorización requiere una decisión de producto independiente. El piloto alinea la visibilidad con el controlador actual.

| Tarea posterior | Archivos y modelo | Prueba y límite |
| --- | --- | --- |
| B0 · Registrar la entrega que efectivamente se programe | Dueño del arnés. Revisar K2, `scripts/arneses/coordinador/programa.mjs`, catálogo vigente y `alinear-etapas/etapas.mjs`. Copiar la resolución por spec de una fase registrada | Complementar `coordinador/programa.test.mjs` y `alinear-etapas/alinear-etapas.test.mjs` con identificación del plan, spec, partes y pareja móvil. Una sección ausente debe ser detectada. No marcar V7A como producto verificado ni introducir una falsa dependencia numérica |
| B1 · Verificar O1–O9 y U30 · revisión adversarial | `OrganizationUsersController`, `Permissions`, [ficha](../../../../features/organizaciones.md), [pruebas de organización](../../../../../tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Organization/OrganizationUsersTests.cs). Buscar primero cobertura existente | Lectura, invitar, administrar, revocación durante el flujo, otra organización, versión en competencia y último dueño. Conservar servidor y permisos. Si falta cobertura, asignar el test dirigido al contrato antes de acreditar la operación |
| B2 · Asistente y límites · revisión adversarial | [Acciones de Usuarios](../../../../../tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Assistant/OrganizationUserActionSourceTests.cs) y [cambio de rol](../../../../../tests/ArquitecturaBaseMultitenant.Application.UnitTests/Services/OrganizationUsers/OrganizationUserRoleChangePolicyTests.cs) | Propuesta preparada sin facultad actual, delegación no permitida y guardado humano. Ningún alta, envío ni lectura externa como consecuencia de cambiar un diseño |

## Front

Todas las rutas siguientes parten del front. En [variantes](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/4204720e7b19c74f17dc90fc5e144533432eceab/docs/design/estudio/V7A/variantes.md) se indica qué reutilizar y cómo mantener el modo previo. Las tareas son futuras, en el orden indicado. No habilitar una tarea parcial para completar una captura.

| Tarea de V7B | Archivos y referencia | Resultado y prueba dirigida |
| --- | --- | --- |
| F0 · Galería, I08 | `scripts/capturas/etapa-base-12b.json` para Usuarios. Buscar los casos de Inicio, Organizaciones, Configuración, Formularios y Cuenta en `scripts/capturas/` y seguir `scripts/capturar-etapa.mjs` | Respuestas explícitas para consultas sin tomar, configuración del canal, facetas y chats de cuenta. En Inicio respetar separador y cultura. Una llamada no prevista falla. Prohibir comodín de éxito y dependencias de servicios reales |
| F1 · Marco, I01 e I07 | `src/shared/ui/app/BottomNav.tsx` y `AppBar.tsx`, con `app.test.tsx`, `src/layouts/AppShell.test.tsx` y la galería de Consultas | Reproducir 347 sobre 320 antes del ajuste. T01–T04 y T09–T12. Conservar cinco destinos y el acceso Más en las cuatro marcas. Comprobar otras combinaciones de menú y cuenta |
| F2 · Facultades U30 · adversarial | `src/areas/business/users/pages/UsersPage.tsx` y `UserDetailPage.tsx`. Seguir canInvite en reenvío. Mantener las reglas de estado, módulo y acceso. La ficha y el listado comparten semántica | Ampliar pruebas homónimas con T49 y U30. Verificar menú sin ítems, pendiente, vencida, aceptada, revocada y ausencia de identificador. No condicionar toda la edición a invitar |
| F3 · Variante común | `src/shared/ui/app/ListRow.tsx`, `Page.tsx`, `FilterBar.tsx`, `RowActions.tsx` y `DataTable.tsx` dentro de shared/ui. Copiar composición actual de la fila y preservar DetailGrid | T05–T24, `app/lists.test.tsx`, `app/app.test.tsx`, `DataTable.test.tsx`, `DetailGrid.test.tsx`. Modificar solo las piezas necesarias. Alinear las fichas de pantalla, listados y responsive y sus detectores junto con la variante |
| F4 · Lista y tarjeta | `src/areas/business/users/columns.tsx`, `pages/UsersPage.tsx` y `api/users.ts` como referencia de contrato. Aprovechar la fila móvil, opciones remotas y conteos existentes | U01–U07 y U16–U21 con `columns.test.tsx` y `pages/UsersPage.test.tsx`. Estado de entrega distinto de aceptación. Comparar filtro y orden con el control. Un alta, ningún alta sin permiso |
| F5 · Ficha, edición y retorno · adversarial | `pages/UserDetailPage.tsx`, `lib/access.ts`, `components/UserCompanyDialog.tsx` de Usuarios y `src/shared/hooks/useEditForm`. Preservar pestañas de módulos y guardado autorizado | U08–U15 y U22–U29 con `UserDetailPage.test.tsx`, `UserDetailCompanyAssignments.test.tsx`, `lib/access.test.ts`. Probar edición concurrente, acto cancelado, refresco, rechazo y vuelta al filtro |
| F6 · Accesibilidad y tema | `src/layouts/BrandProvider.tsx`, `src/index.css`, `src/theme-tokens.test.ts` y `src/layouts/BrandProvider.test.tsx` como referencias | Acreditar la [matriz de marcas](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/4204720e7b19c74f17dc90fc5e144533432eceab/docs/design/estudio/V7A/marcas.md). Incluir foco, idioma, tamaño, sin solapamiento, retorno y tecnología de asistencia. No fijar colores específicos en las áreas |

**Orden de chats para una futura ejecución.** Los textos siguientes quedan preparados. Iniciar la fase de código solo tras autorización y registro. El contrato precede a los dos repositorios. En el front, separar el marco de las áreas y coordinar los archivos compartidos.

- **Contrato.** «Leé V7A, la spec y el mapa del front. Revalidá K0–K2, B0, las nueve operaciones y la separación entre invitar y administrar. Verificá el registro existente de V7B sin duplicarlo. Delimitá el piloto a las cuatro parejas y la regresión de navegación. No cambies permisos ni agregues rutas».
- **Back.** «Tomá B1 y B2. Contrastá el controlador, guardas y pruebas de O1–O9, U30 y las propuestas. Preservá los contratos. Agregá únicamente la cobertura que falte dentro del alcance autorizado y señalá cualquier diferencia de producto antes de alterar la conducta».
- **Front.** «Aplicá F0–F6 en orden. Reproducí primero I01 y U30. Conservá la tarjeta anterior y activá la composición en Usuarios. Validá U01–U29, T01–T24 y los casos de las familias aplicables. No migres las áreas siguientes ni uses proveedores reales».

## IA, reportes y MCP

La [matriz por operación](spec.md#acciones-del-asistente) conserva las propuestas, lecturas, reportes y alcance externo actuales. Ningún elemento nuevo. El control adversarial cubre cambio de organización, pérdida de empresa, datos residuales y confirmación sobre un destinatario anterior. La extensión de una interfaz no concede autonomía al Asistente.

## Revisión y cierre

Revisar dependencia de shared hacia módulos, solicitudes duplicadas al cambiar tamaño, selección por clave, conservación de borrador, errores por código, datos en caché y activos publicados. Incluir un consumidor que conserva el diseño anterior. Actualizar [manual](../../../../manual/organizacion/usuarios.mdx), ficha y captura de la aplicación al cambiar la tarea real. Verificar la documentación de Mintlify en esa entrega. Sin reemplazar pantallas publicadas por capturas de prototipos.

## Verificación de la etapa

Para V7A comprobar enlaces, conteos, archivos de referencia, opciones de ambos dispositivos y relación entre casos. Las pruebas existentes describen la base. Comprobar la clave específica de la entrega en K2 antes de interpretar un resultado global.

En V7B, una vez programada, recorrer en la copia del corte el flujo autorizado con las dos sesiones y los cuatro perfiles de U30. Elegir en los guiones vigentes los pasos de Usuarios, invitaciones y Más. Registrar su selección para el alcance en `scripts/recorrido-usuario.mjs`, la galería, el inventario y la prueba real de la etapa. Si falta el recorrido, agregarlo con su prueba en esa entrega. Comparar las 29 situaciones en las 16 celdas con datos equivalentes. Ejecutar los cuatro casos de texto largo en inglés y controles de frontera de la matriz. Ensayar teléfono físico, lector y teclado. No presentar una captura como prueba del envío o pago.

**Parada y reversión.** Ante pérdida de datos, privilegio incoherente, dos operaciones por gesto, recorte de una acción o cruce de organizaciones, detener la expansión. Conservar el modo previo durante la adopción, volver al consumidor anterior mediante una entrega correctiva aislada y comprobar sus pruebas y el caso afectado. Mantener la corrección de autorización aunque se retire la nueva tarjeta. No revertir una operación de negocio ni recrear una invitación como parte de la vuelta visual.

## Relación con otras etapas

| Secuencia | Trabajo y referencias | Condición para extender |
| --- | --- | --- |
| V7B · 4 | Marco y piloto. I01–I08. Lista, invitación, ficha y regreso | Sin cambios de alcance, efectos duplicados ni retrocesos del modo anterior |
| V7C · 25 | Roles y permisos, empresas, organizaciones, operadores. Empezar con asignación por empresa y un operador de Plataforma. P04–P07 y P13 | Roles incluidos y no delegables distinguibles. Sin herencia de rol de empresa hacia operador |
| V7D · 72 | Inicio, configuración, legales, recuperación administrativa, auditoría y campana. P01, P02, P10, P11 y P14. I09 | Avisos y lectura sin cambiar el trámite. No agregar agenda ni operaciones de N a la interfaz vigente |
| V7E · 38 | Identidad, cuenta, sitios y preferencia personal A16. P16, P08 y P17 | Recuperación, invitación y retorno válidos en cada host. Ningún dato de contexto privado en el sitio público |
| V7F · 146 | Tres tramos independientes. WhatsApp de ambos ámbitos, Asistente actual, integraciones entrantes y consumo vigente. P14, P15, P17 y P18. I10 e I11 | Cambio de canal, bandeja, actor, credencial, precio o proveedor revisado sin fuga ni ejecución implícita. P2 y P5 conservan sus propias decisiones |
| V7G · 97 | Desplegar por grupos A a E de V4. Listados, edición, carga, resultados y administración. I02 e I12 | Probar usuario que solo carga, editor, aprobador y operador. E03–E09 móviles pendientes de capacidad funcional. Si falta contrato, conservar el comportamiento restringido |
| V7H · 1 | A21 y sus trece ejemplos. Volver sobre I01–I12 en las áreas incorporadas | Registrar diferencias pendientes por área, controlar convivencia, retirar una variante anterior solo tras comprobar que no quedan usos y actualizar reglas con sus tests |

**Usa de las anteriores.** V1E y parejas V1–V6, registros de acceso, plantillas de prueba y componentes existentes. **Deja para las siguientes.** El piloto fija la convivencia y la prueba de integración por consumidor. Las 108 parejas de alcance diferenciado conservan su etapa K, N, Soporte, KAN-477 o P5. Las incorporaciones futuras reutilizan el mapa y se verifican al habilitar su contrato, independientemente del cierre visual del resto.

## Cambios al contrato

Sin cambios al contrato HTTP ni de datos.

## Adopción

**Cierre visual aprobado el 19/12/2026 · decisión 335.** [Composiciones y alcance B–H](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/2b61f441081fb29e0d160a46b835b04415f6e692/docs/design/estudio/V7A/README.md#cierre-visual-de-v7h). Se conserva el inventario original para rastrear los estados de cada pareja. Las prioridades de esta sección actualizan la propuesta de partida. El [piloto V7B](../v7b-usuarios/plan.md) ya está registrado en [el conductor](../../../../../scripts/arneses/coordinador/etapas.mjs). F3 se integró con el piloto y [Accesos](../v7c-accesos/plan.md) alcanzó Código listo. Los números F0–F6 de este insumo son referencias de diseño. Para ejecutar rige el plan específico F1–F3.

### Qué se cambia una vez y qué queda en cada área

| Pieza y responsable | Alcance común | Qué aporta la pantalla y cómo comprobar la convivencia |
| --- | --- | --- |
| Marco y tema · P01–P03 | Usar la navegación, cabecera, contadores, tokens y áreas seguras existentes. Controlar dos niveles, lateral contraído y Más | El área aporta destino, permiso y acción primaria. Conservar la ruta hija activa al reabrir. Probar cinco destinos de Plataforma y un acceso Personal sin panel privado |
| Tabla, fila y filtros · P04–P06 | Variante optativa de fila, nombre accesible, estado y acción independiente. Orden, búsqueda, carga y paginado actuales | El área elige identidad y dato decisivo. No inferir permisos del estado visual. Conservar tabla para comparación y selección donde es la intención. Probar una lista migrada y una anterior con el mismo ancho útil |
| Consulta y acciones · P07, P10, P12–P13 | Reutilizar diálogo, hoja, menú y devolución de foco. Evitar dos superficies abiertas. Carga, error recuperable y cierre seguro | El área decide datos, versión, alcance, motivo, acciones visibles y petición de detalle. Sin precarga de todas las fichas. Comprobar que resolver tarde la consulta A no cambia la ficha B |
| Edición · P08–P11 | Reutilizar validación, selector remoto, aviso de salida y presentación de conflicto | El área conserva reglas de escritura, confirmación y relectura. Probar cancelar, doble toque, denegación y conflicto. Un fallo de respuesta no autoriza repetir un efecto incierto |
| Especialidades · P14–P18 | Reutilizar estados, formato semántico, archivos y controles de privacidad | El área conserva hilo, pago, evidencia, aprobación, identidad y conexión real. Abrir una vista no envía, consume saldo, activa un módulo ni revela credenciales |

**Decisión técnica propuesta.** Extender las piezas existentes con adopción explícita por consumidor. Cambiar por defecto todas las tarjetas afectaría pantallas de selección, pagos e hilos que tienen otras interacciones. Copiar una ficha nueva por marca obligaría a repetir correcciones de teclado y foco. La variante común se mantiene independiente de permisos de negocio y de módulos opcionales. Si un caso exige una operación nueva, se deriva a su etapa con la matriz de autorización y se conserva la conducta disponible.

### Orden de salida por familia

1. **V7B · 4.** Conservar U15 y M18 para evitar una escritura al elegir una opción. Después consulta desde la identidad, menú por facultad, filas, filtros y retorno. Reutilizar la corrección de invitaciones y las muestras de F1. Mantener la edición por ruta y comprobar las [53 situaciones](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/2b61f441081fb29e0d160a46b835b04415f6e692/docs/design/estudio/V7A/piloto.md#cierre-visual-aprobado) antes de extender a C. El piloto se adopta en Usuarios de Organización. Un cambio de acceso debe descartar consulta, selección y acciones anteriores.
2. **V7C · 25.** Primero Roles y Empresas, con H01–H03. Después administración de la organización, operadores y cuentas de Plataforma, con H04. Probar homónimos por empresa, delegación limitada, último administrador y operador sin roles. El menú de un usuario de Organización no se copia a un operador.
3. **V7D · 72.** Inicio, configuración, auditorías, legales y avisos. Usar H05–H07 y H12. Conservar motivos internos fuera de la vista de Organización. La interfaz actual cubre 64 parejas (D01–D56 y D65–D72). D65–D68 corresponden a la campana actual. Reservar D57–D64 (V2E 17–24) para [JP5/F8](../../../trabajos-de-fondo/10-tareas-de-plataforma/plan.md) tras el contrato JP2 de la decisión 319. El panel técnico sigue en lectura. Guardar un horario y pedir una ejecución son decisiones distintas. Un resultado incierto requiere conciliación.
4. **V7E · 38.** Ingreso y recuperación, elección de acceso, cuenta y sitio público. Probar retorno válido, enlace vencido, cambio de organización y limpieza del contexto privado. E26 de esta tabla es Mi cuenta, V5C-C02. Verificar la capacidad de exportar con su contrato antes de ofrecerla. Distinguirla de la etapa E26 de Formularios.
5. **V7F · 146.** Primero WhatsApp con H08–H11 y H13. Después Asistente y propuestas. Finalmente integraciones y consumo. Contrastar las ocho parciales F114–F116, F141 y F143–F146 con su anfitrión actual. Verificar cambio de bandeja, permiso retirado, borrador, reenvío incierto, identidad del pagador y finalidad. Mantener por separado entrada MCP, permisos de herramientas y salidas P5. P2 define cambios de modelos.
6. **V7G · 97.** Adoptar por bloques G001–G023, G024–G044, G045–G068, G069–G087 y G088–G097. Las 19 parciales son G002–G007 (carpetas E26), G016, G041, G051–G053 y G083 (contraste con T22R) y G090–G096 (biblioteca oficial). G035 y G056 conservan contraste de canal externo. Usar G046 para selección, G069 para detalle de resultados, G083 para fecha según procedencia y G086 para lectura sin resolución. En G089–G096 verificar entrada móvil, permiso individual, identidad y motivo. Mientras falte la operación, mantener la restricción del front.
7. **V7H · 1.** Aplicar A21 a cada lista al adoptarla. En el cierre revisar las diferencias que queden y los consumidores del modo anterior. Conservarlo mientras haya usos. Las doce listas ya están contadas en C, D y F.

**Dependencias propias.** K (14, incluida Reactivar), N (61), Soporte (18), KAN-477 (12) y P5 (3) suman 108 parejas. Al entrar cada una, cotejar su avance real con el contrato vigente. En K comprobar importe, moneda, vigencia, checkout y retorno incierto. En N y Soporte distinguir entrega, lectura, acción y seguimiento. En bases externas separar conexión y acceso efectivo. En P5 retirar el destino al revocar el mandato. El inventario describe alcance visual y no mide programación pendiente.

### Verificación y reversión por entrega

- **Antes de editar.** Identificar la pareja en [tareas](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/2b61f441081fb29e0d160a46b835b04415f6e692/docs/design/estudio/V7A/tareas.md), estado, permiso efectivo, operación, anfitrión, módulo y [casos T](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/2b61f441081fb29e0d160a46b835b04415f6e692/docs/design/estudio/V7A/pruebas.md). Contrastar límites con el código actual. No repetir una corrección ya incorporada ni sumar endpoints para completar una maqueta.
- **Prueba dirigida.** Reproducir la diferencia antes de modificar el consumidor. Cubrir estado anterior y nuevo, datos largos, sin dato, error, sesión revocada y regreso de una ficha. Igual volumen de llamadas de lista que el control, ninguna petición por fila y ninguna mutación al consultar. Probar en el área y en la pieza común si cambia. Compilar y revisar el cambio según el arnés.
- **Marcas y tamaños.** Usar Genérico, Nexobyte, Tower Travel y Del Sud a 1440, 768, 390 y 320 px. Las 16 combinaciones por situación conservan operaciones, estado y datos. Contrastar texto en español e inglés, foco, contraste, zoom, etiquetas largas, táctil, área segura y teclado. Controlar en especial lateral oscuro y foco en Nexobyte, acento de portada frente a peligro en Tower Travel y cabecera inversa de Del Sud. En Genérico distinguir verde de acción y de estado. A 768 elegir por el espacio que deja el panel.
- **Código listo.** Revisión y suites de la entrega por conductor. **Verificada.** Contrato, recorrido aislado en ambos tamaños, galería de cambios, comparación con la referencia y pruebas físicas que correspondan. V7B está integrado y la verificación física sigue diferida. No acreditar una integración por una captura. Actualizar manual y ficha al reflejar la conducta real.
- **Si falla.** Frenar la extensión del patrón afectado. Volver al modo anterior solo en el consumidor que cambió, conservando correcciones de permiso y confirmación. Si eso restauraría una escritura insegura, mantener el control seguro y corregir antes de liberar. Reprobar el caso, el retorno y un consumidor anterior. Eliminar una variante únicamente después de comprobar sus últimos usos.

**Antes de programar V7D.** Contrastar las 64 parejas con sus pantallas actuales. Registrar la especificación, el plan y las dependencias en el conductor. Verificar el retorno de foco, la entrega incierta y la pérdida de permisos antes de extender cada patrón afectado. Mantener aparte la agenda de tareas y el futuro Centro de avisos.
