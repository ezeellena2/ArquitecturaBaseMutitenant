# E26 · Carpetas de formularios y catálogos (spec)

**Estado:** pendiente · Diseño aprobado por el usuario el 16/12/2026. Alcance funcional de [KAN-785](https://ezequielellena0003.atlassian.net/browse/KAN-785), decisiones 231 y 265. Completar el contrato técnico y el plan de ejecución durante E10/MS. Implementación y verificación pendientes.

## Qué leer ✓

1. [E26 y decisiones 231 y 265](../../hoja-de-ruta.md#e26--carpetas-de-formularios-y-catálogos-ab-cm1-a-cm6), [orden de entrega](../../../plan-de-desarrollo.md#orden-aprobado-del-traspaso-22) y [Formularios](../../../../features/formularios.md).
2. [Aislamiento](../../../../rules/multitenancy.md), [permisos](../../../../rules/permisos.md), [módulos](../../../../rules/modulos-habilitados.md), [concurrencia](../../../../rules/concurrencia.md), [idempotencia](../../../../rules/idempotencia.md) y [caché](../../../../rules/cache.md).
3. En el back, contrastar los listados de `BusinessFormsController` y `BusinessFormCatalogsController`, los bloqueos de `FormDraftEditor` y la copia de biblioteca en `FormTemplateUseService`. En el front, partir de `FormsPage.tsx`, `CatalogsPage.tsx` y `CatalogEditorPage.tsx`.

## Qué se construye

Las carpetas ordenan elementos de la organización en dos niveles. Un formulario o catálogo puede estar en varias carpetas. Moverlo, quitarlo o borrar su carpeta conserva el contenido, sus permisos y su alcance por empresa. Solo aparecen en el menú formularios activos que la persona puede abrir. La administración de carpetas permite verlas vacías. Un catálogo se asigna desde «Carpetas…» y sigue fuera del menú de formularios.

## Pantallas ✓

**Modernización aprobada el 17/12/2026.** En [V4A](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/da83aa32a50bf22b327a7ab51447b72aa57e960f/docs/design/estudio/V4A-Formularios/README.md) usar A01–A07 para navegación, selección y acceso, A08 para el filtro de catálogos y A19 para el destino de la copia. Elegir las versiones de escritorio y M- con su marca. Para las filas cubiertas por [LC4](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/51d7ce703a64bab86880455b778044476a8bbe7a/docs/design/estudio/Formularios-Compactos/README.md) rige la presentación compacta. V4A conserva navegación y estados. Los CM1–CM6 siguen como antecedentes de comportamiento y referencia para estados alternativos. El contrato y los permisos de E26 se mantienen.

Los [12 tableros del Estudio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/5e36c67a9a4e4e16ad16a3df0e1360add869bc8e/docs/design/estudio/E26-CM1/canvas.json) tienen aprobación visual en Genérico, Nexobyte, Tower Travel y Del Sud. Cada ID incluye su par con prefijo `M-`. Son seis pares y 48 combinaciones de tablero y marca. Las revisiones exactas están en el manifiesto. Recorridos de [escritorio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/5e36c67a9a4e4e16ad16a3df0e1360add869bc8e/docs/design/recorridos/e26-carpetas-escritorio.json) y [teléfono](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/5e36c67a9a4e4e16ad16a3df0e1360add869bc8e/docs/design/recorridos/e26-carpetas-telefono.json), 12 pasos por tamaño.

| Par aprobado | Recorrido y resultado esperado |
| --- | --- |
| `E26-CM1` | Abrir una carpeta entre los módulos y Administración. Mantener orden alfabético, panel, grupo plegable por subcarpeta, selección y migas. En teléfono usar el cajón. |
| `E26-CM2` | Crear por nombre e ícono, ofrecer el primero libre, agregar formularios con búsqueda y selección múltiple. Distinguir borradores. Ante conflicto conservar marcas y ofrecer volver a leer. |
| `E26-CM3` | Filtrar Formularios y Catálogos por carpeta o sin carpeta, sin panel adicional. Asignar varias desde fila o editor. Solo quien administra formularios puede crear al asignar. |
| `E26-CM4` | Editar, crear subcarpeta, mover al primer nivel o a otra carpeta y confirmar borrado con recuento. Explicar por qué una carpeta con hijos no puede anidarse. |
| `E26-CM5` | Abrir planilla si puede ver o aprobar respuestas, carga si solo carga y diseño si solo administra. Si además carga, ofrecer agregar respuesta en la planilla. Ocultar acciones sin permiso. |
| `E26-CM6` | Probar carga, vacío, solo catálogos, subcarpeta vacía, nombre repetido, error, reintento, cuota, conflicto, texto largo, revocación y apagado. |

## Contrato ✓

Acceso empresarial autenticado, módulo Formularios disponible y organización del contexto. Revalidar el permiso efectivo, la empresa y las referencias al leer, guardar y entregar. El contrato técnico fijará rutas nuevas, DTO, revisiones, errores y OpenAPI antes de dividir el trabajo. Los siguientes son criterios de aceptación.

| Operación | Regla y control |
| --- | --- |
| Consultar menú | En E26-K1 separar la proyección del menú de los listados administrativos. Probar por separado `formrecords.create`, `formrecords.read`, `formapprovals.decide` y `forms.manage` según CM5. Filtrar por acceso efectivo antes de contar. Quien solo carga debe poder entrar sin requerir `forms.read` ni obtener el diseño. |
| Filtrar listados | Conservar los permisos de `GET /api/organization/forms` y `GET /api/organization/forms/catalogs`. Paginar y buscar en servidor. Probar más de 20 formularios, selección entre páginas, dos niveles y el máximo de carpetas, sin revelar nombres o cantidades ajenas. |
| Crear, editar, mover, borrar o asignar formularios | Exigir `forms.manage`. Creación idempotente y cambios con revisión. Releer bajo bloqueo para impedir ciclos, tercer nivel, edición perdida o referencias cruzadas. |
| Asignar catálogos | Exigir `formcatalogs.manage` sobre catálogos y validar destinos permitidos. Asignar no otorga gestión de carpetas. En K1 precisar los destinos visibles para quien solo administra catálogos antes de exponer nombres. Conservar la eliminación de catálogo de la [decisión 320](../../../traspasos/22/spec.md#diseño-aprobado-del-traspaso-22) como acción independiente. |
| Usar plantilla de biblioteca | Elegir carpeta. La copia de un estándar va a la carpeta del sistema correspondiente. Doble toque devuelve el mismo borrador. La misma clave con otro destino da conflicto. |

Recurso ajeno o inaccesible por organización, 404. Permiso insuficiente en el ámbito propio, 403. Frente a revisión obsoleta, 409 con recuperación sin sobrescribir cambios. Validar también navegación directa, cambio a Personal y retiro de acceso durante la operación.

## Datos ✓

Carpetas y vínculos privados de la organización con `ITenantOwned`, RLS, índices por organización y referencias del mismo ámbito. Dos niveles desde el inicio, hasta 500 carpetas por organización, doce íconos y carpetas del sistema por clave. Clasificar ubicación y recuperación en [H01](../../../almacenamiento/10-almacenamiento-hibrido/plan.md). Concretar esquema y migración aditiva para dos versiones en el contrato.

Guardar en una transacción con bloqueos ordenados y revisión de la selección leída. Para coordinar con 320, distinguir pertenencia organizativa de evidencia histórica de uso. Fijar en K1 el tratamiento de los vínculos al borrar. Bloquear catálogo antes de carpetas y resolver los vínculos en la misma transacción. Probar en `FormCatalogDeletionTests` asignación y borrado concurrentes en ambos órdenes, sin huérfanos y sin eludir la protección de historial. El menú se actualiza al publicar, dar de baja, reactivar o eliminar y al cambiar asignaciones. Si se cachea, separar organización, acceso efectivo y versión, usar generaciones y probar pérdida parcial de Redis. Sin sondeo periódico ni efectos externos nuevos.

## Pasos ✓

1. **Contrato.** Cotejar los dos listados, la biblioteca, navegación y permisos con el código vigente. Completar la matriz por operación y los casos de error antes de iniciar back y front.
2. **Back.** Cubrir árbol, pertenencia, aislamiento y modificaciones concurrentes con PostgreSQL. Probar alta simultánea, movimiento y baja entre réplicas, asignación revocada y reintento de copia.
3. **Front.** Integrar panel y cajón, filtros, acciones y estados de recuperación en las páginas existentes. Probar con los tests de los listados y el editor, foco, teclado, lector y cambios de organización sin datos anteriores.

## Acciones del asistente ✓

Conservar la visibilidad y las autorizaciones de los recursos originales en Asistente, reportes y MCP. Esta aprobación de interfaz no agrega herramientas ni habilita operaciones nuevas en esos canales. Contrastar la matriz al cerrar el contrato.

## Qué verificar al arrancar ✓

Revisar enlaces, permisos vigentes, biblioteca, carpetas del sistema, límites y contrato de navegación. Verificar los IDs exactos en el Estudio además del detector de etapas. Si cambia la interfaz, presentar solo las diferencias.

## Decisiones tomadas

Rigen 231 y 265. Los seis pares son parte de la única E26. No requieren otro ticket ni una segunda aprobación del mismo diseño.

## Fuera de esta etapa

La selección por inicial de la decisión 191 y los procesos de ARCA conservan sus propias entregas. Soporte es independiente de Carpetas.

## Cómo se cierra ✓

Aplicar los dos hitos vigentes. Probar contrato, aislamiento entre dos organizaciones y empresas, versiones simultáneas, apagado y retiro del módulo. Verificar en la galería los seis pares en cuatro marcas, 1440 y 390, con controles a 768 y 320, ambos idiomas y recorrido real. Actualizar ficha funcional y manual con la implementación.

## Requisitos previos

Preparar E26-K1 tras INTEGRAL, durante E10 y MS. Clasificar la ubicación en H01 antes de cerrar la persistencia. La programación requiere E26-K1 con contrato y plan ejecutable listos, E10 y MS. Puede avanzar en paralelo con Centro o Soporte. Debe estar disponible antes de las integraciones de la decisión 76 y de la etapa 2 de ARCA.
