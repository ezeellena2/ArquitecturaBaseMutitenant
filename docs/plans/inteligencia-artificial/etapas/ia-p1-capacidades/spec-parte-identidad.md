# P1 · Identidad y permisos por canal

**Estado:** pendiente · parte de la [spec P1](spec.md) y contrato común de [P0 a P7](../../plan-maestro.md). Propuesta de diseño sin activación de conexiones.

## Quién es quién

En este documento «nosotros» significa **Plataforma**, el equipo que ofrece y opera el servicio. «Dueño de una organización» es un rol de un cliente. Administrar el sistema no da permiso para leer el negocio de los clientes.

```mermaid
flowchart TD
    P["Plataforma · nosotros"] -->|Presta el servicio| A["Organización · Grupo Delta"]
    P -->|Presta el servicio| B["Organización · Grupo Río"]
    A --> N[Empresa Norte]
    A --> S[Empresa Sur]
    B --> C[Empresa Centro]
    U[Cuenta de Bruno] -->|Como Empresa| M[Membresía en Delta]
    M -->|Puede consultar invitaciones| N
    M -->|Solo solicitudes| S
    U -->|Como Persona| T[Sus trámites]
    O[Cuenta exclusiva de operador] -->|Permisos individuales| P
```

Las flechas muestran vínculos de servicio y acceso, sin herencia de privilegios. Una organización puede tener varias empresas independientes, por ejemplo sedes o razones sociales. Un permiso de organización vale en su alcance y un rol de empresa aplica donde fue asignado. Elegir una empresa nunca suma los permisos de las demás. Una consulta organizacional, como ver el consumo total autorizado, no exige inventar una empresa. Un usuario que integra dos organizaciones elige una primero. Su acceso personal permanece separado.

[Modelo de accesos](../../../../architecture/multitenancy.md) · [Roles](../../../../features/roles.md) · [Operadores](../../../../features/plataforma-operadores.md) · [Identidad](../../../../features/identidad.md).

## Regla de autorización

Toda operación en nombre de una persona exige su cuenta registrada, autenticada y autorizada. El canal solo puede restringir los permisos vigentes. Revalidá antes de descubrir, ejecutar y entregar, incluso si la operación ya estaba en curso.

La identidad de referencia es la cuenta estable del sistema. El acceso B2B usa membresía activa, organización autenticada y empresa válida si corresponde. El acceso B2C usa el titular comprobado del objeto. El operador usa cuenta exclusiva, segundo factor y permisos individuales. El acceso excepcional a una organización conserva el servicio administrativo previsto con autorización, registro de seguridad previo e ITenantScope. Queda excluida la impersonación del empleado.

Una interacción pública se limita a información publicada y ayuda humana. Una automatización técnica autorizada se ejecuta con identidad identificable propia, finalidad y permisos mínimos. Ninguna excepción permite actuar como una persona. Una invitación pendiente, una entrada en Contactos, conocer un correo, un teléfono o el nombre de un usuario no autentican.

```mermaid
flowchart TD
  A[Mensaje o llamada] --> B{Qué solicita}
  B -->|Público| C[Contenido publicado o pase humano]
  B -->|Personal| D[Autenticar y comprobar vínculo]
  B -->|Servicio| E[Validar credencial y finalidad técnica]
  D --> F[Resolver acceso y alcance]
  E --> F
  F --> G{Permiso vigente de cuenta o servicio, canal y recurso}
  G -->|No| H[Denegar sin consultar el origen]
  G -->|Sí| I[Ofrecer la herramienta autorizada]
  I --> J[Revalidar y ejecutar en el servicio dueño]
  J --> K{Sigue autorizado}
  K -->|No| L[Descartar la entrega y registrar la decisión]
  K -->|Sí| M[Respuesta permitida o propuesta para revisar]
```

Para una modificación personal exigir confirmación de la persona en la superficie prevista y permiso vivo al guardar. Ante una operación sensible exigir verificación reciente adicional acorde al riesgo. Un audio o un «sí» aislado no sustituyen esa verificación. Las llamadas técnicas existentes conservan el contrato y restricciones de su servicio.

## Cómo se acredita cada actor

| Entrada | Prueba y alcance | Qué impide el acceso |
|---|---|---|
| Web, panel y audio | Sesión del portal, acceso actual y referencia visible resuelta de nuevo | Identificador ajeno, pestaña desactualizada, sesión cerrada o cambio de acceso |
| WhatsApp Internos | Canal de la organización autenticado, remitente verificado, teléfono aún vinculado a la misma cuenta, miembro activo, canal habilitado y empresa inequívoca | Número desconocido, compartido declarado, con indicios de reasignación o desvinculado, membresía suspendida o permiso ausente. No consultar otro ámbito como alternativa |
| WhatsApp Clientes | Saludo, preguntas públicas y pase humano disponibles. Para datos propios, desafío puntual de P4 aceptado desde el portal personal y comprobación de titularidad | Cuenta distinta, código reutilizado o vencido, registro ajeno o respuesta que no puede ver toda la bandeja |
| Cliente MCP personal | Ingreso en nuestro portal por el método habitual. Delegación acotada por cliente, recurso, acceso, organización, empresa cuando aplique, operaciones, consentimiento, vigencia y revisión | Token web, audiencia distinta, cliente no validado en K0, rechazo, concesión vencida o revocada |
| MCP entrante técnico | Integración existente con roles propios y autorización independiente | No representa a una persona ni recibe su historial o sesión. Una operación exclusivamente personal se deniega |
| Conector saliente, incluido puente | Cuenta individual vinculada al proveedor o servicio técnico expresamente aprobado. Aplicar también los permisos del sistema externo y del asistente asignado | Si falta el vínculo personal nunca sustituirlo por el administrador. Si no se demuestra titularidad, excluir «mis datos» |
| Bases externas y MCP personalizados | Actor local habilitado, lectura, revisión y publicación vigentes, credencial técnica de solo lectura y partición exigida en cada operación | La cuenta SQL y el acceso a la conexión no conceden permisos del portal. Eliminar acceso directo no crea una publicación, ni a la inversa |
| Operador | Acceso separado de Plataforma y su permiso individual sobre recursos propios | Un token o permiso de Plataforma no equivale al de un empleado. Soporte excepcional solo por el circuito aprobado |

**WhatsApp interno.** Desde una sesión autenticada de Mi cuenta, probar control del número con el mecanismo de verificación existente y confirmar el vínculo para ese uso. Si llega una solicitud desde el chat, pedir que complete ese paso en el portal. No pedir contraseñas ni códigos de ingreso por chat. Bloquear vínculos ambiguos. El remitente por sí solo no permite detectar un teléfono prestado o reasignado. Exigir nueva prueba al vencer el vínculo o ante señales de cambio, y confirmación en el portal para acciones sensibles. Configurar la vigencia según la política visible de la aplicación.

**Clientes externos.** Evaluar Codex, Claude y Gemini individualmente como clientes de nuestro MCP. Tener una cuenta en uno de esos servicios no habilita una cuenta local. Si se usa como proveedor del modelo, la autorización de la persona sigue en el canal de origen.

## Ciclo de una autorización

1. **Vincular.** El portal resuelve identidad, muestra cliente o teléfono enmascarado, organización, empresa, operaciones, finalidad y vencimiento. Un cliente delegado utiliza autorización de código y PKCE validada en K0, con emisor, recurso, retorno exacto y estado de un solo uso. Nunca transferir la sesión web, contraseñas o tokens entre proveedores. Autorizar por cuenta y cliente. Denegar si falta compatibilidad. Evitar coincidencias automáticas por correo declarado.
2. **Delimitar.** El administrador del ámbito acota qué canales, clientes y capacidades pueden utilizarse. El consentimiento individual solo puede acotar más. Una nueva operación, empresa, destino o permiso ampliado requiere revisar el alcance. No pedir nuevamente el ingreso en cada pregunta mientras la autorización siga vigente y sea suficiente.
3. **Usar.** Compartir el servicio de autorización y las reglas del área entre menú, texto, voz y herramienta. El modelo no elige al actor ni otorga permisos. Limitar primero descubrimiento, autocompletado, manual y catálogos. Revalidar al ejecutar, paginar, retomar, confirmar y entregar. Para trabajo diferido conservar referencia mínima y volver a resolver, sin guardar el token del usuario en la cola.
4. **Gestionar.** En Mi cuenta → Seguridad → Aplicaciones conectadas ver aplicaciones propias, permisos, canal, empresa, estado, último uso y revocar una. Separar desactivar el asistente por teléfono, desvincular copias del chat y quitar el teléfono como método de ingreso. La administración de organización puede restringir o bloquear el uso en su ámbito, sin leer secretos ni revocar vínculos de otra organización.
5. **Cortar.** Ante revocación, baja, cambio de teléfono o de titular, expiración, reducción del rol, módulo apagado o suspensión, bloquear el alcance afectado en todas las réplicas. Invalidar tokens de renovación, caché derivada, cursores, borradores y continuaciones afectados. Descartar salidas tardías y cesar nuevos fragmentos. Lo ya entregado no se puede retirar. Si el efecto se confirmó antes del corte, conservarlo, impedir reejecución y ocultar el resultado a quien perdió acceso. Si es incierto, conciliar sin repetir.
6. **Recuperar.** Revocar localmente aun si el proveedor está caído. Mostrar revocación remota pendiente y reintentar solo la revocación de forma idempotente. Reautorizar de modo explícito. Si solo se cerró una sesión web no confundirla con «revocar todos los canales». El alcance y el texto de esa operación global requieren decisión de producto.

## Contrato común de implementación futura

Extender el mecanismo de actores existente. Separar autenticación del transporte, resolución del actor, política del recurso y ejecución. Evitar un motor de roles por canal. El servidor deriva la organización del acceso autenticado, o de la vinculación verificada del canal o credencial según su contrato, nunca de la pregunta. Una referencia de sesión, un subdominio o una empresa solicitada se tratan como datos a validar.

- **Mi cuenta.** Proponer recursos de autorizaciones propias bajo el contrato de cuenta para listar por página, consultar detalle y actividad, consentir, cancelar y revocar. La respuesta contiene identificadores opacos, cliente y ámbito legibles, método enmascarado, operaciones concedidas, última actividad, vencimiento, estado y versión. Sin secretos ni permiso de modificar políticas del administrador.
- **Administración.** Lectura y actualización versionada de la política de canales por organización. Mostrar impacto previo por empresa y cliente, sin historiales personales. Plataforma usa contratos y permisos propios. K1 revisa permisos existentes, identifica los faltantes y define rutas y mensajes antes de habilitar operaciones. No asignar nuevas facultades por similitud de nombre.
- **Persistencia.** Clasificar en H01 la concesión personal, las restricciones por ámbito, los vínculos externos y su revocación. Referenciar credenciales protegidas y tiempos UTC. Asegurar unicidad por titular, ámbito y cliente. Confirmar cambios con versión e idempotencia. La base es autoridad. Usar versiones agrupadas y proyecciones acotadas, sin consulta por herramienta. Las señales RabbitMQ propagan la invalidación según H07 y ADR 0083. La seguridad no espera al consumidor. Si la caché falla consultar la autoridad. Si no puede probarse el permiso, denegar.
- **Trazabilidad.** Registrar actor real, modalidad personal o técnica, ámbito, cliente, canal, herramienta, resultado, motivo técnico y correlación según la política de auditoría. No registrar códigos, teléfonos completos, prompts, enlaces de ingreso, tokens, filas ni argumentos sensibles. Distinguir actividad propia, auditoría de organización y operación de Plataforma. La recuperación jamás amplía el acceso.

## Cómo comprobarlo

El [mapa de escritorio](http://127.0.0.1:4198/?tablero=IA-IdMapa&marca=generico) y el [mapa móvil](http://127.0.0.1:4198/?tablero=M-IA-IdMapa&marca=generico) explican el recorrido. Los datos son ficticios. Las pantallas de la propuesta de identidad requieren aprobación. Las tareas y pruebas por operación se distribuyen en las ocho specs. P7 verifica el conjunto y las regresiones con distintos accesos y fallos durante la ejecución.
