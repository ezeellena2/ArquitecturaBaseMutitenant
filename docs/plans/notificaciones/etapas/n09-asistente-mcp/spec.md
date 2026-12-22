# N9 · Asistente y servidor MCP (spec)

_Consolidación · 2026-12-20 · Clave `n9-asistente-mcp`_

**Estado:** pendiente · [Plan de ejecución](plan.md) · [Programa de notificaciones](../../plan-maestro.md)

## Qué leer

1. [N8 · Catálogo de eventos, empresas y secuencias](../n08-secuencias/spec.md). Confirmar las capacidades usadas en K0.
2. Leer el [contrato común](../../contratos.md), las [decisiones aprobadas](../../plan-maestro.md#decisiones-y-alcance) y [orígenes e integraciones](../../../../features/notificaciones-integracion.md).
3. Fichas específicas para las tareas de esta etapa. [permisos](../../../../rules/permisos.md), [idempotencia](../../../../rules/idempotencia.md), [cuotas](../../../../rules/cuotas.md), [logs](../../../../rules/logs.md), [auditoria](../../../../rules/auditoria.md). Aplicar además las [reglas por frontera](../../verificacion.md).
4. Referencias verificadas en el árbol del proyecto. `Application/Services/Capabilities/CapabilityInvoker.cs`, `Api/Modules/Integrations/Mcp/Writers/RoleMcpWriter.cs`, `src/shared/assistant-actions/AssistantProposalDialog.tsx`. Las rutas de destino del plan se crean o adaptan durante la implementación.

5. [Reglas y avisos](../../reglas-y-avisos.md), [creación asistida](../../creacion-asistida.md) y [entrega programada](../../entrega-programada.md). Aplicar al alcance de N9 y a las funciones ya disponibles.

## Qué se construye

Consultar externamente, preparar borradores y solicitar ejecuciones de reglas ya aprobadas sin delegar poderes de administración.

La misma ejecución puede consultarse en la app y solicitarse desde un sistema externo con la autoridad correspondiente.

**Condición de seguridad.** La IA nunca guarda desde CapabilityReadOnlyScope. En app se revisa en el formulario ordinario. Una automatización autónoma se ejecuta en servicio de aplicación fuera de la lectura con el mandato previo. La clave de credencial no suplanta una identidad humana.

## Pantallas

**Alcance visual del 20/12 · [AV-09C](#aceptación-de-contrato) · F1–F3.** 45 y tarjeta de Inicio. Distinguir ayuda, propuesta editable, simulación, confirmación de creación, comprobante del borrador inactivo y relectura. Desde WhatsApp interno habilitado confirmar el alta sin recargar el formulario. Si hace falta prueba reforzada o todavía no está certificado, preservar la derivación a la app. En 46–47 separar las credenciales técnicas de la identidad personal, sin crear pantallas de Codex o Claude. [Criterio de Diseño](../../diseno/general.md#creación-asistida).

**[NA-Revision aprobada el 20/12/2026](../../diseno/general.md#inventario-visual-aprobado).** `variantes` con `NA-Asistente`. `avisos` con `NA-Crear`. Cada ID incluye su par `M-` en las cuatro marcas del inventario. En 45, la situación histórica de revisión en la app sigue como alternativa. Los pasos 44–54 de variantes muestran el alta asistida y sus restricciones.

**Presentación de base.** [V3D](../../diseno/n7-n9.md) aprobada el 17/12/2026 para 45–47 en Genérico, Nexobyte, Tower Travel y Del Sud. Pasos 10–12 de [escritorio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/1ee966e13ddaeb6496f835d62274a78fc01f605d/docs/design/recorridos/v3d-escritorio.json) y [celular](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/1ee966e13ddaeb6496f835d62274a78fc01f605d/docs/design/recorridos/v3d-telefono.json). Usar `V3D-Asistente`, `V3D-Mandato`, `V3D-Ejecucion` y sus pares con prefijo `M-` en el [manifiesto](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/1ee966e13ddaeb6496f835d62274a78fc01f605d/docs/design/estudio/V3D-Notificaciones/canvas.json). Las parejas originales conservan la trazabilidad funcional.

[Seguimiento de Diseño](../../diseno/general.md). [Versión aprobada del lienzo](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/6cbe1dc2b8893e86cc227e0f7927fb86b45ea7e3/docs/design/estudio/NT-Bandeja/canvas.json) (front `6cbe1dc2`). Recorridos de [escritorio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/6cbe1dc2b8893e86cc227e0f7927fb86b45ea7e3/docs/design/recorridos/avisos-n09-escritorio.json) y [teléfono](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/6cbe1dc2b8893e86cc227e0f7927fb86b45ea7e3/docs/design/recorridos/avisos-n09-telefono.json).

**Aprobación de producto del 16/12/2026.** Pantallas 45–47 en Genérico, Nexobyte, Tower Travel y Del Sud. Escritorio de 1440 × 900 y teléfono de 390 × 844. Incluye la vista principal y los casos alternativos del recorrido vinculado en cada tamaño. Quedan fuera las copias, otras marcas y revisiones posteriores. La implementación y las pruebas de aplicación siguen pendientes.

Pares aprobados en orden de recorrido · `NT-Asistente` / `M-NT-Asistente` · `NT-Integraciones` / `M-NT-Integraciones` · `NT-Ejecucion` / `M-NT-Ejecucion`.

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

Para crear desde una ficha con ID, el alta se abre desde su listado o editor y recibe la referencia al confirmar. En ningún caso se obtiene el acceso de la URL. Validar enlaces de retorno registrados. Si se pierde el permiso, salir sin conservar la carga en caché de otro perfil.

## Contrato

Cada fila define una operación. Leer acceso, tipos, cuota, 201, 202, concurrencia y control de integración con el [contrato común](../../contratos.md). Los campos seguidos de ? son opcionales. En una lectura, la tercera columna enumera filtros. En una escritura enumera el cuerpo. El permiso efectivo incluye siempre el del origen.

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

Aplicar el [contrato de creación asistida](../../creacion-asistida.md). El resumen confirmado vincula identidad, canal, alcance, revisión, operación y contenido. Consumirlo una vez mediante la misma operación del dueño. Releer por referencia tras un resultado incierto. La clave repetida con otro contenido produce conflicto. Si cambia la autorización, descartar la propuesta y ocultar el resultado. La continuidad en el portal no acredita el alta directa en WhatsApp.

### Errores propios

- `Notifications.Mandate.InvalidOperations` · 422 si el conjunto de operaciones no está admitido
- `Notifications.Execution.NotApproved` · 409 ante revisión obsoleta
- `Notifications.Execution.OutsideMandate` · 403 solo sobre recurso autorizado
- `Notifications.Execution.PayloadMismatch` · 409 para clave repetida con cambio
- `Notifications.Execution.InvalidFields` · 400 si se agrega audiencia o cuerpo.

**Execution.** La solicitud admite solo ruleId, revision, originRef y occurrenceRef. Resolver actor, mandato y empresa desde la autoridad. El recibo informa executionId y state. Revalidar la referencia incluso para repetir un recibo. Las herramientas publican una descripción limitada y ejemplos ficticios que nunca incluyen credenciales reales.

## Datos

Diccionario del [contrato común](../../contratos.md). Cada fila nueva incorpora los campos comunes de su clase y los campos particulares indicados. Las referencias entre destinos son escalares y carecen de FK física.

| Clase | Tabla | Columnas específicas y tipos | Restricción y acceso principal |
|---|---|---|---|
| T | `AutomationExecutionMandates` | `RuleId:g, Revision:i, ActorRef:g, Operations:j, ScopeRef:g, Purpose:k, Limit:i, ExpiresAtUtc:t, RevokedAtUtc:t?, ApprovalRef:g` | Índice actor, regla y revisión. Revocar por credencial e identidad |
| T | `AutomationExecutionRequests` | `MandateId:g, OccurrenceId:g, InputDigest:h, EffectKey:h, State:k, OperationRef:g, RequestedAtUtc:t` | Única clave causal y binding por actor. Conservar durante replay |
| T | `AutomationMandateUsage` | `MandateId:g, WindowStartUtc:t, Reserved:i, Consumed:i` | Única mandato y ventana. Bloquear al reservar incluso en múltiples réplicas |

**Despliegue y reversión.** Publicar primero lectura, después guardado de borradores y por último ejecución por mandato. Inicializar sin mandatos. Retirar descubrimiento y bloquear invocación directa al revocar, sin eliminar evidencia durable ni fingir el resultado del proveedor.

**Carga y aislamiento.** Descubrimiento por catálogo y permisos agrupados, filtros y límites del servidor, cuota integrationCall y sin esperar proveedores dentro del scope de lectura.

## Pasos

1. El Asistente responde preguntas sobre reglas, próximos disparos, causas seguras y costos estimados. Comparar efectos y alcance antes de confirmar. Para borradores aplicar AV-09C y la [excepción acotada](../../creacion-asistida.md). Para las demás órdenes mantener la ruta ordinaria de ADR 0068. Una solicitud de disparo no aporta destinatarios ni cuerpo. Solo selecciona regla vigente y referencia a un hecho comprobable. Un disparo autónomo requiere mandato humano previo y contrato explícito de ejecución. No ampliar las facultades del chat por interpretación de texto.

2. El servidor MCP lista por credencial las herramientas autorizadas y repite los controles al invocar, al reanudar una clave y al consultar el resultado. Admitir disparo sin intervención manual por una integración exclusivamente dentro del mandato aprobado. El motor vuelve al origen para verificar vigencia, audiencia y causalidad. Una nueva clave de transporte para el mismo hecho no crea un segundo efecto.

3. Diferenciar lectura privada, reporte agregado, gestión de borrador y ejecución de revisión. Registro sin identidad humana para Integraciones. Sin herramienta de aprobación, reenviar inciertos, autorizar contactos, cambiar mínimos o sustituir cuenta. Documentar ejemplos exitosos y errores seguros en el inventario MCP.

### Orden de implementación

El [plan de N9](plan.md#back) asigna archivos y pruebas por tarea. Después de K1, el orden del back comienza en `Domain/Automations/ExecutionMandate.cs` y termina la parte específica en `Application/Modules/Automations/Services/AutomationExecutionReadSource.cs`. El front trabaja sobre el contrato aprobado y sus datos de prueba, con los estados de la tabla de pantallas. El registro y la verificación de cada escena figuran en [Front](plan.md#front).

## Acciones del asistente

NT-Ejecucion declara executions.create por la ruta ordinaria y binding durable. org_automation_execution y dataset automation_execution_totals por origen, estado y período. El servidor separa tools/list, descubrimiento y tools/call. Ejemplos en la ficha de MCP sin exponer credenciales. Revocar, aprobar y ampliar mandato son exclusivamente humanos.

El código de la última columna enlaza cada guardado con su propio contrato. `A` permite propuesta de la aplicación. `W` suma writer sólo para el recurso y el estado autorizados. `H` reserva la acción a una persona, `P` a Plataforma, `L` indica consulta sin efectos y `T` un borde técnico. Los GET no se publican automáticamente como herramientas. Aplicar la [matriz de exposición](../../contratos.md#asistente-reportes-y-mcp).

## Aceptación de contrato

### AV-09A · Operaciones delegadas

operations admite exclusivamente [read] o [read, execute]. Una entrada desconocida, vacía, repetida o execute aislado da 422. La identidad autenticada debe corresponder al actor aprobado. Intersectar permisos de la credencial, mandato, ámbito, origen y revisión al descubrir, invocar, reintentar y leer. Reservar cupo por mandato y ventana de forma atómica. El receptor recupera por identidad de hecho. La reserva no sustituye la autorización.

**Prueba.** Crear «Solo consulta» en la 46 y llamar directamente al disparo. Autorizar ejecución con otra revisión y disputar el último cupo desde dos réplicas. Revocar antes de repetir la clave y probar una ampliación de público.

**Variante de escala.** A conserva caché caliente sin Redis y B sigue conectada. Revocar en B y repetir desde A con la clave previa. En otra corrida disputar una unidad con hechos distintos y mandato vigente. El arbitraje durable de la autoridad del mandato impide reservar y cobrar dos veces, incluso al cambiar de primario. No confiar en la exclusión local. Ver [prueba transversal](../../revision-transversal.md).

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

N8 y KAN-341. Inventariar por etapa las capacidades, acciones, reports, excepciones humanas y contratos vigentes. Confirmar el actor de integración y las restricciones de ADR 0064, 0068 y 0074.

## Decisiones tomadas

Lectura, propuesta y ejecución autorizada por credencial con mandato vigente, mismo efecto aunque cambie la clave externa.

Trazabilidad de los criterios en la [matriz de correcciones](../../trazabilidad.md). NOT-002, NOT-004, NOT-005, NOT-020, NOT-030, NOT-035, NOT-049.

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

## Requisitos previos

K0 confirma el inventario de fuentes, destino y módulos. Diseño coteja las escenas con la versión aprobada. K1 publica el contrato y sus ejemplos. En [verificación](../../verificacion.md) se distingue lo que requiere proveedor o dispositivo real.
