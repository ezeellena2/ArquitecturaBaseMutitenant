---
title: "Caché, resiliencia y avisos en vivo"
sidebarTitle: "Todas las de este tema"
icon: "list"
description: "Qué pasa si Redis se cae y cómo se avisa al instante."
---

- **[Caché en Redis](/decisions/0052-cache-compartida-redis)** (0052, enmendada). Redis es la única caché, sin copia en memoria: claves con ambiente, alcance y generaciones durables en PostgreSQL, que se renuevan después del commit, con un inventario cerrado. Sin Redis, cada lectura va a PostgreSQL.
- **[Si Redis se cae](/decisions/0058-sin-redis-la-copia-sigue-en-el-trafico)** (0058, enmendada). Sin Redis la copia sigue en el tráfico: su chequeo de salud da Degraded, que responde 200, y las lecturas y las cuotas caen a PostgreSQL. `/alive` no lo mira.
- **[Avisos en vivo](/decisions/0078-avisos-en-vivo-por-sse)** (0078). Los avisos en vivo viajan por SSE autenticado: se publican después del commit por Redis, sin datos personales, y se filtran con los permisos vigentes. Sin Redis, `resync` cada 30 s. El front no sondea por reloj.
