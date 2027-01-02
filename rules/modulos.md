---
title: "Módulos quitables"
sidebarTitle: "Módulos que se sacan"
icon: "package-minus"
---

<Info>
**Regla:** cada módulo quitable vive en `Modules/<Módulo>/` en Api, Application e Infrastructure y puede tener tipos en `Domain/<Módulo>`. El núcleo y los otros módulos se comunican con él mediante puertos neutrales. `Api/Program.cs` es la excepción de composición, donde se registran los módulos instalados.
</Info>

**Cómo se enchufa un módulo y qué pasa si no está:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#ECFDF5','primaryBorderColor':'#059669','primaryTextColor':'#064E3B','lineColor':'#059669','edgeLabelBackground':'#ECFDF5','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Se decide qué módulos lleva la aplicación"] -->|"Está instalado"| B["Se registra y se enchufa por puertos del núcleo"]
  A -->|"Se retira con su guía"| C["El núcleo compila y anda sin él"]
  B --> D["Suma sus rutas, canales, mensajes y avisos"]
  D -->|"Si le falta configuración"| E["Su canal figura como no disponible"]
```

## Cómo se hace
1. **Registralo desde `Program.cs`.** Cada capa aporta su registro. Por ejemplo, Integraciones usa `AddIntegrations()`, `AddIntegrationsModule()` y `AddIntegrationsApiModule()`. El módulo aplica sus propias configuraciones EF y sus recursos. Evitá registrar Application desde Infrastructure o un módulo desde otro.
2. **Usá el puerto que corresponda.** La mayoría vive en `Application/Interfaces/Integrations/`. Para el modelo EF usá `Infrastructure/Persistence` y para la CSP, `Api/Hosting`.

| Puerto | Qué aporta el módulo |
|---|---|
| `ILoginCodeChannel`, `IInvitationChannel`, `ILoginCodeAdmission`, `IInvitationAdmission` | un canal de códigos e invitaciones (el núcleo trae `"email"`), con sus topes por la clave del canal |
| `IAccountNoticeChannel` | los avisos de la cuenta, del catálogo cerrado `Application/Models/Notifications/AccountNotice.cs` |
| `IPendingItemSource` | lo que suma a «Para resolver» ([ADR 0040](/decisions/0040-para-resolver)) |
| `IFeatureDefinitionContributor`, `IModuleLimitContributor` | su módulo y sus topes ([Módulos por organización](/rules/modulos-habilitados)) |
| `IPersistenceModelContributor` | su modelo EF, solo con las configuraciones de su namespace |
| `IQueuedMessageContributor`, `IFileUseContributor`, `IAccountDeletionParticipant`, `IMembershipRetentionParticipant`, `IMembershipEndParticipant` | sus mensajes de cola, sus usos de archivos y su parte de la baja, con las organizaciones a las que tiene que entrar. También a quién conservar aunque venza su invitación y qué borra cuando termina una membresía ([datos personales](/rules/datos-personales)) |
| `INoticeRecipientObserver`, `IModuleActivationObserver` | qué hace su aviso que esperaba a quién mandárselo, cuando alguien pasa a poder recibirlo o Plataforma prende el módulo. Corre en la transacción de ese cambio: solo deja mensajes, sin mirar si hay avisos ([trabajos de fondo](/rules/trabajos-de-fondo)) |
| `IOutboxValidityObserver` | qué hace con los cierres que ya programó, cuando Plataforma acorta la vigencia de una clase de mensaje. Corre igual, en la transacción de ese cambio |
| `IContentSecurityPolicySource` | orígenes https para `script-src`, `frame-src` o `connect-src`; el núcleo rechaza `'unsafe-*'`, `data:` y comodines sueltos |

3. **Correos propios** (las alertas del Asistente, «Chats esperando»): el módulo arma sus textos y los pasa a `IEmailTemplateRenderer.RenderNoticeAsync`, el armado común, sin plantilla propia.
4. **Canales:** el núcleo emite sin saber qué canal es. El canal declara su `AuditMethod` para los éxitos y fallos de código, y un módulo aporta sus canales a `GET /api/auth/methods`.
5. **Tests del módulo:** las referencias, los inventarios exclusivos y su parte de `RouteIsolationMatrixTests` viven en su carpeta de tests, y los archivos partial aportan solo sus entradas. Las guardas mixtas conservan su parte del núcleo y sus controles sintéticos.
6. **Su guía de retiro:** [WhatsApp](/guides/quitar-whatsapp), [Asistente](/guides/quitar-asistente), [Formularios](/guides/quitar-formularios) e [Integraciones](/guides/quitar-integraciones). Nombra lo que queda afuera de las carpetas del módulo y lo usa (un test, su grupo de permisos, un `EmbeddedResource` con la ruta literal), con qué hacer.
7. **Matriz de cada módulo.** Completá en la spec y mantené en la ficha la [matriz por operación](/guides/nuevo-desarrollo#matriz-por-operación). Implementá acciones del Asistente, consultas, reportes y capacidades MCP con la misma autorización del servicio. Justificá por operación las exclusiones. Probá descubrimiento y ejecución directa con permiso revocado, otra organización y módulo apagado. Al retirar el módulo, sus capacidades salen del catálogo sin afectar las demás.

### Cuándo cambia algo
- **Apagar y retirar son operaciones distintas.** Al apagar para una organización se conservan tablas, datos y permisos. Al retirar se eliminan carpetas, registros y tablas según la guía. Probá el retiro una vez en la etapa del módulo, con base vacía, compilando y corriendo los tests sin él.
- Lo que la migración del módulo creó por SQL a mano (una clave diferida) EF no lo ve: la migración que lo quita lo suelta en su `Up` y lo recrea en su `Down` ([migración](/guides/migracion)).
- **Instalado pero no disponible:** sin número de Plataforma conectado, el canal de WhatsApp dice «no disponible» y no publica sus capacidades; su modelo EF conserva las tablas. El webhook responde 404 si faltan sus dos secretos (`AppSecret` y `VerifyToken`).
- Una ruta global declara `[InstalledModuleRoute]` y su disponibilidad depende de `IInstalledModuleRouteAvailability`. Una ruta por organización declara `[FeatureGate]`. Ver [módulos habilitados](/rules/modulos-habilitados).
- **WhatsApp:** envía siempre por el outbox, cifrado, nunca en línea con el pedido. Los países admitidos, el bot y sus reglas están en [WhatsApp](/features/whatsapp).
- **Plantillas de WhatsApp:** un mensaje que inicia la plataforma (fuera de las 24 horas desde que la persona escribió) usa una plantilla aprobada por Meta, registrada en `WhatsApp:Templates:<Nombre>` con el orden de sus variables ([Plantillas de WhatsApp](/operations/whatsapp-plantillas)).

## Prohibido
| Qué | Por qué | Lo frena |
|---|---|---|
| Referenciar un módulo desde el núcleo o desde otro módulo | ambos deben compilar si se retira | el [arnés del cambio](/guides/reglas-del-cambio) reconoce referencias con el namespace completo, incluidos los cuatro dominios opcionales actuales. `ModuleIsolationTests` revisa los tipos compilados |
| Decidir por `channel == "whatsapp"` en el núcleo o leer `WhatsApp:*` fuera del módulo y su composición | la implementación del canal pertenece al módulo | `ModuleIsolationTests` controla dependencias de tipos. El arnés avisa por comparaciones y lecturas de configuración literales fuera de WhatsApp y de `Api/Program.cs` |
| Mezclar en un controller la ruta global instalada y la habilitación por organización, u omitir ambas | la disponibilidad depende del tipo de ruta | el arnés revisa la declaración y `ModuleControllersTests` comprueba el catálogo, la categoría y los permisos de las rutas globales |
| Un texto del núcleo que nombra un módulo | quedaría al quitarlo | `CoreTextsNeutralTests` |
| Algo de afuera que usa el módulo y no figura en su guía de retiro | el retiro rompería el build | `ModuleRemovalGuideTests` |
| Un mensaje libre al cumplirse 24 horas desde el último mensaje entrante o después | Meta lo rechaza | `WhatsAppPhoneEchoTests` comprueba el instante de cierre. `WhatsAppInboxTests` y `WhatsAppOutboxTests` prueban el rechazo y la ausencia de envío al vencer |
| Cambiar las variables o la categoría de una plantilla del sistema aprobada bajo el mismo nombre | creá otra con sufijo `_v2` y mantené ambas durante la migración. Si solo cambia el texto, corregilo en Meta | el arnés avisa por cambios de definición o categoría en `WhatsAppTemplateCatalog`. `WhatsAppTemplateTests` prueba el armado. Revisá el nombre y la aprobación por idioma |

## Copiá de
- **Una funcionalidad dentro de un módulo:** el Asistente. La composición, en `Application/Modules/Assistant/AssistantModule.cs`; el módulo, en `Application/Modules/Assistant/Services/AssistantFeatureDefinitionContributor.cs`; las rutas, en `Api/Modules/Assistant/Controllers/BusinessAssistantController.cs`.
- Sus permisos, con `Infrastructure/Persistence/Migrations/20261010203618_SystemRoleAssistantPermissions.cs` (roles de sistema) y `Infrastructure/Persistence/Migrations/20261010214712_PlatformOperatorAssistantPermissions.cs` (operadores).
- **Webhook y outbox:** `Api/Modules/WhatsApp/Controllers/WhatsAppWebhookController.cs` e `Infrastructure/Modules/WhatsApp/WhatsAppChannelSender.cs`.

## Lo verifica
- El [arnés del cambio](/guides/reglas-del-cambio#seis-casos-de-réplicas-mcp-y-colas) avisa por matrices faltantes y selecciona pruebas de permisos vigentes y módulos apagados al editar el catálogo MCP.
- `AssistantActionDeclarationTests`, `CapabilityCoverageTests` y `McpDocumentationTests` cruzan declaraciones de acciones, escrituras Business y documentación del catálogo. La revisión compara la matriz con las pruebas del área.
- `ModuleIsolationTests` comprueba que el núcleo y los demás módulos no dependan de un módulo opcional fuera de la composición.
- `ModuleControllersTests`: los controllers de un módulo declaran su módulo del catálogo y el núcleo no tiene ninguno.
- `CoreTextsNeutralTests`: los textos del núcleo no nombran un módulo, y un resto olvidado de un retiro falla.
- `ModuleRemovalGuideTests`: cada módulo instalado tiene su guía, con todo lo de afuera que deja de compilar sin él.
- `RouteIsolationMatrixTests` y `SecurityHeadersTests`: las rutas del módulo aisladas y su aporte a la CSP validado.

## Detalle
[backend.md §15](/architecture/backend-hosting#15-whatsapp-un-módulo-quitable) · [Módulos por organización](/rules/modulos-habilitados) · [WhatsApp](/features/whatsapp)
