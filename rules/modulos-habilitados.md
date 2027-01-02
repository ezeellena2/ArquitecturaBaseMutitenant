---
title: "Módulos habilitados por organización (feature flags)"
sidebarTitle: "Módulos por organización"
icon: "toggle-right"
---

<Info>
**Regla:** en una ruta por organización, primero se resuelven la identidad y el acceso activo. Si el módulo está apagado, la ruta responde 404. Si está disponible y falta el permiso, responde 403. Las rutas globales de un módulo instalado tienen su propia comprobación de disponibilidad.
</Info>

**Cómo se decide si el módulo está prendido para una organización:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#ECFDF5','primaryBorderColor':'#059669','primaryTextColor':'#064E3B','lineColor':'#059669','edgeLabelBackground':'#ECFDF5','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Una organización pide una ruta de un módulo"] -->|"Apagado de emergencia"| F["Responde 404"]
  A -->|"Se mira la organización"| B["¿Tiene algún registro de ese módulo?"]
  B -->|"No tiene"| C["Vale el valor de entrada del módulo"]
  B -->|"Tiene"| D["Se busca alguno prendido y sin vencer"]
  C -->|"Apagado"| F
  C -->|"Prendido"| E["Sigue: se comprueba el permiso"]
  D -->|"No hay"| F
  D -->|"Hay"| E
```

## Cómo se hace
1. **Declararlo:** un `IFeatureDefinitionContributor` registrado en Application, como `AssistantFeatureDefinitionContributor`, con la clave, de qué lado vive (`FeatureScope`: `Consumer`, `Business` o `Both`) y si arranca prendido. El núcleo no declara módulos (`Features.All` está vacío); cada módulo instalado aporta el suyo, y `IFeatureCatalog` rechaza claves repetidas. El módulo entrega su `ResourceManager` en `IFeatureDefinitionContributor.Texts`. En sus recursos de español e inglés declara `Module.<clave>.Name`, `.Description` y `.WhenOff` (qué pasa mientras está apagado). `ModuleTexts` los lee en la cultura que recibe. `ModuleTextsTests` exige los tres textos en ambos idiomas, aun si existe una traducción de respaldo.
2. **Configuración.** `FeaturesRegistration` genera `EnabledFor` con el filtro `Tenant` para cada clave del catálogo. No hace falta repetirlo en `appsettings`. `FeatureManagement:<clave>` en `false` es el apagado de emergencia en `FeatureService`. La disponibilidad de las rutas globales se decide por separado.
3. **Controller por organización.** Declará `[FeatureGate("clave")]` en la clase, además del acceso y los permisos. Si requiere dos módulos, usá `RequirementType.All` con las dos claves. `FeatureGateMiddleware` comprueba la disponibilidad antes de los permisos y devuelve 404 con ProblemDetails cuando corresponde.
4. **Sus trabajos de fondo, consumidores y correos** preguntan `IFeatureService.IsEnabledAsync(clave, ct)`, con la clave del módulo (como `IntegrationsFeature.Key`), antes de hacer algo por una organización.
5. **Controller global.** Declará `[InstalledModuleRoute]` sin `[FeatureGate]`. Registrá la disponibilidad de esa ruta mediante `IInstalledModuleRouteAvailability`. El webhook técnico usa la categoría por defecto, es anónimo y no pide permisos. El chat y la gestión de Plataforma exigen `[Access(Access.Platform)]` en la clase. Declará `[HasPlatformPermission]` en la clase o en cada acción.
6. **Sus topes** con máximo de Plataforma: un `IModuleLimitContributor` (como `AssistantModuleLimitContributor`) declara la clave `<módulo>.<campo>`, su clase (`Count` o `Amount`), el valor de entrada, el mínimo y de dónde lee su máximo. Se leen solo con `ModuleLimitResolver.ResolveAsync(key, organizationId, ct)`, y en cada uso vale `Effective(lo elegido)`, que solo existe para un `Count`: pedírselo a un `Amount` es un bug y lanza.

### Dónde se decide
- **`platform.TenantFeatures`** tiene una fila por origen ([ADR 0069](/decisions/0069-modulos-y-suscripciones)): `Manual` y `Trial`, que edita Plataforma; `Approved`, que escribe la aprobación de un pedido de la organización, y `Subscription`, reservada para el cobro; y `Plan`, solo para leer filas viejas.
- **La regla, en un solo lugar:** `TenantFeatureRow.IsModuleEnabled(rows, key, defaultEnabled, nowUtc)`. Sin filas vale el valor de entrada; con filas, está prendido si **alguna** está vigente. La usan el filtro, `FeatureService`, `[FeatureGate]`, `/api/me` y la política de WhatsApp para los trabajos sin sesión. Un trabajo que descubre organizaciones la aplica dentro de su consulta con `WithModule` (`TenantModuleExtensions`), así no entra a las que tienen el módulo apagado.
- **El filtro:** `TenantFeatureFilter` lee los módulos de la organización activa con la caché `t:{tenantId}:features`. Guarda filas y fechas, nunca el resultado: una prueba vence en su instante aunque siga cacheada. La comprobación HTTP corre después de resolver el acceso y antes de los permisos.
- **Por acceso:** `IFeatureAvailabilityPolicy` decide la disponibilidad de su clave (`true` o `false`), o delega en `TenantFeatures` (`null`). Sin política, Plataforma queda apagado.
- **`GET /api/me`** devuelve los `features` del acceso activo; `IModuleCapabilityContributor` suma capacidades neutrales. Un módulo de datos compartidos vale para una persona si está prendido en la organización con la que interactúa.

### Plataforma
- La ficha de una organización tiene la sección «Módulos», para prenderlos, apagarlos y fijar el fin de una prueba, con motivo y `SecurityEvent`.
- `GET /api/platform/tenants/{id}/features` conserva en los campos originales la fila de Plataforma (`IsPlatformManaged()`) o sus valores iniciales con versión 0. Para decidir si está prendido se usa `on`, que reúne todas las vías. `rows` muestra cada una. El `PUT` edita la de Plataforma. Si apaga o fija una fecha, también termina una aprobación vigente y para eso exige su `approvedVersion`. Prender sin fecha la conserva. La suscripción nunca se toca.
- El `PUT` acepta solo `Plan`, `Manual` y `Trial` (`PlatformFeatureSource`, separado del `TenantFeatureSource` del dominio y publicado con ese nombre de esquema por `OpenApiExtensions`, así los orígenes del cobro no cambian el contrato); `Approved` o `Subscription` dan 400, y `Trial` exige vencimiento. Una edición vieja o una carrera da 409.
- El contrato usa la fecha civil `expiresOn`, que se convierte al fin del día en la zona de la organización; los gates comparan en UTC.

### Cuándo cambia algo
- `TenantFeatureWriter` toma los bloqueos del estado de la organización y del módulo, lee todas las vías y edita la que corresponde. Registra `TenantFeaturesChanged` con el motivo en la misma transacción. Avisa cada cambio con `OnModuleChangedAsync` y solo dispara `OnModuleActivatedAsync` al pasar de apagado a prendido. Los observadores dejan mensajes para volver a comprobar la vigencia al consumirlos.
- `EnabledSinceUtc` marca el inicio sin interrupciones de esa vía. `EndedAtUtc` registra el apagado manual de una vía vigente. Repetir el apagado o apagar después del vencimiento conserva el fin original. Una fecha anterior desconocida sigue en blanco.
- **Apagar no toca los roles:** los permisos del módulo siguen guardados y vuelven a valer al prenderlo.
- **Apagar conserva los datos.** Las rutas sujetas a la habilitación responden 404 y los trabajos funcionales omiten esa organización. La purga sigue corriendo. Una ruta global de gestión puede seguir disponible para administrar el módulo.
- **El núcleo no es un módulo:** usuarios, roles, empresas, configuración, auditoría y la página pública están siempre prendidos; publicar la página es su estado (`Draft` o `Published`).

## Prohibido
| Qué | Por qué | Lo frena |
|---|---|---|
| `if (tenant.Plan == "Pro")` o un permiso que simula un plan | una prueba vencida puede coexistir con otra habilitación vigente | el [arnés del cambio](/guides/reglas-del-cambio) avisa ante comparaciones directas de `tenant.Plan` u `organization.Plan` con un literal. Revisá el caso con `IFeatureService` |
| Omitir la declaración del controller, mezclar las dos modalidades o condicionar el núcleo a un módulo | la ruta quedaría sujeta a una comprobación incorrecta | el arnés revisa declaraciones directas y retiros. Si la clase es parcial, el retiro se avisa porque la declaración puede estar en otra parte. `ModuleControllersTests` valida todas las partes y las claves del catálogo |
| Chequear el módulo solo en el front | el back es el que protege | `ModuleControllersTests` |
| Un máximo de un tope leído fuera de su aporte y su pantalla, o la configuración de otro módulo | cada módulo es dueño de sus topes | `ModuleLimitArchitectureTests` |
| Conservar una habilitación temporal después de decidir su retiro | estar activo para todos puede ser compatible con planes, pruebas o apagado de emergencia | revisión manual de la decisión y su ADR. `FeatureGateTests` comprueba el acceso y el vencimiento |

## Copiá de
- `Infrastructure/Features/TenantFeatureFilter.cs` · la guía [`agregar-un-area.md`](/guides/agregar-un-area), paso «¿es un módulo?».

## Lo verifica
- `ModuleControllersTests`: los controllers de un módulo declaran su clave del catálogo y las rutas globales, su categoría.
- `TenantFeatureRowTests` y `TenantFeatureMultipleSourcesTests` comprueban la vigencia conjunta y que una extensión con otra vía activa avise el cambio sin reactivar.
- `PlatformModuleRequestTests` y `TenantFeatureMultipleSourcesTests` comprueban que la ficha invalide una decisión abierta, que una edición vieja no termine una aprobación y que apagar o fijar una fecha lo haga una sola vez.
- `TenantFeatureTests` y `PlatformFeatureAdministrationTests` comprueban fechas, versión y motivo. `TenantFeaturesBySourceMigrationTests` protege las fechas al volver atrás.
- `FormActionFairnessTests`, `FormPublicationExecutionTests` y `StorageLocationTests` comprueban que el guardado encole la señal y que Formularios trabaje desde el consumidor. En cada nueva vía se revisa que la escritura pase por `TenantFeatureWriter`.
- `WhatsAppModuleOffKeepsDataTests` y `FormsModuleOffKeepsDataTests`: apagar no borra; al prender se ve igual.
- `ModuleLimitArchitectureTests` y `ModuleLimitResolverTests`: cada máximo leído solo por su aporte, y el tope efectivo.
- `IntegrationCredentialExpiryNoticeTests`: con el módulo apagado o su prueba vencida, un aviso no hace nada y prenderlo lo vuelve a dejar. Al recuperar, `WithModule` deja afuera a esas organizaciones. Que un trabajo nuevo lo use lo mira la revisión.

## Detalle
[backend.md §20](/architecture/backend-datos#20-reglas-de-datos-que-se-aplican-solas) · [ADR 0069](/decisions/0069-modulos-y-suscripciones) · [módulos quitables](/rules/modulos)
