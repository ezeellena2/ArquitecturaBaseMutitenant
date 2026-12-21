# Desarrollo

Cómo está armado el sistema por dentro, para quien lo programa. Lo que se **hace** al programar (cómo guardar, validar o exponer una ruta) está en las [reglas](../rules/README.md); por qué se eligió cada cosa, en las [decisiones](../decisions/README.md); cómo levantarlo y desplegarlo, en [Despliegue](../despliegue/README.md).

¿Vas a hacer un commit? [Mirá qué revisan los arneses y cómo resolver los avisos](../guides/reglas-del-cambio.md).

## Un pedido de punta a punta

1. **Entra** con un token de OpenIddict que dice el acceso (persona, empresa o Plataforma) y la organización activa.
2. **La ruta declara quién entra** (`[Access]`, `[PublicSite]` o `[AllowAnonymous]`) y qué permiso pide.
3. **El controller** traduce HTTP y llama a un `I<X>Service`.
4. **El servicio** valida afuera y guarda adentro de una sola transacción (`IUnitOfWork.ExecuteInTransactionAsync`): locks, lecturas, reglas y escrituras.
5. **La base** filtra por organización dos veces: el filtro de EF y RLS de PostgreSQL.
6. **Después de guardar** salen los avisos por [RabbitMQ](rabbitmq.md), se renueva la caché (Redis) y se escriben los logs.
7. **Si algo falla por una regla,** el servicio devuelve un `Result` con su código y la respuesta es un ProblemDetails.

El detalle de cada paso está en [Backend](backend.md); el aislamiento entre organizaciones, en [Multitenancy](multitenancy.md).

## Lo que no se negocia

Las doce reglas de la sección «Reglas que no se negocian» del [`AGENTS.md`](../../AGENTS.md) raíz: capas, una sola forma de guardar, `Result`, accesos y organización, Plataforma, permisos, tiempo, datos y formatos, textos, logs, build y dos versiones que conviven. Cada una tiene su ficha en [Reglas](../rules/README.md) y un test que la hace cumplir.

## Por dónde seguir

| Para… | Leé |
|---|---|
| entender las capas, el pipeline y las piezas transversales | [Backend](backend.md) |
| entender organizaciones, empresas y aislamiento | [Multitenancy](multitenancy.md) |
| ver qué corre en segundo plano y cada cuánto | [Trabajos de fondo](trabajos-de-fondo.md) |
| saber dónde buscar una entrega fallida o una corrida por horario | [RabbitMQ](rabbitmq.md#cómo-verificar-una-entrega) · [Hangfire](hangfire.md#2-leer-el-tablero) |
| comprobar si dos tickets pueden avanzar a la vez | [Programa, reservas y pruebas en paralelo](../operations/jira.md#el-recorrido-de-un-ticket) |
| saber de dónde salen monedas, países y zonas horarias | [Datos de referencia](datos-de-referencia.md) |
| saber dónde va cada carpeta | [Árbol](arbol.md) |
| seguir un flujo en el código | [Cómo leer un flujo del backend](../guides/leer-backend.md) |
| sumar un área entera | [Agregar un área](../guides/agregar-un-area.md) |
| ver todos los estándares, definidos y propuestos | [Estándares](estandares.md) |
| evaluar el back y el front y priorizar mejoras | [Auditoría técnica](../features/auditoria-tecnica.md) |
| averiguar quién cambió un dato | [Auditoría de la organización](../manual/organizacion/auditoria.mdx) · [Auditoría de Plataforma](../manual/plataforma/auditoria.mdx) |
