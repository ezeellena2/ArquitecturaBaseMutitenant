---
title: "Condición de cierre de un desarrollo"
sidebarTitle: "Cuándo se cierra"
icon: "list-checks"
description: "Qué regla se mira en cada entrega y qué la controla sola."
---

Ezequiel lo pidió el 26/12/2026: todo lo que se entrega respeta las reglas del proyecto. Vale para código, especificaciones, diseños y documentos. Las reglas no se repiten acá: cada fila lleva a la suya y dice qué la controla sola y qué tiene que mirar alguien.

Las fichas del front están en `docs/rules/` de [su repositorio](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/../ArquitecturaBaseMutitenantFront/docs/rules/README.md).

| Regla | Dónde está | Lo controla solo | Qué hay que mirar |
|---|---|---|---|
| **Arquitectura limpia y capas** | [Resumen](/architecture/backend), [capas y flujo](/rules/capas-y-flujo); front, `estructura-y-features` | `LayerDependencyTests`, `ControllerServiceRepositoryTests`, `ModuleIsolationTests` | Que la regla de negocio viva en Domain o en el servicio, nunca en el controller, la consulta o la pantalla |
| **SOLID, clean code y responsabilidades** | [capas y flujo](/rules/capas-y-flujo), [revisar la arquitectura](/guides/revisar-arquitectura) | `ServiceDependencyCountTests`, `MethodSizeTests`, `InheritanceTests` | Una clase, un motivo para cambiar. Nombres que se entienden. Sin parámetros que nadie usa ni que cambian lo que hace un método |
| **Patrones y helpers** | [capas y flujo](/rules/capas-y-flujo), con su lista cerrada de sufijos, y [duplicación](/rules/duplicacion) | `ApplicationServicesTests`, `DuplicateCodeTests` | Que use la pieza que ya existe y copie el ejemplo de referencia, Roles y permisos, en vez de inventar otra forma |
| **Guardado, errores y validación** | [Guardar](/rules/guardado), [errores](/rules/result-y-errores), [validación](/rules/validacion), [Dos personas a la vez](/rules/concurrencia), [No duplicar](/rules/idempotencia); front, `errores` | `TransactionBoundaryTests`, `BusinessExceptionTests`, `ValidationMessageTests`, `IdempotentActionsTests` | Dos personas a la vez, doble toque y un corte a la mitad |
| **Organizaciones, permisos y datos personales** | [Aislar organizaciones](/rules/multitenancy), [Permisos](/rules/permisos), [datos personales](/rules/datos-personales), [auditoría](/rules/auditoria); front, `accesos-y-permisos` | `AccessDeclarationTests`, `DataClassificationTests`, `QueryFilterBypassTests`, `TenantScopeUsageTests`, `TenantAvailabilityContractTests` | Dos organizaciones, dos empresas y un permiso que se saca con la pantalla abierta. Toda ruta de organización declara qué contesta mientras está en mantenimiento |
| **Paginado y volumen** | [paginado y búsqueda](/rules/paginado-y-busqueda), [Rendimiento](/rules/rendimiento); front, `paginado-y-listados` | `GrowingCollectionContractTests` | Contrastar el [ciclo de vida](/rules/ciclo-de-vida) del paso 3 con índices y pruebas a diez años o revalidar su exclusión. Toda lista creciente tiene límite y orden estable |
| **Textos y traducciones** | [textos y traducciones](/rules/textos-y-traducciones), en los dos repos | `ResourceParityTests`, `ErrorCodeTests`, `CoreTextsNeutralTests` | Voseo, sin tecnicismos, «Organización» y nunca «tenant», y que el inglés diga lo mismo |
| **Fechas, montos, teléfonos y formatos** | [fechas](/rules/fechas-y-zonas), [números y moneda](/rules/numeros-y-moneda), [teléfonos](/rules/telefonos), [correos](/rules/emails); front, `formatos` | `DecimalPrecisionTests`, `NoManualFormattingTests`, `PhonePropertyTests` | La zona y la moneda de quien mira. Una fecha, siempre con su año |
| **Asistente, WhatsApp y MCP** | [matriz por operación](/guides/nuevo-desarrollo#matriz-por-operación), ADR [0068](/decisions/0068-acciones-del-asistente) y [0074](/decisions/0074-ia-integral-reportes-y-mcp) | `CapabilityCoverageTests`, `CapabilityArchitectureTests`, `AssistantActionDeclarationTests`, `McpDocumentationTests` | Cada operación dice por qué canales anda, cómo se confirma y quién puede, o por qué queda afuera. Tiene artículo de ayuda |
| **Pantallas y diseño** | front, `pantallas-y-ui`, `formularios`, `responsive` y `accesibilidad`; [skill de Diseño](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/.agents/skills/diseno-multitenant/SKILL.md) | las pruebas de cada pantalla | Igual al tablero aprobado, en la compu y el celular, en las cuatro marcas y con teclado |
| **Módulos que se apagan o se quitan** | [módulos](/rules/modulos), [módulos habilitados](/rules/modulos-habilitados) | `ModuleIsolationTests`, `ModuleRemovalGuideTests` | Apagado no muestra ni ejecuta nada, y el núcleo no lo nombra |
| **Integrarse con lo común** | [integrarse con lo común](/rules/integrarse-con-lo-comun) | `CommonPieceIntegrationTests` | Que cada «no» tenga un motivo cierto y cada pendiente, su tarea. Si se entregó una pieza que otros pueden usar, que hayan contestado todas las áreas |
| **Trabajos de fondo, caché y cuotas** | [trabajos de fondo](/rules/trabajos-de-fondo), [caché](/rules/cache), [Límites de uso](/rules/cuotas) | `BackgroundExecutionArchitectureTests`, `CacheArchitectureTests` | Varias copias a la vez, dos versiones conviviendo, y RabbitMQ o Redis caídos |
| **Base de datos y migraciones** | [persistencia](/rules/persistencia-ef), [migración](/guides/migracion), [ADR 0060](/decisions/0060-dos-versiones-conviven) | `EntityConfigurationTests`, `MigrationSqlTests`, `PersistenceNamingTests`, `StorageLocationTests` | Se agrega antes de borrar, y se puede volver atrás. Cada tabla dice en qué base vive |
| **Registros** | [Registros](/rules/logs) | `OperationLogTests`, `SensitiveToStringLoggingTests` | Una falla deja rastro, sin datos personales |
| **Carpetas con su `AGENTS.md` y su `CLAUDE.md`** | [arnés](/architecture/arnes) | `HarnessTests` y, en el front, `harness.test.ts` | Que digan algo cierto y útil de esa carpeta |
| **Resumen en cada archivo** | [capas y flujo](/rules/capas-y-flujo); front, `estructura-y-features` | `FileSummaryTests`; front, `file-summary.test.ts` | Cada clase, y cada archivo del front con lógica, dice arriba en una o dos líneas para qué existe y por qué. No repite el nombre |
| **Documentación** | [documentación](/rules/documentacion) | el control de manual de GitHub y los detectores `estado-docs`, `realinear-docs` y `alinear-etapas` | Especificación, ficha, manual con su «Para probar» e índices dicen lo que hace el código |
| **Pruebas** | [pruebas](/rules/tests), en los dos repos | GitHub: en cada PR, lo más cercano al cambio; todo entero, de noche y al cerrar un grupo de PR ([qué corre](/architecture/backend-hosting#22-qué-corre-el-ci)) | Que fallen si se rompe la regla. Nunca se afloja una prueba ni se sube una línea base para pasar |

## Cómo se cierra

Si hay un plan con [Premisas](/guides/nuevo-desarrollo#premisas-del-plan), ejecutá `node scripts/arneses/alinear-etapas/premisas.mjs <ruta-del-plan> --cierre`. Autor y revisor recorren las mismas filas del plan, verifican las pruebas del cambio, revalidan las exclusiones y distinguen las tareas derivadas de las cumplidas. En el PR enlazá el plan y señalá qué quedó para después. No des por cumplida una fila solo porque el control encontró un archivo.

1. **Quien hizo la entrega** recorre la tabla y deja en el PR, por fila: cumple y dónde se ve, o no aplica y por qué. En una especificación, qué tarea del plan la cubre.
2. **Otro, que no la hizo,** la revisa contra la misma tabla sin leer esa conclusión.
3. **Una fila que no cumple no se cierra.** Se arregla, o Ezequiel acepta la excepción y queda escrita en la ficha.

Una opinión de gusto no es un incumplimiento. Un hallazgo dice qué regla no se cumple, dónde y qué problema trae.
