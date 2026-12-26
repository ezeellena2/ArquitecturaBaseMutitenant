# N9 · Asistente y servidor MCP (spec)

**Estado:** pendiente · escrita el 20/12/2026. Se rehace contra el código cuando le toque · [plan](plan.md) · [spec del área](../../spec.md)

**Espera de verdad:** [N4](../n04-politicas/plan.md), por la regla aprobada. **Queda en dejar que un sistema externo dispare una regla:** sus lecturas, borradores y ayuda salen con cada etapa ([canales](../../spec-parte-canales.md)).

## Qué leer

1. [Spec del área](../../spec.md), [canales](../../spec-parte-canales.md) y [decisiones](../../spec-parte-decisiones.md).
2. **Fichas:** [permisos](../../../../rules/permisos.md), [idempotencia](../../../../rules/idempotencia.md), [cuotas](../../../../rules/cuotas.md), [logs](../../../../rules/logs.md), [auditoria](../../../../rules/auditoria.md).
3. **Código:** `Application/Services/Capabilities/CapabilityInvoker.cs`, `Api/Modules/Integrations/Mcp/Writers/RoleMcpWriter.cs`, `src/shared/assistant-actions/AssistantProposalDialog.tsx`.

## Qué se construye

Consultar externamente, preparar borradores y solicitar ejecuciones de reglas ya aprobadas sin delegar poderes de administración.

La misma ejecución puede consultarse en la app y solicitarse desde un sistema externo con la autoridad correspondiente.

**Condición de seguridad.** La IA nunca guarda desde CapabilityReadOnlyScope. En app se revisa en el formulario ordinario. Una automatización autónoma se ejecuta en servicio de aplicación fuera de la lectura con el mandato previo. La clave de credencial no suplanta una identidad humana.

## Pantallas

**Alcance visual del 20/12 · [AV-09C](#aceptación-de-contrato) · F1–F3.** 45 y tarjeta de Inicio. Distinguir ayuda, propuesta editable, simulación, confirmación de creación, comprobante del borrador inactivo y relectura. Desde WhatsApp interno habilitado confirmar el alta sin recargar el formulario. Si hace falta prueba reforzada o todavía no está certificado, preservar la derivación a la app. En 46–47 separar las credenciales técnicas de la identidad personal, sin crear pantallas de Codex o Claude.

**Ajustes aprobados el 20/12/2026.** `variantes` con `NA-Asistente`. `avisos` con `NA-Crear`. En 45, la situación histórica de revisión en la app sigue como alternativa. Los pasos 44–54 de variantes muestran el alta asistida y sus restricciones.

**Base aprobada el 17/12/2026:** `V3D-Asistente`, `V3D-Mandato`, `V3D-Ejecucion` y sus pares `M-`. Pasos y versión compacta, en [diseño](../../diseno.md).

| Escena | Entrada, campos y acción | Estado alternativo y móvil |
|---|---|---|
| `NT-Asistente` | Chat → tarjeta. Mostrar qué se entendió, origen, alcance, cambios, costo y permisos faltantes. Abrir la pantalla ordinaria para las acciones reservadas. En WhatsApp interno permitir confirmar el alta del borrador con las garantías de AV-09C. Derivar la prueba reforzada a la app. | En móvil regresar al chat tras cancelar. Una referencia ambigua exige elegir entre opciones autorizadas. No sustituir una autorización vencida con texto del modelo. |
| `NT-Integraciones` | Desde una regla aprobada elegir credencial vigente, operaciones, finalidad, alcance, vencimiento y máximo. Mostrar qué puede consultar o disparar, aprobar o revocar con prueba y motivo. | En móvil mostrar límites antes de confirmar. Una credencial revocada aparece inactiva. No mostrar claves ni permitir que una integración apruebe su mandato. |
| `NT-Ejecucion` | Consultar una ejecución por referencia. Ver causa, revisión, ámbito autorizado, fecha y estado. Solicitar disparo de una regla aprobada sobre un hecho existente. | En teléfono repetir una solicitud perdida devuelve el mismo recibo. Sin mandato o revisión válida no se ofrecen destinatarios alternativos. |

### Navegación propuesta

| Referencia | Ruta o anfitrión | Componente de la tarea |
|---|---|---|
| `NT-Asistente` | Tarjeta del Asistente | `F1` · `AutomationProposal.tsx` |
| `NT-Integraciones` | `/automatizaciones/reglas/{id}/mandatos` | `F2` · `ExecutionMandatesPage.tsx` |
| `NT-Ejecucion` | `/automatizaciones/ejecuciones/{id}` | `F3` · `ExecutionRequestsPage.tsx` |

## Contrato

| Método y ruta | Acceso y permiso | Entrada | Respuesta | Borde |
|---|---|---|---|---|
| `GET /api/organization/automations/capabilities` | B+ · `automations.read` | `operation?, scope?` | 200 capacidades habilitadas y motivos seguros | `GET` |
| `GET /api/organization/automations/rules/{id}/mandates` | B+ · `automations.read` | `page` | 200 mandatos sin secretos | `GET` |
| `GET /api/organization/automations/mandates/{id}` | B+ · `automations.read` | — | 200 estado, operations, límites y version sin secretos | `GET` |
| `POST /api/organization/automations/rules/{id}/mandates` | B+ · `automations.approve` | `revision, actorRef, operations, scope, purpose, limit, expiresAtUtc, approvalRef` | 201 mandato | `H` |
| `POST /api/organization/automations/mandates/{id}/revoke` | B+ · `automations.approve` | `reason, version` | 200 versión revocada | `H` |
| `POST /api/organization/automations/executions` | B+ · `automations.execute` | `ruleId, revision, originRef, occurrenceRef` | 202 executionId,state | `W executions.create@1` |
| `GET /api/organization/automations/executions/{id}` | B+ · `automations.read` | — | 200 state,revision,reason?,updatedAtUtc | `GET` |
| `POST /mcp` | M · `integrationCall` | `contrato MCP existente` | respuesta de la herramienta autorizada | `T` |

### Confirmación multicanal

Aplicar el [contrato de creación asistida](../../spec-parte-canales.md). El resumen confirmado vincula identidad, canal, alcance, revisión, operación y contenido. Consumirlo una vez mediante la misma operación del dueño. Releer por referencia tras un resultado incierto. La clave repetida con otro contenido produce conflicto. Si cambia la autorización, descartar la propuesta y ocultar el resultado. La continuidad en el portal no acredita el alta directa en WhatsApp.

### Errores propios

- `Notifications.Mandate.InvalidOperations` · 422 si el conjunto de operaciones no está admitido
- `Notifications.Execution.NotApproved` · 409 ante revisión obsoleta
- `Notifications.Execution.OutsideMandate` · 403 solo sobre recurso autorizado
- `Notifications.Execution.PayloadMismatch` · 409 para clave repetida con cambio
- `Notifications.Execution.InvalidFields` · 400 si se agrega audiencia o cuerpo.

**Execution.** La solicitud admite solo ruleId, revision, originRef y occurrenceRef. Resolver actor, mandato y empresa desde la autoridad. El recibo informa executionId y state. Revalidar la referencia incluso para repetir un recibo. Las herramientas publican una descripción limitada y ejemplos ficticios que nunca incluyen credenciales reales.

## Datos

| Clase | Tabla | Columnas específicas y tipos | Restricción y acceso principal |
|---|---|---|---|
| T | `AutomationExecutionMandates` | `RuleId:g, Revision:i, ActorRef:g, Operations:j, ScopeRef:g, Purpose:k, Limit:i, ExpiresAtUtc:t, RevokedAtUtc:t?, ApprovalRef:g` | Índice actor, regla y revisión. Revocar por credencial e identidad |
| T | `AutomationExecutionRequests` | `MandateId:g, OccurrenceId:g, InputDigest:h, EffectKey:h, State:k, OperationRef:g, RequestedAtUtc:t` | Única clave causal y binding por actor. Conservar durante replay |
| T | `AutomationMandateUsage` | `MandateId:g, WindowStartUtc:t, Reserved:i, Consumed:i` | Única mandato y ventana. Bloquear al reservar incluso en múltiples réplicas |

**Despliegue y reversión.** Publicar primero lectura, después guardado de borradores y por último ejecución por mandato. Inicializar sin mandatos. Retirar descubrimiento y bloquear invocación directa al revocar, sin eliminar evidencia durable ni fingir el resultado del proveedor.

**Carga y aislamiento.** Descubrimiento por catálogo y permisos agrupados, filtros y límites del servidor, cuota integrationCall y sin esperar proveedores dentro del scope de lectura.

## Pasos

1. El Asistente responde preguntas sobre reglas, próximos disparos, causas seguras y costos estimados. Comparar efectos y alcance antes de confirmar. Para borradores aplicar AV-09C y la [excepción acotada](../../spec-parte-canales.md). Para las demás órdenes mantener la ruta ordinaria de ADR 0068. Una solicitud de disparo no aporta destinatarios ni cuerpo. Solo selecciona regla vigente y referencia a un hecho comprobable. Un disparo autónomo requiere mandato humano previo y contrato explícito de ejecución. No ampliar las facultades del chat por interpretación de texto.

2. El servidor MCP lista por credencial las herramientas autorizadas y repite los controles al invocar, al reanudar una clave y al consultar el resultado. Admitir disparo sin intervención manual por una integración exclusivamente dentro del mandato aprobado. El motor vuelve al origen para verificar vigencia, audiencia y causalidad. Una nueva clave de transporte para el mismo hecho no crea un segundo efecto.

3. Diferenciar lectura privada, reporte agregado, gestión de borrador y ejecución de revisión. Registro sin identidad humana para Integraciones. Sin herramienta de aprobación, reenviar inciertos, autorizar contactos, cambiar mínimos o sustituir cuenta. Documentar ejemplos exitosos y errores seguros en el inventario MCP.

## Acciones del asistente

La [matriz completa](../../spec-parte-canales.md#matriz-por-operación) está en Canales.

NT-Ejecucion declara executions.create por la ruta ordinaria y binding durable. org_automation_execution y dataset automation_execution_totals por origen, estado y período. El servidor separa tools/list, descubrimiento y tools/call. Ejemplos en la ficha de MCP sin exponer credenciales. Revocar, aprobar y ampliar mandato son exclusivamente humanos.

## Aceptación de contrato

### AV-09A · Operaciones delegadas

operations admite exclusivamente [read] o [read, execute]. Una entrada desconocida, vacía, repetida o execute aislado da 422. La identidad autenticada debe corresponder al actor aprobado. Intersectar permisos de la credencial, mandato, ámbito, origen y revisión al descubrir, invocar, reintentar y leer. Reservar cupo por mandato y ventana de forma atómica. El receptor recupera por identidad de hecho. La reserva no sustituye la autorización.

**Prueba.** Crear «Solo consulta» en la 46 y llamar directamente al disparo. Autorizar ejecución con otra revisión y disputar el último cupo desde dos réplicas. Revocar antes de repetir la clave y probar una ampliación de público.

**Variante de escala.** A conserva caché caliente sin Redis y B sigue conectada. Revocar en B y repetir desde A con la clave previa. En otra corrida disputar una unidad con hechos distintos y mandato vigente. El arbitraje durable de la autoridad del mandato impide reservar y cobrar dos veces, incluso al cambiar de primario. No confiar en la exclusión local: si falla Redis, `RedisExclusiveSlots` cae a una que no cubre a las otras copias. Es el caso 7 de [los del cierre](../n12-operacion/spec-parte-guardia-e-incidencias.md#los-nueve-casos-del-cierre).

**Resultado exigido.** Con lectura no se descubre ni se ejecuta la escritura. Una sola reserva se consume por efecto. Sin mandato vigente no se devuelve el cuerpo privado anterior. Ningún parámetro externo modifica público o contenido. Ampliar exige nueva decisión humana.

### AV-09B · Recurso creado y lectura segura

El 201 de mandato señala el detalle singular de mandato mediante Location. Exigir lectura y pertenencia al recurso al seguirlo. El actor humano que gestiona requiere lectura además de aprobación. Una persona autorizada ve el estado revocado sin credenciales. Una credencial de ejecución nunca gestiona ese recurso.

**Prueba.** Seguir Location como administrador autorizado, otro miembro sin permiso y otra organización. Revocar, repetir desde la integración y consultar desde la administración.

**Resultado exigido.** 200 con límites y acciones efectivas sin secretos para el autorizado. 403 al miembro sin permiso, 404 al ámbito ajeno. Tras revocar se conserva evidencia administrativa sin facultad de disparo.

### AV-09C · Creación real en cada canal

Completar en cada entrada habilitada el recorrido de ayuda, sugerencia, ajuste, confirmación explícita, alta y relectura. Separar creación de borrador, aprobación y ejecución. La evidencia pertenece a la cuenta, acceso, canal, versión y propuesta de uso único.

**Prueba y resultado exigido.** Desde Inicio, WhatsApp interno y cada cliente MCP personal autorizado crear una regla y un aviso puntual. Recuperar la misma referencia tras pérdida de respuesta. Probar audio ambiguo, instrucciones incrustadas en datos, replay, otra empresa, vínculo vencido y revocación al entregar. Cero efectos indebidos.

**Comprobación visual.** Probar texto, voz ambigua, cancelación, respuesta perdida, confirmación repetida y revocación en cada entrada admitida. Acreditar por separado la relectura del mismo objeto en Asistente, WhatsApp interno, Codex y Claude. Crear no activa ni envía.

## Qué verificar al arrancar

Qué capacidades dejó cada etapa, qué actor usa una credencial y los límites de ADR 0064, 0068 y 0074.

## Decisiones tomadas

Lectura, propuesta y ejecución autorizada por credencial con mandato vigente, mismo efecto aunque cambie la clave externa.

Puntos de las [revisiones](../../spec-parte-decisiones.md): NOT-002, NOT-004, NOT-005, NOT-020, NOT-030, NOT-035, NOT-049.

## Fuera de esta etapa

Aprobar mediante una credencial o usar el chat como canal para transferir datos internos a un tercero.

## Cómo se cierra

Consultar con credencial de Delta y revocarla entre listado y llamada. Repetir solicitud tras perder respuesta. Cambiar el público por argumento extra y rechazar. Validar el reporte sin dimensión empresarial explícita y AV-09C por canal habilitado. En K0 comprobar P1/P4/P5 y la enmienda de ADR 0068 antes del alta directa en WhatsApp interno. Probar borrador inactivo único tras confirmación, rechazo ante ambigüedad o reenvío y relectura desde Asistente, WhatsApp y MCP personal autorizado. Conservar el enlace al portal mientras falte habilitación y dejar el canal pendiente, sin acreditar acceso directo ni suplirlo con credenciales técnicas.

| Dado | Cuando | Entonces |
|---|---|---|
| Credencial de Delta ve una herramienta | Revocarla antes de invocar | Lista actualizada y llamada directa denegada |
| Hecho ya aceptado | Repetir con otra clave y luego alterar el cuerpo | Un efecto y rechazo del intento de cambio |
| Asistente de WhatsApp | Solicitar ampliar la campaña a una nueva región | Propuesta para revisar en la app sin activar ni modificar el corte |
| Mandato con una unidad disponible | Dos réplicas reciben hechos distintos | Solo una reserva y la otra queda limitada |
