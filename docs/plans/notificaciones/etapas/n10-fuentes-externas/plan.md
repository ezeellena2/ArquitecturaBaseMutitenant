# N10 · MCP saliente y bases externas

**Estado:** pendiente · escrito el 16/12/2026. Se rehace contra el código cuando le toque · [spec](spec.md) · [plan del área](../../plan.md)

**Spec:** [N10 · MCP saliente y bases externas](spec.md)

**Resultado exigido.** Lectura externa declarada, entrada de hechos registrada y reanudación segura por posición y versión.

## Contrato

### K0 · Lo que dejaron las etapas anteriores

Contrastar la spec con `main` y con lo que espera de verdad. Lo que cambió va a «Cambios al contrato».

### K1 · Espera K0

| Familia y archivo propuesto | Operaciones y permisos | Prueba obligatoria |
|---|---|---|
| `Api/Modules/Automations/Controllers/BusinessObservationController.cs` | 18 · `automations.sources.manage` | 404 con módulo apagado antes de comprobar el permiso. Validar un recurso ajeno. |
| `Api/Modules/Automations/Controllers/InboundObservationController.cs` | 1 · `proveedor` | Validar emisor y duplicación antes de crear efectos. Dar acuse sin revelar información interna. |

Formar `ObservationContractTests.cs` con éxito, entrada inválida, ámbito ajeno y conflicto. **Se mantiene la primera posición, se deduplica al volver y no se infiere baja por vacío.**

#### Contrato y casos dirigidos

B3 expone la evaluación pura de la muestra registrada a B7 sin invocar el receptor real. B8 prueba reanudación por generación. F4 muestra motivos seguros. F3 contrasta falta de página con final vacío confirmado.

| Caso y resultado en la spec | Tareas responsables |
|---|---|
| [AV-10A · Recepción ficticia](spec.md#aceptación-de-contrato) | B3, B7, B9–B10, F4 |
| [AV-10B · Posición y cobertura externa](spec.md#aceptación-de-contrato) | B1–B6, B8, F1–F3 |
| [AV-10C · Cobertura de la observación](spec.md#aceptación-de-contrato) | B3–B8, F2–F4 |

### Límites físicos de esta entrega

La observación, regla y mapeo comercial viven en Automations. Los adaptadores de MCP saliente y de datos externos viven en el dueño de cada conexión, con referencia protegida. Respetar los nombres reales que establezcan KAN-476 y KAN-477 antes de crear carpetas.

## Back

| Estado y tarea | Espera | Destino y cambio | Referencia y prueba dirigida |
|---|---|---|---|
| B1 | K1 | `Domain/Automations/ObservationCheckpoint.cs` · Formalizar orden estable, solapamiento, vigencia, línea base y generación. Distinguir fotografía completa de parcial | `Domain/Authorization/Role.cs` · `ObservationCheckpointTests.cs` → Vacío parcial nunca equivale a eliminación |
| B2 | B1 | `Application/Interfaces/Integrations/Notifications/IApprovedObservationReader.cs` · Definir referencias de lectura, esquema, página y motivo acotado. Sin API de SQL libre ni credenciales en Application | `Application/Modules/Integrations/Services/IntegrationCredentialService.cs` · `ObservationIApprovedObservationReaderTests.cs` → Implementación intercambiable entre dobles, MCP y túnel |
| B3 | B2 | `Application/Modules/Automations/Services/ObservationMappingService.cs` · Validar proyección por tipos y autoridad local. Separar datos del modelo y parámetros del mandato | `Application/Modules/Integrations/Services/IntegrationCredentialService.cs` · `ObservationMappingServiceTests.cs` → Ambigüedad se excluye sin búsqueda de cuentas ni aumento de audiencia |
| B4 | B3 | `Application/Modules/Automations/Services/ObservationRunService.cs` · Separar reclamo y confirmación en dos operaciones públicas con una UoW cada una. Leer entre ambas sin transacción ni contexto de IA. Confirmar posición y hechos juntos tras revalidar la concesión | `Application/Modules/Integrations/Services/IntegrationCredentialService.cs` · `ObservationRunServiceTests.cs` → Cancelación y revocación durante espera no adelantan posición |
| B5 | B4 | `Infrastructure/Modules/McpClient/ApprovedObservationReader.cs` · Para B5 y B6 dejar pendiente cada ensayo real con KAN-476 y 322 respectivamente. Los dobles solo acreditan el contrato. Después de KAN-476 verificar herramienta aprobada, esquema y ámbito al observar. Mantener la política de transporte del conector | `Application/Services/Capabilities/CapabilityInvoker.cs` · `ObservationApprovedObservationReaderTests.cs` → Cambio de esquema y contenido no esperado cierran solo esa fuente |
| B6 | B5 | `Infrastructure/Modules/ExternalDatabases/ApprovedObservationReader.cs` · Después de KAN-477 vincular consultas selladas con parámetros tipados y túnel configurado. Presupuestar espera y concurrencia | `Application/Services/Capabilities/CapabilityInvoker.cs` · `ObservationApprovedObservationReaderTests.cs` → Cortar cada túnel al paginar y medir conexiones liberadas |
| B7 | B6 | `Application/Modules/Automations/Services/InboundFactService.cs` · En K1 resolver la referencia pública mediante un índice global de enrutamiento de H01 antes de leer tablas por organización. Verificar firma, destino, generación y pertenencia antes de procesar. Ignorar el ámbito declarado por el cuerpo. Probar dos organizaciones, referencia revocada y traslado sin procesar en el destino anterior.  Validar autorización del emisor y esquema antes de admitir. Registrar identidad externa sin aceptar destinatarios de la petición | `Application/Modules/Integrations/Services/IntegrationCredentialService.cs` · `ObservationInboundFactServiceTests.cs` → Duplicado, desorden, referencia vencida y conexión revocada |
| B8 | B7 | `Infrastructure/Modules/Automations/ObservationRecoveryJob.cs` · Descubrir ventanas de negocio vencidas por índice, aplicar dispersión permitida y detener fuentes sin frescura | `Application/Services/Capabilities/CapabilityInvoker.cs` · `ObservationRecoveryJobTests.cs` → Una fuente lenta no consume las plazas de las otras |
| B9 | B8 | `Infrastructure/Modules/Automations/Persistence/Configurations/ObservationConfiguration.cs` · Distribuir por dueño los mapeos de la spec, índices, protecciones y filtros por destino. Separar la configuración del núcleo y la del módulo. Una migración por destino bajo un único responsable, con snapshot y datos de versión anterior | `RoleConfiguration.cs` · `ObservationMigrationTests.cs` → Se mantiene la primera posición, se deduplica al volver y no se infiere baja por vacío |
| B10 | B9 | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Tenancy/ObservationIsolationTests.cs` · Ejecutar la misma operación visible, ajena y revocada en dos copias. Cubrir cierre, purga y exclusión de datos del perfil anterior | `LiveNoticesMultiCopyTests.cs` · `ObservationIsolationTests.cs` → Conflicto aislado y sin segundo efecto |
| B11 | B10 | `Application/Modules/Automations/Services/ObservationReadSource.cs` · Aplicar la matriz de acciones de esta etapa. Separar fuentes, adaptadores y pruebas de exclusión humana. Actualizar el inventario MCP solo para capacidades efectivamente registradas | `RoleActionSource.cs` · `ObservationCapabilityTests.cs` → La ruta y el permiso coinciden con la operación y se rechaza el acceso revocado |

## Front

Referencia real para estructura y estados en `src/modules/integrations/components/IntegrationCredentialEditor.tsx`.

| Tarea | Espera | Tablero y destino | Prueba de interacción |
|---|---|---|---|
| F1 | K1 | `NT-Fuente-Externa` · `V3E-Conexion` → `src/modules/automations/pages/ObservationSourcePage.tsx` | `ObservationSourcePage.test.tsx` · En teléfono configuración resumida. Sin conector certificado explicar qué falta. No mostrar secretos, SQL ni herramientas no aprobadas. |
| F2 | F1 | `NT-Mapeo` · `V3E-Mapeo` → `src/modules/automations/pages/ObservationMappingPage.tsx` | `ObservationMappingPage.test.tsx` · En móvil asignar un campo por vez. Instrucciones devueltas por el origen son datos inertes. Una referencia ambigua va a revisión, sin asociar por correo. |
| F3 | F2 | `NT-Sincronizacion` · `V3E-Sincronizacion` → `src/modules/automations/pages/ObservationRunsPage.tsx` | `ObservationRunsPage.test.tsx` · En móvil distinguir vacío válido, atraso y lectura parcial. La nueva línea base muestra que no reproducirá históricos. Nunca mostrar las filas externas. |
| F4 | F3 | `NT-Entrada` · `V3E-Entrada` → `src/modules/automations/pages/InboundSourcePage.tsx` | `InboundSourcePage.test.tsx` · En móvil ocultar detalles de autenticación. Repetición se correlaciona sin nuevo hecho. Cambiar la conexión no amplía el público. |

## IA, reportes y MCP de la etapa

- `observations.create@1` → `POST /api/organization/automations/observations`
- `observations.edit@1` → `PUT /api/organization/automations/observations/{id}`
- `observations.remove@1` → `DELETE /api/organization/automations/observations/{id}`

Usar `Application/Modules/Automations/Services/ObservationActionSource.cs` como destino de propuestas siguiendo `Application/Services/Roles/RoleActionSource.cs`.

## Verificación de la etapa n10-fuentes-externas

En AV-10B, tomar como referencia de alcance y suspensión los [pares T22R-Bases, T22R-Conexion y T22R-Consulta aprobados bajo condición de K0](../../../traspasos/22/spec.md#diseño-aprobado-del-traspaso-22) de KAN-477. Dentro de B6 y B10, probar [KAN-784](../../../integraciones/bases-externas-por-tunel/plan.md#kan-784--alcance-por-empresa) con conexión general y de empresa. Retirar Sur mientras se lee la segunda página. Sin avisos, avance de posición ni acceso a la copia local de Sur desde Norte. La otra empresa continúa. Si el conector no está disponible, ejecutar el contrato con dobles y reservar el ensayo integrado a su entrega.

Con dobles, dos túneles, herramienta saliente y emisor entrante, interrumpir la segunda página, atrasar eventos, cambiar versión y anular posición. Comprobar que ningún valor observado se transforme en una instrucción para la IA.

`scripts/galeria-etapa-n10.mjs` contrasta `NT-Fuente-Externa`, `NT-Mapeo`, `NT-Sincronizacion`, `NT-Entrada` y variantes móviles como antecedentes. La referencia visual definitiva es `V3E-Conexion`, `V3E-Mapeo`, `V3E-Sincronizacion`, `V3E-Entrada` con sus pares `M-` en las cuatro marcas.

## Relación con otras etapas

- **Espera de verdad:** [N8](../n08-secuencias/plan.md), para recibir hechos firmados. KAN-476 y KAN-477, solo para ir a buscarlos.
- **Deja:** Lectura externa declarada, entrada de hechos registrada y reanudación segura por posición y versión.

## Cambios al contrato

Vacía.
