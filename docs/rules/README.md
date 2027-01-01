# Reglas

Cómo se programa en este repo. Cada ficha tiene la misma forma: **la regla** en una frase, **cómo se hace** con un ejemplo real, **qué está prohibido** y qué lo frena, **el archivo para copiar** y **los tests** que fallan si no se cumple. Buscá lo que vas a hacer y leé su ficha antes de escribir código. Es la misma tabla que «Si vas a…» del [`AGENTS.md` raíz](../../AGENTS.md), agrupada por tema; cómo se controlan las fichas está en [arnes.md](../architecture/arnes.md).

Para crear o modificar una regla, seguí la [ficha de tests](tests.md) y la [guía de mantenimiento del arnés](../guides/reglas-del-cambio.md#cuando-cambia-una-regla).

## Arquitectura y código

| Si vas a… | Leé |
|---|---|
| crear una clase: un servicio, un helper, un puerto, un controller u otra | [capas-y-flujo](capas-y-flujo.md) |
| repetir una lógica que ya existe | [duplicacion](duplicacion.md) |
| loguear | [logs](logs.md) |
| escribir tests | [tests](tests.md) |
| crear un documento o saber si quedó viejo | [documentacion](documentacion.md) |

## Guardar y leer datos

| Si vas a… | Leé |
|---|---|
| empezar o cerrar un desarrollo de cualquier área o canal | [ciclo de vida, históricos y escala](ciclo-de-vida.md) |
| guardar algo en la base | [guardado](guardado.md) |
| crear una entidad, una tabla o una migración | [persistencia-ef](persistencia-ef.md) |
| hacer una pantalla que edita algo | [concurrencia](concurrencia.md) |
| hacer un listado sobre datos que crecen | [paginado-y-busqueda](paginado-y-busqueda.md) |
| escribir una consulta que tiene que escalar | [rendimiento](rendimiento.md) |
| cachear un dato | [cache](cache.md) |

## Formatos y datos de entrada

| Si vas a… | Leé |
|---|---|
| validar un pedido | [validacion](validacion.md) |
| devolver un error | [result-y-errores](result-y-errores.md) |
| recibir un texto libre | [textos-libres](textos-libres.md) |
| mostrar un texto al usuario | [textos-y-traducciones](textos-y-traducciones.md) |
| recibir un correo | [emails](emails.md) |
| guardar un teléfono | [telefonos](telefonos.md) |
| recibir un CUIT, CUIL o DNI | [identificacion-fiscal](identificacion-fiscal.md) |
| usar una fecha u hora | [fechas-y-zonas](fechas-y-zonas.md) |
| usar un monto o un porcentaje | [numeros-y-moneda](numeros-y-moneda.md) |
| usar una moneda, un país o una zona horaria | [datos-de-referencia](datos-de-referencia.md) |

## Seguridad y aislamiento

| Si vas a… | Leé |
|---|---|
| tocar datos de una organización o del sitio público | [multitenancy](multitenancy.md) |
| proteger una ruta o crear un permiso | [permisos](permisos.md) |
| registrar quién hizo qué | [auditoria](auditoria.md) |
| tocar el registro, la cuenta o datos personales | [datos-personales](datos-personales.md) |
| limitar pedidos | [cuotas](cuotas.md) |

## API HTTP

| Si vas a… | Leé |
|---|---|
| exponer una ruta | [api-http](api-http.md) |
| hacer un `POST` que crea o envía | [idempotencia](idempotencia.md) |

## Trabajos de fondo y archivos

| Si vas a… | Leé |
|---|---|
| programar un trabajo de fondo o un mensaje en cola | [trabajos-de-fondo](trabajos-de-fondo.md), [rabbitmq](rabbitmq.md) |
| subir, guardar o mostrar un archivo | [archivos](archivos.md) |

## Módulos

| Si vas a… | Leé |
|---|---|
| tocar un módulo quitable (Asistente, Formularios, Integraciones, WhatsApp) | [modulos](modulos.md) |
| agregar una funcionalidad vendible u opcional | [modulos-habilitados](modulos-habilitados.md) |
| planificar o cerrar un desarrollo, o entregar algo que otras áreas pueden usar | [integrarse-con-lo-comun](integrarse-con-lo-comun.md) |
