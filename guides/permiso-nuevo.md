---
title: "Permiso nuevo"
sidebarTitle: "Agregar un permiso"
icon: "key"
description: "Dónde se declara y todo lo que hay que tocar."
---

Usá esta receta para agregar un permiso a un área o crear el catálogo de otra. Las rutas piden permisos, no roles. La referencia es [Roles](/features/roles); la regla está en [Permisos](/rules/permisos).

**Cómo se suma un permiso:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Declarás el permiso y su alcance"] --> B["Decidís si incluye el «Ver» de su área"]
  B --> C["Lo traducís en español e inglés"]
  C --> D["Lo pedís en la ruta"]
  D -->|"Organización o empresa"| E["Migración: lo suma a los roles de sistema ya guardados"]
  D -->|"Plataforma"| F["Actualizás y corrés las pruebas"]
  E --> F
```

1. **Declaralo en Domain.** Agregá `Permissions.<Area>.<Action>` con nombre en minúsculas y un punto, por ejemplo `catalog.read`. Sumalo a `Permissions.OrganizationScoped` o a `Permissions.CompanyScoped`, según su alcance, en el orden en que debe aparecer en el selector de roles. `Permissions.All` se arma solo con las dos listas.
2. **Decidí qué incluye.** Si el permiso no sirve sin el «Ver» de su misma área, declaralo en `Permissions.Includes` o `PlatformPermissions.Includes`: `[Users.Manage] = [Users.Read]` ([permisos, «Un permiso incluye a otro»](/rules/permisos#un-permiso-incluye-a-otro)). `PermissionInclusions.Compose` lo valida al arrancar y `PermissionInclusionsTests` fija los pares. Uno que sirve solo o que depende de otra área no incluye nada, y su (i) dice qué más necesita.
   - Si el permiso ya existía y empieza a incluir otro, agregá una migración de datos que complete los roles de cada organización (con su RLS, su historia sin autor y la generación `t:<organización>:roles`) y los operadores, como `CompleteIncludedPermissions`. Guardá el arreglo entero en el orden en que lo guarda la app (el ordinal en un rol, el del catálogo en un operador): si no, la primera vez que alguien guarda el rol sin cambios queda un cambio de permisos a su nombre.
   - Buscá los tests que pedían 403 con ese permiso solo: dejan de probar lo que decían.
3. **Traducilo.** En `Application/Resources/Permissions.resx` y `Permissions.en.resx`, agregá `Permission.<código>` y `PermissionDescription.<código>`. Para un área nueva, agregá también `Area.<prefijo>`. Voseo en español y las claves de los dos idiomas en paridad.
4. **Pedilo en la ruta.** `[HasPermission(Permissions.<Area>.<Action>)]` para organización, `[HasCompanyPermission]` para empresa y `[HasPlatformPermission]` para plataforma. No compares roles ni claims dentro del controller.
5. **Calculalo desde el servidor.** Los permisos de organización salen de las asignaciones activas del tenant de `tenant_id`; nunca aceptes el tenant desde el cuerpo o la URL.
6. **Actualizá los roles y su caché.** El commit de `RoleService` avanza la generación de los roles de la organización y la caché de permisos deja de servir lo anterior ([Caché](/rules/cache)). Una constante nueva que no cambia ningún rol no cambia la caché.
   - Si cambia `SystemRoles.CreateDefaults`, la fábrica solo alcanza a las organizaciones nuevas: generá además una migración de datos para las plantillas de sistema ya guardadas. Agregá únicamente los permisos que faltan a los roles de sistema con el nombre, el alcance y la empresa esperados, dentro del scope RLS de cada organización Business, sin tocar roles personalizados ni otros permisos. El modelo es `SystemRoleAssistantPermissions`.
   - Como el SQL se saltea el guardado, la misma migración avanza la generación `t:<organización>:roles` de cada organización que toca (`INSERT … ON CONFLICT ("Tag") DO UPDATE SET "Generation" = "Generation" + 1` sobre `platform."CacheTagVersions"`), así ninguna copia sirve los permisos anteriores. Se aplica antes del tráfico.
   - Un upgrade aditivo de permisos no se deshace en su `Down` y condiciona el retiro de un módulo: lo que pasa con los del Asistente está en [quitar el Asistente, «Permisos persistidos y aprovisionamiento»](/guides/quitar-asistente#permisos-persistidos-y-aprovisionamiento).
7. **Probalo.** Actualizá el test de catálogo del Domain, `PermissionTextsTests`, el orden de grupos en `RoleServiceTests` y el test de autorización HTTP. Si el área es nueva, cubrí el 403 por permiso ausente y el 404 de un tenant ajeno, y verificá el catálogo traducido con integración.

No cambies la seed global para inventar usuarios u organizaciones. Los roles de sistema se preparan por tenant cuando nace una organización real; los tests crean los suyos en su propia base.
