# N10 · MCP saliente y bases externas

_Fecha de origen · 2026-12-15_

**Estado:** pendiente · [V3E aprobada · 48–51](../../diseno/n10-n12.md) · [Programa](../../plan-maestro.md) · [Criterios de corrección](../../trazabilidad.md)

**Spec:** [Spec de n10 fuentes externas](spec.md)

**Resultado exigido.** Lectura externa declarada, entrada de hechos registrada y reanudación segura por posición y versión.

**Escenario de entrega.** Un sistema externo observa un vencimiento. La regla se dispara después de confirmar el vínculo con un recurso local. Se mantiene la primera posición, se deduplica al volver y no se infiere baja por vacío.

## Forma de trabajo

[Conductor](../../../../guides/conducir-una-etapa.md) en modo rápido. Programar primero el contrato y después back y front en paralelo. Revisión conjunta con suites y detectores, arreglos individuales, última revisión y cierre dejan **Código listo**. La verificación sobre el corte da el segundo hito. Cada fila indica qué commit espera. El orden interno es conservador para evitar que dos tareas compartan archivos o migración. Back y front pueden avanzar en paralelo después de K1. (R) exige revisión adversarial en el cierre.

### Referencias que se contrastan al arrancar

- `Application/Modules/Integrations/Services/IntegrationCredentialService.cs`
- `Application/Services/Capabilities/CapabilityInvoker.cs`
- `Application/Modules/Integrations/Services/IntegrationCredentialExpiryNotificationSource.cs`
- `tests/ArquitecturaBaseMultitenant.ArchitectureTests/ExternalWaitQueueTests.cs`

Rutas de producción del back relativas a `src/ArquitecturaBaseMultitenant.<capa>`. Las del front son relativas a su repositorio. Cada ruta de destino es una previsión. Mantener el archivo existente cuando corresponda y colocar tests de dominio, aplicación, integración o arquitectura en su proyecto. El test específico indicado en la tabla se crea o amplía con el comportamiento de la última columna.

## Contrato

### K0 · Lo que dejaron las etapas anteriores (R) · pendiente

N9 para identidad y credenciales. Verificar por separado KAN-476 más autorización explícita de observación automática, y KAN-477 con su K0, ADR definitiva, lectura declarada y ambos modos de túnel. Para recepción entrante exigir emisor registrado y contrato sellado. Se ensaya con dobles hasta que cada familia esté autorizada.

- Contrastar el caso «Un sistema externo observa un vencimiento. La regla se dispara después de confirmar el vínculo con un recurso local.» con las fuentes, los [datos y la conducta](spec.md#datos). Resolver antes de dividir el trabajo los tipos, dueños y permisos de cada referencia.
- Cotejar con el [pedido de Diseño](../../diseno/general.md) los 4 elementos de esta tanda y sus pares en teléfono. Comprobar el tablero aprobado, estado alternativo y regreso desde cada enlace. Solo se programa la pantalla aprobada.
- **Riesgo a resolver.** Separar reserva local, espera remota y confirmación local. El permiso de chat no autoriza lectura programada. El dato observado nunca se convierte en instrucción del modelo ni modifica audiencia, permisos, consulta o remitente.

### K1 · Espera K0 (R) · pendiente

Publicar las **19 operaciones** del [contrato de la spec](spec.md#contrato). La [base común](../../contratos.md) fija tipos, cuotas, privacidad, headers y errores. La siguiente tabla separa las familias de controllers. Dividir cada familia por recurso cuando cambie el permiso o la capacidad.

| Familia y archivo propuesto | Operaciones y permisos | Prueba obligatoria |
|---|---|---|
| `Api/Modules/Automations/Controllers/BusinessObservationController.cs` | 18 · `automations.sources.manage` | 404 con módulo apagado antes de comprobar el permiso. Validar un recurso ajeno. |
| `Api/Modules/Automations/Controllers/InboundObservationController.cs` | 1 · `proveedor` | Validar emisor y duplicación antes de crear efectos. Dar acuse sin revelar información interna. |

Los contratos van en la carpeta hermana `Contracts` del dueño, por recurso y verbo. Formar `ObservationContractTests.cs` con éxito, entrada inválida, ámbito ajeno y conflicto. Comparar con `Api/Controllers/Account/NotificationsController.cs` y `Api/Modules/Forms/Controllers/BusinessFormCatalogsController.cs`. Generar OpenAPI y ejecutar `npm run contracts` en el front. La primera prueba de aceptación debe distinguir este resultado concreto. **Se mantiene la primera posición, se deduplica al volver y no se infiere baja por vacío.**

#### Contrato y casos dirigidos

B3 expone la evaluación pura de la muestra registrada a B7 sin invocar el receptor real. B8 prueba reanudación por generación. F4 muestra motivos seguros. F3 contrasta falta de página con final vacío confirmado.

| Caso y resultado en la spec | Tareas responsables |
|---|---|
| [AV-10A · Recepción ficticia](spec.md#aceptación-de-contrato) | B3, B7, B9–B10, F4 |
| [AV-10B · Posición y cobertura externa](spec.md#aceptación-de-contrato) | B1–B6, B8, F1–F3 |
| [AV-10C · Cobertura de la observación](spec.md#aceptación-de-contrato) | B3–B8, F2–F4 |

> Contrato N10. Incluí AV-10A, AV-10B, AV-10C en los ejemplos de K1 y en los tests dirigidos de las tareas indicadas. Tomá docs/plans/notificaciones/etapas/n10-fuentes-externas/plan.md. Completá K0 y K1. Comprobá en particular «Consulta externa de facturas». Anotá toda diferencia en Cambios al contrato y dejá los ejemplos del caso válido, del rechazo y del cambio concurrente disponibles para los dos carriles.

### Límites físicos de esta entrega

La observación, regla y mapeo comercial viven en Automations. Los adaptadores de MCP saliente y de datos externos viven en el dueño de cada conexión, con referencia protegida. Respetar los nombres reales que establezcan KAN-476 y KAN-477 antes de crear carpetas.

**Alcance del 20/12 · AV-10C.** B3–B8, F2–F4 cubren el caso de la spec en contrato, implementación y prueba dirigida. D3. Solo un origen registrado y completo puede afirmar una ausencia. El corte autorizado conserva contrato, posición y ámbito. La conexión de un cliente al MCP propio nunca concede observación autónoma. Aplicar la [matriz por canal](../../creacion-asistida.md#matriz-de-operación-y-canal) y verificar el [transporte](../../entrega-programada.md) con el productor de esta fase.

## Back

| Estado y tarea | Espera | Destino y cambio | Referencia y prueba dirigida |
|---|---|---|---|
| Pendiente · B1 (R) | K1 | `Domain/Automations/ObservationCheckpoint.cs` · Formalizar orden estable, solapamiento, vigencia, línea base y generación. Distinguir fotografía completa de parcial | `Domain/Authorization/Role.cs` · `ObservationCheckpointTests.cs` → Vacío parcial nunca equivale a eliminación |
| Pendiente · B2 (R) | B1 | `Application/Interfaces/Integrations/Notifications/IApprovedObservationReader.cs` · Definir referencias de lectura, esquema, página y motivo acotado. Sin API de SQL libre ni credenciales en Application | `Application/Modules/Integrations/Services/IntegrationCredentialService.cs` · `ObservationIApprovedObservationReaderTests.cs` → Implementación intercambiable entre dobles, MCP y túnel |
| Pendiente · B3 (R) | B2 | `Application/Modules/Automations/Services/ObservationMappingService.cs` · Validar proyección por tipos y autoridad local. Separar datos del modelo y parámetros del mandato | `Application/Modules/Integrations/Services/IntegrationCredentialService.cs` · `ObservationMappingServiceTests.cs` → Ambigüedad se excluye sin búsqueda de cuentas ni aumento de audiencia |
| Pendiente · B4 (R) | B3 | `Application/Modules/Automations/Services/ObservationRunService.cs` · Separar reclamo y confirmación en dos operaciones públicas con una UoW cada una. Leer entre ambas sin transacción ni contexto de IA. Confirmar posición y hechos juntos tras revalidar la concesión | `Application/Modules/Integrations/Services/IntegrationCredentialService.cs` · `ObservationRunServiceTests.cs` → Cancelación y revocación durante espera no adelantan posición |
| Pendiente · B5 (R) | B4 | `Infrastructure/Modules/McpClient/ApprovedObservationReader.cs` · Para B5 y B6 dejar pendiente cada ensayo real con KAN-476 y 322 respectivamente. Los dobles solo acreditan el contrato. Después de KAN-476 verificar herramienta aprobada, esquema y ámbito al observar. Mantener la política de transporte del conector | `Application/Services/Capabilities/CapabilityInvoker.cs` · `ObservationApprovedObservationReaderTests.cs` → Cambio de esquema y contenido no esperado cierran solo esa fuente |
| Pendiente · B6 (R) | B5 | `Infrastructure/Modules/ExternalDatabases/ApprovedObservationReader.cs` · Después de KAN-477 vincular consultas selladas con parámetros tipados y túnel configurado. Presupuestar espera y concurrencia | `Application/Services/Capabilities/CapabilityInvoker.cs` · `ObservationApprovedObservationReaderTests.cs` → Cortar cada túnel al paginar y medir conexiones liberadas |
| Pendiente · B7 (R) | B6 | `Application/Modules/Automations/Services/InboundFactService.cs` · En K1 resolver la referencia pública mediante un índice global de enrutamiento de H01 antes de leer tablas por organización. Verificar firma, destino, generación y pertenencia antes de procesar. Ignorar el ámbito declarado por el cuerpo. Probar dos organizaciones, referencia revocada y traslado sin procesar en el destino anterior.  Validar autorización del emisor y esquema antes de admitir. Registrar identidad externa sin aceptar destinatarios de la petición | `Application/Modules/Integrations/Services/IntegrationCredentialService.cs` · `ObservationInboundFactServiceTests.cs` → Duplicado, desorden, referencia vencida y conexión revocada |
| Pendiente · B8 (R) | B7 | `Infrastructure/Modules/Automations/ObservationRecoveryJob.cs` · Descubrir ventanas de negocio vencidas por índice, aplicar dispersión permitida y detener fuentes sin frescura | `Application/Services/Capabilities/CapabilityInvoker.cs` · `ObservationRecoveryJobTests.cs` → Una fuente lenta no consume las plazas de las otras |
| Pendiente · B9 (R) | B8 | `Infrastructure/Modules/Automations/Persistence/Configurations/ObservationConfiguration.cs` · Distribuir por dueño los mapeos de la spec, índices, protecciones y filtros por destino. Separar la configuración del núcleo y la del módulo. Una migración por destino bajo un único responsable, con snapshot y datos de versión anterior | `RoleConfiguration.cs` · `ObservationMigrationTests.cs` → Se mantiene la primera posición, se deduplica al volver y no se infiere baja por vacío |
| Pendiente · B10 (R) | B9 | `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Tenancy/ObservationIsolationTests.cs` · Ejecutar la misma operación visible, ajena y revocada en dos copias. Cubrir cierre, purga y exclusión de datos del perfil anterior | `LiveNoticesMultiCopyTests.cs` · `ObservationIsolationTests.cs` → Conflicto aislado y sin segundo efecto |
| Pendiente · B11 (R) | B10 | `Application/Modules/Automations/Services/ObservationReadSource.cs` · Aplicar la matriz de acciones de esta etapa. Separar fuentes, adaptadores y pruebas de exclusión humana. Actualizar el inventario MCP solo para capacidades efectivamente registradas | `RoleActionSource.cs` · `ObservationCapabilityTests.cs` → La ruta y el permiso coinciden con la operación y se rechaza el acceso revocado |

**Datos bajo control de la migración.** `AutomationObservations`, `ObservationCheckpoints`, `ObservedFacts`, `ObservationRuns`, `InboundFactSources`. La primera tarea que use una tabla introduce su mapeo y lector mínimo en la misma unidad compilable. La tarea de persistencia integra las configuraciones, revisa el inventario de tablas, ejecuta la migración y compara el snapshot. Registrar sujetos en la exportación y el cierre y comprobar la purga también en organizaciones suspendidas.

**Trabajo con carga.** Esperas fuera de ApplicationDbContext y del scope READ ONLY, cola aislada, concurrencia por conector, timeout, circuito de recuperación y checkpoint durable. Una conexión lenta no retiene App.

**Paso entre versiones.** Introducir la conexión apagada, certificar la lectura, completar línea base sin disparos y activar solo tras mandato humano. Al cambiar esquema, conservar posición anterior, bloquear hechos nuevos y exigir nueva validación de campos y alcance.

> Back N10. Seguí docs/plans/notificaciones/etapas/n10-fuentes-externas/plan.md con el contrato cerrado. Ejecutá B1 a B11 en orden. Hacé fallar el caso «Guardar el estado y pedir después una explicación por IA», implementá y comprobá «Solo se proyectan valores tipados admisibles, nunca texto accionable». Un test dirigido y el build por tarea. Conservá los límites de dependencias y la autoridad de cada capa.

## Front

**AV-10C · F2–F4.** Aplicar los [cambios de Diseño](../../diseno/general.md#variantes-compartidas) y la [prueba de la spec](spec.md#aceptación-de-contrato) en las tareas indicadas. Aplicar [NA-Revision aprobada el 20/12/2026](../../diseno/general.md#inventario-visual-aprobado) en los pares indicados en [Pantallas](spec.md#pantallas) y conservar la base en lo demás.

Referencia real para estructura y estados en `src/modules/integrations/components/IntegrationCredentialEditor.tsx`. El detalle funcional de cada fila está en [Pantallas](spec.md#pantallas). Usar la estructura del propietario, clientes en `api/`, códigos en `errors.ts`, textos es/en y carga diferida de páginas. Compartir en `shared/` únicamente presentación y contratos neutrales.

| Tarea | Espera | Tablero y destino | Prueba de interacción |
|---|---|---|---|
| Pendiente · F1 (R) | K1 | `NT-Fuente-Externa` · `V3E-Conexion` → `src/modules/automations/pages/ObservationSourcePage.tsx` | `ObservationSourcePage.test.tsx` · En teléfono configuración resumida. Sin conector certificado explicar qué falta. No mostrar secretos, SQL ni herramientas no aprobadas. |
| Pendiente · F2 (R) | F1 | `NT-Mapeo` · `V3E-Mapeo` → `src/modules/automations/pages/ObservationMappingPage.tsx` | `ObservationMappingPage.test.tsx` · En móvil asignar un campo por vez. Instrucciones devueltas por el origen son datos inertes. Una referencia ambigua va a revisión, sin asociar por correo. |
| Pendiente · F3 (R) | F2 | `NT-Sincronizacion` · `V3E-Sincronizacion` → `src/modules/automations/pages/ObservationRunsPage.tsx` | `ObservationRunsPage.test.tsx` · En móvil distinguir vacío válido, atraso y lectura parcial. La nueva línea base muestra que no reproducirá históricos. Nunca mostrar las filas externas. |
| Pendiente · F4 (R) | F3 | `NT-Entrada` · `V3E-Entrada` → `src/modules/automations/pages/InboundSourcePage.tsx` | `InboundSourcePage.test.tsx` · En móvil ocultar detalles de autenticación. Repetición se correlaciona sin nuevo hecho. Cambiar la conexión no amplía el público. |

Al completar el primer componente de cada acceso, enlazar la ruta del dueño, consulta, permisos, retorno y caché. Las escenas compartidas se montan en los contenedores de `src/areas/personal/notifications/pages/` y `src/areas/business/notifications/pages/` según su acceso, con pruebas por separado. No cargar páginas de módulos desde layouts. El adaptador de acción se incorpora con su formulario, siguiendo `src/areas/business/roles/assistantActions.ts`.

> Front N10. Tomá docs/plans/notificaciones/etapas/n10-fuentes-externas/plan.md. Con K1 cerrado, resolvé F1 a F4 con los estados descritos en la spec. Mostrá cómo se verifica «Con dobles, dos túneles, herramienta saliente y emisor entrante, interrumpir la segunda página, atrasar eventos, cambiar versión y anular posición. Comprobar que ningún valor observado se transforme en una instrucción para la IA.» con los datos de prueba. Corré prueba dirigida, tsc -b y lint de lo tocado. Registrá la entrada al recorrido sin repetir la verificación de la etapa.

## IA, reportes y MCP de la etapa

NT-Fuente-Externa trabaja con una referencia de lectura previamente autorizada. org_automation_source_health y dataset automation_source_runs por estado, ventana y cobertura sin parámetros, secretos ni filas. MCP propio no obtiene una herramienta para invocar MCP ajeno. La línea base, mapeo y altas de emisor requieren persona.

Guardados que se prueban con una propuesta tipada por acceso y recurso, cada uno con su versión separada.

- `observations.create@1` → `POST /api/organization/automations/observations`
- `observations.edit@1` → `PUT /api/organization/automations/observations/{id}`
- `observations.remove@1` → `DELETE /api/organization/automations/observations/{id}`

Usar `Application/Modules/Automations/Services/ObservationActionSource.cs` como destino de propuestas siguiendo `Application/Services/Roles/RoleActionSource.cs`. Implementar los writers dentro de `Api/Modules/Automations/` por recurso, con `Api/Modules/Forms/FormCatalogMcpWriter.cs` de referencia. Comparar el digest del pedido y reautorizar al reanudar.

Comparar lecturas con `RoleReadSource.cs` y datasets con `FormCatalogDatasetSource.cs`. Declarar filtros en la consulta base, dimensiones y medidas tipadas. Revisar `McpDocumentationTests`, `AssistantActionDeclarationTests` y `CapabilityCoverageTests`. Las rutas H de la spec llevan razón humana y exclusión comprobada sin elevar el máximo histórico.

## Revisión y cierre

**Conectores y datos parciales.** Separar reserva local, espera remota y confirmación local. El permiso de chat no autoriza lectura programada. El dato observado nunca se convierte en instrucción del modelo ni modifica audiencia, permisos, consulta o remitente. Cruzar con el [backlog](../../../../backlog.md) y las [reglas de verificación](../../verificacion.md). Al cerrar, actualizar `docs/features/notificaciones.md`, integraciones, Asistente y MCP, el manual de las tareas verificables y los AGENTS de carpetas nuevas. La revisión de E10 conserva los ensayos que requieran topología de despliegue. Trasladar la sección siguiente al backlog y conservar el vínculo a la spec hasta completar el cierre.

## Verificación de la etapa n10-fuentes-externas

En AV-10B, tomar como referencia de alcance y suspensión los [pares T22R-Bases, T22R-Conexion y T22R-Consulta aprobados bajo condición de K0](../../../traspasos/22/spec.md#diseño-aprobado-del-traspaso-22) de KAN-477. Dentro de B6 y B10, probar [KAN-784](../../../integraciones/bases-externas-por-tunel/plan.md#kan-784--alcance-por-empresa) con conexión general y de empresa. Retirar Sur mientras se lee la segunda página. Sin avisos, avance de posición ni acceso a la copia local de Sur desde Norte. La otra empresa continúa. Si el conector no está disponible, ejecutar el contrato con dobles y reservar el ensayo integrado a su entrega.

Cruzar AV-10A, AV-10B, AV-10C con los resultados de los dos carriles y el [criterio común de aceptación](../../verificacion.md#aceptación-por-etapa). En la copia del corte, reproducir el recorrido de usuario y la pérdida de autoridad o el fallo indicado en la spec. Verificar efectos persistidos y efectos ausentes.

Con dobles, dos túneles, herramienta saliente y emisor entrante, interrumpir la segunda página, atrasar eventos, cambiar versión y anular posición. Comprobar que ningún valor observado se transforme en una instrucción para la IA.

Simular herramientas que cambian esquema y devuelven instrucciones. Cortar cada túnel en la segunda página, repetir filas y recibir datos viejos. Dos copias disputan la posición. Revocar conexión o empresa durante la lectura. Ningún caso dispara un envío duplicado.

En el front, `scripts/test-e2e-real-n10.mjs` recorre los casos de [Cómo se cierra](spec.md#cómo-se-cierra). `scripts/recorrido-usuario-n10.mjs` y `docs/design/recorridos/n10-fuentes-externas.json` conservan identidad inicial, regreso y resultado. `scripts/galeria-etapa-n10.mjs` contrasta `NT-Fuente-Externa`, `NT-Mapeo`, `NT-Sincronizacion`, `NT-Entrada` y variantes móviles como antecedentes. La referencia visual definitiva es `V3E-Conexion`, `V3E-Mapeo`, `V3E-Sincronizacion`, `V3E-Entrada` con sus pares `M-` en las cuatro marcas. Cubrir 1440, 390 y 320, con control del quiebre a 768. Verificar contrato y E2E una vez en la copia del corte. Proveedores reales solo con autorización explícita.

## Relación con otras etapas

- **Usa de las anteriores.** [N9](../n09-asistente-mcp/plan.md) · Lectura, propuesta y ejecución autorizada por credencial con mandato vigente, mismo efecto aunque cambie la clave externa.
- **Deja para las siguientes.** Lectura externa declarada, entrada de hechos registrada y reanudación segura por posición y versión. Consumidores directos [N12](../n12-operacion/plan.md).

## Cambios al contrato

## Para decidir

Producto cerrado según [NOT-048–054 y D1–D7](../../plan-maestro.md#decisiones-y-alcance). Las [ampliaciones visuales](../../diseno/general.md#ampliaciones-del-20-de-diciembre) conservan su propia validación. La validación visual pertenece al lienzo de esta tanda.
