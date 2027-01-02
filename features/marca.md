---
title: "Marca de cada organización"
sidebarTitle: "Marca"
icon: "palette"
description: "Colores, letra, vista previa, historial y permisos de la organización."
---

<Tip>¿Querés usar o probar esta función? [Ver el manual](/manual/organizacion/marca) · [Recorridos de QA](/manual/pruebas/index)</Tip>

Una organización comparte sus colores y su letra entre todas sus empresas. La persona elige una combinación en [Administración → Marca](/manual/organizacion/marca), compara la propuesta con lo vigente y guarda el conjunto completo. El [plan](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/marca/plan.md) separa esta entrega del logo, el ícono y las comunicaciones externas.

## Acceso y contrato

| Operación | Acceso de Empresa | Resultado |
|---|---|---|
| `GET /api/me` | Cuenta activa con membresía vigente en organización activa | `organizationBrand` resume versión, colores originales y letra. Sin autores ni historial. Para la configuración de fábrica y fuera de ese contexto devuelve `null` |
| `GET /api/organization/brand` | `settings.read` | Identificador de la organización activa, versión, selección, ajustes de contraste, fecha y autor, y hasta diez revisiones. Antes del primer cambio devuelve versión cero |
| `PUT /api/organization/brand` | `settings.manage` | Recibe `colors`, `font` y `version`. Devuelve la nueva versión y los ajustes. Restaurar envía la selección elegida con la versión **vigente** |
| Consultar el detalle de auditoría | `audit.read` | Una entrada por cambio de marca en Configuración, con los campos modificados y los valores anterior y nuevo |

El identificador del contexto autenticado fija la organización en todas las operaciones. El perfil no consulta el historial. Al cambiar de acceso, dominio o sesión se retiran los estilos anteriores. Las muestras del ingreso se mantienen fuera de las pantallas privadas.

## Colores y letra

Las opciones son `primary`, `menu`, `menuAccent`, `topBar`, `header` y `alternateRow`. Un color automático se representa con `null`. Los códigos llegan literales para que una cadena vacía o con espacios no quite el color elegido. `BrandColor` valida el formato `#RRGGBB` y normaliza el valor. `BrandFont` valida las siete claves admitidas. El error 400 señala el campo con `Branding.Brand.ColorInvalid` o `Branding.Brand.FontUnknown`. Una versión ausente también impide guardar.

`BrandPaletteRule.Derive` parte de la selección original. Si falta contraste, propone un ajuste y muestra el motivo. El ajuste calculado no reemplaza la elección guardada. La vista previa usa la misma [regla](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/marca/spec-parte-colores.md) con valores de fábrica para las partes automáticas. El catálogo local de letras incluye Inter, Public Sans, IBM Plex Sans, Source Sans 3, Hanken Grotesk, Nunito Sans y Poppins.

## Escritura y concurrencia

`OrganizationBrandService` valida el pedido antes de entrar a la transacción. `OrganizationBrandWriter` compara la versión aun cuando los valores coinciden. Guardar lo mismo con la versión vigente conserva el historial. Dos primeros guardados distintos compiten por la clave única de organización. Ante una edición concurrente se devuelve 409 y el editor conserva lo escrito para revisarlo.

- `tenant.OrganizationBrands` guarda una fila por organización que cambió la marca. Volver a la combinación original preserva la fila y el control de versión.
- `tenant.OrganizationBrandRevisions` conserva las diez versiones más recientes. Los cambios consecutivos de una misma credencial de integración sustituyen su última revisión y avanzan el número. La auditoría conserva los cambios efectivos.
- Ambas tablas tienen aislamiento por organización y residen en la base central. El historial resuelve los nombres al consultar. La baja de una cuenta conserva el diseño de la organización.
- Solo el resumen usa la caché compartida. Cada sesión obtiene la marca al refrescar su perfil. Guardar actualiza la sesión que realizó el cambio. El resto puede recargar para verla antes.

## Asistente y conexiones

Con el permiso de lectura, `org_brand@1` permite consultar lo vigente. Con el de gestión, `org_brand_preview@1` simula sin guardar y `brand.edit@1` prepara la edición. Las opciones ausentes conservan el valor vigente. La ayuda `business.brand` explica la función. El acceso personal, los clientes de WhatsApp y los operadores de Plataforma quedan fuera.

La propuesta del Asistente se revisa y guarda en el editor. El botón de confirmación directa, su recibo y la restauración por conversación esperan a E3 de Base de IA. Para [MCP](/features/mcp), el programa tiene que contar con la autorización vigente y respetar la versión. La [matriz por operación](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/marca/spec-parte-canales.md) distingue los canales y las entregas siguientes.

## Carpetas

- `Domain/Branding/` y `Domain/ValueObjects/BrandColor.cs` contienen las reglas y el catálogo de fuentes.
- `Application/Services/Branding/`, `Models/Branding/` y `Validation/Branding/` definen la operación, la propuesta y las consultas.
- `Infrastructure/Persistence/` configura la marca y sus revisiones y separa las lecturas de la escritura.
- `Api/Controllers/Organization/` y `Api/Modules/Integrations/Mcp/Writers/` exponen el contrato y el adaptador de integración.
- En el front, `src/areas/business/brand/` contiene el editor, `src/shared/brand/` la paleta y `src/layouts/BrandProvider.tsx` aplica los estilos de la sesión.

## Lo verifica

`OrganizationBrandEndpointTests` cubre permisos, valores inválidos, guardados simultáneos, retorno a fábrica y auditoría. `ProfileServiceTests` comprueba qué accesos reciben el resumen. `OrganizationBrandPersistenceTests` cubre almacenamiento e historial. Los casos compartidos de [paleta](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/contracts/brand-palette.json) y el editor comprueban la representación y el regreso entre organizaciones.

---

*Revisado el 28/12/2026.*
