# Base común de IA · Operadores fuera de la web

**Estado:** pendiente · parte de la [spec](spec.md). Es la última entrega, E5: usa lo que dejan E2 (WhatsApp) y E1 (el catálogo).

**Decisión del 28/12, pendiente de implementación.** La [enmienda al ADR 0074](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/pull/284) amplía las consultas del 26/12. Primero en el Asistente de Plataforma y después con la conexión personal de P5. En cada cambio, revalidar operador, permiso individual, confirmación en la vista común, destino y segundo factor reciente como en la web. El operador completa el motivo. Nunca pedir códigos al modelo. Dar o quitar acceso de operador, reiniciar el factor de otra cuenta y crear o rotar secretos siguen solo en la web. WhatsApp se revisa al final.

**Las reglas de consulta siguientes no autorizan cambios.** La credencial de consulta o una clave compartida nunca sustituyen la identidad personal de P5.

**Hoy** el número de Plataforma lo reconoce y le contesta «Para entrar, usá la web.», y `/mcp` solo acepta credenciales de una organización.

## Cómo se permite

A Plataforma se entra con segundo factor. Ni un teléfono ni un programa lo piden, así que se pide **al permitirlo, y vence**.

| | WhatsApp | Su propio programa, por MCP |
|---|---|---|
| Dónde | Plataforma › Asistente › «Preguntar fuera de la web» | la misma página |
| Qué pide permitirlo o renovarlo | `platform.assistant.use` y el segundo factor, puesto hace menos de diez minutos (`RecentPlatformProof`) | lo mismo |
| Qué lo identifica | el teléfono verificado de su cuenta. Si no tiene, lo agrega ahí con el código de siempre | una credencial propia. Se ve una sola vez, con la configuración para pegar |
| Dónde escribe | solo en el número de Plataforma, nunca en el de una organización | la misma dirección `/mcp` |
| Cuánto dura | 30 días. Se renueva en la misma página | 30 días |
| Quién lo corta | él, o quien tiene `platform.operators.manage`, cada uno por [su ruta](spec.md#contrato-). **Cortar no pide el segundo factor:** quien perdió el autenticador también tiene que poder | lo mismo |

**Se corta solo cuando se le cierran las sesiones:** al suspenderlo o quitarlo, al restablecerle el autenticador y con «Cerrar sesiones». Para no depender de que cada lugar avise, se guarda el sello de la cuenta (`SecurityStamp`) con que se permitió, y en cada uso se comparan el sello y el vencimiento. Por WhatsApp se compara también el teléfono.

Permitirlo, renovarlo y cortarlo queda en Auditoría. A quien no lo permitió se le sigue contestando la frase de hoy, sin decirle más.

## Qué puede preguntar

- **Solo lo que su área declaró que no nombra a nadie** (`CapabilityExposure.PlatformWithoutPeople`), con sus permisos de ese momento, y la ayuda. Se vuelven a mirar en cada pregunta y antes de mandar.
- **Lo demás de Plataforma sigue cerrado.** Contesta «Eso se ve en la web», con el enlace. Son `platform_accounts`, `platform_recoveries` y `platform_security`, y también `platform_organizations` y `platform_find_organization`: traen el nombre y el correo del Dueño, y la búsqueda los mira.
- **Una consulta nueva para estos canales,** `platform_organization_status@1`: el nombre de la organización, su estado, desde cuándo espera y sus módulos. Busca solo por el nombre de la organización.
- **Consulta sin autorización de cambio.** Ante «Aprobá Gamma S.A.» orientar a pantalla. Para confirmar en la vista hay que cumplir todos los requisitos de cambio del operador.
- **Nada de una organización,** como en la web.

**Lo frenan dos cosas, por si un área se equivoca:** `CapabilityInvoker` no entrega por estos canales una respuesta con personas anotadas, y una prueba corre cada consulta abierta con datos y falla si aparece el nombre o el correo de alguien.

Gasta su cupo y el presupuesto de Plataforma, como el chat de hoy. Una consulta por MCP no gasta IA nuestra: la pone su programa.

## Cómo se hace

- **WhatsApp:** las piezas de E2, con el Asistente de Plataforma. Se decide **antes del bot,** en los dos caminos de hoy. Con Consultas prendidas (`PlatformWhatsAppInboundWriter`), en la bandeja queda «El Asistente le respondió en privado». Con Consultas apagadas (`WhatsAppSignInReplyIssuer`) no hay bandeja, y queda solo en su conversación. Si el número de Plataforma también está en un celular, va solo el enlace.
- **MCP:** un camino propio al lado del de las integraciones, que hoy exige una organización activa con el módulo prendido. Otro esquema reconoce su prefijo y entra como un `ICapabilityCaller` de Plataforma. No figura ninguna herramienta que guarde. `/mcp` es del módulo Integraciones: si se quita, esto se va con él y la página deja de ofrecerlo.
- **Un solo dato nuevo:** `platform.PlatformOperatorChannels`, central. Guarda el operador, el canal, el teléfono o la huella de la credencial, el sello, desde cuándo, hasta cuándo y el último uso. Se borra con la baja del operador.

## Qué verificar

- Sin permitirlo, vencido o cortado no contesta nada, y la frase es la misma en los tres casos.
- Restablecerle el autenticador, cerrar sus sesiones o suspenderlo corta los dos canales en el uso siguiente, también con una pregunta en curso.
- Un teléfono que cambió de dueño, y un permiso quitado entre la pregunta y la respuesta.
- Quien administra operadores corta el acceso de otro aunque no tenga `platform.assistant.use`, y sin ese permiso nadie corta el ajeno.
- El secreto se muestra una sola vez: repetir el alta no lo devuelve, y no aparece en la base, en los registros ni en `platform.IdempotencyKeys`.
- La credencial de un operador no ve nada de una organización, y la de una organización no ve nada de Plataforma: ni en la lista ni llamándola por su nombre.
- Ninguna respuesta por estos canales lleva el nombre ni el correo de una persona, y buscar un correo no devuelve su organización.
- Permitirlo sin el segundo factor reciente se rechaza. Cortarlo sin él, no.
- Con Consultas prendidas y apagadas, y con Integraciones quitado.
