# V7C · Accesos, empresas y organizaciones

_Fecha de origen · 2026-12-20_

**Estado:** cerrado · Código listo e integrado. El hito Verificada sigue pendiente del control físico de accesibilidad.

**Spec:** [Accesos, empresas y organizaciones](spec.md)

## Forma de trabajo

Contrato y pruebas primero. Programación en copias aisladas, revisión independiente, ajustes dirigidos, control de la diferencia completa y cierre. Verificar sobre el mismo corte, sin proveedores reales. La aprobación de las 25 parejas de la decisión 330 se refiere al diseño en Genérico. El 20/12/2026 Ezequiel habilitó V7C sin dar por realizada la comprobación física de V7B. La dependencia técnica es el código integrado de Usuarios.

| Trabajo | Estado |
|---|---|
| K0, K1, B1 | Hechos. Matriz de pantallas, consumidores, permisos y documentación. Contrato vigente sin cambios |
| F1–F5 | Integradas en [Accesos #49](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/pull/49) y [manual #140](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/pull/140). CI aprobado en ambos repositorios |
| Revisión | Corregidos el retorno del foco, la revocación de permisos, la confirmación de reenvío, los homónimos y el regreso desde la creación de roles. Contrato, compilación y pruebas aprobados |
| Verificación | Servidor local 8/8 en escritorio y 8/8 en celular emulado. Con datos de prueba, 400 combinaciones por idioma para cuatro marcas y cuatro anchos. Pendiente el teléfono físico con lector de pantalla |

## Contrato

### K0 · Referencias y registro

Registrar V7C en scripts/arneses/coordinador/etapas.mjs y comprobar el enlace propio de plan y spec en programa.test.mjs y alinear-etapas. Relevar la matriz V7A, sus 25 parejas y 188 situaciones, H01 a H04, los GET y los consumidores de enlaces en recorridos, galerías y manuales. No modificar los originales. El código de Usuarios aporta identidad compacta, diálogo, acciones y grilla de resumen.

### K1 · Facultades y lectura (R)

Aplicar la matriz por operación de la spec. Reutilizar DataTable, FilterBar, RowActions, CompactIdentity, Dialog, DetailGrid y consultas cancelables. Variantes explícitas en cada anfitrión permiten conservar los selectores y tablas de comparación del resto de la aplicación. Duplicar una ficha por área o marca haría divergir el cierre, las lecturas y la cancelación. La consulta sobre una lista sin GET individual relee solo la página autorizada y exige la misma identidad. No hay lecturas anticipadas por fila, tareas en segundo plano ni ampliación de permisos. Descartar el resultado si se pierde acceso. Controlar rechazo de identidad incorrecta y fallo de red.

## Back

### B1 · Contraste del servidor y manuales (R)

Comparar las rutas de las fichas de Roles, Organizaciones, Cuentas y Operadores con los controladores y lectores. Mantener 403, 404, 409, idempotencia, protección del último gestor y límites de consulta. Sin migraciones ni cambios en la API. Actualizar al cierre las fichas de las áreas afectadas y el flujo del manual. No mezclar las ediciones de otros trabajos.

## Front

### F1 · Consulta compartida y regreso (R)

Partir de UsersPage, ListRow y useRestoreFocusOnClose. En shared/ui/QuickDetail, shared/hooks/useListReturn y la fila de ListRow, comprobar apertura y origen por sesión, empresa, ruta y pestaña, sin aceptar destinos arbitrarios. Pruebas de relectura, revocación, respuesta tardía, cancelación y foco. Mantener la lógica de negocio en cada área. Cubrir el ingreso a UserDetailPage desde una empresa.

### F2 · Organización y empresa (R)

En business/roles y business/companies adaptar las columnas, páginas, pestañas, editores, confirmaciones y recursos es/en de C01, C02, C07 a C14, C22 y C23. Probar roles con el mismo nombre, solo lectura, permisos incluidos, invitaciones y quita local sin afectar otra empresa. Conservar estado de las listas al volver. Reutilizar las consultas y comandos de cada área.

### F3 · Administración de organizaciones (R)

En platform/tenants, C15 a C21, separar apertura y gestión, conservar el alta y las decisiones de dominio, módulos y página pública. Probar Historial por cursor y Dueños sin menú de fila, retorno de ficha y pérdida de lectura. Revisar que la persona mantenga su identidad de Plataforma.

### F4 · Cuentas y operadores (R)

En platform/accounts, C03 a C06, C24 y C25, compartir listado y filtro de operadores. Probar homónimos, teléfono enmascarado, permisos y acciones por estado, cuenta propia y protección del último operador. Distinguir entrega de invitación de habilitación efectiva. Conservar motivos e idempotencia.

### F5 · Recorridos y comparación (R)

Buscar selectores de enlaces en scripts del front. Abrir desde la persona o menú correcto y comprobar diálogo, ruta, identidad y regreso, sin saltar el paso con navegación directa. Incorporar el recorrido v7c-accesos en recorrido-usuario.mjs con los pasos de Organización y Plataforma. Contrastar los mismos escenarios con las cuatro marcas. No confundir la muestra del Estudio con un resultado de servidor.

## IA, reportes y MCP de la etapa

No se agregan operaciones ni datos consultables. Conservar las propuestas, herramientas y exclusiones existentes, permisos efectivos y contexto del acceso al abrir un editor. No inferir autoridad desde una selección previa.

## Revisión y cierre

Revisar en conjunto la densidad, textos largos, foco, teclado, traducciones, control de permisos por empresa y conservación del comportamiento. Suite, lint, compilación y contrato de front una vez en el corte de revisión. Para correcciones, prueba dirigida y compilación. Reversión por consumidor sin migraciones ni efectos en otras listas.

## Verificación de la etapa v7c-accesos

En copia del corte, usar recorrido-usuario.mjs con --etapa=v7c-accesos en 1440 y 390. Revisar entradas afectadas de Base12, Base12B, gestión de Plataforma y WhatsApp sin servicios reales. Contrastar galería, clic, menú, cierre y regreso con Genérico, Nexobyte, Tower Travel y Del Sud a 320, 390, 768 y 1440. Registrar por separado datos simulados, servidor, límites físicos y controles pendientes. No acreditar el teléfono por emulación.

## Relación con otras etapas

Usa la base y las decisiones 325 a 330 y 335. Deja consulta y retorno reutilizables. La gestión de integraciones pertenece a V7F. No se inicia V7D.

## Cambios al contrato

Ninguno.

## Para decidir

Sin decisiones de producto abiertas.
