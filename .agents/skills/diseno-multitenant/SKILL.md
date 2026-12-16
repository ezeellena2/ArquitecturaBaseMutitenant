---
name: diseno-multitenant
description: Diseñar, reutilizar, adaptar y revisar lienzos de ArquitecturaBaseMultitenant. Usar al pedir pantallas, tableros de Claude, prototipos, variantes de marca, recorridos o fidelidad visual en el Estudio de diseño. Para una pantalla ya aprobada que solo se va a programar, seguir la guía de implementación del front.
---

# Diseño de Multitenant

Trabajá en el rol de Diseño. La propuesta vive separada de los tableros publicados. No programes la aplicación por un pedido de prototipo. No asignés aprobación sin una decisión explícita del usuario sobre la vista mostrada.

## Antes de dibujar

1. Desde el back, ubicá el front en `../ArquitecturaBaseMutitenantFront`. Los comandos siguientes se ejecutan en ese front. Leé ambos `AGENTS.md`, la spec del área, sus decisiones posteriores y, en el front, `docs/design/lienzo/README.md`, `docs/rules/pantallas-y-ui.md`, `docs/rules/responsive.md` y `docs/architecture/tema.md`. Para Avisos, usá el pedido de `docs/plans/2026-12-15-notificaciones-diseno.md` del back y la pareja de la etapa que corresponde.
2. Consultá los ocho tableros Criterio y las trece preguntas de la guía. Buscá en los manifiestos `docs/design/lienzo/canvas*.json` por tarea y acceso. Un archivo fuera de los índices, una nota de propuesta o un tablero por refinar sirve como antecedente, sin autoridad de aprobación.
3. Abrí el Estudio con `node scripts/estudio-diseno/servidor.mjs` si el servidor local aún no está disponible. La [guía del Estudio](../../../../ArquitecturaBaseMutitenantFront/scripts/estudio-diseno/README.md) explica los comandos y qué persiste. Usá `http://127.0.0.1:4179/?tablero=Usuarios` para abrir una fuente por su id sin extensión. Elegí Original para leer las decisiones históricas. Compará la tarea, el comportamiento y el acceso con la pantalla vigente de `src/`, sus componentes de `shared/ui` y el contrato. Diferenciá lo que existe, lo que se pidió y lo que proponés.

## Diseñar por reutilización

- Elegí una pareja base y anotá qué piezas vienen de cada antecedente en la nota de la página. Para un listado, partí de Usuarios y M-Usuarios. Para Avisos cotejá Campana-25 y su par móvil. Para campañas buscá Difusiones. Para un editor cotejá Formularios. Copiá estructura, densidad, comportamiento, estados y jerarquía desde la fuente y su generador. Buscá la pieza existente antes de crear una variante.
- Para cambios de rótulos o estados usá Nuevo o Duplicar, comprobá todas las coincidencias de Editar texto y exportá JSON. El JSON del Estudio referencia tableros por id. El HTML exportado es una vista transportable. Para estructura nueva usá el generador de fuentes. Ejemplo desde el front, solo cuando corresponda crear esa propuesta y el id esté libre.

```sh
node scripts/estudio-diseno/crear.mjs Usuarios NT-Bandeja "Bandeja de avisos"
```

- Revisá y adaptá los dos `.dc.html` y `canvas.json` de `docs/design/estudio/<id>/`. El primer resultado es el molde. Cambiá contenido, datos, rutas, comportamiento, accesos, nombres accesibles, textos de error y controles de estado. Conservá `support.js`, `ds/`, `$preview`, el mecanismo de estados y la convención `M-`. Cada tablero lleva página, posición sin solapar, ancho, alto e `is_interactive`. Reutilizá el manifiesto de la propuesta al sumar más pantallas a esa página. No dupliques ids entre carpetas. No edites en paralelo el original de Claude.
- Usá datos ficticios, organización y perfil visibles, voseo, fechas regionales y permisos del caso. Reproducí carga, vacío inicial, búsqueda vacía, falta de permiso, error y reintento, cuota, edición concurrente y datos largos donde correspondan. Declarar un estado exige poder verlo. La fuente del área define qué acciones se ofrecen. Documentá el recorrido con actor, tablero, estado, acción, transición y resultado. No agregues enlaces a funcionalidades futuras.

## Cuatro diseños vigentes

Tomá los nombres de `src/shared/lib/brand.ts`, los textos de `src/locales/es/common.json`, las variables y reglas de `src/index.css`, el marco real de `src/layouts/` y los recursos de `public/brands/`. Genérico es el predeterminado. Revisá también Nexobyte, Tower Travel y Del Sud. Compará cabecera, dos paneles, logo, selección, indicador, contraste de foco, tabla, botones y portada de ingreso. Del Sud tiene cabecera azul y lateral claro. El visor adapta clases históricas mediante `scripts/estudio-diseno/marcas.css`. Si una clase conserva un color fijo, corregí en el adaptador con tokens y revisá su familia. El modo Original tiene que seguir disponible. Nunca lleves los tonos históricos a producción por copiar el molde.

## Verificación y entrega

- Reiniciá solo el proceso propio si cambió el catálogo. Montá la pareja con `node scripts/estudio-diseno/inventario.mjs NT-Bandeja M-NT-Bandeja` usando los ids reales. Contrastá visualmente cada fuente y propuesta a 1440 × 900 y 390 × 844, y revisá la adaptación a 768 y 320 en una vista que redistribuya contenido. El zoom de un tablero fijo solo cambia su escala. Si aún falta una vista adaptativa, declará esa cobertura pendiente.
- Probá en el navegador la navegación, el par teléfono, los filtros y el retorno, teclas, textos completos, foco y áreas de toque. Revisá las trece preguntas de la guía antes de presentar. Si algo queda fuera de la muestra, señalalo. Nunca presentes el control de montaje como aprobación visual.
- Entregá la comparación, enlaces de escritorio y teléfono, estado de aprobación, diferencias deliberadas y pruebas pendientes. Conservá fuentes editables en Git cuando se pida diseño versionado. El estado local del navegador no es prueba de aprobación del producto. Registrá la decisión humana sobre el diseño y la marca exactos antes de promoverlo, con los ids y el recorrido en la spec. La publicación externa, el registro del conductor y la implementación son trabajos independientes.
