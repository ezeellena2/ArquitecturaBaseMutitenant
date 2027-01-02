# Traspaso 22 · Qué adoptar de ArquitecturaBase

> Premisas · 🔴 0 · 🟡 0

_Fecha de origen · 2026-12-16_

**Estado:** en curso · Comparación de código cerrada el 16/12/2026. Ocho decisiones y [34 tableros T22R aprobados en las cuatro marcas, con SQL sujeto a K0](spec.md#diseño-aprobado-del-traspaso-22). Los [12 tableros de E26](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/5e36c67a9a4e4e16ad16a3df0e1360add869bc8e/docs/design/estudio/E26-CM1/README.md) completan los 46 aprobados en escritorio y teléfono. Visor (324) y recuperación del envío (KAN-667) verificados. Retirar la comparación cuando las entregas incorporen las pruebas y referencias pendientes. [Hoja de ruta](../../plan-de-desarrollo.md) · [Backlog](../../../backlog.md).

## Alcance y orden

**Orden aprobado el 16/12/2026.** Seguir la [hoja de ruta](../../plan-de-desarrollo.md#orden-aprobado-del-traspaso-22) y la [secuencia por decisión](spec.md#secuencia-de-implementación). La integral local cerró con las [salvedades de Formularios](../../formularios/hoja-de-ruta.md). 320 ya se integró con borrado solo en desarrollo. Siguen KAN-858 y K0 de KAN-477 según sus requisitos. Las ampliaciones se verifican en sus entregas. KAN-476 y KAN-477 son independientes. La migración de instalaciones requiere también marca y los módulos de cada cliente.

La [comparación técnica](spec-parte-contraste.md) conserva fuentes y pruebas por tema. Las premisas siguientes cubren el trabajo pendiente de 318, 321 y 317 y la medición de bandeja. La prioridad del corte sigue en la hoja de ruta. Mantener aparte las respuestas y el menú. Las decisiones aprobadas no habilitan por sí solas el inicio de una tanda ni un ensayo real.

## Formularios y WhatsApp

### Carga conversacional

**317** sigue a 321 por prioridad. En ventana se puede usar Anthropic. Conservar el Flow actual. Para la modalidad conversada faltan la sesión por versión, la corrección del resumen y la confirmación única. Primero texto, luego medios. Aplicar [permisos y pruebas por operación](spec.md#acciones-del-asistente-) y los [casos de origen](spec-parte-contraste.md#carga-conversacional).

### Ítems y catálogos

Respetar los límites de [320](spec-parte-catalogos.md) y las [reglas de ítems](spec-parte-contraste.md#ítems-y-catálogos). No habilitar el borrado en otros entornos.

### Ventana de atención y conexión

**321** avanza en paralelo con 318. Ya se pueden enviar plantillas y recuperar un envío. Falta separar al cerrar la ventana las opciones de retomar y enviar el Flow autorizado. Confirmar otra vez si cambia la condición de envío. Ver [ventana y conexión](spec-parte-contraste.md#ventana-de-atención-y-conexión).

## Asistente, conexiones y gobierno

### Proveedor y modelo

**318** amplía la selección vigente en Funcionamiento. Mantener chat Anthropic y voz OpenAI. Primero verificar herramientas para chat OpenAI, después Gemini. DeepSeek y Alibaba quedan en evaluación. Documentos usa su propia finalidad, incluso con [planillas](../../formularios/documentos-lectura-generica/plan.md). Reutilizar [catálogo y políticas existentes](spec-parte-contraste.md#proveedor-y-modelo). Aplicar la [decisión de OpenRouter del 30/12/2026](../../inteligencia-artificial/etapas/ia-p2-proveedores/plan.md#openrouter). El tramo de OpenRouter con dobles empieza en paralelo con Soporte. La conexión general se administra en Integraciones de Plataforma y cada organización podrá aportar su clave. Conservar los proveedores directos.

### KAN-476 · MCP saliente

**Aceptación adicional del 28/12 (T23).** Negociar versión compatible y probar 2025-06-18. Limitar profundidad, tamaño y cantidad de elementos anidados antes de invocar. Un cambio interior altera el sello aunque se conserve el nombre. Mostrar motivo seguro en revisión, negar la ejecución anterior, revalidar permiso y empresa al entregar. Cubrir esquema cíclico, cambio de recurso y revocación con servidor simulado. Mantener ADR 0079.

**Planificado.** [ADR 0079](../../../decisions/0079-conexiones-mcp-salientes-del-asistente.md) y [KAN-476](https://ezequielellena0003.atlassian.net/browse/KAN-476). El servidor entrante ya tiene [McpToolEndpoint](../../../../src/ArquitecturaBaseMultitenant.Api/Modules/Integrations/Mcp/McpToolEndpoint.cs), [McpCapabilityCatalogTests](../../../../tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Integrations/McpCapabilityCatalogTests.cs) y escritores registrados. Mantener separado su alcance, incluido N9. No duplicar KAN-341 ni confundirlo con el problema de reintento entrante KAN-749.

- En Configuración, respetar el [lienzo MCP aprobado](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/e3da0f55/docs/design/lienzo/canvas-mcp.json#L306). Recuperar filtro y foco al regresar. Tomar la ruta hija del origen solo como referencia. Crear sin descubrir, probar, descubrir, revisar esquema y permiso por herramienta, habilitar y pausar. Adaptar [McpConnections.test](https://github.com/ezeellena2/ArquitecturaBaseFront/blob/8e59b0d7/src/features/mcp/pages/McpConnections.test.tsx), [McpEndpointsTests](https://github.com/ezeellena2/ArquitecturaBase/blob/5407226e8/tests/ArquitecturaBase.Api.IntegrationTests/Modules/Mcp/McpEndpointsTests.cs) y [McpToolReviewService](https://github.com/ezeellena2/ArquitecturaBase/blob/5407226e8/src/ArquitecturaBase.Application/Modules/Mcp/Services/McpToolReviewService.cs). Herramienta nueva apagada. Un cambio de esquema vuelve a revisión incluso entre descubrimiento y ejecución. No entregar la credencial en la respuesta.
- Solo Inicio, módulo instalado y habilitado, administración con `mcp.manage`, organización y empresa opcional. Plataforma con motivo y SecurityEvent antes del alcance. Revalidar permisos efectivos al ejecutar. HTTPS público validado, sin redirecciones ni credenciales internas. Cerrar [CapabilityReadOnlyScope](../../../../src/ArquitecturaBaseMultitenant.Infrastructure/Capabilities/CapabilityReadOnlyScope.cs) antes de esperar por la red.
- **Ampliar la prueba de turno** según [AiAssistantExecutionService](https://github.com/ezeellena2/ArquitecturaBase/blob/5407226e8/src/ArquitecturaBase.Application/Modules/ArtificialIntelligence/Services/AiAssistantExecutionService.cs). Una tanda externa decidida antes de ver resultados. Después, ningún resultado puede elegir otra herramienta externa. Excluir lecturas internas sensibles y propuestas incompatibles en ambos órdenes, incluso al reanudar. Probar esquema cambiado, servidor lento, respuesta sobredimensionada, cambio de empresa y revocación. Cero repetición automática tras espera incierta. Verificar que otra organización conserve conexiones disponibles. Medir el reparto de herramientas externas sin desplazar las internas. Usar un doble de SQL si KAN-477 aún no está disponible. Comparar las cuatro plazas compartidas de origen con el catálogo real. Distinguir definiciones ofrecidas de las 16 llamadas máximas por paso. Probar un solo conector, ambos, revocación y reanudación.

### KAN-477 · SQL Server

**Planificado.** [K0 y sus cinco bloqueantes](../../integraciones/bases-externas-por-tunel/plan.md) acumulan los casos de [SqlClientExternalDatabaseConnector](https://github.com/ezeellena2/ArquitecturaBase/blob/5407226e8/src/ArquitecturaBase.Infrastructure/Modules/ExternalDatabases/Sql/SqlClientExternalDatabaseConnector.cs), [ExternalDatabaseSqlServerTests](https://github.com/ezeellena2/ArquitecturaBase/blob/5407226e8/tests/ArquitecturaBase.Api.IntegrationTests/Modules/ExternalDatabases/ExternalDatabaseSqlServerTests.cs) y [ExternalDatabasesPage.test](https://github.com/ezeellena2/ArquitecturaBaseFront/blob/8e59b0d7/src/features/external-databases/pages/ExternalDatabasesPage.test.tsx). KAN-784 aprobó el alcance opcional por empresa para SQL, independiente del de MCP. KAN-803/804 cubren sincronización y catálogos. El [ADR 0047 de origen](https://github.com/ezeellena2/ArquitecturaBase/blob/5407226e8/docs/decisions/0047-lecturas-definidas-sobre-bases-externas.md) sigue propuesto allí. Aquí se aprobó el constructor declarativo de D3 sujeto a K0, con identidad independiente del servidor y control de egreso. Ni SQL libre ni dependencia del túnel para contestar un formulario.

### Tareas automáticas

**Parcial.** [ScheduledJobRegistration](../../../../src/ArquitecturaBaseMultitenant.Infrastructure/Scheduling/ScheduledJobRegistration.cs), [ScheduledJobLocks](../../../../src/ArquitecturaBaseMultitenant.Infrastructure/Scheduling/ScheduledJobLocks.cs), [ScheduledJobClusterTests](../../../../tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Hosting/ScheduledJobClusterTests.cs) y [ScheduledJobDiscoveryArchitectureTests](../../../../tests/ArquitecturaBaseMultitenant.ArchitectureTests/ScheduledJobDiscoveryArchitectureTests.cs) resuelven ejecución técnica. [ScheduledJobsSettingsService](https://github.com/ezeellena2/ArquitecturaBase/blob/5407226e8/src/ArquitecturaBase.Application/Services/Settings/ScheduledJobsSettingsService.cs) guarda por revisión, anuncia el cambio y ejecuta por separado. [CleanupSettingsPage.test](https://github.com/ezeellena2/ArquitecturaBaseFront/blob/8e59b0d7/src/features/settings/pages/CleanupSettingsPage.test.tsx) muestra frecuencia, próxima y última ejecución, historial, confirmación y conflicto. No dar escritura al panel técnico.

**Aprobada · 319.** En E10 (K1, B13, F8 e I1) limitar a Plataforma la gestión de tareas explícitamente configurables. Mostrar automático, manual y desactivado solo donde sean válidos. Excluir garantías de purga, seguridad, conciliación y recuperación de una pausa arbitraria. Guardar nunca ejecuta. Separar permiso, motivo, revisión y clave de ejecución manual. Probar doble disparo coincidente con vencimiento, horario repetido o inexistente, desactivación y traslado en curso. Un turno por vencimiento, sin bloquear otro destino. Los horarios funcionales de las organizaciones siguen en su módulo, incluidos N2 y N4.

### Módulos y permisos

**Conservar el modelo local.** [RoleService](../../../../src/ArquitecturaBaseMultitenant.Application/Services/Roles/RoleService.cs) arma el catálogo de permisos desde Permissions.All. [OrganizationDelegationPolicy](../../../../src/ArquitecturaBaseMultitenant.Application/Services/Roles/OrganizationDelegationPolicy.cs) comprueba delegación por alcance y [RoleEditorPage](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/e3da0f55/src/areas/business/roles/pages/RoleEditorPage.tsx) adapta la selección a los grupos disponibles. La disponibilidad por organización es otra decisión. No importar el interruptor único por instalación. La [spec de suscripciones](../../modulos-y-suscripciones/spec-parte-pasos-y-verificar.md) incorpora los casos de [PermissionDelegationGuard](https://github.com/ezeellena2/ArquitecturaBase/blob/5407226e8/src/ArquitecturaBase.Application/Services/Roles/PermissionDelegationGuard.cs), [DisabledModuleMessageRelease](https://github.com/ezeellena2/ArquitecturaBase/blob/5407226e8/src/ArquitecturaBase.Infrastructure/Messaging/DisabledModuleMessageRelease.cs) y [DisabledModuleMessageReleaseTests](https://github.com/ezeellena2/ArquitecturaBase/blob/5407226e8/tests/ArquitecturaBase.Api.IntegrationTests/Messaging/DisabledModuleMessageReleaseTests.cs). El [drenaje actual](../../../features/whatsapp-entrega.md) ya despierta al reactivar. KAN-781, 791, 825 y 826 conservan sus alcances. KAN-825 distingue la revisión humana de mensajes del registro único de Flows válidos aceptados antes del corte. Sin salidas automáticas retroactivas.

**Pilares de IA.** Reutilizar [CapabilityInvoker](../../../../src/ArquitecturaBaseMultitenant.Application/Services/Capabilities/CapabilityInvoker.cs) y [SemanticReportExecutor](../../../../src/ArquitecturaBaseMultitenant.Infrastructure/Reports/SemanticReportExecutor.cs) con permisos y RLS. Según [0068](../../../decisions/0068-acciones-del-asistente.md) y [0074](../../../decisions/0074-ia-integral-reportes-y-mcp.md), inventariar las nuevas operaciones al cerrar cada contrato. Lecturas de estado sin secretos, cambios permitidos con vista previa y confirmación humana en la pantalla real, datos agregados solo con definición y autorización propias. No habilitar por reflejo credenciales, pruebas con costo, disparos manuales o borrados en canales máquina. KAN-334 conserva la nivelación de áreas anteriores.

## Rendimiento y pantallas

**PERFIL · KAN-859** mide la lista de chats existente. Usar el [escenario de bandeja](../../../../scripts/carga/README.md) en un turno aislado, solo en local, con 50 operadores, 2.000 contactos y 40.000 mensajes. Ejecutar `node scripts/carga/correr.mjs --escenarios=bandeja --operadores=50 --contactos=2000 --mensajes=40000` al autorizar la medición. Exigir p95 inferior a 800 ms en lista y conversación, 500 ms en «Sin tomar», menos de 1 % de fallos y más de 99 % de comprobaciones correctas. No inferir rendimiento de los tests de índices.

KAN-839 ya escribe el Excel por partes. Falta medir primer byte y concurrencia máxima según el [contrato de carga](../../despliegue/10-contrato/plan.md#rendimiento-y-costos). Conservar el resto de las [pruebas por pantalla](spec-parte-contraste.md#rendimiento-y-pantallas).

### Interfaz y navegación

[Referencias para el marco y las vistas](spec-parte-contraste.md#interfaz-y-navegación).

### Redis y SSE

[Condiciones para caché y reconexión](spec-parte-contraste.md#redis-y-sse).

## Operación, avisos y migración

[Dependencias y límites de cada entrega](spec-parte-contraste.md#operación-avisos-y-migración).

## Decisiones aprobadas

Las [decisiones 317–324](../../formularios/hoja-de-ruta.md#decisiones-del-traspaso-22) fijan el alcance de las cinco ampliaciones y de KAN-784, KAN-825 y KAN-664. La [spec](spec.md) distingue el contrato previsto de las referencias de origen. Aplicar las precisiones aprobadas de 322 y 323 y las [mediciones por entrega](../../despliegue/10-contrato/plan.md#rendimiento-y-costos).

### Controles de planificación

Antes de confiar en `alinear-etapas` y `conformidad`, ampliar sus pruebas con planes sin número, anexos, pares T22R, E26 y MS, Centro y Soporte. Asociar T22R a sus entregas y CM1–CM6 a E26. Comprobar ambas bandejas con métodos y prefijos reales, rutas omitidas, método incorrecto, tablero ausente y coincidencia válida. Si no se reconoce el plan o falta cobertura, indicarlo y contrastar manualmente. Un resultado vacío no acredita cobertura.

### Usarlo desde Claude u otra IA

Conservar las herramientas y respuestas que ya ofrece el MCP de la organización según sus permisos. La [vista común para confirmar acciones](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/pull/284) sigue en revisión. La [matriz de la spec](spec.md#acciones-del-asistente-) identifica a quién corresponde cada operación.

- **317.** Los reportes autorizados con `formrecords.read` siguen mostrando respuestas finales. La clave de organización no representa al participante ni al operador. No confirma, lee ni descarta borradores privados. La publicación de la modalidad exige la revisión del editor.
- **321.** La previsualización y la confirmación de un gasto corresponden al operador del número y la bandeja. No habilitar envíos por MCP en esta entrega. Conservar la tarea separada de plantillas de KAN-334.
- **318.** Configurar o probar una clave afecta al titular y puede consumir saldo. Reservarlo al administrador de ese ámbito. Cambiar de modelo no habilita editar secretos ni amplía permisos.

Al perder el módulo requerido, retirar su aporte del Asistente y Claude y denegar la ejecución o la entrega pendiente. Si solo se quita Integraciones se retira MCP. Si solo se quita Asistente se retiran sus funciones. Probar que el envío directo que no depende del proveedor sigue disponible con los permisos correspondientes.

## Contratos HTTP para contrastar

[Prefijos y rutas de origen](spec-parte-contraste.md#contratos-http-para-contrastar).

## Límites de las operaciones revisadas

[Alcance, permisos y exclusiones](spec-parte-contraste.md#límites-de-las-operaciones-revisadas).

## 1. Qué es

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Qué resuelve y para quién](../../../rules/documentacion.md) | Sí | 318-proveedor · Ampliar chat para administradores y usuarios. 321 y 317 permiten enviar y completar un formulario | `AssistantChannelModelPolicy.cs` | Probar herramientas, ventana cerrada y corrección de una respuesta. |  |
| ★ [Qué queda afuera](../../../rules/capas-y-flujo.md) | No | Las decisiones 319, 320 y 322–324 tienen entregas propias. No duplicar su trabajo ni reabrir lo integrado. |  |  |  |
| ★ [Qué puede fallar](../../../rules/result-y-errores.md) | Sí | 317-recibo · Conciliar la confirmación si se pierde la respuesta | `WhatsAppFormSendServiceTests.ReplyLoss.cs` | Un solo registro aun al reintentar desde otra copia. |  |

## 2. Módulo

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Va en el núcleo o es un módulo](../../../rules/modulos.md) | Sí | T1 · 317-módulos · Formularios conserva publicación y registro, WhatsApp la conversación, el Asistente su selección de modelos y Plataforma la conexión común de OpenRouter | `WhatsAppModule.cs` | El núcleo compila sin esos módulos. |  |
| ★ [Se quita sin romper nada](../../../rules/modulos.md) | Sí | 317-retiro · Al apagar o quitar retirar en Asistente y Claude lo que depende del módulo | `ModuleIsolationTests.cs` | Rechazar también llamada directa y entrega en curso. Mantener los otros canales autorizados. |  |
| ★ [A quién necesita y quién lo necesita](../../../rules/modulos.md) | Sí | 321-puertos · Comprobar versión publicada y número disponible por los puertos vigentes | `WhatsAppFormSendPolicy.cs` | Sin Formularios desaparece la oferta del formulario. El chat común sigue disponible. |  |
| ☆ [Se prende por organización](../../../rules/modulos-habilitados.md) | Sí | T2 · 318-habilitación · Comprobar disponibilidad para la organización, propósito y modelo | `AssistantModelCompatibilityPolicy.cs` | Una credencial ajena nunca completa una configuración faltante. |  |
| ☆ [Podría separarse como servicio](../../../rules/capas-y-flujo.md) | No | No se justifica otro servicio. La salida actual y las responsabilidades por módulo permiten probar y cambiar proveedor. |  |  |  |

## 3. Datos y seguridad

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [De quién es cada dato](../../../rules/multitenancy.md) | Sí | 317-aislamiento · Separar contacto, cuenta de WhatsApp, organización, formulario y versión | `WhatsAppFormSendService.cs` | El mismo teléfono en dos organizaciones nunca recupera el otro borrador. |  |
| ★ [Permisos](../../../rules/permisos.md) | Sí | 321-acceso · Aplicar la matriz de la spec al ofrecer, enviar y entregar | `WhatsAppFormSendPolicy.cs` | Retirar acceso al equipo entre selección y envío. Denegar antes de despachar. |  |
| ★ [Base y migración, con dos versiones a la vez](../../../rules/persistencia-ef.md) | Sí | 317-versiones · Incorporar primero lectores compatibles de modalidad y sesión. Aplicar igual orden en 318 para proveedor | `FormPublicationPolicy.cs` | Dos versiones conviven sin interpretar una modalidad nueva como Flow. |  |
| ★ [Datos personales, exportar, baja de la cuenta y fin de la membresía](../../../rules/datos-personales.md) | Sí | 317-baja · Revisar acceso, exportación y retención de borradores y archivos | `WhatsAppInboundService.cs` | Revocar acceso al salir del equipo y respetar baja y conciliación pendiente. |  |
| ★ [Auditoría](../../../rules/auditoria.md) | Sí | T3 · 318-auditoría · Conservar titular, propósito y autor al cambiar configuración | `AssistantSettingsService.cs` | Auditar un cambio sin guardar la clave ni contenidos. |  |
| ★ [Crecimiento e históricos a diez años](../../../rules/ciclo-de-vida.md) | Sí | 317-historia · Crecimiento ilimitado de cargas conversadas y de mensajes enviados por plantilla. Hipótesis de 4 KiB por carga cerrada con resumen e índices y 2 KiB por envío, adjuntos aparte en `StoredFiles` · Escala a 10 años con mil cargas y mil envíos diarios, 3,65 millones de filas por familia, unos 14 GiB y 7 GiB antes de bajas · Operación una sola carga activa por organización, número y conversación, leída por referencia vigente sin recorrer las cerradas · Historia la respuesta final queda en Formularios y el envío en el chat, sin copiar contenido · Índices por organización y conversación para la activa, y por estado y vencimiento para la limpieza · Retención del chat y de respuestas vigente, borrar borradores al descartar o vencer, conservar los recibos inciertos hasta conciliar · Aislamiento por organización, número y permisos revalidados al continuar, confirmar y entregar | `WhatsAppFlowSession.cs` | Volumen con 3,65 millones de cargas, 90 % en una organización. Buscar la activa y vencer un lote usan índice bajo RLS, sin frenar a otra organización. |  |

## 4. Reglas del negocio

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Validaciones y errores](../../../rules/validacion.md) | Sí | 318-errores · Diferenciar capacidad ausente de error temporal | `AssistantProviderIssueTests.cs` | Bloqueo explicado, sin sustitución automática ni datos del proveedor. |  |
| ★ [Dos personas a la vez y no repetir](../../../rules/concurrencia.md) | Sí | 321-duplicados · Conservar identidad de envío y recuperar recibo | `WhatsAppFormSendServiceTests.ReplyLoss.cs` | Dos operadores y respuesta perdida no generan otro cargo. |  |
| ☆ [Fechas, montos, monedas, teléfonos e identificación fiscal](../../../rules/fechas-y-zonas.md) | Sí | 321-ventana · Revisar hora de cierre, destinatario y tarifa antes del despacho | `WhatsAppFormSendPolicy.cs` | Si se cierra la ventana conservar datos y exigir nueva confirmación. |  |
| ☆ [Límites que se cambian en pantalla](../../../rules/validacion.md) | Sí | T4 · 317-límite · Separar límite por carga del presupuesto y el tope del chat | `AssistantSettingsEditor.tsx` | Conservar el borrador al llegar al tope. Probar con y sin regla de pase al equipo según [317 y la decisión 340](spec.md#conversación-y-ventana). |  |

## 5. Pantallas

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Diseño aprobado](../../../rules/documentacion.md) | Sí | T5 · 317-diseño · Usar los tableros aprobados de la spec, incluidas las alternativas de 318 y 321 | `SendFormDialog.tsx` | Contrastar B18, C07–C09 y E10 con las versiones aprobadas. |  |
| ★ [Textos y traducciones](../../../rules/textos-y-traducciones.md) | Sí | 321-textos · Traducir avisos de ventana y costo y respetar idioma de plantilla | `SendFormDialog.tsx` | Probar español e inglés con plantilla no disponible. |  |
| ★ [Paginado, búsqueda y filtros](../../../rules/paginado-y-busqueda.md) | No | No se agrega listado ni búsqueda. PERFIL mide la bandeja existente por separado. |  |  |  |
| ★ [Celular y accesibilidad](../../../rules/tests.md) | Sí | 317-acceso · Revisar resumen, corrección y confirmación con teclado y tacto | `ChatsPage.test.tsx` | Foco al volver, controles legibles y sin desborde en teléfono. |  |
| ☆ [Marca](../../../rules/integrarse-con-lo-comun.md) | Sí | 321-marca · Respetar los componentes del selector | `SendFormDialog.tsx` | Verificar contraste y foco en las cuatro marcas. |  |
| ☆ [Inicio](../../../rules/integrarse-con-lo-comun.md) | No | No hay acceso nuevo en Inicio. Se entra desde Configuración, editor y chat. |  |  |  |
| ☆ [Ver cambios sin recargar](../../../rules/concurrencia.md) | Sí | 317-vigencia · Actualizar estado al tomar, pausar o completar desde otro operador | `ChatsPage.test.tsx` | Un cambio tardío no reactiva botones anteriores. |  |

## 6. Avisos

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Campana y «Para resolver»](../../../rules/integrarse-con-lo-comun.md) | No | No se incorpora una categoría de aviso. La derivación se ve en la bandeja actual. |  |  |  |
| ☆ [Correo](../../../rules/emails.md) | No | Sin correo nuevo. La interacción ocurre en el chat autorizado. |  |  |  |
| ☆ [WhatsApp](../../../rules/integrarse-con-lo-comun.md) | Sí | 321-plantilla · Diferenciar retomar de enviar Flow fuera de ventana | `WhatsAppFormSendService.cs` | Un envío no abre la ventana. Exigir respuesta para retomarla. |  |
| ☆ [Recordatorios y demoras](../../../rules/trabajos-de-fondo.md) | No | No se agrega recordatorio. No volver a contactar por silencio del participante. |  |  |  |

## 7. IA

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Preguntar](../../../rules/capas-y-flujo.md) | Sí | 318-consulta · Calificar herramientas con resultado controlado por finalidad | `AssistantProviderAdapterTests.cs` | Mismos permisos y resultados para la misma operación en cada modelo admitido. |  |
| ★ [Pedir que lo haga](../../../rules/capas-y-flujo.md) | Sí | 317-propuesta · Separar propuesta del modelo de confirmación del participante | `IStructuredFormSource.cs` | Corregir una respuesta invalida el resumen previo. No registrar hasta confirmar. |  |
| ★ [Ícono en la pantalla](../../../rules/capas-y-flujo.md) | No | No se agrega icono al chat. El editor y el envío usan las entradas aprobadas. |  |  |  |
| ★ [Usarlo desde Claude u otra IA](../../../rules/integrarse-con-lo-comun.md) | Sí | 317-puertas · Según la matriz, mantener las herramientas autorizadas sin depender de una vista incrustada. Excluir publicación del canal, borradores privados, suplantación, envío pago y gestión de secretos | `CapabilityInvoker.cs` | Una integración no confirma por la persona ni ejecuta acciones excluidas. |  |
| ★ [Ayuda](../../../rules/documentacion.md) | Sí | 318-ayuda · Explicar disponibilidad, costo y finalidad en la configuración | `AssistantSettingsEditor.tsx` | La ayuda nunca revela secretos ni enumera accesos ajenos. |  |
| ★ [MCP](../../../rules/api-http.md) | Sí | 318-contrato · Conservar el catálogo compartido y contrastar permisos, errores y efectos por operación | `assistant-capabilities.json` | Un nuevo modelo no abre una herramienta ni modifica la identidad del canal. |  |
| ☆ [Por WhatsApp](../../../rules/permisos.md) | Sí | 317-chat · Ofrecer la modalidad de la versión vigente a un participante autorizado | `WhatsAppAssistantTurnService.cs` | Probar texto en ventana con Anthropic sin depender de Gemini. El teléfono solo no autoriza. |  |
| ☆ [Reportes](../../../rules/paginado-y-busqueda.md) | Sí | 317-reportes · Contabilizar únicamente la respuesta final | `IStructuredFormSource.cs` | Pausa y descarte no suman. Dos confirmaciones cuentan una vez. |  |

## 8. Por detrás

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ☆ [RabbitMQ](../../../rules/rabbitmq.md) | Sí | 321-cola · Reutilizar la salida de WhatsApp y revalidar al consumir | `WhatsAppFormSendService.cs` | Una entrega repetida no reenvía el Flow ni una plantilla retirada. |  |
| ☆ [Hangfire](../../../rules/trabajos-de-fondo.md) | No | No se crea trabajo periódico. Conciliar con el circuito de salida y recuperación vigente. |  |  |  |
| ☆ [Caché en Redis](../../../rules/cache.md) | Sí | 318-vigencia · Respetar invalidación de ajustes al rotar credenciales | `AssistantSettingsService.cs` | Una segunda réplica no reutiliza una clave revocada. |  |
| ☆ [Cuotas](../../../rules/cuotas.md) | Sí | 318-cupo · Aplicar límites de consumo y finalidad antes de invocar | `AssistantChannelModelPolicy.cs` | Sin saldo o capacidad no consumir ni cambiar de titular. |  |
| ☆ [Archivos](../../../rules/archivos.md) | Sí | 317-medios · Tras el texto, validar audio, fotos y documentos con la política común | `WhatsAppInboundService.cs` | Probar archivo ajeno y limpieza al descartar, excepto cuando el recibo siga incierto. |  |
| ☆ [Formularios](../../../rules/integrarse-con-lo-comun.md) | Sí | T6 · 317-publicación · Validar las cuatro modalidades al publicar | `FormPublicationPolicy.cs` | Solo conversación no genera Flow. Al republicar, revalidar antes de continuar. |  |
| ★ [Paneles de Plataforma, si hay trabajos](../../../rules/trabajos-de-fondo.md) | No | No se agregan trabajos. Mantener estado y consumo en las vistas existentes. |  |  |  |
| ★ [Registros](../../../rules/logs.md) | Sí | 318-registros · Correlacionar fallas por propósito sin prompts, documentos ni claves | `AssistantProviderIssueTests.cs` | Una excepción del proveedor devuelve motivo seguro. |  |
| ★ [Volumen y varias copias](../../../rules/rendimiento.md) | Sí | 859-bandeja · Medir el escenario existente con 50 operadores en entorno aislado | `bandeja.js` | Comparar lista, contador, detalle y errores con las metas de PERFIL. |  |

## 9. Código

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Capas](../../../rules/capas-y-flujo.md) | Sí | 317-capas · Mantener la publicación en Formularios y la salida en WhatsApp | `IStructuredFormSource.cs` | Compilar por módulo y comprobar las dependencias. |  |
| ★ [SOLID y responsabilidades](../../../rules/capas-y-flujo.md) | Sí | 318-responsabilidad · Separar selección, compatibilidad y transporte de cada proveedor | `AssistantModelCompatibilityPolicy.cs` | Una capacidad ausente bloquea solo su operación. |  |
| ★ [Patrones y piezas que ya existen](../../../rules/duplicacion.md) | Sí | T7 · 321-recuperación · Reusar el envío recuperable de KAN-667 | `WhatsAppFormSendService.cs` | Repetir con mismo identificador devuelve el resultado anterior. |  |
| ★ [Inyección de dependencias](../../../rules/capas-y-flujo.md) | Sí | 318-registro · Separar los adaptadores del Asistente de la conexión de OpenRouter compartida por puerto del núcleo | `AssistantModule.cs` | Probar con dobles que Soporte conserva su acceso autorizado al quitar el Asistente. |  |
| ☆ [Librería antes que código propio](../../../rules/duplicacion.md) | Sí | 318-adaptador · Contrastar el cliente disponible con los contratos requeridos antes de añadir dependencias | `AssistantProviderAdapterTests.cs` | Verificar cancelación, herramientas y costos con dobles. |  |

## 10. Cierre

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Pruebas que pueden fallar](../../../rules/tests.md) | Sí | 317-pruebas · Extender casos de envío y conversación indicados en la spec | `ChatsPage.test.tsx` | Incluir permiso revocado, recibo perdido y botón de otra versión. |  |
| ★ [Manual y documentación](../../../rules/documentacion.md) | Sí | 321-manual · Revisar guía de envío, configuración y carga al entregar cada cambio | `SendFormDialog.tsx` | Contrastar manual y operación efectiva antes de publicar. |  |
| ★ [Qué se le muestra a Ezequiel](../../../rules/tests.md) | Sí | T8 · 317-demostración · Mostrar selección de modelo, plantilla y corrección antes de guardar | `AssistantSettings.test.tsx` | Recorrido con datos ficticios y sin gasto real. Mostrar aparte el resultado de PERFIL. |  |
