# Datos, fechas y formatos

Parte de la [arquitectura del backend](backend.md). Cómo se guarda, se audita y se valida un dato, y cómo se representan fechas, textos y números.

## 9. Persistencia

Un ApplicationDbContext compone el núcleo y los contribuidores instalados. Los esquemas y barreras están en [multitenancy](multitenancy.md#9-barreras); entidades, índices y convenciones en [persistencia EF](../rules/persistencia-ef.md). La guía de [migración](../guides/migracion.md) contiene el comando y la revisión del SQL. DesignTime construye el mismo modelo sin arrancar la Api ni conectar una base. Development aplica migraciones con la conexión administrativa; en producción las va a aplicar, antes del tráfico, un comando de la misma imagen que [todavía no existe](../despliegue/base-de-datos.md#el-migrador-planeado-b11).

**Dos versiones conviven en cada despliegue** ([ADR 0060](../decisions/0060-dos-versiones-conviven.md)): la migración corre antes que la imagen nueva y la vieja atiende hasta que la nueva pasa readiness, y al volver a la imagen anterior la vieja lee lo que escribió la nueva. Por eso se agrega antes de borrar, un valor nuevo de un enum guardado como texto se lee un despliegue antes de escribirse y las colas devuelven, con espera, lo que una copia no entiende. Las reglas del esquema están en [migración](../guides/migracion.md#convivencia-de-versiones).

### Paginado, orden y búsqueda

[Paginado y búsqueda](../rules/paginado-y-busqueda.md) define páginas, cursores, orden estable e índices. Los readers proyectan; los repositorios conservan entidades tracked para escribir.

## 10. Auditoría

[Auditoría](../rules/auditoria.md) distingue marcas de fila, AuditEntries privados y SecurityEvents globales. Los cambios y su rastro se confirman juntos; los lectores traducen sin reconstruir datos personales.

## 11. Fechas, UTC y zonas horarias

[Fechas y zonas](../rules/fechas-y-zonas.md) define TimeProvider, UTC, fechas civiles y conversión temporal.

## 12. Idioma, traducciones y resources

[Textos y traducciones](../rules/textos-y-traducciones.md) define cultura, resources es/en y voseo. [Datos de referencia](../rules/datos-de-referencia.md) aporta opciones, relaciones y patrones. Accept-Language gobierna cada petición; los workers reciben cultura explícita.

## 18. Representación y formato de datos (unificado)

### Contrato en la API (JSON)

[Números y moneda](../rules/numeros-y-moneda.md), [fechas](../rules/fechas-y-zonas.md), [teléfonos](../rules/telefonos.md), [identificación fiscal](../rules/identificacion-fiscal.md) y [API HTTP](../rules/api-http.md) definen la representación.

### Formato del lado del backend

DisplayFormatter recibe cultura y zona explícitas. El [catálogo común de formatos](../../../ArquitecturaBaseMutitenantFront/docs/rules/formatos.md) describe la presentación; los dos repos consumen [los mismos casos](../contracts/format-cases.json). La precisión técnica IA se limita a [ADR 0051](../decisions/0051-precision-tecnica-de-costos-ia.md).

## 20. Reglas de datos que se aplican solas

Las convenciones de JSON, EF y MVC aplican las [fichas](../rules/README.md). El inventario transversal está en [estándares](estandares.md). Una feature usa sus piezas existentes y copia Roles; no duplica validación, normalización, formatos ni guardado ([duplicacion](../rules/duplicacion.md)).

Los archivos privados de Organización y Plataforma se registran en `StoredFiles` y `PlatformStoredFiles`. El módulo aporta la política de su uso y guarda el vínculo. La [ficha de archivos](../rules/archivos.md) describe la inspección y el guardado fuera de la unidad de trabajo, la apertura con permisos y la limpieza durable.
