# Marca de cada organización

**Revisado:** 2027-01-02

Una organización comparte sus colores, su letra, su logo y su ícono entre todas sus empresas. La persona elige una combinación en [Administración → Marca](../manual/organizacion/marca.mdx), compara la propuesta con lo vigente y guarda el conjunto completo. Afuera, su página pública, los correos de las reglas y los PDF de las respuestas llevan esa marca. El [plan](../plans/marca/plan.md) deja para después los colores por pieza y el logo de los correos de Plataforma.

## Acceso y contrato

| Operación | Acceso de Empresa | Resultado |
|---|---|---|
| `GET /api/me` | Cuenta activa con membresía vigente en organización activa | `organizationBrand` resume versión, colores originales, letra, logo e ícono. Sin autores ni historial. Para la configuración de fábrica y fuera de ese contexto devuelve `null` |
| `GET /api/organization/brand` | `settings.read` | Identificador de la organización activa, versión, selección, ajustes de contraste, fecha y autor, y hasta diez revisiones. Antes del primer cambio devuelve versión cero |
| `PUT /api/organization/brand` | `settings.manage` | Recibe `colors`, `font` y `version`. Devuelve la nueva versión y los ajustes. Restaurar envía la selección elegida con la versión **vigente** |
| `GET /api/organization/brand/images/{kind}/{key}` | Cualquier miembro. La imagen anterior, con `settings.read` | El logo o el ícono, con `private, no-cache` y ETag. Una clave ajena, quitada o inventada da el mismo 404 |
| `PUT`, `DELETE …/images/{kind}` y `POST`, `DELETE …/images/{kind}/previous` | `settings.manage` | Sube, quita, vuelve a la anterior o la borra para siempre. Cada imagen tiene su versión, aparte de los colores |
| Consultar el detalle de auditoría | `audit.read` | Una entrada por cambio de marca en Configuración, con los campos modificados y los valores anterior y nuevo |

El identificador del contexto autenticado fija la organización en todas las operaciones. El perfil no consulta el historial. Al cambiar de acceso, dominio o sesión se retiran los estilos anteriores. Las muestras del ingreso se mantienen fuera de las pantallas privadas.

## Colores y letra

Las opciones son `primary`, `menu`, `menuAccent`, `topBar`, `header` y `alternateRow`. Un color automático se representa con `null`. Los códigos llegan literales para que una cadena vacía o con espacios no quite el color elegido. `BrandColor` valida el formato `#RRGGBB` y normaliza el valor. `BrandFont` valida las siete claves admitidas. El error 400 señala el campo con `Branding.Brand.ColorInvalid` o `Branding.Brand.FontUnknown`. Una versión ausente también impide guardar.

`BrandPaletteRule.Derive` parte de la selección original. Si falta contraste, propone un ajuste y muestra el motivo. El ajuste calculado no reemplaza la elección guardada. La vista previa usa la misma [regla](../plans/marca/spec-parte-colores.md) con valores de fábrica para las partes automáticas. El catálogo local de letras incluye Inter, Public Sans, IBM Plex Sans, Source Sans 3, Hanken Grotesk, Nunito Sans y Poppins.

## Logo e ícono

Se guardan apenas se suben. `FileIntake` mira el contenido, lo vuelve a dibujar sin datos escondidos y lo achica: el logo, hasta 800 × 400, y el ícono, a 256 × 256. Mide además la luz de la imagen para saber si se pierde sobre un fondo oscuro o claro. `OrganizationBrandImageWriter` cambia la fila, libera el archivo que ya no usa nadie y copia el logo a la página pública en la misma transacción.

- **Dónde se ve:** arriba del menú y en «Más», con el nombre al lado si es casi cuadrado. El ícono, en el menú contraído y en la pestaña. Si la imagen no carga, se ve el nombre.
- **El logo que ya estaba en Página pública** se sigue viendo en todos lados hasta que alguien cambia el de Marca. Ese primer cambio lo guarda como anterior, y quitarlo no lo hace reaparecer. Página pública lo muestra y lleva a Marca. Si una pestaña vieja lo manda, recibe `PublicSite.PublicPage.LogoMoved`.
- **Quién y cuándo** lo dice Auditoría, con «Subió el logo», «Quitó el ícono» y lo demás.

## Hacia afuera

`OrganizationLetterheadBuilder` arma el membrete de cualquier correo o PDF que una organización le manda a alguien. El logo y el color no dependen de que la página esté publicada. El contacto, sí. **Con la página bloqueada por Plataforma o la organización suspendida queda solo el nombre,** y se puede bloquear aunque todavía no haya página. Adentro de la aplicación, el equipo sigue viendo su logo.

- **El correo de una regla** sale con el nombre y una línea del color principal. `EmailChannelSender` busca el logo al mandarlo y lo pone adentro del mensaje. Así, uno que se quitó o se bloqueó mientras el correo esperaba no sale, y una versión que no conoce esa parte manda el nombre. La invitación y los códigos conservan la cara de la aplicación.
- **El PDF** lleva el logo y el contacto en el encabezado. En el diseño de cada formulario, «El de la marca» toma el color vigente al armar cada PDF. Los que ya se armaron no cambian.
- **La página pública** usa los colores, la letra, el logo y el ícono de su dirección, nunca los de la sesión de quien mira.

## Escritura y concurrencia

`OrganizationBrandService` valida el pedido antes de entrar a la transacción. `OrganizationBrandWriter` compara la versión aun cuando los valores coinciden. Guardar lo mismo con la versión vigente conserva el historial. Dos primeros guardados distintos compiten por la clave única de organización. Ante una edición concurrente se devuelve 409 y el editor conserva lo escrito para revisarlo.

- `tenant.OrganizationBrands` guarda una fila por organización que cambió la marca. Volver a la combinación original preserva la fila y el control de versión.
- `tenant.OrganizationBrandRevisions` conserva las diez versiones más recientes. Los cambios consecutivos de una misma credencial de integración sustituyen su última revisión y avanzan el número. La auditoría conserva los cambios efectivos.
- `tenant.OrganizationBrandImages` guarda hasta dos filas por organización, con la imagen puesta y la anterior. `public_site.PublicPages.LogoImageId` dice cuál es el logo vigente para el directorio. `LogoBytes` se sigue escribiendo para la versión anterior de la aplicación.
- Las tres tablas de la marca tienen aislamiento por organización y residen en la base central. El historial resuelve los nombres al consultar. La baja de una cuenta conserva el diseño de la organización.
- Solo el resumen usa la caché compartida. Cada sesión obtiene la marca al refrescar su perfil. Guardar actualiza la sesión que realizó el cambio. El resto puede recargar para verla antes.

## Asistente y conexiones

Con el permiso de lectura, `org_brand@1` permite consultar lo vigente. Con el de gestión, `org_brand_preview@1` simula sin guardar y `brand.edit@1` prepara la edición. Las opciones ausentes conservan el valor vigente. La ayuda `business.brand` explica la función. El acceso personal, los clientes de WhatsApp y los operadores de Plataforma quedan fuera.

La propuesta del Asistente se revisa y guarda en el editor. El botón de confirmación directa, su recibo y la restauración por conversación esperan a E3 de Base de IA. Para [MCP](mcp.md), el programa tiene que contar con la autorización vigente y respetar la versión. La [matriz por operación](../plans/marca/spec-parte-canales.md) distingue los canales y las entregas siguientes.

## Carpetas

- `Domain/Branding/` y `Domain/ValueObjects/BrandColor.cs` contienen las reglas y el catálogo de fuentes.
- `Application/Services/Branding/`, `Models/Branding/` y `Validation/Branding/` definen la operación, la propuesta y las consultas.
- `Infrastructure/Persistence/` configura la marca y sus revisiones y separa las lecturas de la escritura.
- `Api/Controllers/Organization/` y `Api/Modules/Integrations/Mcp/Writers/` exponen el contrato y el adaptador de integración.
- En el front, `src/areas/business/brand/` contiene el editor, `src/shared/brand/` la paleta y `src/layouts/BrandProvider.tsx` aplica los estilos de la sesión.

## Lo verifica

`OrganizationBrandImageTests` cubre subir, quitar, volver y borrar, los archivos que no sirven, los permisos, otra organización, el logo viejo, el sitio publicado, el correo, el bloqueo y diez años de cambios. `FormPdfBrandColorTests` cubre el color del PDF. En el front, `BrandImages.test.tsx` y `OrganizationLogo.test.tsx`.

`OrganizationBrandEndpointTests` cubre permisos, valores inválidos, guardados simultáneos, retorno a fábrica y auditoría. `ProfileServiceTests` comprueba qué accesos reciben el resumen. `OrganizationBrandPersistenceTests` cubre almacenamiento e historial. Los casos compartidos de [paleta](../contracts/brand-palette.json) y el editor comprueban la representación y el regreso entre organizaciones.
