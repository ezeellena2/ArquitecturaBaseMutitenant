---
title: "¿Por qué el sistema es así?"
sidebarTitle: "Por dónde empezar"
icon: "compass"
description: "Cada decisión de arquitectura, con su estado y si ya está programada."
---

<CardGroup cols={2}>
  <Card title="Identidad y cuentas" icon="key-round" href="/decisions/tema-identidad-y-cuentas">
    Cómo se crea una cuenta, cómo se entra y cómo se da de baja.
  </Card>
  <Card title="Organizaciones, aislamiento y accesos" icon="building-2" href="/decisions/tema-organizaciones-aislamiento-y-accesos">
    Una base compartida donde cada organización ve solo lo suyo.
  </Card>
  <Card title="Permisos y Plataforma" icon="shield" href="/decisions/tema-permisos-y-plataforma">
    Quién da permisos y cómo trabaja un operador.
  </Card>
  <Card title="Datos y persistencia" icon="database" href="/decisions/tema-datos-y-persistencia">
    Cómo se guarda, se versiona y se archiva.
  </Card>
  <Card title="Mensajería, colas y trabajos" icon="send" href="/decisions/tema-mensajeria-colas-y-trabajos">
    RabbitMQ, horarios, correo y lo que no se sabe si salió.
  </Card>
  <Card title="Caché, resiliencia y avisos en vivo" icon="zap" href="/decisions/tema-cache-resiliencia-y-avisos-en-vivo">
    Qué pasa si Redis se cae y cómo se avisa al instante.
  </Card>
  <Card title="Módulos y WhatsApp" icon="boxes" href="/decisions/tema-modulos-y-whatsapp">
    Módulos por organización, WhatsApp y Formularios.
  </Card>
  <Card title="IA, asistente y MCP" icon="sparkles" href="/decisions/tema-ia-asistente-y-mcp">
    Qué puede hacer la IA, cuánto cuesta y quién confirma.
  </Card>
  <Card title="API, contrato y front" icon="braces" href="/decisions/tema-api-contrato-y-front">
    Cómo se entienden el back y el front.
  </Card>
  <Card title="Cómo trabajamos" icon="git-pull-request" href="/decisions/tema-como-trabajamos">
    Controles, revisión, conductor y bot.
  </Card>
</CardGroup>

Cada decisión de arquitectura, con su estado y si ya está programada. Las que entran en una línea viven solo en esta página; las que necesitan contexto y alternativas tienen además su archivo. Lo que hay que **hacer** al programar no está acá, sino en las [reglas](/rules/index).

## Por dónde empezar

Estas diez explican casi todo el sistema:

1. **0030** · Una cuenta, dos accesos que no se mezclan: como persona y como empresa.
2. **0008** y **0032** · Una base compartida con aislamiento por organización (RLS), y tres clases de datos: privado, público y compartido.
3. **0021** · Cada ruta declara quién entra; la organización sale solo del token.
4. **0012** y **0034** · Empresas dentro de la organización, y roles que valen en todas o en una.
5. **[0061](/decisions/0061-nadie-da-lo-que-no-tiene)** · Nadie da un permiso que no tiene.
6. **[0042](/decisions/0042-operadores-de-plataforma)** y **[0044](/decisions/0044-sesion-de-plataforma-aparte)** · Los operadores de Plataforma, con cuenta y sesión aparte.
7. **0001** y **[0060](/decisions/0060-dos-versiones-conviven)** · Una sola forma de guardar, y dos versiones que conviven en cada despliegue.
8. **0028** y **[0069](/decisions/0069-modulos-y-suscripciones)** · Los módulos se habilitan por organización.
9. **[0076](/decisions/0076-mensajeria-y-trabajos-programados)**, **[0080](/decisions/0080-turno-por-organizacion-en-las-colas)** y **[0083](/decisions/0083-transporte-rabbitmq)** · Mensajes con RabbitMQ, trabajos con Hangfire y un turno por organización.
10. **[0068](/decisions/0068-acciones-del-asistente)** y **[0074](/decisions/0074-ia-integral-reportes-y-mcp)** · La IA prepara y una persona confirma; lo mismo por la web, el asistente y MCP.

**De un pedido a sus decisiones:** entra con un token (0013, 0030), la ruta pide su acceso (0021), se autoriza por permiso (0012, 0061), se guarda en una transacción con RLS (0001, 0008), avisa por la cola (0076) y la caché se renueva después de guardar (0052).

**Cómo leer el estado:**
- **vigente:** rige tal cual; **enmendada:** rige con los cambios de su sección «Enmiendas»;
- **reemplazada por NNNN:** ya no rige; **heredada:** viene de ArquitecturaBase, la plantilla de una sola organización.
- **Programada:** `sí`, `parcial (E#)` o `no (E#)`, con la etapa que la trae.

**Antes de numerar una nueva,** mirá esta página y los archivos de la carpeta: dos sesiones ya tomaron el mismo número el mismo día.

**Lo que no hacemos:**
- un marketplace de productos con catálogo, carrito y compras (solo la mecánica genérica, en la 0032);
- una base obligatoria por organización (la [0081](/decisions/0081-almacenamiento-hibrido) admite dedicadas optativas);
- resolver la organización de la sesión por subdominio: el subdominio resuelve solo lo público (0031);
- nueve roles de base de datos y una clase de transacción por caso de uso;
- un proveedor de identidad externo para los operadores: tienen TOTP propio.
