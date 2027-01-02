---
title: "¿Qué necesitás entender o cambiar?"
sidebarTitle: "Guía de desarrollo"
icon: "compass"
description: "Cómo está hecho el sistema por dentro y cómo se trabaja en él."
---

<CardGroup cols={2}>
  <Card title="Arquitectura" icon="blocks" href="/architecture/backend">
    Las capas, el recorrido de un pedido, los datos y la separación entre organizaciones.
  </Card>
  <Card title="Trabajos de fondo" icon="timer" href="/architecture/trabajos-de-fondo">
    Lo que corre sin que nadie lo pida: mensajes, horarios y limpiezas.
  </Card>
  <Card title="Cuentas y organizaciones" icon="users" href="/features/identidad">
    El núcleo por dentro: el ingreso, los roles, la página pública, los avisos y Plataforma.
  </Card>
  <Card title="Módulos" icon="boxes" href="/features/modulos-y-suscripciones">
    Formularios, WhatsApp, el Asistente, los reportes y las integraciones por dentro.
  </Card>
  <Card title="Paso a paso" icon="list-ordered" href="/guides/agregar-un-area">
    Recetas para agregar algo nuevo o sacar un módulo, con lo que te va a frenar.
  </Card>
  <Card title="Cómo trabajamos" icon="git-pull-request" href="/guides/nuevo-desarrollo">
    De un pedido a un cambio integrado: planes, revisión y lo que controla Git.
  </Card>
</CardGroup>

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

## Palabras que vas a cruzarte

| Palabra | Qué es |
|---|---|
| **Etapa** (E0, E12…) | un bloque numerado del plan. `(E12)` al lado de un test dice en qué etapa nació. De la E0 a la E25 están cerradas todas menos la E10, el despliegue |
| **K1, B7, F3, I1** | una tarea de un plan: K es el contrato; B, el back; F, el front; I, la prueba en el entorno real. El número vale solo en ese plan |
| **KAN-123** · **ADR 0061** · **(260)** | un ticket de Jira · una [decisión](/decisions/index) técnica · una [decisión de producto](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/formularios/hoja-de-ruta.md#5-decisiones-de-producto) |
| **Ficha** | una página de [Reglas](/rules/index) o la que cuenta qué hace un área hoy. En una pantalla, el detalle de un registro |
| **Arnés** | lo que te guía y te frena: las fichas, el `AGENTS.md` corto de cada carpeta y los tests de arquitectura. Los «ejecutables» son scripts que revisan el cambio ([cómo funciona](/architecture/arnes)) |
| **Tablero** y **lienzo** | el dibujo de una pantalla y el archivo que los reúne |
| **Puerta** | por dónde entra cada persona (`/login`, `/login/empresa`). En textos viejos, la verificación de una etapa |
| **Código listo** y **Verificada** | los dos hitos de una etapa: programada y revisada, y recorrida de punta a punta |
