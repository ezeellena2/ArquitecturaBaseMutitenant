---
title: "Desarrollo"
---

Cómo está armado el sistema por dentro, para quien lo programa. Lo que se **hace** al programar (cómo guardar, validar o exponer una ruta) está en las [reglas](/rules/index); por qué se eligió cada cosa, en las [decisiones](/decisions/index); cómo levantarlo y desplegarlo, en [Despliegue](/despliegue/index).

¿Vas a hacer un commit? [Mirá qué revisan los arneses y cómo resolver los avisos](/guides/reglas-del-cambio).

## Un pedido de punta a punta

1. **Entra** con un token de OpenIddict que dice el acceso (persona, empresa o Plataforma) y la organización activa.
2. **La ruta declara quién entra** (`[Access]`, `[PublicSite]` o `[AllowAnonymous]`) y qué permiso pide.
3. **El controller** traduce HTTP y llama a un `I<X>Service`.
4. **El servicio** valida afuera y guarda adentro de una sola transacción (`IUnitOfWork.ExecuteInTransactionAsync`): locks, lecturas, reglas y escrituras.
5. **La base** filtra por organización dos veces: el filtro de EF y RLS de PostgreSQL.
6. **Después de guardar** salen los avisos por [RabbitMQ](/architecture/rabbitmq), se renueva la caché (Redis) y se escriben los logs.
7. **Si algo falla por una regla,** el servicio devuelve un `Result` con su código y la respuesta es un ProblemDetails.

El detalle de cada paso está en [Backend](/architecture/backend); el aislamiento entre organizaciones, en [Multitenancy](/architecture/multitenancy).

## Lo que no se negocia

Las doce reglas de la sección «Reglas que no se negocian» del [`AGENTS.md`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/AGENTS.md) raíz: capas, una sola forma de guardar, `Result`, accesos y organización, Plataforma, permisos, tiempo, datos y formatos, textos, logs, build y dos versiones que conviven. Cada una tiene su ficha en [Reglas](/rules/index) y un test que la hace cumplir.

## Por dónde seguir

| Para… | Leé |
|---|---|
| entender las capas, el pipeline y las piezas transversales | [Backend](/architecture/backend) |
| entender organizaciones, empresas y aislamiento | [Multitenancy](/architecture/multitenancy) |
| ver qué corre en segundo plano y cada cuánto | [Trabajos de fondo](/architecture/trabajos-de-fondo) |
| saber de dónde salen monedas, países y zonas horarias | [Datos de referencia](/architecture/datos-de-referencia) |
| saber dónde va cada carpeta | [Árbol](/architecture/arbol) |
| seguir un flujo en el código | [Cómo leer un flujo del backend](/guides/leer-backend) |
| sumar un área entera | [Agregar un área](/guides/agregar-un-area) |
| ver todos los estándares, definidos y propuestos | [Estándares](/architecture/estandares) |
| evaluar el back y el front y priorizar mejoras | [Auditoría técnica](/features/auditoria-tecnica) |
