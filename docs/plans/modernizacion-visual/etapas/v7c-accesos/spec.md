# V7C · Accesos, empresas y organizaciones

_Fecha de origen · 2026-12-20_

**Estado:** cerrado · Código listo. Verificación física diferida. Las 25 parejas aprobadas por la decisión 330 ya se integraron. El 20/12/2026 Ezequiel autorizó avanzar dejando pendiente el control de V7B con TalkBack o VoiceOver en teléfono físico. La emulación no acredita esa prueba.

## Qué leer

[Decisión 330](../v7a-modernizacion-visual/spec.md#cierre-visual-de-v7c), [piloto](../v7b-usuarios/spec.md), [plan de adopción](../v7a-modernizacion-visual/plan.md), [roles](../../../../features/roles.md), [organizaciones](../../../../features/organizaciones.md), [cuentas](../../../../features/plataforma-cuentas.md), [operadores](../../../../features/plataforma-operadores.md) y [gestión de Plataforma](../../../../features/plataforma-organizaciones.md). Aplicar las decisiones 325 a 330 y 335 con los anfitriones y variantes del índice V7A del front.

## Pantallas

Las situaciones son referencias de diseño. La cobertura de producto se mide por separado. V2A y V2B aportan edición y estados, V6A aporta excepciones y permisos. Las 12 composiciones compactas LC1, LC2 y LC4 se superponen a los originales. H01 a H04 y A21 sirven para comparar densidad, lectura, orden y retorno.

| Parejas | Acceso y anfitrión | Lo que se ve y se conserva |
|---|---|---|
| C01, C02, C22 | Organización, Roles y editor | Nombre y alcance juntos, empresa para homónimos, permisos incluidos, restringidos y propios. Distinguir rol de sistema, de organización y exclusivo de empresa. El editor mantiene el aviso al salir y la recuperación de conflicto. |
| C07–09 | Organización, Empresas | Consulta por nombre y menú con las opciones autorizadas. Diferenciar crear, editar, gestionar miembros y consultar roles. Conservar identificación fiscal, zona, estado, duplicado y versión. |
| C10–12, C23 | Empresa, Miembros | Encabezado con empresa y resumen con estado excepcional. Separar contacto, entrega y aceptación. Preservar agregar, invitar y cambiar roles. Una quita local solo afecta esa empresa. |
| C13–14 | Empresa, Roles propios | Mantener el ámbito de la empresa y regresar a su pestaña con la consulta previa. Ningún rol de otra empresa en el detalle. |
| C15–16 | Plataforma, Organizaciones | Mostrar estado. Separar consulta, ficha y acciones de ciclo de vida. El alta conserva persona responsable y resultado de invitación sin cambiar el acceso de Plataforma. |
| C17–18 | Plataforma, Historial y Dueños | Abrir por identidad. Sin menú por fila. Revisar fecha, cambio, motivo autorizado y diferencia entre titular e invitación. |
| C19–21 | Plataforma, Módulos, Dominio y Página pública | Origen, vigencia, habilitación y bloqueo visibles según tarea. Consultar no activa módulos, verifica DNS ni publica. Mantener el consentimiento de publicación de la organización. |
| C03–06, C24–25 | Plataforma, Cuentas y filtro Operadores | Una lista con filtros y ficha individual. Preservar datos enmascarados, permisos efectivos y delegables, invitación pendiente o incierta, cuenta propia y último administrador. |

## Contrato

Se mantienen rutas, cuerpos, códigos, versiones y claves de idempotencia documentadas en las cinco fichas. No se modifica el servidor. El destino al volver se construye con la ruta fija del área y el estado de navegación de esa cuenta y ámbito. Una entrada directa, otra cuenta o una organización diferente descartan el origen anterior.

| Acción y acceso | Dato y lector | Autoridad y límite | Fallo esperado y prueba |
|---|---|---|---|
| Ver o editar roles | Organización, GET de roles, catálogo y ficha | roles.read y roles.manage para modificar. Respetar grantable e includes. roles.assign por sí solo no edita usuarios | Dos roles homónimos en empresas diferentes abren el correcto. Al retirar la gestión desaparece la edición. Un 409 mantiene la edición recuperable. |
| Consultar o cambiar empresa | GET de empresas y ficha | companies.read, companies.manage. Acceso puntual a empresa por company.members.read según API | Un identificador ajeno o ausente descarta el detalle. Conservar filtros y orden al volver de la ficha. |
| Administrar la pertenencia | GET de miembros paginado en la empresa elegida | company.members.read y company.members.manage de esa empresa. Invitaciones según la operación y users.invite. users.read solo para la ficha de Organización | Releer la página y verificar identificador. No deducir último administrador desde la página. Conservar el 409 del servidor, versión y alcance local. |
| Leer y administrar cuentas | GET de cuentas y ficha de Plataforma | platform.accounts.read, platform.accounts.manage. Historial solo con platform.audit.read | Ocultar datos tras 403, no mostrar teléfonos sin máscara. Suspender, cerrar sesiones y borrar mantienen sus confirmaciones y motivo. |
| Gestionar operadores | Ficha y operaciones de operador | platform.operators.manage, sin roles de empresa. Mantener la protección de la cuenta propia y del último operador | El permiso de cuentas no concede gestión de operadores. Entrega incierta requiere consultar el resultado antes de repetir. |
| Organizaciones y pestañas | GET paginado, ficha, historial por cursor y módulos de Plataforma | platform.tenants.read y gestión según cada operación. Sin asumir acceso a datos privados de Organización | Conservar actor, cursor, orden y pestaña. Historial y Dueños sin escrituras. Verificar 403, 404, 409 y acciones limitadas por estado. |

## Datos

Sin persistencia, cachés de permisos, migraciones ni réplicas nuevas. Una consulta solo después de abrir. Usar la ficha individual o la página acotada de la que salió la fila, con cancelación y comprobación de identidad. No cargar fichas por fila. Una respuesta de otra apertura, página o ámbito no habilita acciones ni reemplaza el registro actual. Al perder permiso descartar el contenido sin exponer datos previos. Mantener zona, cultura, máscara y texto alternativo.

## Pasos

1. Entrar desde el menú y submenú del acceso o desde Más. Buscar, filtrar, paginar y ordenar con los criterios disponibles en el servidor, incluidos los campos que pasan al detalle.
2. Abrir el nombre con toque, teclado o puntero. Anunciar la carga. Confirmar lectura autorizada antes de presentar la consulta. Reintentar solo la lectura fallida. Cerrar con el control o Escape y devolver el foco a la misma fila, una vecina o la búsqueda.
3. Abrir los tres puntos cuando corresponda. Comprobar el nombre y ámbito, elegir una operación y conservar la confirmación y los motivos de la función existente. Cancelar sin escrituras. Mantener un único diálogo visible.
4. Volver desde la ficha o editor a la misma consulta. Validar permiso efectivo también al ejecutar. Cambiar de cuenta, empresa o acceso con una petición en curso y descartar el resultado anterior.

## Acciones del asistente

La composición no agrega operaciones de negocio, propuestas, herramientas de lectura, fuentes semánticas ni MCP. Conservar los destinos de las propuestas existentes y los permisos por operación. Una ruta o el identificador de una fila no confieren acceso. Las operaciones humanas de Plataforma siguen bajo sus controles actuales.

## Casos de regresión obligatorios

- Abrir la edición del operador con versión v7, cambiar la selección y forzar una relectura v8 desde otra sesión. La acción mantiene la versión que se editó o se interrumpe. Nunca se reemplaza silenciosamente por v8.
- Precalentar una cuenta activa, suspenderla en otra sesión, consultar por nombre y abrir la ficha antes del vencimiento de caché. El estado no vuelve a activo. Aplicar el mismo criterio a los GET completos de roles, organizaciones y empresas. Una fila releída en una página no reemplaza una ficha individual.
- Retirar gestión mientras se pide confirmar la baja de un rol, una empresa o una membresía. Conservar lectura e impedir que la confirmación anterior envíe una escritura.
- Cambiar la pertenencia desde la ficha de usuario y volver sin esperar. Controlar con caché vigente que la lista se actualice y que el foco se restaure cuando deje de estar inerte. Probar también pérdida del registro y error al abrir el rol de empresa.
- Comparar roles homónimos por empresa, entrega incierta y lista mixta de cuentas. En la ficha del propio operador comprobar también la ausencia de cambios desde el menú móvil. Historial admite una lista vacía sin inventar movimientos.

## Qué verificar al arrancar

- Coincidencia del piloto integrado con las referencias de Usuarios, sus piezas comunes y los guiones de retorno. Control físico separado por decisión del usuario.
- Contrastar cada permiso con los lectores y servicios vigentes. Conservar los controles de alcance, pertenencia y último administrador. Identificar consumidores de enlaces de lista en recorridos, manual y capturas.
- Ninguna dependencia de un proveedor real. La cobertura visual con datos de muestra no demuestra autorización en el servidor.

## Cómo se cierra

Pruebas dirigidas y revisión de estructura, permisos y aislamiento. Compilación, lint, suite, contrato y recorridos afectados. Contrastar las cuatro marcas a 320, 390, 768 y 1440, textos largos y es/en, foco, estado, lectura y ausencia de recorte. Revisar las 188 situaciones por dispositivo en el índice de diseño y diferenciar las reproducidas en la aplicación. Actualizar las fichas y el manual. Un control físico pendiente permanece visible hasta realizarlo.
