---
title: "Agregar un área"
icon: "square-plus"
description: "De la entidad a la pantalla, y qué falla si falta algo."
---

Receta breve para un CRUD nuevo que pertenece a una organización. Antes de empezar, leé [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/AGENTS.md), [backend.md](/architecture/backend), [multitenancy.md](/architecture/multitenancy) y las fichas de cada pieza. La referencia implementada es [Roles](/features/roles). Seguí la [forma de trabajo](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/AGENTS.md#forma-de-trabajo), con TDD y commits chicos; no agregues una capa nueva si el área no la necesita.

**Antes del primer commit.** Cada commit que toca `src/` pide el manual actualizado o una línea en su mensaje. Mientras el área no se vea, usá la línea, con el motivo real: `QA-interno: entidad y reglas de Sucursales, todavía sin ruta ni pantalla`. El commit que prende la pantalla lleva la página del manual, su captura y «Para probar». Al final está [lo que falla si te olvidás de algo](#lo-que-falla-si-falta).

Para un módulo B2C, seguí [Personal](/features/personal): el dato privado vive en el espacio personal, las rutas Consumer no piden permisos explícitos y la receta cubre publicación, interacción y baja de la copia. Copiá su CRUD de `TestFeatures` y las pruebas de aislamiento entre personas y accesos. Una bandeja Business real conserva sus permisos del catálogo.

## Pasos

**Cómo se suma un área, de punta a punta:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Clasificás el dato y quién entra"] --> B["Escribís el dominio y sus errores"]
  B --> C["Sumás la base: aislamiento y migración"]
  C --> D["Armás pedidos, servicio y permisos"]
  D --> E["Exponés las rutas"]
  E --> F["Probás la conducta y actualizás el contrato"]
  F --> G["Programás la pantalla con su tablero aprobado"]
  G --> H["Sumás Asistente, MCP y documentación"]
```

1. **Clasificá el dato y la puerta.** Decidí si es privado del tenant (`ITenantOwned` + esquema `tenant` + RLS), público (`IPublishedByBusiness` + `public_site`) o compartido (`IConsumerBusinessShared` + `engagement`). La ruta B2B declara `[Access(Access.Business)]`; la B2C declara Consumer. Un subdominio solo resuelve contenido público publicado. Definí también la [ubicación de los datos](/rules/persistencia-ef) y anotá la tabla en el [inventario](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/almacenamiento/10-almacenamiento-hibrido/inventario.md#tablas).
2. **Dominio primero.** Creá `Domain/<Área>/<Entidad>.cs` y `<Entidad>Errors.cs`; expresá las reglas en métodos de la entidad y devolvé `Result`. Cada código de error lleva su texto en `Errors.resx` y `Errors.en.resx`. Probá transiciones y límites en `Domain.UnitTests` antes del código.
3. **Persistencia y aislamiento.** Creá los puertos específicos en `Application/Interfaces/Persistence`, la configuración EF y el repositorio/lector en Infrastructure. Para datos privados, usá el helper RLS del tipo correcto; no asignes columnas de tenant a mano ni ignores filtros. Sumá el `DbSet` a `ApplicationDbContext`. Generá la migración, con el `GRANT` a `mt_app` de cada tabla y los índices de cada orden y búsqueda ([migración](/guides/migracion)), leé su SQL y probá RLS con PostgreSQL aislado. Registrá el repositorio y el lector en `Infrastructure/Persistence/PersistenceRegistration.cs`. Si un índice único traduce una regla (un nombre repetido), su nombre va en `UniqueKeys` y el servicio traduce el choque a su `Error` ([Entidades y tablas](/rules/persistencia-ef)).
4. **Pedidos y validación.** Definí `*Request`, `*Response`, filas de lectura y validadores en Application. Reutilizá `PagedRequest` y `PagedRequestValidator<T>` (el lector busca con `ApplySearch`), los catálogos de referencia y `ValidationRules`. No expongas EF ni contratos HTTP desde Application.
5. **Servicio.** Agregá `I<X>Service` y `<X>Service`; copiá la estructura de [`RoleService.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Services/Roles/RoleService.cs). Registralo, con sus helpers, en `Services/<Área>/<Área>Registration.cs`, como `RolesRegistration.cs`, y llamá a ese registro desde `AddApplication()`. Cada método público que escribe valida afuera y abre exactamente una `IUnitOfWork`; adentro toma locks antes de leer. Los servicios usan repositorios/readers explícitos, devuelven `Result` y envuelven métodos públicos en `OperationLog.RunAsync`.
6. **Permisos y textos.** Sumá la clave a `Permissions` y a su lista (`OrganizationScoped` o `CompanyScoped`; `All` las une), con sus textos en `Permissions.resx` y `Permissions.en.resx`. El Dueño (`TenantAdmin`) recibe `Permissions.All`, así que una clave nueva cambia su plantilla: las organizaciones que ya existen necesitan la migración de [Agregar un permiso](/guides/permiso-nuevo). Aplicá `[HasPermission]` a cada operación protegida. Si el acceso es de empresa o plataforma, usá su atributo específico y su catálogo.
7. **Borde HTTP.** En `Api/Contracts/<Área>` agregá entradas nullable con `ToString()` que no exponga datos personales; en `Api/Controllers/`, dentro de la carpeta del acceso (`Organization/` para lo de una empresa), traducí HTTP → servicio → resultado. Incluí `[Access]`, permiso, idempotencia en escrituras que la requieren, respuestas ProblemDetails y códigos de éxito/error del OpenAPI.

   **¿Es un módulo opcional?** Seguí [módulos habilitados](/rules/modulos-habilitados): su clave y su alcance van en un `IFeatureDefinitionContributor`, y su controller lleva `[FeatureGate(clave)]` además del acceso y el permiso.
8. **Pruebas de conducta.** Cubrí unidad, HTTP y aislamiento: 401/403, validación, acceso cruzado como 404, concurrencia, idempotencia y paginado si corresponde. Los tests crean sus propios usuarios y organizaciones en su base; no agregues fixtures de negocio a Development.
9. **Contrato y arnés.** El build regenera `docs/contracts/openapi.json`; en el front, `npm run contracts` regenera los tipos y `contracts:check` detecta la deriva. Sumá cada ruta nueva a `ExplicitRouteInventoryTests` y escribí los punteros de las carpetas nuevas.
10. **Interfaz.** La pantalla copia su tablero aprobado; si no existe, se dibuja y se aprueba antes de programarla. Seguí la receta del front, [cómo agregar una pantalla](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/docs/architecture/frontend.md), que llama al contrato generado y muestra los estados y errores que define la API.
11. **El asistente, reportes y MCP** (desde «Acciones del asistente» y E14–E25). Si una pantalla del área crea, edita, da de baja, reactiva o elimina, declará sus acciones para que la IA las prepare y la persona las confirme ahí: son cuatro piezas, sin código de IA, con `<Área>ActionSource`, sus textos, el adaptador de la pantalla y sus casos ([agregar una acción](/guides/agregar-una-accion-al-asistente), [0068](/decisions/0068-acciones-del-asistente)).

    **Cada escritura de Empresa publicada por MCP necesita un escritor.** Copiá [`RoleMcpWriter.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/Modules/Integrations/Mcp/Writers/RoleMcpWriter.cs), registralo en `McpActionWritersRegistration.cs` y escribí la sección de cada herramienta en la ficha de tu área (`docs/features/<área>.md`) o en [`features/mcp.md`](/features/mcp), con su «Llamada» y su «Respuesta». Además, aplicá la [ADR 0074](/decisions/0074-ia-integral-reportes-y-mcp) y la [Base común de IA](/guides/agregar-una-herramienta-al-asistente): declará `<Área>ReadSource` (con `Exposure`, `Routes`, `Screen`, `Texts` y `CapabilityAssistantProjection`), `<Área>ScreenSource` para tus pantallas privadas, y revisá la cobertura con [`/arquitectura-ia`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/.agents/skills/arquitectura-ia/SKILL.md).
    En `tests/ArquitecturaBaseMultitenant.ArchitectureTests/CapabilityCoverage/<área>.tsv`, documentá las exclusiones con ruta, canal y motivo. La lista de partida de `pendientes.tsv` solo puede disminuir. Retirá las rutas que cubriste. Agregá las preguntas con y sin permiso en `tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/TestFeatures/ChannelQuestions/<área>/`. Comprobá el catálogo de [la aplicación](/features/asistente#qué-podés-pedirme) y el de [la credencial](/features/mcp#herramientas) por separado.

12. **Documentación.** Escribí `docs/features/<área>.md` y, en cada carpeta del área, un `AGENTS.md` de una línea que lo nombre, con su `CLAUDE.md` (solo `@AGENTS.md`), como pide [arnes.md](/architecture/arnes) §3. Sumá la página del manual en `docs/manual/<área>/`, con su captura ([documentación](/rules/documentacion)). Durante el trabajo alcanzan los tests del área y el build del proyecto.

## Lo que falla si falta

| Si sumás… | También va en… | Si falta, falla |
|---|---|---|
| un código de error | `Errors.resx` y `Errors.en.resx` | `ErrorCodeTests` |
| una tabla | su `GRANT` a `mt_app`, en la migración | `RuntimeRoleTableGrantsTests` |
| una tabla | `TableRetention.txt`, en `ArchitectureTests`: quién la limpia o por qué se conserva | `TableRetentionTests` |
| una tabla | el [inventario de almacenamiento](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/almacenamiento/10-almacenamiento-hibrido/inventario.md#tablas) | `StorageLocationTests` |
| una entidad auditada | `Entity.<X>`, `AuditSummary.<X>` y `Field.<dato>`, en `Audit.resx` y `Audit.en.resx` | **nada avisa:** el historial dice «un registro» en lugar de «una sucursal» |
| una carpeta en `src/` | `TEMAS`, en [`destinos.mjs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/scripts/tocado/destinos.mjs) | `destinos.test.mjs` |
| una carpeta en `Application/Services` o un módulo | su área y sus respuestas a cada pieza común, en `CommonPieces.txt` ([la regla](/rules/integrarse-con-lo-comun)) | `CommonPieceIntegrationTests` |
| un `AGENTS.md` de carpeta | su fila en el [mapa](/architecture/arbol#mapa-de-carpetas--punteros) de ese repo | `HarnessTests` y, en el front, `harness.test.ts` |
| una ruta con un id | su caso ajeno en `RouteIsolationMatrixTests` | ese mismo test |
| una ruta de Empresa o Plataforma | su lectura, reporte o acción, o el motivo de exclusión por canal en `CapabilityCoverage/<área>.tsv` | `CapabilityCoverageTests` |
| una acción con destino que guarda por MCP | escritor y consulta del destino declarada para la credencial | `CapabilityDeclarationTests` |
| un permiso de organización | `organizationPermissions`, en `src/auth/usePermissions.ts` del front | `usePermissions.test.ts` |
| una ruta del front | `docs/contracts/frontend-routes.json`. Se regenera desde el front con `UPDATE_FRONTEND_ROUTES=1` y `npx vitest run src/test/frontend-routes-contract.test.ts` | ese mismo test |
| una ficha en `docs/features/` | el menú de la web, en [`menu.mjs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/scripts/docs-site/menu.mjs), con su nombre corto, su ícono y una línea | el trabajo «Manual y QA» del CI |

## Cuando el área guarda datos privados de una membresía

1. Leé el período vigente por `IMemberReader` y seguí la [regla de membresía](/rules/multitenancy#período-de-membresía) para guardarlo y revalidarlo. El período queda en el servidor.
2. Implementá `IMembershipEndParticipant` en tu área y registralo como en `Application/Modules/Assistant/Services/AssistantMembershipEndParticipant.cs` y `AssistantModule.AddRetention`. Usá el contexto que entrega `OrganizationUserAccessRemover` dentro de la transacción de salida.
3. Si puede entrar una escritura privada durante la salida, coordiná ambos caminos sobre la misma fila y revalidá el acceso después del bloqueo. Copiá el caso de carrera de `AssistantMembershipEndTests`. Verificá también la baja de cuenta y el reingreso en la misma organización.

Usuarios y la baja de cuenta comunican la salida. El chat limpia conversaciones y Formularios limpia datos de la persona sin cambiar la conservación de respuestas. Las primeras copias del período corresponden al [historial de avisos](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/notificaciones/etapas/n01-bandeja/plan.md) y a [Soporte](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/soporte/spec.md). La marca de leído de un pendiente y las preferencias del tablero de Formularios (tarjetas ocultas y forma de contar) conservan su alcance actual. No guardan el contenido de una conversación ni de una respuesta.

Al adaptar un área anterior, separá lo que pertenece a la organización de lo privado de cada persona. Conservá los registros de la organización con sus controles de acceso. No adjudiques datos privados antiguos al período actual solo porque coincide la cuenta o el miembro. Si no podés comprobar que pertenecen al período vigente, excluilos de la lectura y de los envíos y aplicá la política de retención del área. Probalo con una salida y un reingreso.

## Cuando el área genera avisos

Identificá el hecho, quién decide si sigue vigente y qué ve cada parte. Para una tarea de Inicio usá el flujo de [pendientes](/features/inicio). Para la campana y la invalidación después del commit seguí [Notificaciones](/features/notificaciones). La [ficha de integración](/features/notificaciones-integracion) separa lo disponible de las extensiones planificadas y trae un ejemplo de alta de un origen. Registrá en la ficha del área el dueño del efecto y la prueba de que retirar el módulo no deja emisiones activas.

## Ejemplo mínimo para validar esta receta

En un checkout descartable, modelá `Tags` como dato privado de la organización: entidad con `ITenantOwned`, tabla con RLS, servicio y ruta Business con `tags.read`/`tags.manage`. No agregues menú ni pantalla. La verificación mínima es que el proyecto compile, el test de dominio pase y una consulta/escritura no atraviese el tenant en un test de PostgreSQL. Eliminá el esqueleto temporal al terminar; no debe quedar diff en el repositorio principal.
