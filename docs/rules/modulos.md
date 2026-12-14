# Módulos quitables

**Regla:** un módulo (hoy Asistente, Formularios, Integraciones y WhatsApp) vive en `Modules/<Módulo>/` en cada capa, más `Domain/<Módulo>`, y se enchufa al núcleo **solo por puertos**. El núcleo nunca referencia `*.Modules.*`.

## Cómo se hace
1. **Registrarlo:** un `Add<Módulo>Module()` por capa, llamado desde `Program.cs`. El módulo aplica sus propias configuraciones EF y sus resources; nunca se registra Application desde Infrastructure ni un módulo desde otro.
2. **Enchufarlo por los puertos del núcleo**, en `Application/Interfaces/Integrations/` (y la CSP, en `Api/Hosting`):

| Puerto | Qué aporta el módulo |
|---|---|
| `ILoginCodeChannel`, `IInvitationChannel`, `ILoginCodeAdmission`, `IInvitationAdmission` | un canal de códigos e invitaciones (el núcleo trae `"email"`), con sus topes por la clave del canal |
| `IAccountNoticeChannel` | los avisos de la cuenta, del catálogo cerrado `Application/Models/Notifications/AccountNotice.cs` |
| `IPendingItemSource` | lo que suma a «Para resolver» ([ADR 0040](../decisions/0040-para-resolver.md)) |
| `IFeatureDefinitionContributor`, `IModuleLimitContributor` | su módulo y sus topes ([modulos-habilitados](modulos-habilitados.md)) |
| `IPersistenceModelContributor` | su modelo EF, solo con las configuraciones de su namespace |
| `IQueuedMessageContributor`, `IFileUseContributor`, `IAccountDeletionParticipant` | sus mensajes de cola, sus usos de archivos y su parte de la baja |
| `IContentSecurityPolicySource` | orígenes https para `script-src`, `frame-src` o `connect-src`; el núcleo rechaza `'unsafe-*'`, `data:` y comodines sueltos |

3. **Correos propios** (las alertas del Asistente, «Chats esperando»): el módulo arma sus textos y los pasa a `IEmailTemplateRenderer.RenderNoticeAsync`, el armado común, sin plantilla propia.
4. **Canales:** el núcleo emite sin saber qué canal es. El canal declara su `AuditMethod` para los éxitos y fallos de código, y un módulo aporta sus canales a `GET /api/auth/methods`.
5. **Tests del módulo:** las referencias, los inventarios exclusivos y su parte de `RouteIsolationMatrixTests` viven en su carpeta de tests, y los archivos partial aportan solo sus entradas. Las guardas mixtas conservan su parte del núcleo y sus controles sintéticos.
6. **Su guía de retiro:** [WhatsApp](../guides/quitar-whatsapp.md), [Asistente](../guides/quitar-asistente.md), [Formularios](../guides/quitar-formularios.md) e [Integraciones](../guides/quitar-integraciones.md). Nombra lo que queda afuera de las carpetas del módulo y lo usa (un test, su grupo de permisos, un `EmbeddedResource` con la ruta literal), con qué hacer.

### Cuándo cambia algo
- **Un módulo se retira, no se apaga:** se borran sus carpetas, sus registros y sus tablas, y se prueba compilando y corriendo los tests sin él, una vez, en la etapa del módulo y con la base vacía. Apagarlo (`FeatureGateMiddleware` responde 404) no es retirarlo.
- Lo que la migración del módulo creó por SQL a mano (una clave diferida) EF no lo ve: la migración que lo quita lo suelta en su `Up` y lo recrea en su `Down` ([migración](../guides/migracion.md)).
- **Instalado pero no disponible:** sin número de Plataforma conectado, el canal de WhatsApp dice «no disponible» y no publica sus capacidades; su modelo EF conserva las tablas y el webhook responde 404.
- Una ruta técnica global usa `InstalledModuleRoute`, sin `[FeatureGate]` por organización.
- **WhatsApp:** envía siempre por el outbox, cifrado, nunca en línea con el pedido. Los países admitidos, el bot y sus reglas están en [WhatsApp](../features/whatsapp.md).
- **Plantillas de WhatsApp:** un mensaje que inicia la plataforma (fuera de las 24 horas desde que la persona escribió) usa una plantilla aprobada por Meta, registrada en `WhatsApp:Templates:<Nombre>` con el orden de sus variables ([whatsapp-plantillas](../operations/whatsapp-plantillas.md)).

## Prohibido
| Qué | Por qué | Lo frena |
|---|---|---|
| `using …Modules.<Módulo>` o un tipo de un módulo en el núcleo | el núcleo tiene que compilar sin él | `ModuleIsolationTests` |
| `if (channel == "whatsapp")` en el núcleo, o leer `WhatsApp:*` fuera de `Modules/WhatsApp` | el núcleo no conoce canales | la revisión (ningún test) |
| Un controller de módulo sin `[FeatureGate]` de su catálogo | no se podría apagar | `ModuleControllersTests` |
| Un texto del núcleo que nombra un módulo | quedaría al quitarlo | `CoreTextsNeutralTests` |
| Algo de afuera que usa el módulo y no figura en su guía de retiro | el retiro rompería el build | `ModuleRemovalGuideTests` |
| Un mensaje libre fuera de la ventana de 24 horas | Meta lo rechaza | la revisión (ningún test) |
| Cambiar las variables o la categoría de una plantilla aprobada (se crea otra con sufijo `_v2`; corregir solo el texto se edita en Meta) | rompe los envíos en curso | la revisión (ningún test) |

## Copiá de
- **Una funcionalidad dentro de un módulo:** el Asistente. La composición, en `Application/Modules/Assistant/AssistantModule.cs`; el módulo, en `Application/Modules/Assistant/Services/AssistantFeatureDefinitionContributor.cs`; las rutas, en `Api/Modules/Assistant/Controllers/BusinessAssistantController.cs`.
- Sus permisos, con `Infrastructure/Persistence/Migrations/20261010203618_SystemRoleAssistantPermissions.cs` (roles de sistema) y `Infrastructure/Persistence/Migrations/20261010214712_PlatformOperatorAssistantPermissions.cs` (operadores).
- **Webhook y outbox:** `Api/Modules/WhatsApp/Controllers/WhatsAppWebhookController.cs` e `Infrastructure/Modules/WhatsApp/WhatsAppChannelSender.cs`.

## Lo verifica
- `ModuleIsolationTests` (E8): ninguna referencia del núcleo a un módulo, leída del IL.
- `ModuleControllersTests` (E8): los controllers de un módulo declaran su módulo del catálogo y el núcleo no tiene ninguno.
- `CoreTextsNeutralTests` (E12): los textos del núcleo no nombran un módulo, y un resto olvidado de un retiro falla.
- `ModuleRemovalGuideTests` (E13): cada módulo instalado tiene su guía, con todo lo de afuera que deja de compilar sin él.
- `RouteIsolationMatrixTests` (E9) y `SecurityHeadersTests` (E9): las rutas del módulo aisladas y su aporte a la CSP validado.

## Detalle
[backend.md §15](../architecture/backend-hosting.md#15-whatsapp-un-módulo-quitable) · [modulos-habilitados](modulos-habilitados.md) · [WhatsApp](../features/whatsapp.md)
