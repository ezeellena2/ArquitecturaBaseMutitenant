# Condición de cierre de un desarrollo

Ezequiel lo pidió el 26/12/2026: todo lo que se entrega respeta las reglas del proyecto. Vale para código, especificaciones, diseños y documentos. Las reglas no se repiten acá: cada fila lleva a la suya y dice qué la controla sola y qué tiene que mirar alguien.

Las fichas del front están en `docs/rules/` de [su repositorio](../../../ArquitecturaBaseMutitenantFront/docs/rules/README.md).

| Regla | Dónde está | Lo controla solo | Qué hay que mirar |
|---|---|---|---|
| **Arquitectura limpia y capas** | [backend](../architecture/backend.md), [capas y flujo](../rules/capas-y-flujo.md); front, `estructura-y-features` | `LayerDependencyTests`, `ControllerServiceRepositoryTests`, `ModuleIsolationTests` | Que la regla de negocio viva en Domain o en el servicio, nunca en el controller, la consulta o la pantalla |
| **SOLID, clean code y responsabilidades** | [capas y flujo](../rules/capas-y-flujo.md), [revisar la arquitectura](revisar-arquitectura.md) | `ServiceDependencyCountTests`, `MethodSizeTests`, `InheritanceTests` | Una clase, un motivo para cambiar. Nombres que se entienden. Sin parámetros que nadie usa ni que cambian lo que hace un método |
| **Patrones y helpers** | [capas y flujo](../rules/capas-y-flujo.md), con su lista cerrada de sufijos, y [duplicación](../rules/duplicacion.md) | `ApplicationServicesTests`, `DuplicateCodeTests` | Que use la pieza que ya existe y copie el ejemplo de referencia, Roles y permisos, en vez de inventar otra forma |
| **Guardado, errores y validación** | [guardado](../rules/guardado.md), [errores](../rules/result-y-errores.md), [validación](../rules/validacion.md), [concurrencia](../rules/concurrencia.md), [idempotencia](../rules/idempotencia.md); front, `errores` | `TransactionBoundaryTests`, `BusinessExceptionTests`, `ValidationMessageTests`, `IdempotentActionsTests` | Dos personas a la vez, doble toque y un corte a la mitad |
| **Organizaciones, permisos y datos personales** | [multitenancy](../rules/multitenancy.md), [permisos](../rules/permisos.md), [datos personales](../rules/datos-personales.md), [auditoría](../rules/auditoria.md); front, `accesos-y-permisos` | `AccessDeclarationTests`, `DataClassificationTests`, `QueryFilterBypassTests`, `TenantScopeUsageTests`, `TenantAvailabilityContractTests` | Dos organizaciones, dos empresas y un permiso que se saca con la pantalla abierta. Toda ruta de organización declara qué contesta mientras está en mantenimiento |
| **Paginado y volumen** | [paginado y búsqueda](../rules/paginado-y-busqueda.md), [rendimiento](../rules/rendimiento.md); front, `paginado-y-listados` | `GrowingCollectionContractTests` | Toda lista que crece va por páginas, con orden estable y sin traer todo a memoria |
| **Textos y traducciones** | [textos y traducciones](../rules/textos-y-traducciones.md), en los dos repos | `ResourceParityTests`, `ErrorCodeTests`, `CoreTextsNeutralTests` | Voseo, sin tecnicismos, «Organización» y nunca «tenant», y que el inglés diga lo mismo |
| **Fechas, montos, teléfonos y formatos** | [fechas](../rules/fechas-y-zonas.md), [números y moneda](../rules/numeros-y-moneda.md), [teléfonos](../rules/telefonos.md), [correos](../rules/emails.md); front, `formatos` | `DecimalPrecisionTests`, `NoManualFormattingTests`, `PhonePropertyTests` | La zona y la moneda de quien mira. Una fecha, siempre con su año |
| **Asistente, WhatsApp y MCP** | [matriz por operación](nuevo-desarrollo.md#matriz-por-operación), ADR [0068](../decisions/0068-acciones-del-asistente.md) y [0074](../decisions/0074-ia-integral-reportes-y-mcp.md) | `CapabilityCoverageTests`, `CapabilityArchitectureTests`, `AssistantActionDeclarationTests`, `McpDocumentationTests` | Cada operación dice por qué canales anda, cómo se confirma y quién puede, o por qué queda afuera. Tiene artículo de ayuda |
| **Pantallas y diseño** | front, `pantallas-y-ui`, `formularios`, `responsive` y `accesibilidad`; [skill de Diseño](../../.agents/skills/diseno-multitenant/SKILL.md) | las pruebas de cada pantalla | Igual al tablero aprobado, en la compu y el celular, en las cuatro marcas y con teclado |
| **Módulos que se apagan o se quitan** | [módulos](../rules/modulos.md), [módulos habilitados](../rules/modulos-habilitados.md) | `ModuleIsolationTests`, `ModuleRemovalGuideTests` | Apagado no muestra ni ejecuta nada, y el núcleo no lo nombra |
| **Trabajos de fondo, caché y cuotas** | [trabajos de fondo](../rules/trabajos-de-fondo.md), [caché](../rules/cache.md), [cuotas](../rules/cuotas.md) | `BackgroundExecutionArchitectureTests`, `CacheArchitectureTests` | Varias copias a la vez, dos versiones conviviendo, y RabbitMQ o Redis caídos |
| **Base de datos y migraciones** | [persistencia](../rules/persistencia-ef.md), [migración](migracion.md), [ADR 0060](../decisions/0060-dos-versiones-conviven.md) | `EntityConfigurationTests`, `MigrationSqlTests`, `PersistenceNamingTests`, `StorageLocationTests` | Se agrega antes de borrar, y se puede volver atrás. Cada tabla dice en qué base vive |
| **Registros** | [logs](../rules/logs.md) | `OperationLogTests`, `SensitiveToStringLoggingTests` | Una falla deja rastro, sin datos personales |
| **Carpetas con su `AGENTS.md` y su `CLAUDE.md`** | [arnés](../architecture/arnes.md) | `HarnessTests` y, en el front, `harness.test.ts` | Que digan algo cierto y útil de esa carpeta |
| **Resumen en cada archivo** | [capas y flujo](../rules/capas-y-flujo.md); front, `estructura-y-features` | `FileSummaryTests`; front, `file-summary.test.ts` | Cada clase, y cada archivo del front con lógica, dice arriba en una o dos líneas para qué existe y por qué. No repite el nombre |
| **Documentación** | [documentación](../rules/documentacion.md) | el control de manual de GitHub y los detectores `estado-docs`, `realinear-docs` y `alinear-etapas` | Especificación, ficha, manual con su «Para probar» e índices dicen lo que hace el código |
| **Pruebas** | [pruebas](../rules/tests.md), en los dos repos | GitHub: en cada PR, lo más cercano al cambio; todo entero, de noche y al cerrar un grupo de PR ([qué corre](../architecture/backend-hosting.md#22-qué-corre-el-ci)) | Que fallen si se rompe la regla. Nunca se afloja una prueba ni se sube una línea base para pasar |

## Cómo se cierra

1. **Quien hizo la entrega** recorre la tabla y deja en el PR, por fila: cumple y dónde se ve, o no aplica y por qué. En una especificación, qué tarea del plan la cubre.
2. **Otro, que no la hizo,** la revisa contra la misma tabla sin leer esa conclusión.
3. **Una fila que no cumple no se cierra.** Se arregla, o Ezequiel acepta la excepción y queda escrita en la ficha.

Una opinión de gusto no es un incumplimiento. Un hallazgo dice qué regla no se cumple, dónde y qué problema trae.
