# Base común de IA · Operadores fuera de la web

**Estado:** pendiente · parte de la [spec](spec.md). Es la última entrega, E5: usa lo que dejan E2 (WhatsApp) y E1 (el catálogo).

**Decidido por Ezequiel el 26/12,** al contestar las preguntas de Paneles: un operador pregunta por WhatsApp y desde su propio Claude, **solo para consultar**. Ejemplo: a la mañana escribe «¿falló algo anoche?» y recibe «Una limpieza falló en una organización. No hay que hacer nada», con el enlace a Trabajos.

**Hoy** el número de Plataforma lo reconoce y le contesta «Para entrar, usá la web.», y `/mcp` solo acepta credenciales de una organización.

## Cómo se permite

A Plataforma se entra con segundo factor. Ni un teléfono ni un programa lo piden, así que se pide **al permitirlo, y vence**.

| | WhatsApp | Su propio programa, por MCP |
|---|---|---|
| Dónde | Plataforma › Asistente › «Preguntar fuera de la web» | la misma página |
| Qué pide | `platform.assistant.use` y el segundo factor, puesto hace menos de diez minutos (`RecentPlatformProof`) | lo mismo |
| Qué lo identifica | el teléfono verificado de su cuenta. Si no tiene, lo agrega ahí con el código de siempre | una credencial propia. Se ve una sola vez, con la configuración para pegar |
| Dónde escribe | solo en el número de Plataforma, nunca en el de una organización | la misma dirección `/mcp` |
| Cuánto dura | 30 días. Se renueva en la misma página, con el segundo factor | 30 días |
| Quién lo corta | él, o quien tiene `platform.operators.manage` | lo mismo |
| Cuándo se corta solo | si lo suspenden o deja de ser operador, si cambia de teléfono o si le restablecen el autenticador | lo mismo, menos el teléfono |

Permitirlo, renovarlo y cortarlo queda en Auditoría. A quien no lo permitió se le sigue contestando la frase de hoy, sin decirle más.

## Qué puede preguntar

- **Las consultas y los reportes de Plataforma, con sus permisos de ese momento,** y la ayuda. Se vuelven a mirar en cada pregunta y antes de mandar.
- **Nada que nombre personas.** `platform_accounts`, `platform_recoveries` y `platform_security` siguen solo en la web. Contesta «Eso se ve en la web», con el enlace. Cada área que tenga una así la saca con su motivo.
- **Ninguna acción.** «Aprobá Gamma S.A.» recibe el enlace a la pantalla, donde pone el motivo y el segundo factor.
- **Nada de una organización,** como en la web.

Gasta su cupo y el presupuesto de Plataforma, como el chat de hoy. Una consulta por MCP no gasta IA nuestra: la pone su programa.

## Cómo se hace

- **WhatsApp:** las piezas de E2. La pregunta corre en el Asistente de Plataforma, y en la bandeja de Consultas queda «El Asistente le respondió en privado». Si el número de Plataforma también está en un celular, va solo el enlace.
- **MCP:** otro prefijo de credencial, que entra como `ICapabilityCaller` de Plataforma. Es el mismo servidor y la misma lista por permisos. No figura ninguna herramienta que guarde.
- **`CapabilityExposure.Platform`** es lo único que prende los dos canales: las áreas no declaran nada más. La que nombra personas suma `.Without(canal, "nombra personas")`.
- **Un solo dato nuevo:** `platform.PlatformOperatorChannels`, central. Guarda el operador, el canal, el teléfono o la huella de la credencial, desde cuándo, hasta cuándo y el último uso. Se borra con la baja del operador.

## Qué verificar

- Sin permitirlo, vencido o cortado no contesta nada, y la frase es la misma en los tres casos.
- Un teléfono que cambió de dueño, un operador suspendido y un permiso quitado entre la pregunta y la respuesta.
- La credencial de un operador no ve nada de una organización, y la de una organización no ve nada de Plataforma: ni en la lista ni llamándola por su nombre.
- Ninguna respuesta por estos canales lleva el nombre ni el correo de una persona.
- Permitirlo sin el segundo factor reciente se rechaza.
