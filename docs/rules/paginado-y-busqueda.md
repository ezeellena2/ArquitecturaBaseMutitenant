# Paginado, orden y búsqueda

**Regla:** todo listado pagina en el backend. La regla es **por páginas**, con 10 filas por defecto. Las tablas que solo crecen (auditoría, eventos, mensajes) paginan **por cursor**.

## Cómo se hace
- **Pedido:** `record ListXRequest : PagedRequest` con `SortableFields = ["name", "createdAtUtc"]`. `PagedRequest.AllowedPageSizes` es la colección inmutable única de tamaños: 10 (por defecto), 20, 50 o 100.
- **Validador y contrato:** `PagedRequestValidator<ListXRequest>` valida contra esa colección; OpenAPI publica el mismo enum numérico en `PagedRequest.pageSize` y en el parámetro `pageSize` de cada ruta paginada. Una lectura que trae menos filas por vez (las opciones de una pregunta, E14) le pasa al validador su tope, un subconjunto de esos tamaños, y el error lo dice («entre 1 y 50»).
- **Reader:**
  ```csharp
  private static readonly SortMap<Role> Sort = new() { ["name"] = r => r.Name, ["createdAtUtc"] = r => r.CreatedAtUtc };
  return await query.ApplyXFilters(request).ApplySearch(request.Search, r => r.Name)
      .ApplySort(SortDescriptor.Parse(request.Sort), Sort,
          new SortDescriptor("name", Descending: false), r => r.Id)
      .Select(r => new RoleRow(...))
      .ToPagedResultAsync(request, ct);
  ```
- **Respuesta:** `PagedResult<XRow>`. Una página fuera de rango devuelve `items` vacío con el `totalCount` real, sin error.
  - Para pasar las filas a otra forma sin tocar `page`, `pageSize` ni `totalCount`: `page.Map(...)` o `page.WithItems(...)`. Una página vacía es `PagedResult.Empty<T>(request)`, y un catálogo cerrado que se pagina en memoria usa `PagedResult.Slice(...)`, con las guardas de `ToPagedResultAsync`.
- **Filtros y conteos:** una sola función `ApplyXFilters`, que usan el listado y `GET …/filter-counts`.
- **Búsqueda:** siempre `ApplySearch`. No distingue acentos ni mayúsculas y escapa `%` y `_`. Cada columna buscable lleva un índice GIN trigram sobre `f_unaccent(lower(col))`, en una migración con SQL (`IX_<Tabla>_Search_<Columna>`).
  - Para buscar entre varios valores de una fila (todos los correos verificados de una persona), cada tabla filtra con `ApplySearch` y las partes se combinan con `Contains`: `MemberSearch` lo hace para Usuarios y Miembros de empresa. Una columna con conversor (un `Email`) se busca con `EF.Property<string>`.
  - **Lo que una lista muestra tapado no se busca:** a quién sumar a una empresa (`GET /api/companies/{companyId}/candidates/paged`) muestra el correo con `PersonalDataMask` y se busca solo por nombre; buscar por correo lo destaparía de a una letra.
  - **Excepción, la auditoría de la organización:** `OrganizationAuditReader` busca con SQL en el texto de los cambios, porque `Changes` es jsonb y `ApplySearch` no lo pasa a texto. Usa la misma expresión (`public.f_unaccent(lower("Changes"::text))`, y la del tipo) y tiene sus índices (`IX_AuditEntries_Search_Changes` y `IX_AuditEntries_Search_EntityType`). A quien actuó lo busca por nombre con `ApplySearch`. Una búsqueda nueva en SQL entra en la lista de `SearchIndexTests` con su expresión e índice.
  - **Los parecidos de las opciones que nombra el asistente (E12):** `FormCatalogReader.ListItemCandidatesAsync` busca de una vez varias opciones con `unnest` y `LATERAL`, que `ApplySearch` no arma; usa la misma expresión sobre el texto y el código (`IX_FormCatalogItems_Search_Text` y `_Code`) y está en esa lista, que mira también los readers de los módulos.
  - **Excepción, las opciones de catálogo de «Filtros» (E15):** `FormRecordReader.ListFacetOptionsAsync` busca con `ApplySearch` la última etiqueta sellada de cada opción, que es una proyección agrupada sobre las filas de una sola pregunta, ya acotadas por `(TenantId, FieldId, ChoiceId)`. No lleva índice trigram, porque la consulta no lo usaría y pesaría en cada respuesta que se guarda. `SearchIndexTests` la declara entre las `Projections` del módulo, con su reader, su campo y su motivo, y una búsqueda con el mismo nombre en otro reader sigue pidiendo su índice. Una búsqueda sobre una proyección sin índice entra ahí solo si está acotada a un padre de pocas filas.
- **Índices:** cada campo de un `SortMap` tiene su índice: `(TenantId, campo, Id)` en una tabla privada y uno que termina en `(campo, Id)` en una global. El `SortMap` es un campo estático del lector; si ordena una proyección, `SortIndexTests` declara la columna de cada campo, o ninguna si sale de la cuenta global (nombre o correo), de una cuenta en SQL (el estado de una persona, las personas o los permisos de un rol, los miembros de una empresa, los integrantes de un equipo, los entregados de una difusión) o de una lista acotada a un padre que ordena sus pocas filas (los destinatarios de una difusión).
- **Orden de textos:** lo da la collation ICU `es-AR` de la base ([persistencia-ef](persistencia-ef.md)), sin `ToLower` ni `COLLATE` a mano.
- **Qué ordena** (decisión 264 de la [hoja de ruta de formularios](../plans/2026-10-12-formularios-dinamicos-hoja-de-ruta.md)): toda columna con un dato que muestra la pantalla está en el `SortMap`; no entran las acciones, un ícono ni varios valores. Lo vacío va al final en los dos sentidos (en un orden descendente o con varias claves, `ApplySort` ordena primero por «es nulo»), y un estado o un tipo ordena por el orden de su circuito: como acá los enums se guardan como texto, con un `CASE` en su orden de declaración, nunca por su texto. Un campo puede ordenar por varias claves (el número de una respuesta: su prefijo y su número), y una columna dinámica suma su id (`sortFieldId`). Las tablas cuyo orden es un dato (las opciones de un catálogo) y las colas («Por aprobar») no ordenan por columnas, ni una columna con contenido cifrado de un chat (`WhatsAppChatContentTests`) o con el nombre de una cuenta en un módulo, que no lee identidad (`IdentityStorageAccessTests`). `ApplySort` lo hace solo: un campo que devuelve un enum ordena por su circuito, uno con un tipo anónimo (`row => new { row.Prefix, row.Number }`) por cada clave y queda vacío si le falta alguna, y con el mismo valor sigue el orden de siempre de la lista (`defaultSort`) y después el desempate. El nombre de cada campo es el `id` de su columna en el front.
- **Cursor:** `CursorRequest`, `CursorResult<T>` y `ToCursorResultAsync`. Orden fijo por instante UTC e Id, del más nuevo al más viejo; sin total. `CursorCodec` codifica ambos en base64url; un cursor inválido devuelve 400 `Validation.Failed` con `errors.after`.
- **Contrato HTTP:** `<X>Query` con `page`, `pageSize`, `sort`, `search` y los filtros, mapeado a mano.
- **Filtros en el cuerpo (E15):** una lectura con filtros privados (las respuestas de un formulario) va por `POST …/search`, con `filters`, `page`, `pageSize`, `sort`, `sortFieldId` y `sortCatalogFieldId` en el cuerpo y nunca en la dirección; solo lee, responde 200 y no lleva `[Idempotent]` ni versión. Los conteos, la navegación, el Excel y el tablero toman los mismos `filters`. Su orden propio se decide contra las columnas dinámicas del formulario (`FormRecordFiltersPolicy`, con `Forms.RecordFilter.Invalid`), y el `ToString` de cada pedido no muestra los filtros.
- **Compatibilidad de arrays anteriores:** un recurso creciente incorpora una ruta paginada aditiva. Su adaptador anterior devuelve sólo la primera página de 10 desde SQL, lleva `BoundedLegacyCollection` con la sucesora y publica `deprecated`, `maxItems: 10` y `x-successor` en OpenAPI. No habilita una lista completa ni una excepción por área; las únicas listas completas son catálogos cerrados. Las opciones de auditoría paginan el conjunto de actores u organizaciones distintos, mientras el historial conserva su cursor sin total.

## Prohibido
- Devolver listas sin paginar.
- Ordenar sin desempate (lo agrega `ApplySort`).
- `Contains` o `ToLower` a mano para buscar.
- `Skip`/`Take` fuera de `ToPagedResultAsync` y `PagedResult.Slice`, o armar a mano una página con `page.Page, page.PageSize, page.TotalCount`.
- Contar sobre una tabla de solo crecimiento.

## Copiá de
- `Infrastructure/Persistence/Readers/RoleReader.cs` y `Application/Models/Roles/ListRolesRequest.cs` (E4).
- `Infrastructure/Persistence/Readers/CompanyReader.cs` (E6): un listado con sus conteos por filtro.

## Lo verifica
- `HarnessTests` (E0): formato y referencias de la ficha.
- `PaginationContractsTests` (E1): `Map`, `WithItems`, `Empty` y `Slice` conservan la página y el total, y `Slice` rechaza una página o un tamaño fuera de rango y el desborde.
- `SortIndexTests` (E2): cada campo de cada `SortMap` de los lectores tiene su índice en la base, y el de una tabla corre en PostgreSQL en los dos sentidos.
- `WhatsAppBroadcastTests` (E11, 264): cada tabla de WhatsApp ordena por cada columna en los dos sentidos, el consentimiento y el estado por su circuito, y entregados vacíos al final.
- `WhatsAppContactsTests` (E12, 264): las conversaciones y las difusiones de la ficha de un contacto ordenan por cada columna en los dos sentidos y, con el mismo valor, la conversación más nueva primero; el último mensaje y quien la atiende no ordenan.
- `ListSortTests` (E12, 264): con datos reales, los roles por sus personas y los permisos que muestra su fila, las empresas por sus miembros activos y las organizaciones de Plataforma por el Dueño que muestra la fila y sus contadores, las personas y los miembros de una empresa por la entrega y el vencimiento de su invitación, las cuentas de Plataforma por su contacto, su último ingreso, su estado y su entrega, y las recuperaciones por el nombre de su cuenta, en los dos sentidos, lo vacío al final y el nombre como desempate.
- `SortMapTests` (E2, 264): lo vacío al final en los dos sentidos, el circuito de un estado, un campo con varias claves y el orden de siempre antes del desempate, en memoria y en el SQL que arma EF.
- `FormRecordsTests` (E15): cada ruta de las respuestas, con 401, 404 con Formularios apagado, 403, 400 y una página fuera de rango vacía con su total, y sus filtros solo en la ruta o el cuerpo; `SensitiveToStringLoggingTests`, que sus pedidos no muestran los filtros.
- `GrowingCollectionContractTests` (E0), correctivo C9: detecta arrays e interfaces de colección HTTP también dentro de respuestas anidadas, permite sólo catálogos cerrados o adaptadores legacy acotados con sucesora paginada y verifica los límites publicados; cada relación anidada permitida se declara por propiedad, y una lectura con filtros en el cuerpo se mira como un `GET` (E15). `HomeResponse.Pending` es el adaptador vacío (`maxItems: 0`); los pendientes HTTP van en los grupos acotados.

## Detalle
[backend.md §9, "Paginado, orden y búsqueda"](../architecture/backend.md#paginado-orden-y-búsqueda)
