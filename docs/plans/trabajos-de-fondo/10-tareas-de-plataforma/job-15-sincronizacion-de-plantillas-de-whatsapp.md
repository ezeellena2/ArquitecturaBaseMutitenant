# E10 · Job 15 · Sincronización de plantillas de WhatsApp

_Fecha de origen · 2026-12-18_

**Estado:** pendiente · Parte de JP4 del [plan de tareas de Plataforma](plan.md#jobs). La forma de trabajo, el contrato JP2, el front y las pruebas comunes están en el plan.

**Alternativa B aprobada, pendiente de implementación.** Conservar `whatsapp.template-sync` en Hangfire para conciliar con Meta una vez al día por defecto. En Plataforma permitir cambiar frecuencia, días, hora y zona, previsualizar, ejecutar manualmente con confirmación, desactivar y reactivar. Advertir que al apagarlo pueden faltar cambios externos. Mantener los webhooks, la actualización al conectar un número o abrir la pantalla y la recuperación por RabbitMQ.

## Defectos actuales

Están en el código y siguen pendientes. Se corrigen con la pasada diaria activa, antes de ofrecer la desactivación.

| Defecto | Hoy | Paso |
|---|---|---|
| Altas guardadas al final | `WhatsAppTemplateSyncService` junta las altas y las guarda al terminar el lote. Si el consumidor se corta (plazo de 3 minutos) o vence el tiempo de respuesta después de que Meta aceptó, la vuelta siguiente importa la plantilla como ajena (`IsUnowned`). Sigue figurando como faltante, y el POST se rechaza a diario con 2388024. `WhatsAppTemplateSyncTests` fija esa conducta. | 1 y 2 |
| Borrado por nombre | `WhatsAppTemplateClient.DeleteAsync` llama a `DELETE …/message_templates?name=` sin `hsm_id`. Meta documenta que el borrado por nombre abarca todos los idiomas de ese nombre en la cuenta. `ApplyRemovalAsync` también da de baja el estado local solo por nombre. Una prueba de `WhatsAppTemplateSyncTests` exige borrar por nombre un huérfano de la misma cuenta. | 3 |
| Nombres del sistema | `PlatformWhatsAppTemplateService.CreateAsync` solo revisa los nombres de Plataforma y no reserva los de `IWhatsAppSystemTemplates`. Un borrado por nombre puede eliminar una plantilla del sistema. | 1 |
| Listado incompleto | `WhatsAppTemplateClient.ListAsync` devuelve éxito al agotar `MaxPages = 50`, descarta en silencio los ítems inválidos y da la lista por completa ante un `next` sin cursor. La aplicación de la lista completa quita estados que siguen en Meta. | 2 |
| Credencial ilegible | `WhatsAppTemplateIssuer.SubmitAsync` usa `Unprotect` y responde 500 en vez de pedir reconexión. | 2 |
| Recuperación | `SyncWhatsAppTemplates` no declara `OnInterruption = Retry`. El disparador descarta el `Result` de `SyncOrganizationMissingAsync`, y las bajas fallidas solo se reintentan con la pasada diaria. No hay recuperación de faltantes de Plataforma ni al reactivar el módulo. | 2 |
| Ejecución manual | `ExclusiveCycle` de una hora en `WhatsAppTemplateSyncJob` rechazaría una ejecución manual cercana a la automática. | 4 |
| Documentación | `docs/operations/whatsapp-plantillas.md` decía «cada hora»; se corrigió a la frecuencia real. | — |

## Pasos

1. **Alta y baja por cuenta.** En ambos servicios de plantillas y `WhatsAppTemplateIssuer`, guardar antes de llamar a Meta la intención y el encargo transaccional por operación, ámbito (organización o Plataforma), cuenta, plantilla, idioma y versión. Guardar el resultado de cada alta en su propia transacción en cuanto Meta responde, no al final del lote. Unificar la reserva y el cierre del primer intento y las reentregas. Evitar que la sincronización diaria o manual duplique operaciones. Respetar las plantillas de sistema de solo lectura y rechazar en Plataforma los nombres que coinciden con ellas.
2. **Recuperación individual.** Usar la cola `whatsapp` para retomar solo operaciones pendientes, sin sondeos. Declarar `OnInterruption = Retry` y devolver al consumidor los fallos recuperables. Recuperar también las de Plataforma y al reactivar el módulo en `WhatsAppModuleActivationObserver`. Revalidar titularidad, conexión y vigencia. Acotar reintentos transitorios. Ante una credencial ilegible o inválida, usar `TryUnprotect`, pedir reconexión y no responder 500. Registrar rechazos definitivos. Ante una interrupción o resultado incierto, consultar a Meta antes de repetir. Ante un 2388024, adoptar la plantilla solo si existe una intención previa propia para esa cuenta, nombre e idioma; nunca por coincidencia de nombre. Un listado que agota las páginas, recibe ítems inválidos o trae `next` sin cursor es incompleto: se informa como fallo y no quita estados. Dejar en revisión lo ambiguo o agotado.
3. **Borrado seguro.** En `WhatsAppTemplateClient` borrar con `hsm_id` y nombre, también en el primer intento. Verificar cuenta, idioma, versión y propiedad al llamar a Meta y al aplicar la baja local. Nunca borrar solo por nombre ni adoptar coincidencias ajenas. Si falta el ID o cambió la identidad, conciliar o derivar a revisión. Ignorar órdenes antiguas tras recrear una plantilla. Invertir la prueba de `WhatsAppTemplateSyncTests` que hoy exige borrar un huérfano por nombre. Si una plantilla sin titularidad comprobada bloquea un nombre, dejarla en revisión manual con cuenta, idioma, ID y motivo. Un operador autorizado del ámbito verifica la titularidad y registra la resolución con fecha y motivo. Sin evidencia suficiente sigue bloqueada, sin adopción, borrado ni reintentos automáticos. La revisión no autoriza operar sobre una plantilla ajena.
4. **Cuentas y ejecución manual.** Al desconectar el último número de una cuenta, marcar sus estados para que una reconexión o un traspaso a otra organización no herede altas ni bajas pendientes ajenas. Es una hipótesis: se confirma con prueba antes de implementarla. Reemplazar `ExclusiveCycle` por la reserva común de JP4 antes de habilitar «Ejecutar ahora», para que la ejecución manual y la automática coincidentes produzcan un solo efecto.
5. **Cruce con difusiones.** Una plantilla en revisión o pausada en una cuenta hace fallar hoy a cada destinatario de una difusión en curso (`WhatsAppBroadcastDispatchService`). Lo resuelve [J12.4](../10-mensajeria/plan.md#job-12--difusiones-de-whatsapp) con la revalidación de plantilla antes del envío. Prueba compartida: con la plantilla recreada y pendiente, la difusión se pausa y retoma sin fallar destinatarios.
6. **Corte.** Conciliar pendientes históricos. Ampliar `WhatsAppTemplateSyncTests`, `WhatsAppTemplateClientTests` y `BackgroundCatalogTests`. Con el job apagado probar:
   - fallos parciales y totales;
   - caída tras la aceptación de Meta y respuesta perdida;
   - pérdida del broker y reentregas;
   - listado de 51 páginas y con cursor ausente;
   - credencial ilegible;
   - dos idiomas del mismo nombre, nombre reutilizado y alta recreada;
   - nombre del sistema en Plataforma;
   - plantilla ajena que bloquea el nombre, revisión sin permiso y resolución auditada. Comprobar cero solicitudes de borrado y cero adopciones por coincidencia.
   - reconexión de una cuenta;
   - dos organizaciones, Plataforma y réplicas.

   Verificar una sola operación efectiva, sin borrados ajenos ni consultas periódicas adicionales. Habilitar la desactivación solo cuando altas y bajas se recuperan por RabbitMQ con la conciliación diaria apagada. Mantener el job protegido hasta probar convivencia y reversión sin depender de la pasada diaria. Verificar en I1 el alcance de `DELETE` con `hsm_id` y la ventana para reutilizar el nombre de una plantilla borrada.
