---
title: "Lecturas y acciones"
icon: "wand"
description: "Qué puede leer y qué cambios puede preparar."
---

<Tip>¿Querés usar o probar esta función? [Ver el manual](/manual/asistente/acciones) · [Recorridos de QA](/manual/pruebas/index)</Tip>

Lo que el chat del Inicio puede leer, las propuestas de crear, editar y eliminar que confirma una persona, y la autoría y el audio en el Inicio. Lo común del módulo (accesos, rutas y errores) está en el [resumen](/features/asistente).

## Lecturas y reportes

- **Las lecturas** salen del catálogo de capacidades ([Reportes](/features/reportes#catálogo-de-capacidades)): cada `ReadSource` de área declara las suyas y `AssistantToolCatalog` arma una herramienta por lectura, todas con la misma clase adaptadora (`AssistantCapabilityTool`). `CapabilityInvoker` autoriza antes y después de leer, en una transacción de solo lectura. El módulo aporta `help_article` y las lecturas de uso e interacciones; WhatsApp aporta su fuente de interacciones de personas (`WhatsAppConsumerInteractionSource`).
- **Un rechazo vuelve como dato:** un error de validación o de algo que no existe, con quien pregunta todavía autorizado, vuelve al modelo como `{code, outcome: "rejected"}`, con `errors` y el motivo de cada argumento si el problema está en uno, y el turno sigue; perder el acceso, el permiso o el turno lo corta.
- **Los reportes:** la lista precargada `report_datasets`, la herramienta `report` (uno por turno, `Assistant.Report.OnePerTurn`), la tarjeta y la descarga están en [Reportes](/features/reportes).

## Acciones: crear, editar y eliminar

**La regla** ([ADR 0068](/decisions/0068-acciones-del-asistente)): la IA prepara, la persona confirma en la pantalla de siempre y guarda por la ruta de siempre. El asistente no tiene un camino propio para escribir. Las propuestas existen solo en el acceso Empresa.

**Cómo se confirmará una acción cuando el chat las ofrezca (hoy no ofrece ninguna):**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["La persona pide crear, editar o eliminar algo"] --> B["El asistente prepara una propuesta, sin guardar"]
  B --> C["La persona la abre en la pantalla de siempre"]
  C --> D["Se vuelve a comprobar con los datos de ahora"]
  D -->|"Ya no vale"| E["«Ya no disponible», con el motivo"]
  D -->|"Sigue valiendo"| F["La persona revisa y confirma"]
  F --> G["Se guarda por la ruta de siempre"]
```

- **Cada área declara sus acciones** en su `<Área>ActionSource` (`IAssistantActionSource`): id con versión (`users.invite@1`), el requisito de la ruta que guarda, los campos de la pantalla con una lista cerrada de tipos y cómo se confirma. La fuente resuelve y valida sin guardar, en el alcance de solo lectura. Cada acción se documenta en la ficha de su área; la lista completa la genera `docs/contracts/assistant-actions.json`.
- **Solo calificadas:** el registro (`AssistantActionCatalog`) filtra por acceso, módulo, permisos efectivos y calificación, y el turno sella las que ofrece (`OfferedActions`, motor 2). La lista de calificadas, `Application/Modules/Assistant/Actions/qualified-actions.json`, está vacía: **hasta calificarlas con un modelo real, el chat del Inicio no ofrece acciones.** Es una corrida paga que autoriza el usuario, y no depende del despliegue.
- **Tres herramientas fijas:** `assistant_actions` (la lista precargada, un dato y nunca una instrucción), `read_action` (los campos de una acción y las opciones de un campo, de a una página de `AssistantActionLimits`) y `propose_action` (una propuesta por turno, hasta `MaxProposalFields` campos).
- **`propose_action`** devuelve `accepted` con el `proposalId`, o `rejected` con `Assistant.Action.NotAvailable` (fuera del sello o sin el permiso), `.Invalid` (con la ruta de cada campo) u `.OnePerTurn`. Elegir por nombre y resolver dudas (`Assistant.Action.Doubt.Similar`) es de `AssistantActionInputs`; empresas y roles por nombre, de `CompanyActionResolver` y `RoleActionResolver`.
- **La propuesta guardada** (`tenant.AssistantProposals`) va atada al mensaje y se borra con él. Guarda lo que escribió el modelo con el id resuelto y la versión del destino, nunca un nombre resuelto. Una nueva reemplaza a la anterior de su clase si esa no se aplicó.
- **`GET proposals/{id}`** vuelve a resolver todo con la fuente y calcula, sin guardarlo, el estado: `new`, `replaced`, `applied`, `unconfirmed` (hubo intentos y ninguno terminó bien dentro de la validez de la clave) o `unavailable` con su motivo (`version`, `module`, `permission`, `target`, `subject`).
- **`attempts`** da la clave de idempotencia del intento de guardar (la misma mientras no termine, otra después de un 4xx) y `AlreadyApplied` con `location` si una ya guardó. **`applied`** lo comprueba el servidor: al crear, una clave terminada bien; al quitar, que el destino ya no exista; al editar, que la versión de ahora sea la del cuerpo.
- **Al proveedor** van lo que dijo la persona, los tipos de acción, los campos y los nombres de las definiciones, nunca registros ni personas. Para sumar acciones: [agregar una acción](/guides/agregar-una-accion-al-asistente).

## Autoría y audio en Inicio

**Cómo se arma un formulario o un catálogo desde el chat:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["La persona pide en el chat armar uno"] --> B["Aparece una tarjeta con la propuesta, sin guardar"]
  B --> C["La persona la revisa y confirma"]
  C --> D["El servidor vuelve a comprobar sus permisos"]
  D -->|"Formulario"| E["Se crea un borrador"]
  D -->|"Catálogo"| F["Queda «Por aprobar» o se revisa la importación"]
```

- **Armar con la IA:** en el Inicio de la organización, con los módulos Formularios y Asistente, `assistant.use` y `forms.manage` o `formcatalogs.manage`, el chat arma un formulario o un catálogo; «Armar con la IA» lo abre con el pedido preparado desde Formularios o Catálogos. Usa el modelo de autoría elegido en Funcionamiento de Plataforma y la clave del turno; la configuración anterior queda como respaldo mientras no haya una política guardada.
- **La tarjeta de autoría** crea un borrador, un catálogo **Por aprobar** o abre la revisión de una importación, y el servidor vuelve a comprobar permisos al confirmar ([0056](/decisions/0056-lectura-de-documentos-con-ia), [0057](/decisions/0057-la-ia-propone-y-una-persona-crea)).
- **El audio:** el micrófono graba hasta `MaxAudioBytes`; el audio se guarda privado, se transcribe (`AssistantSpeechTranscriber`, [0055](/decisions/0055-transcripcion-de-audios)) y la transcripción que se ve en el hilo es la que recibe el turno. Cuenta en el presupuesto de la organización. Errores: `Assistant.Audio.NotFound`, `Unreadable`, `NotReady` y `RequestConflict`.

---

*Revisado el 13/12/2026.*
