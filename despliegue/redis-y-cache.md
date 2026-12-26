---
title: "Redis y caché"
icon: "zap"
description: "Qué guarda Redis y qué pasa si se cae."
---

Redis es la única caché del sistema, compartida por todas las copias de la Api. Guarda lecturas que se repiten mucho (el estado de una organización, los permisos de una persona, la configuración de Plataforma, los catálogos de referencia), cuenta las cuotas de pedidos y reparte los lugares exclusivos entre copias. Ninguna copia guarda datos en memoria propia: si Redis no responde, se lee de PostgreSQL. La regla completa, con el inventario de lo que se cachea, está en [la ficha de caché](/rules/cache).

Cada clave física lleva el prefijo `arquitecturabasemt:<ambiente>:` y las generaciones de sus etiquetas, que avanza el mismo commit que cambia los datos. Las generaciones empiezan por una identidad propia de la base, así una base nueva o recreada nunca lee lo que otra dejó en Redis.

## Qué tenés que hacer

**En local no hay nada que cargar.** `aspire run` levanta el recurso `cache` con una contraseña que el AppHost genera la primera vez (el parámetro `redis-password`, de 32 caracteres o más) y guarda en los user-secrets del AppHost. Los datos quedan en el volumen `arquitecturabase-multitenant-redisdata`, que sobrevive entre corridas. La Api recibe la conexión como `ConnectionStrings:cache`, y en desarrollo espera hasta 5 segundos para conectarse (`Cache:ConnectTimeoutMilliseconds` en `appsettings.Development.json`).

**En producción** cargás una sola clave obligatoria:

1. `ConnectionStrings:cache` (como variable de entorno, `ConnectionStrings__cache`), en el formato de StackExchange.Redis: pares `clave=valor` separados por comas. **No** acepta direcciones `redis://` ni `rediss://`.
2. La cadena tiene que traer contraseña, no puede decir `abortConnect=true` y tiene que usar TLS (`ssl=true`) con los protocolos `Tls12` o `Tls13` y sin apagar la revisión de certificados revocados.

```text
<tu-host>:<tu-puerto>,password=<tu-valor>,ssl=true
```

3. Solo si Redis corre dentro de la misma red privada que la Api, sin puerto abierto a Internet, podés usarlo sin TLS. Para eso hay que pedirlo explícitamente con `Cache:AllowInsecureInternalConnection=true`. Es la excepción que el plan de despliegue prevé para un Redis interno de Azure Container Apps (ver [Despliegue en Azure](/despliegue/azure)); con un Redis administrado que tiene TLS, se deja apagada.

El prefijo de las claves usa el nombre del ambiente del host. Si querés otro, lo fijás con `Cache:Environment` (letras, números y guiones, hasta 40 caracteres). Los plazos de conexión y de cada operación, y sus rangos, están en la [Referencia de configuración](/despliegue/referencia).

El plan de despliegue fija además cómo se configura el Redis interno: `noeviction`, con `maxmemory` por debajo de la memoria del contenedor, y sin persistencia. Es **plan**, todavía no aplicado. Con `noeviction`, un Redis lleno rechaza escrituras en lugar de morir, y el código trata ese rechazo como una caída: lee de PostgreSQL y sigue.

## Qué pasa si falta

- **Sin `ConnectionStrings:cache`, o con una cadena que no se puede leer, la Api no arranca en ningún ambiente**, tampoco en desarrollo. El mensaje nombra `Cache:ConnectionString (ConnectionStrings:cache)` sin mostrar la cadena.
- **Fuera de Development y Testing, la Api tampoco arranca** si a la cadena le falta la contraseña, si dice `abortConnect=true`, si pide un protocolo TLS débil, si apaga la revisión de revocación o si no usa TLS sin `Cache:AllowInsecureInternalConnection=true`. Cada caso tiene su mensaje, todos en la lista de [Qué frena el arranque](/despliegue/arranque).
- **Si Redis se cae con la Api andando, nada se rompe.** Las lecturas van a PostgreSQL y las escrituras o invalidaciones de la caché se pierden sin quitar corrección, porque las generaciones viven en la base. El chequeo `cache` de `/health` queda en `Degraded`, que responde 200: la copia sigue recibiendo tráfico. `/alive` no lo mira, así que el orquestador no reinicia la copia por eso. Ver [Salud, telemetría y /ops](/despliegue/salud-y-ops).
- **Redis no es la copia maestra de nada.** Un backup no lo necesita y una restauración lo puede empezar vacío.

## Dónde está en el código

- Las opciones y sus rangos: [`CacheOptions.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Caching/CacheOptions.cs).
- Las reglas de la cadena fuera de desarrollo: [`CacheOptionsValidator.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Caching/CacheOptionsValidator.cs).
- El registro, la lectura de `ConnectionStrings:cache` y el chequeo `cache`: [`CachingRegistration.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Caching/CachingRegistration.cs).
- El recurso de desarrollo y su contraseña generada: [`AppHost.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.AppHost/AppHost.cs).
- Las decisiones: [ADR 0052](/decisions/0052-cache-compartida-redis) (Redis como caché compartida) y [ADR 0058](/decisions/0058-sin-redis-la-copia-sigue-en-el-trafico) (sin Redis la copia sigue en el tráfico).
