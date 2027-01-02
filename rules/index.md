---
title: "¿Qué vas a programar?"
sidebarTitle: "Buscar por tarea"
icon: "compass"
description: "Cada ficha dice la regla, cómo se hace, qué está prohibido, qué archivo copiar y qué prueba te frena."
---

<CardGroup cols={2}>
  <Card title="Arquitectura y código" icon="blocks" href="/rules/capas-y-flujo">
    Dónde va cada cosa, sin copiar código y con sus pruebas.
  </Card>
  <Card title="Guardar y leer datos" icon="database" href="/rules/ciclo-de-vida">
    Una sola forma de guardar, listar, cachear y soportar volumen.
  </Card>
  <Card title="Formatos y datos de entrada" icon="text-cursor-input" href="/rules/validacion">
    Validar y mostrar correos, teléfonos, fechas, montos y textos.
  </Card>
  <Card title="Seguridad y aislamiento" icon="shield-check" href="/rules/multitenancy">
    Quién puede hacer qué, y que nadie vea lo de otra organización.
  </Card>
  <Card title="API HTTP" icon="route" href="/rules/api-http">
    Exponer una ruta y que repetir un pedido no duplique nada.
  </Card>
  <Card title="Trabajos de fondo y archivos" icon="timer" href="/rules/trabajos-de-fondo">
    Mensajes, horarios y archivos, con varias copias a la vez.
  </Card>
  <Card title="Módulos" icon="boxes" href="/rules/modulos">
    Funciones que se prenden por organización o se sacan enteras.
  </Card>
</CardGroup>

Cómo se programa en este repo. Cada ficha tiene la misma forma: **la regla** en una frase, **cómo se hace** con un ejemplo real, **qué está prohibido** y qué lo frena, **el archivo para copiar** y **los tests** que fallan si no se cumple. Buscá lo que vas a hacer y leé su ficha antes de escribir código. Es la misma tabla que «Si vas a…» del [`AGENTS.md` raíz](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/AGENTS.md), agrupada por tema; cómo se controlan las fichas está en [arnes.md](/architecture/arnes).

Para crear o modificar una regla, seguí la [ficha de tests](/rules/tests) y la [guía de mantenimiento del arnés](/guides/reglas-del-cambio#cuando-cambia-una-regla).

## Arquitectura y código

| Si vas a… | Leé |
|---|---|
| crear una clase: un servicio, un helper, un puerto, un controller u otra | [Capas y flujo](/rules/capas-y-flujo) |
| repetir una lógica que ya existe | [Código repetido](/rules/duplicacion) |
| loguear | [Registros](/rules/logs) |
| escribir tests | [Pruebas](/rules/tests) |
| crear un documento o saber si quedó viejo | [Documentación](/rules/documentacion) |

## Guardar y leer datos

| Si vas a… | Leé |
|---|---|
| empezar o cerrar un desarrollo de cualquier área o canal | [ciclo de vida, históricos y escala](/rules/ciclo-de-vida) |
| guardar algo en la base | [Guardar](/rules/guardado) |
| crear una entidad, una tabla o una migración | [Entidades y tablas](/rules/persistencia-ef) |
| hacer una pantalla que edita algo | [Dos personas a la vez](/rules/concurrencia) |
| hacer un listado sobre datos que crecen | [Listados y búsqueda](/rules/paginado-y-busqueda) |
| escribir una consulta que tiene que escalar | [Rendimiento](/rules/rendimiento) |
| cachear un dato | [Caché](/rules/cache) |

## Formatos y datos de entrada

| Si vas a… | Leé |
|---|---|
| validar un pedido | [Validar un pedido](/rules/validacion) |
| devolver un error | [Errores](/rules/result-y-errores) |
| recibir un texto libre | [Nombres y textos](/rules/textos-libres) |
| mostrar un texto al usuario | [Textos y traducciones](/rules/textos-y-traducciones) |
| recibir un correo | [Correos](/rules/emails) |
| guardar un teléfono | [Teléfonos](/rules/telefonos) |
| recibir un CUIT, CUIL o DNI | [CUIT, CUIL y DNI](/rules/identificacion-fiscal) |
| usar una fecha u hora | [Fechas y horas](/rules/fechas-y-zonas) |
| usar un monto o un porcentaje | [Montos y números](/rules/numeros-y-moneda) |
| usar una moneda, un país o una zona horaria | [Monedas, países y zonas](/rules/datos-de-referencia) |

## Seguridad y aislamiento

| Si vas a… | Leé |
|---|---|
| tocar datos de una organización o del sitio público | [Aislar organizaciones](/rules/multitenancy) |
| proteger una ruta o crear un permiso | [Permisos](/rules/permisos) |
| registrar quién hizo qué | [Quién hizo qué](/rules/auditoria) |
| tocar el registro, la cuenta o datos personales | [Datos personales](/rules/datos-personales) |
| limitar pedidos | [Límites de uso](/rules/cuotas) |

## API HTTP

| Si vas a… | Leé |
|---|---|
| exponer una ruta | [Rutas y contratos](/rules/api-http) |
| hacer un `POST` que crea o envía | [No duplicar](/rules/idempotencia) |

## Trabajos de fondo y archivos

| Si vas a… | Leé |
|---|---|
| programar un trabajo de fondo o un mensaje en cola | [Trabajos de fondo](/rules/trabajos-de-fondo), [Mensajes y colas](/rules/rabbitmq) |
| subir, guardar o mostrar un archivo | [Archivos](/rules/archivos) |

## Módulos

| Si vas a… | Leé |
|---|---|
| tocar un módulo quitable (Asistente, Formularios, Integraciones, WhatsApp) | [Módulos que se sacan](/rules/modulos) |
| agregar una funcionalidad vendible u opcional | [Módulos por organización](/rules/modulos-habilitados) |
| planificar o cerrar un desarrollo, o entregar algo que otras áreas pueden usar | [integrarse-con-lo-comun](/rules/integrarse-con-lo-comun) |
