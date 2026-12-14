# Módulos habilitados por organización (feature flags)

**Regla:** una funcionalidad **vendible u opcional** es un **módulo**. Su controller lleva `[FeatureGate]` y Plataforma decide qué módulos tiene cada organización. **Módulo no es permiso:** primero se pregunta si la organización tiene el módulo (si no, 404, como si no existiera) y después si la persona tiene el permiso (si no, 403).

## Cómo se hace
1. **Declararlo:** un `IFeatureDefinitionContributor` registrado en Application, como `AssistantFeatureDefinitionContributor`, con la clave, de qué lado vive (`FeatureScope`: `Consumer`, `Business` o `Both`) y si arranca prendido. El núcleo no declara módulos (`Features.All` está vacío); cada módulo instalado aporta el suyo, y `IFeatureCatalog` rechaza claves repetidas.
2. **Configurarlo** en `appsettings` con `EnabledFor: [{ "Name": "Tenant" }]`. Ponerlo en `false` es el **apagado de emergencia** para todos, y manda sobre todo lo demás.
3. **Su controller:** `[FeatureGate("clave")]` (como `[FeatureGate("assistant")]` en `BusinessAssistantController`), más `[Access]` y el permiso real. Apagado, responde 404 ProblemDetails (`DisabledFeatureHandler`).
4. **Sus trabajos de fondo, consumidores y correos** preguntan `IFeatureService.IsEnabledAsync(clave, ct)`, con la clave del módulo (como `IntegrationsFeature.Key`), antes de hacer algo por una organización.
5. **Una ruta global de un módulo instalado** usa `[InstalledModuleRoute]` con su categoría (`InstalledModuleRouteCategory`): el webhook técnico es anónimo y sin permisos; el chat y la gestión de Plataforma piden `[Access(Platform)]` y `[HasPlatformPermission]`.
6. **Sus topes** con máximo de Plataforma: un `IModuleLimitContributor` (como `AssistantModuleLimitContributor`) declara la clave `<módulo>.<campo>`, su clase (`Count` o `Amount`), el valor de entrada, el mínimo y de dónde lee su máximo. Se leen solo con `ModuleLimitResolver.ResolveAsync(key, organizationId, ct)`, y en cada uso vale `Effective(lo elegido)`, que solo existe para un `Count`: pedírselo a un `Amount` es un bug y lanza.

### Dónde se decide
- **`platform.TenantFeatures`** tiene una fila por origen ([ADR 0069](../decisions/0069-modulos-y-suscripciones.md)): `Manual` y `Trial`, que edita Plataforma; `Approved` y `Subscription`, que escribe la etapa del cobro; y `Plan`, solo para leer filas viejas.
- **La regla, en un solo lugar:** `TenantFeatureRow.IsModuleEnabled(rows, key, defaultEnabled, nowUtc)`. Sin filas vale el valor de entrada; con filas, está prendido si **alguna** está vigente. La usan el filtro, `FeatureService`, `[FeatureGate]`, `/api/me` y la política de WhatsApp para los trabajos sin sesión.
- **El filtro:** `TenantFeatureFilter` lee los módulos de la organización activa con la caché `t:{tenantId}:features`. Guarda filas y fechas, nunca el resultado: una prueba vence en su instante aunque siga cacheada. La comprobación HTTP corre después de resolver el acceso y antes de los permisos.
- **Por acceso:** `IFeatureAvailabilityPolicy` decide la disponibilidad de su clave (`true` o `false`), o delega en `TenantFeatures` (`null`). Sin política, Plataforma queda apagado.
- **`GET /api/me`** devuelve los `features` del acceso activo; `IModuleCapabilityContributor` suma capacidades neutrales. Un módulo de datos compartidos vale para una persona si está prendido en la organización con la que interactúa.

### Plataforma
- La ficha de una organización tiene la sección «Módulos», para prenderlos, apagarlos y fijar el fin de una prueba, con motivo y `SecurityEvent`.
- `GET /api/platform/tenants/{id}/features` devuelve, de cada módulo, solo la fila de Plataforma (`IsPlatformManaged()`), o sus valores iniciales con versión 0. El `PUT` edita esa fila y nunca otra.
- El `PUT` acepta solo `Plan`, `Manual` y `Trial` (`PlatformFeatureSource`, separado del `TenantFeatureSource` del dominio y publicado con ese nombre de esquema por `OpenApiExtensions`, así los orígenes del cobro no cambian el contrato); `Approved` o `Subscription` dan 400, y `Trial` exige vencimiento. Una edición vieja o una carrera da 409.
- El contrato usa la fecha civil `expiresOn`, que se convierte al fin del día en la zona de la organización; los gates comparan en UTC.

### Cuándo cambia algo
- **Apagar no toca los roles:** los permisos del módulo siguen guardados y vuelven a valer al prenderlo.
- **Apagar no borra datos:** las rutas dan 404 y los trabajos no lo atienden, pero las filas siguen y la purga de siempre corre igual.
- **El núcleo no es un módulo:** usuarios, roles, empresas, configuración, auditoría y la página pública están siempre prendidos; publicar la página es su estado (`Draft` o `Published`).

## Prohibido
| Qué | Por qué | Lo frena |
|---|---|---|
| `if (tenant.Plan == "Pro")` en el código, o un permiso que simula un plan | el módulo lo decide `TenantFeatures` | la revisión (ningún test) |
| Un controller de módulo sin `[FeatureGate]`, o con una clave fuera del catálogo | no se podría apagar | `ModuleControllersTests` |
| Chequear el módulo solo en el front | el back es el que protege | `ModuleControllersTests` |
| Un máximo de un tope leído fuera de su aporte y su pantalla, o la configuración de otro módulo | cada módulo es dueño de sus topes | `ModuleLimitArchitectureTests` |
| Dejar flags viejos | un módulo prendido para todos sale del catálogo con su ADR | la revisión (ningún test) |

## Copiá de
- `Infrastructure/Features/TenantFeatureFilter.cs` · la guía [`agregar-un-area.md`](../guides/agregar-un-area.md), paso «¿es un módulo?».

## Lo verifica
- `ModuleControllersTests` (E5): los controllers de un módulo declaran su clave del catálogo y las rutas globales, su categoría.
- `TenantFeatureRowTests` (E12) y `TenantFeatureMultipleSourcesTests` (E12): varias filas por módulo y la de Plataforma.
- `WhatsAppModuleOffKeepsDataTests` (E12) y `FormsModuleOffKeepsDataTests` (E12): apagar no borra; al prender se ve igual.
- `ModuleLimitArchitectureTests` (E12) y `ModuleLimitResolverTests` (E12): cada máximo leído solo por su aporte, y el tope efectivo.

## Detalle
[backend.md §20](../architecture/backend-datos.md#20-reglas-de-datos-que-se-aplican-solas) · [ADR 0069](../decisions/0069-modulos-y-suscripciones.md) · [módulos quitables](modulos.md)
