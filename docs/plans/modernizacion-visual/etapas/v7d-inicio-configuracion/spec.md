# V7D · Inicio, configuración y gestión

_Fecha de origen · 2026-12-22_

**Estado:** cerrado · Código listo. Adopción de la decisión 331. El código y su manual están integrados. Queda diferido el control en teléfono con lector de V7B y V7C.

## Qué leer

[Adopción y alcance](../v7a-modernizacion-visual/spec.md#cierre-visual-de-v7d), [plan general](../v7a-modernizacion-visual/plan.md), [Inicio](../../../../features/inicio.md), [Organización](../../../../features/organizaciones.md) y [ADR 0040](../../../../decisions/0040-para-resolver.md). En el front, partir de la tabla D del Estudio V7A, V1E y sus variantes compactas. Para cada tarea contrastar la pareja con la ruta vigente y su prueba antes de editar.

## Pantallas

De las 72 parejas aprobadas en Genérico se aplican 64 a funciones que existen hoy. Comparar escritorio y teléfono, las variantes de Actividad compacta y los casos H05–H07 y H12. Las acciones visibles dependen de la autorización del servidor.

| Parejas | Alcance | Resultado observable |
|---|---|---|
| D01–D04 y D71 | Configuración de Organización | Datos regionales, acciones al pie y dominios. Conservar verificación TXT, filtro desde Inicio y versión. |
| D41–D48 | Inicio de Organización y de miembro | Un saludo, datos actuales, empresas y pendientes con sus enlaces. Conservar el regreso desde Más y el Inicio con Asistente. |
| D05–D08 | Página pública | Separar el borrador, la vista previa, la publicación y el retiro. |
| D09–D16 y D69 | Auditoría | Filtrar y volver sin perder el criterio. Distinguir cuenta e ingreso. Ocultar motivos internos fuera de Plataforma. |
| D17–D28 y D70 | Configuración de Plataforma | Altas, correos, límites, consumo, privacidad y confirmación de identidad. Conservar el alcance de cada permiso. |
| D29–D36 | Recuperaciones | Separar la revisión, decisión y resultado. Impedir la aprobación de un pedido sin cuenta. |
| D37–D40 y D72 | Legales | Distinguir versión actual, programada y aceptada. Confirmar la identidad antes de publicar. |
| D49–D56 | Inicio de Plataforma y continuidad | Mantener las entradas a altas y recuperación independientes. Distinguir denegación, ausencia, conflicto y caída. |
| D65–D68 | Campana | Preservar acceso, lectura y destino. Comprobar errores y reintento en ambos tamaños. |

## Contrato

Sin rutas, permisos, respuestas ni operaciones nuevas. Reutilizar los clientes actuales. Una consulta fallida conserva el reintento. Una página incompleta, filtrada, en error o provisional nunca define totales globales. Mantener la versión original al editar y volver a leer tras guardar.

## Matriz por operación

El acceso por Asistente, reportes y MCP conserva los permisos y exclusiones vigentes. La presentación de la cabecera y los filtros locales no generan herramientas ni efectos externos.

| Acción y acceso | Autoridad y referencia | Riesgo y control | Prueba |
|---|---|---|---|
| Leer Inicio de Organización | GET /api/home y sesión vigente, BusinessHomePage | Mostrar solo tarjetas y pendientes devueltos para ese acceso. Descartar respuestas tardías al cambiar de ámbito. | Administrador, miembro y cambio de acceso con lectura pendiente. |
| Ver configuración | GET /api/organization/settings y GET /api/organization/settings/domains/paged con settings.read | Mostrar la organización guardada. Solo contar dominios con datos completos. Sin peticiones para completar el resumen. | Sin dominios, mezcla de estados, filtro, paginación, error y lectura sola. |
| Editar datos y dominios | PUT /api/organization/settings y acciones de dominios con settings.manage | Conservar validación, idempotencia de alta, TXT, motivo cuando corresponda y versión. | Guardar, descartar, DNS fallido, 403, recurso ajeno 404 y conflicto 409. |
| Gestionar y auditar | Clientes de cada área con permisos de Organización o Plataforma | Volver a validar antes de mostrar o enviar. Mantener los eventos existentes, sin registrar secretos ni datos extra. | Comparar permisos concedidos, retirados y recurso ajeno. Cancelar sin escritura. |
| Leer avisos | GET /api/notifications y POST /api/notifications/{id}/read | La lectura no resuelve el trámite. La navegación requiere autorización actual. | Cambiar de acceso, retirar permiso, abrir un destino vigente y otro inexistente. |

| Operación | Acceso y permisos | Asistente | Lectura y reportes | MCP | Prueba |
|---|---|---|---|---|---|
| Consultar Inicio | Miembro en la organización activa | Mantener la propuesta contextual | Leer tarjetas y pendientes del perfil, sin reporte nuevo | Sin herramienta para el saludo, es presentación | Cambiar de organización durante la lectura |
| Consultar datos y dominios | settings.read | Conservar descubrimiento según permiso | Página actual, sin exportar ni inferir totales | Respetar catálogo y ámbito, sin alta de operación | Filtro y paginación |
| Guardar y gestionar dominios | settings.manage | Respetar confirmación y relectura existentes | Mantener la versión y el resultado actual | Sin ampliar el conjunto autorizado ni omitir el TXT | Cambio simultáneo y denegación |
| Auditar, recuperar y publicar | Permiso propio del acceso correspondiente | No delegar confirmación de identidad | Sin ampliar detalle ni alcance de reportes | Conservar exclusiones de acciones sensibles | Retirar permiso antes de confirmar |
| Consultar y marcar avisos | Perfil y acceso actuales | Conservar el contexto autorizado | La lectura no cambia el trámite | Sin nueva acción para la apertura visual | Cambiar de acceso antes de abrir |

## Datos

Sin migraciones, persistencia nueva ni nuevos proveedores. Usar cultura, moneda y zona vigentes. Respetar la paginación del servidor, límites, módulos quitables y las consultas en caché del perfil activo. Nunca inventar contadores o fechas a partir del dibujo.

## Pasos

1. Entrar con gestión y con lectura. Comprobar Inicio, Configuración, guardar y descartar. Verificar que las acciones desaparecen sin permiso.
2. Abrir una tarea filtrada y regresar. Comparar una organización con empresas y una persona que solo pertenece a una empresa.
3. Repetir los escenarios de auditoría, administración, avisos y legales del [plan](plan.md) con perfiles permitidos y denegados.

## Acciones del asistente

Se mantienen las acciones habilitadas por la matriz vigente en web, voz, WhatsApp y MCP. No se incorporan escrituras, reportes ni herramientas. Verificar la apertura contextual, la denegación tras un cambio de permiso y la relectura de Inicio luego de confirmar una propuesta. No disparar proveedores reales en la galería.

## Qué verificar al arrancar

Contrastar cada pareja con la ficha, el test y el código actuales. Revisar reservas y cambios ajenos, en especial la configuración del Asistente. Aislar pruebas de interfaz sin conectar a proveedores reales.

## Cómo se cierra

Pruebas dirigidas, compilación y revisión de reglas por entrega. Al completar el tramo, revisión conjunta, contrato, servidor, comparación con las parejas aprobadas, recorridos, accesibilidad, idiomas, manual y QA. Probar 320, 390, 768 y 1440 px y cuatro marcas. Separar comprobaciones físicas de emulación.

## Fuera de esta etapa

D57–D64 pertenecen al panel de tareas JP5/F8 después de JP2. La campana actual no activa el Centro de avisos ni cambia su calendario. Las pantallas de otros módulos conservan su propio plan.
