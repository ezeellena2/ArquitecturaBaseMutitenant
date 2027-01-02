---
title: "Cómo leer un flujo del backend"
sidebarTitle: "Seguir un pedido completo"
icon: "route"
description: "Del clic en la pantalla a la base y la vuelta, con un rol de ejemplo."
---

No hace falta empezar por los `using` ni entender toda la solución. Elegí una acción que realiza una persona y seguí sus llamadas en este orden:

`Controller → interfaz del servicio → servicio → helper o regla de Domain → puerto → implementación de Infrastructure`

El controller traduce HTTP a una operación. El servicio coordina validaciones, reglas y guardado. Domain expresa conceptos y errores del negocio. Un puerto (`I…Repository`, `I…Reader`, `I…Service` de integración) dice qué necesita el servicio; Infrastructure implementa el acceso a base o proveedor externo.

## Crear, editar y borrar

Es el recorrido de casi todas las áreas. Lo propio de cada una está en su ficha.

**Cómo se crea algo, con un rol de ejemplo:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Guarda el formulario (un doble clic no crea dos)"] --> B["Se comprueba el permiso"]
  B -->|"No lo tiene"| X["403: no se crea"]
  B -->|"Lo tiene"| C["Se revisan los datos"]
  C -->|"Algo está mal"| Y["400: se marca el campo"]
  C -->|"Están bien"| D["Se comprueban las reglas y se guarda todo junto"]
  D -->|"El nombre ya existe"| Z["409: no se crea"]
  D -->|"Sale bien"| E["201: queda creado"]
```

**Cómo se edita:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Abre la ficha, que trae su versión"] --> B["Guarda los cambios con esa versión"]
  B -->|"Sin permiso"| X["403: no se cambia"]
  B -->|"Con permiso"| C["Se revisan los datos y las reglas"]
  C -->|"Algo no cumple"| Y["Se avisa y no se guarda nada"]
  C -->|"Cumple"| D["¿Alguien lo cambió antes?"]
  D -->|"Sí"| Z["409: no se pisa el cambio ajeno"]
  D -->|"No"| E["Se guarda todo junto"]
```

**Cómo se borra:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Elige borrar y lo confirma"] --> B["Se comprueba el permiso"]
  B -->|"No lo tiene"| X["403: no se borra"]
  B -->|"Lo tiene"| C["¿Está en uso?"]
  C -->|"Sí"| Y["409: no se borra"]
  C -->|"No"| D["¿Alguien lo cambió antes?"]
  D -->|"Sí"| Z["409: no se borra"]
  D -->|"No"| E["Se borra y queda en la auditoría"]
```

## Ejemplo completo: crear un rol, del clic a la base y la vuelta

Roles es el área de referencia: lo que veas acá se repite en las demás.

**En la pantalla** (repo del front)

1. «Crear rol» lleva a `/org/roles/nuevo`. El botón, en [`RolesPage`](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/src/areas/business/roles/pages/RolesPage.tsx), y la ruta piden `roles.manage`. Es comodidad: quien decide es el back.
2. [`RoleEditorPage`](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/src/areas/business/roles/pages/RoleEditorPage.tsx) valida lo escrito y lo manda con `useIdempotentMutation`, que suma una clave: un doble clic no crea dos roles.
3. `createRole` hace `POST /api/roles`. `httpClient` agrega el token y el idioma. En desarrollo, Vite se lo pasa a la Api.

**Quién sos y qué podés**

4. Se valida el token. [`TenantResolutionMiddleware`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/Tenancy/TenantResolutionMiddleware.cs) toma de ahí el acceso y la organización, y comprueba que tu cuenta, la organización y tu membresía sigan activas. La organización nunca viene en el pedido.
5. [`RolesController`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/Controllers/Organization/RolesController.cs) declara `[Access(Access.Business)]`, `[HasPermission(Permissions.Roles.Manage)]` e `[Idempotent]`. [`PermissionAuthorizationHandler`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/Authorization/PermissionAuthorizationHandler.cs) lee tus permisos de ese momento, que no viajan en el token. Sin sesión responde 401, y sin el permiso, 403.

**El caso de uso**

6. El controller arma un `CreateRoleRequest` y llama a [`RoleService.CreateAsync`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Services/Roles/RoleService.cs).
7. Antes de la transacción corren el validador y las reglas de `Role.Create`.
8. Adentro de una sola transacción se comprueba que no des permisos que no tenés y que el nombre no exista, y se agrega el rol.
9. Al abrir la conexión, `TenantConnectionInterceptor` le dice a PostgreSQL cuál es la organización. Al guardar, otros interceptores completan `TenantId` y dejan el rastro de auditoría. RLS rechaza una fila de otra organización aunque el código se equivoque.
10. Si otro pedido guardó el mismo nombre un instante antes, frena el índice único y el servicio devuelve `RoleErrors.AlreadyExists`.

**La vuelta**

11. Si salió bien, la Api responde 201. La pantalla avisa, abre el rol y vuelve a pedir la lista.
12. Si salió mal, el error viaja con su código y su texto de `Errors.resx`. `errors.ts` de Roles dice a qué campo corresponde, y «Ya existe un rol con ese nombre.» aparece debajo de **Nombre**.

## Otro ejemplo: vincular Google a una cuenta

No pasa por permisos de una organización y muestra cómo un servicio delega en un helper.

1. [`ExternalLoginController`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/Controllers/Auth/ExternalLoginController.cs) recibe el callback de Google. Si el `state` protegido indica que la persona quiso vincular su cuenta, obtiene el usuario esperado y el usuario de la sesión y llama a `IAccountGoogleService.LinkAsync`.
2. [`IAccountGoogleService`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Interfaces/Services/IAccountGoogleService.cs) muestra el contrato: recibe `LinkGoogleRequest` y devuelve `Task<Result>`. Todavía no dice cómo se implementa.
3. [`AccountGoogleService`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Services/Identity/AccountGoogleService.cs) lee el ingreso externo temporal y lo cierra. Comprueba que vino de Google, que corresponde al usuario en sesión y que Google verificó el correo. Si falla una comprobación, devuelve un error de Domain.
4. Si todo es válido, el servicio abre una transacción con `IUnitOfWork` y delega en [`GoogleMethodLinker`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Services/Identity/GoogleMethodLinker.cs). Ese helper bloquea la cuenta y los identificadores, evita asociar un ingreso que pertenece a otra persona, crea el método y prepara el aviso. Los repositorios y puertos que usa terminan en Infrastructure.

Este recorrido vincula Google a una **cuenta existente**. El registro o ingreso con Google siguen otro camino del mismo controller.

## Cómo leer las líneas

| En el código | Qué significa |
|---|---|
| `using …` | Nombres de otras piezas que usa el archivo. Leelos después, si necesitás seguir una llamada. |
| `namespace …` | Área y capa a la que pertenece el tipo. |
| `internal sealed class X(a, b) : IX` | Clase visible en su proyecto, que no se hereda; recibe `a` y `b` por inyección y cumple el contrato `IX`. |
| `Task<Result>` y `await` | Trabajo asincrónico que termina con éxito o con un error esperado. `Result<T>` también lleva un valor si hubo éxito. |
| `CancellationToken ct` | Permite cancelar la operación si termina la petición. |
| `if (…) return XErrors.Y` | Una condición que corta el flujo con un error conocido. Leé primero estas salidas y luego el camino que llega al último `return`. |
| `ExecuteInTransactionAsync(…, CommitPolicy.OnSuccess, ct)` | Agrupa la escritura en una transacción y confirma cuando el `Result` indica éxito. |
| `OperationLog.RunAsync(…)` | Envuelve la operación con el registro técnico previsto para servicios; la regla de negocio está dentro. |

## Una ruta rápida en Visual Studio

- Empezá por el método del controller y seguí solo las llamadas del recorrido que te interesa.
- **F12** abre la definición de un servicio, helper, interfaz o tipo de error. **Alt+F12** permite verla sin salir del archivo; **Mayús+F12** muestra quién usa esa pieza.
- Preguntate: ¿qué entra?, ¿qué puede fallar?, ¿qué cambia?, ¿dónde empieza la transacción? Cuando un método solo delega, seguí la pieza delegada.
- Al abrir un archivo, leé primero su `/// <summary>`: [dice para qué existe y por qué](/rules/capas-y-flujo). También aparece al pasar el cursor sobre el nombre de la clase. A algunos archivos viejos todavía les falta; el código y los tests muestran el detalle.
- Los comentarios de un método o un bloque aclaran una decisión, una regla o un efecto que el nombre no dice. Por ejemplo, [`AccessErrors`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Domain/Tenancy/AccessErrors.cs) reúne los rechazos de acceso: sus constantes son códigos estables para las traducciones y su `Error.Forbidden` termina en un HTTP 403.

Las reglas generales de carpetas y capas están en [`backend.md`](/architecture/backend); los recorridos del producto, en `docs/features/`.
