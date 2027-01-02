---
title: "Paginado, orden y búsqueda"
sidebarTitle: "Listados y búsqueda"
icon: "list-filter"
---

<Info>
**Regla:** todo listado que puede crecer se acota en el backend. Usá páginas cuando la pantalla necesita el total y cursor para recorridos cronológicos como auditoría, eventos y mensajes. Ambos parten de 10 filas por defecto, también en pantalla (348). Un catálogo cerrado puede devolverse completo.
</Info>

**Qué pasa con un pedido de un listado por páginas:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#ECFDF5','primaryBorderColor':'#059669','primaryTextColor':'#064E3B','lineColor':'#059669','edgeLabelBackground':'#ECFDF5','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Se pide una página de un listado"] --> B["Se revisan página, tamaño, orden y búsqueda"]
  B -->|"Algo no vale"| C["400 con el dato que está mal"]
  B -->|"Vale"| D["Se aplican los filtros y la búsqueda"]
  D --> E["Se ordena y se cuenta el total"]
  E --> F["Se traen solo las filas de esa página"]
```

## Cómo se hace
1. **El pedido:** `record ListXRequest : PagedRequest` con sus `SortableFields`. Los tamaños son los de `PagedRequest.AllowedPageSizes`, y `PagedRequestValidator<ListXRequest>` valida contra ellos; una lectura que trae menos filas le pasa su tope, un subconjunto de esos tamaños.
2. **El lector** comparte `ApplyXFilters` con los conteos, busca con `ApplySearch`, ordena con `ApplySort` y pagina con `ToPagedResultAsync`. La última clave de orden debe ser única, por ejemplo `Id` o `MemberId`.

```csharp
// En RoleReader, roles ya tiene los filtros y la proyección RoleSortRow.
var ordered = roles.ApplySort(SortDescriptor.Parse(request.Sort), Sort, DefaultSort, role => role.Id);
var page = await ordered.ToPagedResultAsync(request, cancellationToken);
```
3. **La respuesta.** Una página válida posterior a la última devuelve `items` vacío y el `totalCount` real. `page.Map(...)` y `page.WithItems(...)` conservan ese total. Usá `PagedResult.Empty<T>(request)` solo cuando el total sea cero y `PagedResult.Slice(...)` para colecciones acotadas en memoria.
4. **El contrato HTTP:** `<X>Query` con `page`, `pageSize`, `sort`, `search` y los filtros, mapeado a mano. OpenAPI publica los tamaños permitidos en cada ruta paginada.

### La búsqueda
- `ApplySearch` no distingue acentos ni mayúsculas y escapa `%` y `_`. Cada columna buscable lleva un índice trigram sobre `f_unaccent(lower(col))`, en una migración con SQL (`IX_<Tabla>_Search_<Columna>`).
- Para buscar entre varios valores de una fila (los correos verificados de una persona), cada tabla filtra con `ApplySearch` y las partes se combinan con `Contains`, como `MemberSearch`. Una columna con conversor se busca con `EF.Property<string>`.
- **Lo que una lista muestra tapado no se busca:** los candidatos a sumar a una empresa muestran el correo con `PersonalDataMask` y se buscan solo por nombre.
- **Una búsqueda escrita en SQL** usa la misma expresión, tiene su índice y entra en la lista de `SearchIndexTests`: la auditoría de la organización (`OrganizationAuditReader`, sobre el jsonb de los cambios) y los parecidos que nombra el asistente (`FormCatalogReader.ListItemCandidatesAsync`).
- **Una búsqueda sin índice** va solo sobre una proyección acotada a un padre de pocas filas, como `FormRecordReader.ListFacetOptionsAsync`; `SearchIndexTests` la declara con su motivo.

### El orden
- Toda columna con un dato que muestra la pantalla está en el `SortMap`, y su nombre es el `id` de la columna en el front. No ordenan las acciones, un ícono, varios valores, una columna cifrada ni el nombre de una cuenta en un módulo.
- Cada campo de un `SortMap` tiene su índice: `(TenantId, campo, Id)` en una tabla privada, o uno que termina en `(campo, Id)` en una global. Si ordena una proyección, `SortIndexTests` declara su columna o por qué no la tiene.
- `ApplySort` pone lo vacío al final en los dos sentidos, ordena un enum por su orden de declaración (no por su texto), admite varias claves con un tipo anónimo y, con el mismo valor, sigue el orden por defecto y después el desempate.
- Los textos los ordena la collation ICU `es-AR` de la base, sin `ToLower` ni `COLLATE` a mano ([Entidades y tablas](/rules/persistencia-ef)).

### Cuándo cambia algo
- **Por cursor.** `ToCursorResultAsync` ordena por instante UTC e `Id` descendentes. Lee una fila extra para saber si hay más, sin calcular el total. Un cursor inválido devuelve 400 `Validation.Failed` con `errors.after`. Al consultar una herramienta, `CapabilityInvoker` devuelve el mismo error de validación con el argumento `cursor`. El turno puede continuar sin datos de esa lectura.
- **Tandas con tope.** `MemberDirectoryReader` y `WhatsAppContactReader` usan `Skip(query.Offset).Take(query.Limit + 1)` para detectar si hay más. También son válidos los topes de lotes internos.
- **Filtros privados** (las respuestas de un formulario) van en el cuerpo de un `POST …/search`, nunca en la dirección: solo lee, responde 200 y no lleva `[Idempotent]`. El `ToString` del pedido no muestra los filtros, y la dirección que se comparte lleva solo el orden, las columnas y lo que no es privado (en el front, los filtros quedan en memoria).
- **Un arreglo viejo** de un recurso que crece devuelve solo la primera página de 10, lleva `BoundedLegacyCollection` con su ruta paginada sucesora y se publica como `deprecated`.

## Prohibido
| Qué | Por qué | Lo frena |
|---|---|---|
| Una lista sin paginar en el contrato HTTP | crece sin tope | `GrowingCollectionContractTests` |
| Un campo de `SortMap` sin su índice | el orden recorre la tabla entera | `SortIndexTests` |
| Una columna buscable sin su índice trigram | la búsqueda recorre la tabla entera | `SearchIndexTests` |
| Sustituir la búsqueda de texto por `Contains` o un patrón manual | puede cambiar el tratamiento de acentos y comodines | el [arnés del cambio](/guides/reglas-del-cambio) avisa en lectores y repositorios ante `Contains(request.Search)` y `Like` o `ILike` sin escape explícito |
| Repetir la fórmula de paginado por número y tamaño en un lector o repositorio | se pierden las guardas del total y del rango | el arnés frena el cálculo directo con `Page` y `PageSize` y avisa ante `new PagedResult<T>` |
| Pedir el total de filas al recorrer por cursor una tabla que crece | el total cuesta cada vez más | `CursorPaginationTests` captura el SQL de las tres páginas del helper de cursor y rechaza `COUNT`. Revisá también los readers propios |

## Copiá de
- `Infrastructure/Persistence/Readers/RoleReader.cs` y `Application/Models/Roles/ListRolesRequest.cs`; `Infrastructure/Persistence/Readers/CompanyReader.cs` para un listado con sus conteos por filtro.

## Lo verifica
- `AssistantToolsExecutionTests` y `HelpdeskMcpCursorTests` prueban un cursor truncado en Soporte, Auditoría y MCP. La ruta HTTP sigue señalando `after`.
- `PaginationContractsTests`: `Map`, `WithItems`, `Empty` y `Slice` conservan la página y el total, y `Slice` rechaza un rango inválido.
- `SortIndexTests`: cada campo de cada `SortMap` tiene su índice y corre en PostgreSQL en los dos sentidos.
- `SearchIndexTests`: cada columna buscable, también en SQL y en los módulos, tiene su índice trigram con la misma expresión.
- `SortMapTests` y `ListSortTests`: lo vacío al final, el orden de un estado, varias claves y el desempate, en memoria y con datos reales.
- `GrowingCollectionContractTests`: ninguna colección del contrato crece sin tope, ni dentro de una respuesta anidada.
- `FormRecordsTests`: los filtros de las respuestas van solo en la ruta o en el cuerpo, y una página fuera de rango vuelve vacía con su total.

## Detalle
[Ciclo de vida](/rules/ciclo-de-vida) · [backend.md §9, «Paginado, orden y búsqueda»](/architecture/backend-datos#paginado-orden-y-búsqueda)
