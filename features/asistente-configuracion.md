---
title: "Configuración y topes"
icon: "sliders-horizontal"
description: "Las claves, los modelos y cuánto se puede gastar."
---

<Tip>¿Querés usar o probar esta función? [Ver el manual](/manual/asistente/configurar) · [Recorridos de QA](/manual/pruebas/index)</Tip>

Cuándo el asistente está configurado, las dos claves, el catálogo de modelos, el cupo diario, los topes del mes, sus avisos y la pantalla de uso. Lo común del módulo (accesos, rutas y errores) está en el [resumen](/features/asistente).

## Estado y configuración

**Cómo se prende el Asistente en una organización, según la clave que elija:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["La organización guarda la configuración"] -->|"Clave de Plataforma"| B["Usa la clave y los topes de Plataforma"]
  A -->|"Clave propia"| C["Plataforma lo permite y hay un Dueño con correo verificado"]
  C -->|"Se cumple"| D["Se prueba la clave nueva y se guarda cifrada"]
  B --> E["Queda configurado si hay clave y un modelo que sirva"]
  D --> E
```

- **Funcionamiento de Plataforma:** `/plataforma/asistente/configuracion?tab=operations` administra modelos por tarea, clave y modelo de transcripción y ajustes avanzados de duración y subidas. `GET/PUT /api/platform/assistant/operations` exige `platform.assistant.configure`. Guardar exige motivo y revisión; una revisión vieja da 409. La política queda en `AssistantPlatformSettings.Operations`; la clave de transcripción tiene un propósito de Data Protection independiente y nunca sale por HTTP.
- **Motivo de voz.** Antes de cambiar la clave, el escritor contrasta el motivo con la candidata, la de arranque y la guardada bajo bloqueo. Si contiene una de esas claves completas o la guardada resulta ilegible, el evento de seguridad usa un motivo fijo. Así se puede recuperar la configuración sin registrar el texto libre. La prueba unitaria `AssistantOperationsTests` comprueba el evento que recibe el repositorio según la [regla de auditoría](/rules/auditoria).
- **Aplicación de cambios:** cada pedido o fase de trabajo lee una instantánea de PostgreSQL dentro de su alcance. La llamada al proveedor y la subida ya iniciadas conservan sus parámetros; los siguientes pasos revalidan modelo, clave y permisos vigentes. Los plazos de turnos admitidos quedan sellados. La cola de subidas conserva reservas y espera existentes al bajar capacidad; un pedido atrasado no puede reponer límites de una revisión anterior.
- **Modelo heredado:** una tarea sin excepción usa el modelo de la organización B2B o, si no hay configuración propia, el predeterminado de Plataforma, incluso antes del primer guardado de Funcionamiento. Se revalidan compatibilidad, permisos, clave y presupuesto; no se elige silenciosamente otro modelo. Los valores de arranque de tareas existentes siguen siendo respaldo hasta guardar una política. Quitar la clave de transcripción desde pantalla impide reactivarla mediante el respaldo de arranque. Reservas, renovaciones, cierre, latidos y gracia de adjuntos son valores internos.

- **Clave de transcripción ilegible:** el intento falla con `Assistant.Provider.KeyUnreadable` sin llamar al proveedor, se cierra y devuelve su reserva. `isSpeechKeyUnreadable` la señala en la lectura para que la pantalla pida reemplazarla. Guardar una clave no la prueba, pero se rechaza la que no puede viajar en el encabezado. Si OpenAI rechaza la clave o no tiene cupo, el audio falla sin cobrarle a la organización.
- **Modelos de transcripción:** solo los que informan su consumo en tokens (`gpt-4o-transcribe`, `gpt-4o-mini-transcribe`), lo único que se sabe cobrar.
- **Sin evaluar:** `evaluated*ModelId` dice qué modelo pasó los casos de evaluación de cada tarea (los de la configuración de arranque). La pantalla marca los demás como «Sin evaluar» y deja elegirlos.
- **Armar por WhatsApp** usa el modelo de «Conversaciones de WhatsApp», no el de «Preparar formularios y catálogos».
- **Esperas:** `turnTimeoutSeconds` (30 a 900) limita también la transcripción de un audio y las pruebas del asistente de WhatsApp; en WhatsApp, cada respuesta o audio tiene además el tope de 5 minutos de su cola; `providerTimeoutSeconds` (5 a 300), cada llamada al modelo. Los transportes HTTP esperan más que esos máximos, así no cortan antes.
- **Un solo formulario:** en Plataforma, General, Modelos permitidos, Topes y WhatsApp y retención comparten versión y guardado (`?tab=`); Funcionamiento y Catálogo se guardan aparte.

- **`configured`** exige clave, un modelo activo compatible con el esfuerzo y, con la clave propia, la política y un Dueño con correo verificado. Sin eso, el chat responde `Assistant.Settings.NotConfigured` y las consultas rápidas siguen andando. `canConfigure` mide su propio permiso. Leer el estado no acepta el aviso ni crea períodos.
- **Dos claves por organización** (`mode`): `PlatformKey` paga Plataforma con sus topes; `OwnKey` usa la clave de Anthropic de la organización, si su política lo permite (`Assistant.Settings.OwnKeyNotAllowed`), y entonces la organización fija sus topes. Con la de Plataforma, tocar los topes da `Assistant.Settings.PlatformLimitsReadOnly`. Guardar `OwnKey` exige un Dueño activo con correo verificado (`Assistant.Settings.AlertRecipientRequired`), porque a él van los avisos del tope.
- **La clave** es de solo escritura: entra con `keyAction: replace` y las respuestas dan solo `hasKey` y `maskedKeySuffix` (los últimos 4). Se guarda cifrada con el anillo de claves de IA (`AiKeyRingControl`, [ADR 0065](/decisions/0065-contenido-del-chat-cifrado)); los pedidos con secretos o texto tienen el `ToString` redactado.
- **Plataforma** fija el modelo por defecto, los modelos que pueden elegir las organizaciones, el esfuerzo, el cupo diario por persona, el tope mensual por organización y el de todas las personas (solo USD), si las personas pueden usarlo, la retención, las consultas a la vez y los máximos del asistente de WhatsApp. Los valores de entrada están en `AssistantFeature`, `AssistantTurnPlaces` y `AssistantAgentLimits`.
- **El catálogo de modelos** (`AssistantModelPrice` con `ModelTechnical`) se edita en la base, sin reinicio: precios por millón, capacidades, esfuerzos, límites de tokens y tarifas de caché. Se ofrece para el chat un modelo Anthropic activo con texto, herramientas y pensamiento adaptativo que entre en los límites técnicos del turno (`AssistantTechnicalLimits`); el resto se guarda sin ofrecerse. Cada turno sella su modelo y sus precios: editarlos no recalcula lo consumido ([ADR 0051](/decisions/0051-precision-tecnica-de-costos-ia)).

## Cupos, topes y uso

**Qué pasa cuando una consulta llega al tope del día o del mes:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Una persona manda una consulta"] --> B["Se mira su cupo del día"]
  B -->|"Se agotó"| C["Se rechaza (429) hasta que se libere cupo"]
  B -->|"Queda cupo"| D["Se mira el tope del mes"]
  D -->|"No alcanza"| E["Se rechaza (429) hasta que cambie el mes o suba el tope"]
  D -->|"Alcanza"| F["Se reserva y la consulta sigue"]
```

**Cuándo sale un aviso del tope del mes:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Se anota el costo de una consulta"] -->|"Llega al 80 % o al 100 %"| B["Se crea el aviso, una vez en el mes por cada marca"]
  B --> C["Se busca quién lo reciba"]
  C -->|"Hay quién"| D["Sale por correo: a los Dueños o a soporte"]
  C -->|"No hay nadie"| E["Queda pendiente"]
  E -->|"Se habilita alguien"| C
  E -->|"Termina el mes"| F["Vence sin enviarse"]
```

- **El cupo diario** es por persona y organización, también con la clave de Plataforma: una persona en dos organizaciones tiene dos cupos. Corta a la medianoche de la zona de la organización o, fuera de una, de la zona del perfil (`AssistantQuotaDayResolver`). **Cambiar la zona no abre otro cupo:** cada fila guarda cuándo termina su día (`ExpiresAtUtc`), y cuentan juntas la fecha que corre y las que todavía no terminaron donde se contaron. La admisión, la subida, el estado y la pantalla de uso usan la misma suma (`Tally`), y `dailyResetAtUtc` es la hora en que entra la próxima consulta, que puede no ser la próxima medianoche. Al agotarse: 429 `Assistant.Limit.DailyReached` con `dailyLimit`, `dailyResetAtUtc` y `Retry-After`. El estado da `remainingMessages` solo cuando quedan 10 o menos.
- **El tope mensual** es de la organización y de la clave que paga, por su mes lógico (`AssistantBudgetMonth`): 429 `Assistant.Limit.MonthlyReached`. El tope de Personas es uno solo para el espacio personal de todas las cuentas, por mes UTC, contado bajo un lock global: 429 `Assistant.Limit.PersonalMonthlyReached`, sin montos.
- **Qué cuenta:** lo intentado cuenta aunque termine incierto; el cupo vuelve solo si el turno venció sin reservar un paso con el proveedor. Antes de leer el cuerpo de una subida se miran el cupo y el tope.
- **El progreso del mes** (`monthlyBudgetProgress`) sale del costo confirmado y del presupuesto de la misma clave en una sola lectura; la persona no ve los montos globales (`monthlyUsedCost` es `null` en el acceso personal).
- **Avisos del tope** (`AssistantBudgetAlerts`, por outbox): al 80 % y al 100 %, una vez por organización, clave y mes. Con la clave propia van a los Dueños con correo verificado; con la de Plataforma y el de Personas, al correo de soporte. Son seis correos con el armado común de avisos (`AssistantBudgetAlertNoticeBuilder`), con montos y fechas de `DisplayFormatter` y un botón a «Ver el uso» o «Revisar configuración».
- **El aviso sin quién lo reciba** queda pendiente hasta el cambio que habilita a alguien, y nadie lo busca por reloj. Ese cambio deja un `RecheckAssistantBudgetAlerts` en su misma transacción (`AssistantBudgetRecipientObserver`): un correo verificado, una cuenta, una membresía o una organización que vuelve a estar activa (también la que gestiona el correo), un rol nuevo, el correo de soporte o el módulo prendido. La señal reparte de a 100 y cada aviso se toma con el bloqueo de su mes, así que uno que falla no frena a los demás. Si nadie puede recibirlo, espera el próximo cambio; al cerrar el mes se vence. Al arrancar una copia se retoman los que hayan quedado sin señal.
- **Un aviso trabado:** después de un día de reintentos queda en `failed.work`, con el efecto en `failed` y su registro. Todavía no está decidido dónde lo ve una persona.
- **Uso** (`IAssistantUsageService`) lee el registro técnico de operaciones completadas: una consulta por operación, con sus llamadas y su título, y conserva el costo después de borrar el contenido. Empresa agrupa por día o por persona; Plataforma, por organización y clave, más un renglón para Personas y otro para Operadores, sin nombres globales ni contenido. No exige `assistant.use`, aviso, clave ni modelo, y no escribe.

---

*Revisado el 24/12/2026.*
