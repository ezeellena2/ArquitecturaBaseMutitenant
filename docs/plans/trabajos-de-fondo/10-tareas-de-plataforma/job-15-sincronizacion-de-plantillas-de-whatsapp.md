# E10 · Job 15 · Sincronización de plantillas de WhatsApp

_Fecha de origen · 2026-12-18_

**Estado:** pendiente · Parte de JP4 del [plan de tareas de Plataforma](plan.md#jobs). La forma de trabajo, el contrato JP2, el front y las pruebas comunes están en el plan.

**Alternativa B aprobada, pendiente de implementación.** Conservar `whatsapp.template-sync` en Hangfire para conciliar con Meta una vez al día por defecto. En Plataforma permitir cambiar frecuencia, días, hora y zona, previsualizar, ejecutar manualmente con confirmación, desactivar y reactivar. Advertir que al apagarlo pueden faltar cambios externos. Mantener los webhooks, la actualización al conectar un número o abrir la pantalla y la recuperación por RabbitMQ.

## Qué dispara cada cambio

Cada alta y cada baja deja su aviso por RabbitMQ y se retoma sola durante un día, con esperas que se duplican hasta una hora. Cada aviso retoma solo su operación: uno que se rinde no deja en revisión a las demás de la cuenta, y uno general, como el de abrir la pantalla, no deja ninguna. El aviso general insiste solo cinco minutos: cada apertura de la pantalla deja otro. La pasada diaria concilia lo que Meta cambió por fuera y lo que se rindió. No entra a las organizaciones con WhatsApp apagado.

**Si la toma una copia que no puede hacerla,** porque tiene `WhatsApp:ProcessInboundInBackground` apagado o su anillo de claves no coincide, no le pregunta a Meta. Deja una advertencia en el registro con el motivo y un aviso general en la cola por cada cuenta pendiente, que toma una copia habilitada. Buscar lo pendiente no abre ninguna clave. Si ninguna copia está habilitada, los avisos esperan ahí.

Una plantilla es de la cuenta y de su dueño, no del número. La termina cualquier número de la cuenta que todavía sirva: primero uno conectado y último el que hay que reconectar. El que la toma queda a cargo. Si deja de servir con el pedido en curso, sigue otro de la cuenta, y lo que Meta haya confirmado vale igual. Un token rechazado no termina el aviso si queda otro número.

## Defecto actual

Se corrige con la pasada diaria activa, antes de ofrecer la desactivación. Una plantilla que queda en revisión (`ReviewReason`: nombre tomado, titularidad sin comprobar, reintentos agotados) no se ve en ninguna pantalla ni se puede resolver. Queda bloqueada. La que frenó desconectar la cuenta se destraba cuando la reconecta la misma organización, salvo que la plantilla ya no esté en la app. Lo resuelve el paso 2.

## Pasos

1. **Reintentos de un día.** Hecho el 26/12/2026 (`BackgroundCatalogTests`), igual que terminar una plantilla por cualquier número de su cuenta (`WhatsAppTemplateSyncTests`).
2. **Revisión manual.** Mostrar las plantillas en revisión con cuenta, idioma, ID y motivo. Un operador autorizado del ámbito verifica la titularidad y registra la resolución con fecha y motivo. Sin evidencia suficiente sigue bloqueada, sin adopción, borrado ni reintentos automáticos. La revisión no autoriza operar sobre una plantilla ajena.
3. **Ejecución manual.** Ya se puede correr cerca de la automática: el bloqueo de cada trabajo evita que se crucen, y si igual se cruzan, la reserva de cada operación deja un solo pedido en Meta (`WhatsAppTemplateSyncTests`). Falta la reserva común de JP4 para informar el resultado del pedido.
4. **Cruce con difusiones.** Una plantilla que Meta rechaza, pausa o da de baja en una cuenta hace fallar hoy a cada destinatario pendiente de una difusión en curso (`WhatsAppBroadcastChannelResolver`). Con la plantilla en revisión de Meta, la difusión queda en pausa. El [trabajo 12](job-12-difusiones-de-whatsapp.md) no lo cambió: ahora solo se entera en el momento. Que se pause y se retome sin fallar destinatarios es otra decisión, que no está tomada.
5. **Corte.** Conciliar pendientes históricos. Ampliar `WhatsAppTemplateSyncTests`, `WhatsAppTemplateClientTests` y `BackgroundCatalogTests`. Con el job apagado probar:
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
