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
| seguir un pedido por el código, del clic a la base y la vuelta | [Cómo leer un flujo del backend](../guides/leer-backend.md) |
| sumar un área entera | [Agregar un área](../guides/agregar-un-area.md) |
| ver todos los estándares, definidos y propuestos | [Estándares](estandares.md) |
| evaluar el back y el front y priorizar mejoras | [Auditoría técnica](../features/auditoria-tecnica.md) |
| averiguar quién cambió un dato | [Auditoría de la organización](../manual/organizacion/auditoria.mdx) · [Auditoría de Plataforma](../manual/plataforma/auditoria.mdx) |

## Palabras que vas a cruzarte

| Palabra | Qué es |
|---|---|
| **Etapa** (E0, E12…) | un bloque numerado del plan. `(E12)` al lado de un test dice en qué etapa nació. De la E0 a la E25 están cerradas todas menos la E10, el despliegue |
| **K1, B7, F3, I1** | una tarea de un plan: K es el contrato; B, el back; F, el front; I, la prueba en el entorno real. El número vale solo en ese plan |
| **KAN-123** · **ADR 0061** · **(260)** | un ticket de Jira · una [decisión](../decisions/README.md) técnica · una [decisión de producto](../plans/formularios/hoja-de-ruta.md#5-decisiones-de-producto) |
| **Ficha** | una página de [Reglas](../rules/README.md) o la que cuenta qué hace un área hoy. En una pantalla, el detalle de un registro |
| **Arnés** | lo que te guía y te frena: las fichas, el `AGENTS.md` corto de cada carpeta y los tests de arquitectura. Los «ejecutables» son scripts que revisan el cambio ([cómo funciona](arnes.md)) |
| **Tablero** y **lienzo** | el dibujo de una pantalla y el archivo que los reúne |
| **Puerta** | por dónde entra cada persona (`/login`, `/login/empresa`). En textos viejos, la verificación de una etapa |
| **Código listo** y **Verificada** | los dos hitos de una etapa: programada y revisada, y recorrida de punta a punta |
