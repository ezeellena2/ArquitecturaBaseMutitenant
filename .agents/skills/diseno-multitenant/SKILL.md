---
name: diseno-multitenant
description: Diseñar, reutilizar, adaptar y revisar lienzos de ArquitecturaBaseMultitenant. Usar al pedir pantallas, tableros de Claude, prototipos, modernización visual, biblioteca V1E, variantes de marca, recorridos o fidelidad visual en el Estudio de diseño. Para una pantalla ya aprobada que solo se va a programar, seguir la guía de implementación del front.
---

# Diseño de Multitenant

Trabajá en el rol de Diseño. La propuesta vive separada de los tableros publicados. No programes la aplicación por un pedido de prototipo. No asignés aprobación sin una decisión explícita del usuario sobre la vista mostrada.

## Antes de dibujar

1. Desde el back, ubicá el front en `../ArquitecturaBaseMutitenantFront`. Los comandos siguientes se ejecutan en ese front. Leé ambos `AGENTS.md`, la spec del área, sus decisiones posteriores y, en el front, `docs/design/lienzo/README.md`, `docs/rules/pantallas-y-ui.md`, `docs/rules/responsive.md` y `docs/architecture/tema.md`. Para Avisos, usá el pedido de `docs/plans/2026-12-15-notificaciones-diseno.md` del back y la pareja de la etapa que corresponde.
2. Consultá los ocho tableros Criterio y las trece preguntas de la guía. Buscá en los manifiestos `docs/design/lienzo/canvas*.json` por tarea y acceso. Un archivo fuera de los índices, una nota de propuesta o un tablero por refinar sirve como antecedente, sin autoridad de aprobación.
3. Abrí el Estudio con `node scripts/estudio-diseno/servidor.mjs` si el servidor local aún no está disponible. La [guía del Estudio](../../../../ArquitecturaBaseMutitenantFront/scripts/estudio-diseno/README.md) explica los comandos y qué persiste. Usá `http://127.0.0.1:4179/?tablero=Usuarios` para abrir una fuente por su id sin extensión. Elegí Original para leer las decisiones históricas. Compará la tarea, el comportamiento y el acceso con la pantalla vigente de `src/`, sus componentes de `shared/ui` y el contrato. Diferenciá lo que existe, lo que se pidió y lo que proponés.

## Elegir el patrón de V1E

Usá la [biblioteca de diseño](../../../../ArquitecturaBaseMutitenantFront/docs/design/estudio/V1E-Sistema/guia.md) para encontrar una composición aplicable. Abrí `V1E-Sistema` o `M-V1E-Sistema` en el Estudio. En Estados elegí capítulo. En Probar navegá la muestra. Para ver cada situación concreta seguí Recorridos → V1E en el dispositivo correspondiente. Cada bloque de tres pasos tiene un criterio y dos casos MS. Tomá del ejemplo solo lo que corresponda a la tarea.

| Si la persona necesita | Mirá | Comprobá al adaptar |
| --- | --- | --- |
| Ubicarse y actuar | 01 Marca y marco · 02 Acciones y ayuda | Acceso, organización, jerarquía, foco, ayuda junto al dato y retorno |
| Buscar, comparar o inspeccionar | 03 Listas y filtros · 04 Fichas y valores | Densidad, filtros al volver, vigencia, moneda, tope efectivo y origen |
| Editar o aceptar | 05 Edición y validación · 06 Consentimiento | Error junto al campo, borrador, versión, motivo y consecuencia antes de confirmar |
| Seguir un proceso o conectar un proveedor | 07 Seguimiento · 08 Conexiones | Titular, estado incierto, ambiente y credenciales enmascaradas. Ninguna operación real |
| Recibir un aviso o actuar por delegación | 09 Comunicaciones · 10 Acceso y decisión | Actor, destinatario, finalidad, canal, permiso, enlace y decisión humana según la matriz |
| Resolver un incidente o entregar | 11 Estados y errores · 12 Control de salida | Recuperación sin duplicar efectos, revocación, accesibilidad y casos pendientes |

**Prepará una línea por tarea** con acceso y permiso, objetivo, origen de datos, pareja aprobada y estado, capítulo, pieza real del front, diferencia solicitada y resultado esperado. Si una regla de producto y un ejemplo difieren, aplicá la spec y las decisiones posteriores. Ante una contradicción que cambie el producto, explicá qué decisión hace falta con una comparación. Mantené vigente la pareja aprobada hasta que el usuario elija.

## Diseñar por reutilización

- Elegí una pareja base y anotá qué piezas vienen de cada antecedente en la nota de la página. Para un listado administrativo, partí de V2A-Usuarios y M-V2A-Usuarios. Usá [las ocho parejas aprobadas de V2A](../../../../ArquitecturaBaseMutitenantFront/docs/design/estudio/V2A-Accesos/README.md) para comparar alcance de roles, miembros y permisos. En Plataforma V2A-Operadores es un filtro de Cuentas y V2A-Permisos edita una sola asignación. Para Empresas, miembros y administración de organizaciones tomá [V2B aprobada](../../../../ArquitecturaBaseMutitenantFront/docs/design/estudio/V2B-Empresas/README.md), con sus 16 parejas y dos recorridos de 82 pasos. Distinguí la administración de una empresa de la de otra y las acciones de Plataforma de las de Organización. En configuración de Organización, correo, página pública y auditorías tomá [V2C aprobada](../../../../ArquitecturaBaseMutitenantFront/docs/design/estudio/V2C-Configuracion/README.md), 16 parejas y dos recorridos de 92 pasos. Compará los pasos 12 y 15 para ver la misma aprobación desde dos accesos. No expongas en Organización el operador interno, motivo ni IP de Plataforma. Para Configuración de Plataforma, Recuperaciones y Legales usá [V2D aprobada](../../../../ArquitecturaBaseMutitenantFront/docs/design/estudio/V2D-Plataforma/README.md), 24 parejas y dos recorridos de 128 pasos. Para Inicio, navegación, avisos de interfaz y tareas de Plataforma tomá [V2E aprobada](../../../../ArquitecturaBaseMutitenantFront/docs/design/estudio/V2E-Inicio/README.md), con los pendientes autorizados en el Inicio móvil de Plataforma en 09–11. En WhatsApp de Plataforma usá [V2F aprobada](../../../../ArquitecturaBaseMutitenantFront/docs/design/estudio/V2F-WhatsApp/README.md), 32 parejas y dos recorridos de 178 pasos. Compará 15 para reemplazar el número, 27 para previsualizar Utilidad y 32 para inspeccionar una plantilla de sistema por idioma. Para Asistente y Campana usá [V2G aprobada](../../../../ArquitecturaBaseMutitenantFront/docs/design/estudio/V2G-Asistente/README.md), 40 parejas y dos recorridos de 229 pasos. Compará el consumo de Organización en 17–20 con el de Plataforma en 33–36. Para Avisos usá 37–40 y cotejá Campana-25 y su par móvil. Los originales quedan de referencia histórica. Para campañas buscá Difusiones. Para un editor cotejá Formularios. Copiá estructura, densidad, comportamiento, estados y jerarquía desde la fuente y su generador. Buscá la pieza existente antes de crear una variante.
- Para cambios de rótulos o estados usá Nuevo o Duplicar, comprobá todas las coincidencias de Editar texto y exportá JSON. El JSON del Estudio referencia tableros por id. El HTML exportado es una vista transportable. Para estructura nueva usá el generador de fuentes. Ejemplo desde el front, solo cuando corresponda crear esa propuesta y el id esté libre.

```sh
node scripts/estudio-diseno/crear.mjs Usuarios NT-Bandeja "Bandeja de avisos"
```

- Revisá y adaptá los dos `.dc.html` y `canvas.json` de `docs/design/estudio/<id>/`. El primer resultado es el molde. Cambiá contenido, datos, rutas, comportamiento, accesos, nombres accesibles, textos de error y controles de estado. Conservá `support.js`, `ds/`, `$preview`, el mecanismo de estados y la convención `M-`. Cada tablero lleva página, posición sin solapar, ancho, alto e `is_interactive`. Reutilizá el manifiesto de la propuesta al sumar más pantallas a esa página. No dupliques ids entre carpetas. No edites en paralelo el original de Claude.
- Usá datos ficticios, organización y perfil visibles, voseo, fechas regionales y permisos del caso. Reproducí carga, vacío inicial, búsqueda vacía, falta de permiso, error y reintento, cuota, edición concurrente y datos largos donde correspondan. Declarar un estado exige poder verlo. La fuente del área define qué acciones se ofrecen. Documentá el recorrido con actor, tablero, estado, acción, transición y resultado. No agregues enlaces a funcionalidades futuras.

## Cuatro diseños vigentes

Tomá los nombres de `src/shared/lib/brand.ts`, los textos de `src/locales/es/common.json`, las variables y reglas de `src/index.css`, el marco real de `src/layouts/` y los recursos de `public/brands/`. Genérico es el predeterminado. Revisá también Nexobyte, Tower Travel y Del Sud. Compará cabecera, dos paneles, logo, selección, indicador, contraste de foco, tabla, botones y portada de ingreso. Del Sud tiene cabecera azul y lateral claro. El visor adapta clases históricas mediante `scripts/estudio-diseno/marcas.css`. Si una clase conserva un color fijo, corregí en el adaptador con tokens y revisá su familia. El modo Original tiene que seguir disponible. Nunca lleves los tonos históricos a producción por copiar el molde.

Compará el mismo caso con `marca=generico`, `marca=nexobyte`, `marca=tower-travel` y `marca=del-sud`. Conservá dato, control, permiso y orden entre variantes. Comprobá cada tamaño en el marco correspondiente. Mantené independientes la marca privada, el sitio público, las plantillas de los canales y los PDF.

## Modernizar sin perder la tarea

- Conservá la comparación por columnas cuando aporta información. En celular agrupá por objeto con identidad, estado, dato decisivo y acción alcanzables. Evitá convertir cada dato en una tarjeta o esconder una restricción debajo del pie fijo. El último dato, el error y el foco deben quedar a la vista al desplazarse.
- En MS usá las 13 parejas vigentes de V0 y V1A–D. Para barras de decisión compactas respetá 48 px en escritorio y 38 px visibles en celular con blanco táctil de 44 px. Los demás controles conservan sus medidas de Tema. Evaluá otras familias una por vez con los consumidores de la pieza compartida. Evitá cambios globales de estilos por un ejemplo.
- Para configuración y mensajes revisá MS 36–38 y 39–56. En un ejemplo de pago distinguí salir, volver y tener confirmación. En un aviso separá contenido, canal y destinatario de la ficha técnica. No copies permisos comerciales a otra área. No atribuyas a un asistente o MCP la confirmación que corresponde a una persona.
- Al modernizar, clasificá cada tarea como conservar, ajustar, rediseñar o referencia en el [inventario](../../../../ArquitecturaBaseMutitenantFront/docs/design/estudio/modernizacion.md). Compará el mismo estado antes y después. Conservá los originales y el retorno a una fuente conocida. Cambiar el Estudio no modifica la aplicación.

## Verificación y entrega

- Reiniciá solo el proceso propio si cambió el catálogo. Montá la pareja con `node scripts/estudio-diseno/inventario.mjs NT-Bandeja M-NT-Bandeja` usando los ids reales. Contrastá visualmente cada fuente y propuesta a 1440 × 900 y 390 × 844, y revisá la adaptación a 768 y 320 en una vista que redistribuya contenido. El zoom de un tablero fijo solo cambia su escala. Si aún falta una vista adaptativa, declará esa cobertura pendiente.
- Probá en el navegador la navegación, el par teléfono, los filtros y el retorno, teclas, textos completos, foco y áreas de toque. Revisá las trece preguntas de la guía antes de presentar. Si algo queda fuera de la muestra, señalalo. Nunca presentes el control de montaje como aprobación visual.
- Usá la [matriz V1E](../../../../ArquitecturaBaseMutitenantFront/docs/design/estudio/V1E-Sistema/pruebas.md) para distinguir lo probado en la maqueta de lo que exige aplicación, dispositivo o proveedor. Si cambia V1E o MS, corré en el front `node --test scripts/estudio-diseno/sistema-visual.test.mjs scripts/estudio-diseno/catalogo.test.mjs`. Al cambiar una regla, actualizá su arnés, las referencias y la cobertura manual.
- Resumí cada decisión con pareja, estado, acceso, cuatro marcas, dos tamaños, resultado, diferencia, pendiente y responsable de decidir. Al promover comprobá las referencias de ambos recorridos, los enlaces, la spec, la ficha y el plan. La aprobación de una familia no se extiende a las siguientes.
- Entregá la comparación, enlaces de escritorio y teléfono, estado de aprobación, diferencias deliberadas y pruebas pendientes. Conservá fuentes editables en Git cuando se pida diseño versionado. El estado local del navegador no es prueba de aprobación del producto. Registrá la decisión humana sobre el diseño y la marca exactos antes de promoverlo, con los ids y el recorrido en la spec. La publicación externa, el registro del conductor y la implementación son trabajos independientes.
