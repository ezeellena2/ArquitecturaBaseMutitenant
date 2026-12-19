---
title: "Reglas"
---

Cómo se programa en este repo. Cada ficha tiene la misma forma: **la regla** en una frase, **cómo se hace** con un ejemplo real, **qué está prohibido** y qué lo frena, **el archivo para copiar** y **los tests** que fallan si no se cumple. Buscá lo que vas a hacer y leé su ficha antes de escribir código. Es la misma tabla que «Si vas a…» del [`AGENTS.md` raíz](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/AGENTS.md), agrupada por tema; cómo se controlan las fichas está en [arnes.md](/architecture/arnes).

Para crear o modificar una regla, seguí la [ficha de tests](/rules/tests) y la [guía de mantenimiento del arnés](/guides/reglas-del-cambio#cuando-cambia-una-regla).

## Arquitectura y código

| Si vas a… | Leé |
|---|---|
| crear un servicio, un helper, un puerto o un controller | [capas-y-flujo](/rules/capas-y-flujo) |
| repetir una lógica que ya existe | [duplicacion](/rules/duplicacion) |
| loguear | [logs](/rules/logs) |
| escribir tests | [tests](/rules/tests) |
| crear un documento o saber si quedó viejo | [documentacion](/rules/documentacion) |

## Guardar y leer datos

| Si vas a… | Leé |
|---|---|
| guardar algo en la base | [guardado](/rules/guardado) |
| crear una entidad, una tabla o una migración | [persistencia-ef](/rules/persistencia-ef) |
| hacer una pantalla que edita algo | [concurrencia](/rules/concurrencia) |
| hacer un listado sobre datos que crecen | [paginado-y-busqueda](/rules/paginado-y-busqueda) |
| escribir una consulta que tiene que escalar | [rendimiento](/rules/rendimiento) |
| cachear un dato | [cache](/rules/cache) |

## Formatos y datos de entrada

| Si vas a… | Leé |
|---|---|
| validar un pedido | [validacion](/rules/validacion) |
| devolver un error | [result-y-errores](/rules/result-y-errores) |
| recibir un texto libre | [textos-libres](/rules/textos-libres) |
| mostrar un texto al usuario | [textos-y-traducciones](/rules/textos-y-traducciones) |
| recibir un correo | [emails](/rules/emails) |
| guardar un teléfono | [telefonos](/rules/telefonos) |
| recibir un CUIT, CUIL o DNI | [identificacion-fiscal](/rules/identificacion-fiscal) |
| usar una fecha u hora | [fechas-y-zonas](/rules/fechas-y-zonas) |
| usar un monto o un porcentaje | [numeros-y-moneda](/rules/numeros-y-moneda) |
| usar una moneda, un país o una zona horaria | [datos-de-referencia](/rules/datos-de-referencia) |

## Seguridad y aislamiento

| Si vas a… | Leé |
|---|---|
| tocar datos de una organización o del sitio público | [multitenancy](/rules/multitenancy) |
| proteger una ruta o crear un permiso | [permisos](/rules/permisos) |
| registrar quién hizo qué | [auditoria](/rules/auditoria) |
| tocar el registro, la cuenta o datos personales | [datos-personales](/rules/datos-personales) |
| limitar pedidos | [cuotas](/rules/cuotas) |

## API HTTP

| Si vas a… | Leé |
|---|---|
| exponer una ruta | [api-http](/rules/api-http) |
| hacer un `POST` que crea o envía | [idempotencia](/rules/idempotencia) |

## Trabajos de fondo y archivos

| Si vas a… | Leé |
|---|---|
| programar un trabajo de fondo o un mensaje en cola | [trabajos-de-fondo](/rules/trabajos-de-fondo) |
| subir, guardar o mostrar un archivo | [archivos](/rules/archivos) |

## Módulos

| Si vas a… | Leé |
|---|---|
| tocar un módulo quitable (Asistente, Formularios, Integraciones, WhatsApp) | [modulos](/rules/modulos) |
| agregar una funcionalidad vendible u opcional | [modulos-habilitados](/rules/modulos-habilitados) |
