---
title: "Referencia de configuración"
sidebarTitle: "Todas las claves"
icon: "list"
description: "Cada clave que lee el sistema, con su variable y su valor por defecto."
---

Cada clave que lee el sistema, generada desde el inventario `docs/despliegue/configuracion.json`. En producción cada una se carga como variable de entorno (la columna **Variable**); en local, donde dice **En local**. Las marcadas **planeada** todavía no existen en el código.

## AppHost

| Clave | Variable | Para qué | Por defecto | Secreta | Obligatoria en producción | En local |
|---|---|---|---|---|---|---|
| `DevTunnel:Enabled` | — | Con true, el AppHost abre un túnel de desarrollo hacia el HTTPS de la Api, para que Meta llegue al webhook de WhatsApp. | `false` | no | no | user-secrets |
| `DevTunnel:TunnelId` | — | Identificador de un túnel existente para conservar la misma URL; vacío crea uno nuevo. | — | no | no | user-secrets |
| `FileDispatch:Sandbox` | — | Arranque aislado del AppHost con PostgreSQL, Redis, RabbitMQ y API sobre datos descartables y puertos propios. | `false` | no | no | AppHost |
| `Logging:LogLevel:Aspire.Hosting.Dcp` | — | Nivel de log del orquestador de Aspire en el AppHost. | `Warning` | no | no | no hace falta |
| `MT_E2E_BUSINESS_EMAIL` | — | Variable de entorno de la corrida E2E aislada: el correo de la cuenta de empresa que prepara el recorrido; sin ella el AppHost corta. | — | no | no | no hace falta |
| `MT_E2E_ISOLATED` | — | Variable de entorno: con 1, el AppHost levanta la corrida E2E aislada (Postgres en 5435, Api de Testing en 7280, contraseñas efímeras). | — | no | no | no hace falta |
| `MT_E2E_MENU_WHATSAPP` | — | El valor 1 habilita el menú en el recorrido aislado de WhatsApp con proveedores simulados. No habilita las opciones de fotos o PDF. | `0` | no | no | no hace falta |
| `MT_E2E_PICKUP_DIR` | — | Variable de entorno de la corrida E2E aislada: carpeta absoluta donde quedan los correos como archivos. | — | no | no | no hace falta |
| `MT_E2E_READY_FILE` | — | Variable de entorno de la corrida E2E aislada: archivo absoluto que avisa que la Api quedó lista. | — | no | no | no hace falta |
| `e2e-app-password` | — | Contraseña efímera de mt_app en la corrida E2E aislada (MT_E2E_ISOLATED=1); el AppHost la genera en cada corrida. | `aleatoria en cada corrida` | sí | no | AppHost |
| `e2e-owner-password` | — | Contraseña efímera de mt_owner en la corrida E2E aislada (MT_E2E_ISOLATED=1); el AppHost la genera en cada corrida. | `aleatoria en cada corrida` | sí | no | AppHost |
| `e2e-postgres-password` | — | Contraseña efímera del superusuario postgres en la corrida E2E aislada (MT_E2E_ISOLATED=1); el AppHost la genera en cada corrida. | `aleatoria en cada corrida` | sí | no | AppHost |
| `e2e-redis-password` | — | Contraseña efímera de Redis en la corrida E2E aislada (MT_E2E_ISOLATED=1); el AppHost la genera en cada corrida. | `aleatoria en cada corrida` | sí | no | AppHost |
| `file-broker-password` | — | URI AMQP de RabbitMQ para todas las colas. Contraseña local que genera Aspire para ese recurso. | `generada` | sí | no | AppHost |
| `file-publisher-password` | — | Conexión directa de PostgreSQL del rol file_publisher para LISTEN y publicación. Contraseña local que genera Aspire para ese recurso. | `generada` | sí | no | AppHost |
| `file-receiver-password` | — | Conexión PostgreSQL del rol file_receiver para reservar y confirmar entregas de todas las colas. Contraseña local que genera Aspire para ese recurso. | `generada` | sí | no | AppHost |
| `mt-app-password` | — | Contraseña del rol mt_app, con el que la Api atiende pedidos, en el PostgreSQL local. | — | sí | no | user-secrets |
| `mt-owner-password` | — | Contraseña del rol mt_owner (dueño de la base, migra en Development) en el PostgreSQL local. | — | sí | no | user-secrets |
| `postgres-password` | — | Contraseña del superusuario postgres del contenedor de PostgreSQL que levanta Aspire en local. | — | sí | no | user-secrets |
| `redis-password` | — | Contraseña del Redis local; si falta, Aspire la genera (32 caracteres) y la guarda en los user-secrets del AppHost. | `generada por Aspire` | sí | no | AppHost |

## Archivos

| Clave | Variable | Para qué | Por defecto | Secreta | Obligatoria en producción | En local |
|---|---|---|---|---|---|---|
| `Files:RootPath` | `Files__RootPath` | Carpeta del disco donde LocalFileStore guarda los archivos privados; es el único almacenamiento que existe hoy. | `<ContentRoot>/.local/private-files` | no | no | no hace falta |
| `Files:VideoToolDirectory` | `Files__VideoToolDirectory` | Directorio absoluto de confianza con FFmpeg y FFprobe para procesar videos privados de Soporte. Si falta alguna herramienta no se ofrecen cargas, se avisa al arrancar y se muestra en Configuración de Soporte. Cómo instalarlas: docs/despliegue/archivos.md. | `—` | no | no | solo para la prueba de video |

## Asistente

| Clave | Variable | Para qué | Por defecto | Secreta | Obligatoria en producción | En local |
|---|---|---|---|---|---|---|
| `Assistant:Authoring:HomeHandoffWritesEnabled` | `Assistant__Authoring__HomeHandoffWritesEnabled` | Compatibilidad de consumidores anteriores sin lector operativo. En la composición vigente, Inicio usa el modelo efectivo de B2B o Plataforma y comprueba capacidades y permisos; esta bandera no condiciona el primer guardado. | `false` | no | no | no hace falta |
| `Assistant:Authoring:ProviderModelId` | `Assistant__Authoring__ProviderModelId` | Respaldo de compatibilidad antes del primer guardado de Funcionamiento en Plataforma. Después manda la política guardada en la base. Excepción de arranque para preparar formularios o catálogos. Si falta, se hereda el modelo general de B2B o Plataforma. | — | no | no | no hace falta |
| `Assistant:Channel:AuthoringQualifiedProviderModelId` | `Assistant__Channel__AuthoringQualifiedProviderModelId` | Respaldo de compatibilidad antes del primer guardado de Funcionamiento en Plataforma. Después manda la política guardada en la base. Id que fija Plataforma cuando el mismo modelo del canal supera la calificación para preparar formularios o catálogos. | — | no | no | no hace falta |
| `Assistant:Channel:PersonActionsAllowedSinceUtc` | `Assistant__Channel__PersonActionsAllowedSinceUtc` | Hora UTC, como 2027-01-10T12:00:00Z, desde la que la pantalla del permiso avisa que por WhatsApp también se confirman cambios: cuando terminó de publicarse ese front. Quien permitió su WhatsApp antes solo consulta, hasta que lo corte y lo vuelva a permitir. Es obligatoria para prender Assistant:Channel:PersonActionsEnabled: sin ella la API no arranca. | — | no | no | no hace falta |
| `Assistant:Channel:PersonActionsEnabled` | `Assistant__Channel__PersonActionsEnabled` | Habilita que un empleado confirme con un botón de WhatsApp un cambio simple que le preparó su Asistente, como mandar un pedido a Soporte. Se prende un despliegue después, cuando todas las copias atienden whatsapp.save-assistant-action (ADR 0060), y necesita Assistant:Channel:PersonQuestionsEnabled y Assistant:Channel:PersonActionsAllowedSinceUtc. Aun prendido, solo ofrece las acciones calificadas con el modelo de la organización. Apagado, el Asistente explica en qué pantalla se hace. | `false` | no | no | no hace falta |
| `Assistant:Channel:PersonQuestionsEnabled` | `Assistant__Channel__PersonQuestionsEnabled` | Habilita que un empleado le pregunte a su Asistente por el WhatsApp interno de su organización. Se prende un despliegue después, cuando todas las copias leen el motor 8 (ADR 0060). Apagado, la configuración no muestra la opción y nadie clasifica un mensaje como consulta. Además, cada organización lo prende y cada persona lo permite. | `false` | no | no | no hace falta |
| `Assistant:Channel:ProviderModelId` | `Assistant__Channel__ProviderModelId` | Respaldo de compatibilidad antes del primer guardado de Funcionamiento en Plataforma. Después manda la política guardada en la base. Excepción de arranque para WhatsApp. Si falta, se hereda el modelo general de B2B o Plataforma. | — | no | no | no hace falta |
| `Assistant:Context:WritesEnabled` | `Assistant__Context__WritesEnabled` | Habilita escribir turnos del motor 6 con referencia de pantalla y registro desde el ícono del Asistente; se prende un despliegue después cuando todas las copias leen el motor 6 (ADR 0060). | `false` | no | no | no hace falta |
| `Assistant:Documents:ProviderModelId` | `Assistant__Documents__ProviderModelId` | Respaldo de compatibilidad antes del primer guardado de Funcionamiento en Plataforma. Después manda la política guardada en la base. Excepción de arranque para leer documentos. Si falta, se hereda el modelo general de B2B o Plataforma. | — | no | no | no hace falta |
| `Assistant:IsolatedE2E` | `Assistant__IsolatedE2E` | Marca el ambiente E2E aislado, el único fuera de Testing donde se admite el proveedor falso. | `false` | no | no | no hace falta |
| `Assistant:Platform:ApiKey` | `Assistant__Platform__ApiKey` | Clave de Anthropic de Plataforma para arrancar; una clave guardada desde la pantalla del asistente de Plataforma manda sobre esta. | — | sí | no | user-secrets |
| `Assistant:ProviderTimeout` | `Assistant__ProviderTimeout` | Respaldo de compatibilidad antes del primer guardado de Funcionamiento en Plataforma. Después manda la política guardada en la base. Plazo de cada llamada al proveedor de IA. | `00:00:30` | no | no | no hace falta |
| `Assistant:TurnTimeout` | `Assistant__TurnTimeout` | Respaldo de compatibilidad antes del primer guardado de Funcionamiento en Plataforma. Después manda la política guardada en la base. Plazo máximo de un turno del asistente. | `00:03:00` | no | no | no hace falta |
| `Assistant:TurnWorkerEnabled` | `Assistant__TurnWorkerEnabled` | Si esta copia ejecuta los turnos del asistente en segundo plano. | `true` | no | no | no hace falta |
| `Assistant:Uploads:BodyTimeout` | `Assistant__Uploads__BodyTimeout` | Respaldo de compatibilidad antes del primer guardado de Funcionamiento en Plataforma. Después manda la política guardada en la base. Plazo para recibir el cuerpo de una subida. | `00:02:00` | no | no | no hace falta |
| `Assistant:Uploads:ConcurrencyLimit` | `Assistant__Uploads__ConcurrencyLimit` | Respaldo de compatibilidad antes del primer guardado de Funcionamiento en Plataforma. Después manda la política guardada en la base. Subidas del Inicio que corren a la vez en cada copia. | `4` | no | no | no hace falta |
| `Assistant:Uploads:QueueLimit` | `Assistant__Uploads__QueueLimit` | Respaldo de compatibilidad antes del primer guardado de Funcionamiento en Plataforma. Después manda la política guardada en la base. Subidas que pueden esperar en cada copia. | `8` | no | no | no hace falta |
| `Assistant:Uploads:QueuePerOrganization` | `Assistant__Uploads__QueuePerOrganization` | Respaldo de compatibilidad antes del primer guardado de Funcionamiento en Plataforma. Después manda la política guardada en la base. Cuántos lugares de la espera puede ocupar una misma organización. | `2` | no | no | no hace falta |
| `Assistant:UseFakeChatClient` | `Assistant__UseFakeChatClient` | Reemplaza el proveedor de IA por uno falso; solo se admite en Testing o en el E2E aislado. | `false` | no | no | no hace falta |
| `Speech:OpenAI:ApiKey` | `Speech__OpenAI__ApiKey` | Respaldo de arranque de transcripción. La clave se administra en Plataforma > Asistente > Funcionamiento y se guarda cifrada; reemplazar o quitar desde pantalla tiene prioridad sobre este respaldo. | — | sí | no | user-secrets |
| `Speech:OpenAI:Model` | `Speech__OpenAI__Model` | Respaldo de compatibilidad antes del primer guardado de Funcionamiento en Plataforma. Después manda la política guardada en la base. Modelo de OpenAI para la transcripción. | `gpt-4o-mini-transcribe` | no | no | no hace falta |

## Base de datos

| Clave | Variable | Para qué | Por defecto | Secreta | Obligatoria en producción | En local |
|---|---|---|---|---|---|---|
| `ConnectionStrings:appdb` | `ConnectionStrings__appdb` | Cadena de conexión Npgsql con el rol mt_app; la Api atiende con ella y arma sus pools. Sin ella no arranca. | — | sí | sí | AppHost |
| `ConnectionStrings:appdb-admin` | `ConnectionStrings__appdb-admin` | Cadena con el rol mt_owner que usa el bootstrap de Development para crear la base, migrar e instalar Hangfire. | — | sí | no | AppHost |
| `ConnectionStrings:postgres-bootstrap` | `ConnectionStrings__postgres-bootstrap` | Cadena con el superusuario postgres que usa el bootstrap de Development para crear roles y la base. | — | sí | no | AppHost |
| `Database:Pools:App` | `Database__Pools__App` | Tope de conexiones por copia para las transacciones de la app (1–200). | `10` | no | no | no hace falta |
| `Database:Pools:Cache` | `Database__Pools__Cache` | Tope de conexiones por copia para las lecturas de la caché compartida (1–20). | `4` | no | no | no hace falta |
| `Database:Pools:Health` | `Database__Pools__Health` | Tope de conexiones por copia para los chequeos de salud (1–5). | `1` | no | no | no hace falta |
| `Database:Pools:Jobs` | `Database__Pools__Jobs` | Tope de conexiones por copia para Hangfire (1–20). | `2` | no | no | no hace falta |
| `Database:Timeouts:LongRequestStatementSeconds` | `Database__Timeouts__LongRequestStatementSeconds` | Segundos que puede tardar cada sentencia en las rutas que exportan o importan una planilla entera ([LongRunningStatements]) (1–300). | `30` | no | no | no hace falta |
| `Database:Timeouts:RequestStatementSeconds` | `Database__Timeouts__RequestStatementSeconds` | Segundos que puede tardar cada sentencia PostgreSQL dentro de un pedido HTTP antes de cortarse con General.QueryTimeout (1–60); los trabajos de fondo no lo llevan. | `5` | no | no | no hace falta |
| `Migrations:ConnectionString` (planeada, B11) | `Migrations__ConnectionString` | Cadena con mt_owner que recibirá el paso migrador y la factory de diseño; hoy la factory tiene una cadena fija. | — | sí | sí | no hace falta |

## Borde y proxies

| Clave | Variable | Para qué | Por defecto | Secreta | Obligatoria en producción | En local |
|---|---|---|---|---|---|---|
| `ForwardedHeaders:EdgeNetworks` (planeada, B8) | `ForwardedHeaders__EdgeNetworks` | Redes de Cloudflare para tomar la IP real del visitante. | — | no | no | no hace falta |
| `ForwardedHeaders:KnownNetworks` | `ForwardedHeaders__KnownNetworks` | Redes (CIDR) de los proxies de confianza. | — | no | no | no hace falta |
| `ForwardedHeaders:KnownProxies` | `ForwardedHeaders__KnownProxies` | IP de los proxies de confianza; sin listas ni TrustAll, solo se confía en loopback. | — | no | no | no hace falta |
| `ForwardedHeaders:TrustAll` | `ForwardedHeaders__TrustAll` | Confía en X-Forwarded-For y X-Forwarded-Proto de cualquier proxy (toma solo el de la derecha); no se combina con las listas. | `false` | no | no | no hace falta |
| `Security:Turnstile:Enabled` (planeada, B9) | `Security__Turnstile__Enabled` | Prende la verificación humana con Turnstile en los pedidos de código. | — | no | no | no hace falta |
| `Security:Turnstile:SecretKey` (planeada, B9) | `Security__Turnstile__SecretKey` | Clave secreta del widget de Turnstile. | — | sí | no | no hace falta |
| `Security:Turnstile:SiteKey` (planeada, B9) | `Security__Turnstile__SiteKey` | Clave pública del widget de Turnstile. | — | no | no | no hace falta |
| `Security:Turnstile:TimeoutMilliseconds` (planeada, B9) | `Security__Turnstile__TimeoutMilliseconds` | Plazo de la verificación con Cloudflare. | — | no | no | no hace falta |

## Caché

| Clave | Variable | Para qué | Por defecto | Secreta | Obligatoria en producción | En local |
|---|---|---|---|---|---|---|
| `Cache:AllowInsecureInternalConnection` | `Cache__AllowInsecureInternalConnection` | Admite Redis sin TLS fuera de Development y Testing, solo para un Redis interno del entorno y con contraseña. | `false` | no | no | no hace falta |
| `Cache:ConnectTimeoutMilliseconds` | `Cache__ConnectTimeoutMilliseconds` | Plazo para conectar a Redis (100–10000). | `1000` | no | no | no hace falta |
| `Cache:ConnectionString` | `Cache__ConnectionString` | Conexión a Redis alternativa; ConnectionStrings:cache la pisa cuando existe. Usá ConnectionStrings:cache. | — | sí | no | no hace falta |
| `Cache:Environment` | `Cache__Environment` | Ambiente del prefijo de las claves de Redis (letras, números y guiones, hasta 40); por defecto, el del host. | `el EnvironmentName del host` | no | no | no hace falta |
| `Cache:OperationTimeoutMilliseconds` | `Cache__OperationTimeoutMilliseconds` | Plazo de cada operación en Redis (50–5000). | `500` | no | no | no hace falta |
| `ConnectionStrings:cache` | `ConnectionStrings__cache` | Conexión a Redis en formato StackExchange.Redis (no redis://). Obligatoria en todo ambiente; fuera de Development y Testing exige contraseña, TLS fuerte y no abortConnect=true. | — | sí | sí | AppHost |

## Colas y trabajos

| Clave | Variable | Para qué | Por defecto | Secreta | Obligatoria en producción | En local |
|---|---|---|---|---|---|---|
| `BackgroundExecution:Enabled` (planeada, B6) | `BackgroundExecution__Enabled` | Interruptor único que apagará Hangfire y los consumidores de RabbitMQ al levantar sobre una base restaurada. | — | no | no | no hace falta |
| `ConnectionStrings:file-broker` | `ConnectionStrings__file-broker` | URI AMQP de RabbitMQ para archivos. Obligatoria al activar el transporte. | — | sí | no | AppHost |
| `ConnectionStrings:file-publisher` | `ConnectionStrings__file-publisher` | Conexión directa de PostgreSQL del rol file_publisher para LISTEN y publicación. Obligatoria al activar el transporte. | — | sí | no | AppHost |
| `ConnectionStrings:file-receiver` | `ConnectionStrings__file-receiver` | Conexión PostgreSQL del rol file_receiver para reservar y confirmar archivos. Obligatoria al activar el transporte. | — | sí | no | AppHost |
| `FileDispatch:AdditionalQueues` | `FileDispatch__AdditionalQueues` | Colas adicionales separadas por comas cuando LocalCutover está apagado. Sin valor solo se suscribe a files. No cambia la ruta de escritura. | `—` | no | no | AppHost |
| `FileDispatch:Enabled` | `FileDispatch__Enabled` | Inicia el transporte RabbitMQ. El AppHost local lo incluye por defecto. Fuera del corte local las rutas se cambian aparte en la base. | `false` | no | no | AppHost |
| `FileDispatch:LocalCutover` | `FileDispatch__LocalCutover` | Solo en Development con RabbitMQ local. El AppHost lo activa por defecto. Suscribe el catálogo instalado y asigna las rutas iniciales sin dueño al origen local. Rechaza pendientes del transporte anterior o rutas pausadas. | `false` | no | no | AppHost |
| `FileDispatch:Origin` | `FileDispatch__Origin` | Origen de PostgreSQL asignado al broker de mensajería. Obligatorio con el transporte activo. En desarrollo es local. | — | no | no | AppHost |
| `HostOptions:ShutdownTimeout` | `HostOptions__ShutdownTimeout` | Cuánto espera el host al apagarse; el validador del outbox compara contra este valor. | `00:00:30` | no | no | no hace falta |
| `Idempotency:DurableRetentionDays` | `Idempotency__DurableRetentionDays` | Días que se conservan los vínculos durables de idempotencia (1–365). | `30` | no | no | no hace falta |
| `Idempotency:StaleReservationMinutes` | `Idempotency__StaleReservationMinutes` | Edad de una reserva sin respuesta que el reintento puede retomar (5–1440). | `15` | no | no | no hace falta |
| `Idempotency:ValidityHours` | `Idempotency__ValidityHours` | Horas que vale una clave idempotente (1–168). | `24` | no | no | no hace falta |
| `Messaging:Outbox:BatchSize` | `Messaging__Outbox__BatchSize` | Mensajes del outbox que se toman por vuelta (1–100). | `25` | no | no | no hace falta |
| `Messaging:Outbox:Channels:<clave>:DeliveryTimeoutSeconds` | `Messaging__Outbox__Channels__<clave>__DeliveryTimeoutSeconds` | Plazo de entrega propio de un canal (email, whatsapp); sin él vale el general. | — | no | no | no hace falta |
| `Messaging:Outbox:Channels:<clave>:MaxAttempts` | `Messaging__Outbox__Channels__<clave>__MaxAttempts` | Tope de intentos propio de un canal; WhatsApp queda en 3 si no se fija. | — | no | no | no hace falta |
| `Messaging:Outbox:CompletionTimeoutSeconds` | `Messaging__Outbox__CompletionTimeoutSeconds` | Plazo para confirmar una entrega; con la entrega, tiene que caber en el apagado del host. | `10` | no | no | no hace falta |
| `Messaging:Outbox:DeliveryTimeoutSeconds` | `Messaging__Outbox__DeliveryTimeoutSeconds` | Plazo de una entrega. | `15` | no | no | no hace falta |
| `Messaging:Outbox:DrainInBackground` | `Messaging__Outbox__DrainInBackground` | Si esta copia entrega el outbox en segundo plano (false por defecto en Testing). | `true` | no | no | no hace falta |
| `Messaging:Outbox:LeaseSeconds` | `Messaging__Outbox__LeaseSeconds` | Cuánto retiene una copia un mensaje que está entregando (180–3600). | `300` | no | no | no hace falta |
| `Messaging:Outbox:MaxAttempts` | `Messaging__Outbox__MaxAttempts` | Intentos de entrega de un mensaje (1–20). | `5` | no | no | no hace falta |
| `Messaging:Outbox:RetryBaseDelaySeconds` | `Messaging__Outbox__RetryBaseDelaySeconds` | Espera base entre intentos. | `30` | no | no | no hace falta |
| `Queues:FileWorkerEnabled` | `Queues__FileWorkerEnabled` | Si esta copia consume la cola de borrado de archivos. Puede seguir encolando borrados aunque esté desactivada. | `true` | no | no | no hace falta |
| `Queues:KeyRingRetrySeconds` | `Queues__KeyRingRetrySeconds` | Espera antes de reintentar un mensaje cuando el anillo de claves no está disponible. | `30` | no | no | no hace falta |
| `Queues:UnknownMessageMaxAgeSeconds` | `Queues__UnknownMessageMaxAgeSeconds` | Edad máxima de un mensaje de tipo desconocido antes de descartarlo. | `3600` | no | no | no hace falta |
| `Queues:UnknownMessageRetrySeconds` | `Queues__UnknownMessageRetrySeconds` | Espera antes de reintentar un tipo de mensaje que esta versión no conoce. | `300` | no | no | no hace falta |
| `Queues:WorkParallelMessages` | `Queues__WorkParallelMessages` | Mensajes en paralelo por copia en la cola general. | `4` | no | no | no hace falta |
| `ScheduledJobs:CancellationCheckSeconds` | `ScheduledJobs__CancellationCheckSeconds` | Cada cuánto se revisa si un trabajo fue cancelado. | `30` | no | no | no hace falta |
| `ScheduledJobs:FailedRetentionDays` | `ScheduledJobs__FailedRetentionDays` | Días que queda visible una corrida fallida. | `14` | no | no | no hace falta |
| `ScheduledJobs:HeartbeatSeconds` | `ScheduledJobs__HeartbeatSeconds` | Latido del servidor de Hangfire. | `30` | no | no | no hace falta |
| `ScheduledJobs:QueuePollSeconds` | `ScheduledJobs__QueuePollSeconds` | Sondeo de la cola de Hangfire. | `30` | no | no | no hace falta |
| `ScheduledJobs:SchedulePollSeconds` | `ScheduledJobs__SchedulePollSeconds` | Segundos entre revisiones de trabajos recurrentes y diferidos de Hangfire por réplica. | `60` | no | no | no hace falta |
| `ScheduledJobs:ServerTimeoutSeconds` | `ScheduledJobs__ServerTimeoutSeconds` | Tras cuánto sin latido se da por muerto un servidor; mayor que el latido. | `300` | no | no | no hace falta |
| `ScheduledJobs:WorkerCount` | `ScheduledJobs__WorkerCount` | Workers de Hangfire por copia. | `2` | no | no | no hace falta |
| `shutdownTimeoutSeconds` | `shutdownTimeoutSeconds` | Clave raíz de .NET para el apagado; si existe, manda sobre HostOptions:ShutdownTimeout. | — | no | no | no hace falta |

## Correo

| Clave | Variable | Para qué | Por defecto | Secreta | Obligatoria en producción | En local |
|---|---|---|---|---|---|---|
| `Email:AppName` | `Email__AppName` | Nombre de la app en los correos y en el emisor TOTP; respaldo de lo que se guarda en la pantalla de Plataforma. | `Arquitectura Base` | no | no | no hace falta |
| `Email:Delivery` | `Email__Delivery` | Cómo salen los correos: Smtp o PickupDirectory (archivos .eml, solo en Development y Testing). | `Smtp` | no | no | appsettings.Development.json |
| `Email:LogoUrl` | `Email__LogoUrl` | URL del logo de los correos; respaldo de lo que se guarda en la pantalla de Plataforma. | — | no | no | no hace falta |
| `Email:PickupDirectory` | `Email__PickupDirectory` | Carpeta de los .eml cuando Delivery es PickupDirectory. | `.emails` | no | no | no hace falta |
| `Email:Quotas:DailyCodeLimitPerAccount` | `Email__Quotas__DailyCodeLimitPerAccount` | Códigos por correo que una cuenta pide desde Mi cuenta en 24 horas. | `10` | no | no | no hace falta |
| `Email:Quotas:DailyCodeLimitPerAddress` | `Email__Quotas__DailyCodeLimitPerAddress` | Códigos por correo pedidos desde una misma dirección IP en 24 horas. | `50` | no | no | no hace falta |
| `Email:Quotas:DailyInvitationLimitPerInviter` | `Email__Quotas__DailyInvitationLimitPerInviter` | Invitaciones por correo de una persona en 24 horas. | `100` | no | no | no hace falta |
| `Email:Quotas:DailyInvitationLimitPerOrganization` | `Email__Quotas__DailyInvitationLimitPerOrganization` | Invitaciones por correo de una organización en 24 horas. | `100` | no | no | no hace falta |
| `Email:Quotas:DailyInvitationReserve` | `Email__Quotas__DailyInvitationReserve` | Lugares del tope reservados para invitaciones; 0 la apaga. | `20` | no | no | no hace falta |
| `Email:Quotas:DailyLimit` | `Email__Quotas__DailyLimit` | Correos con código o invitación que salen en 24 horas entre todos. | `80` | no | no | no hace falta |
| `Email:Smtp:FromAddress` | `Email__Smtp__FromAddress` | Dirección del remitente. | — | no | sí | user-secrets |
| `Email:Smtp:FromName` | `Email__Smtp__FromName` | Nombre del remitente; respaldo de lo que se guarda en la pantalla de Plataforma. | `Arquitectura Base` | no | no | no hace falta |
| `Email:Smtp:Host` | `Email__Smtp__Host` | Servidor SMTP. | `smtp.gmail.com` | no | sí | no hace falta |
| `Email:Smtp:Password` | `Email__Smtp__Password` | Contraseña (de aplicación) de la cuenta SMTP. | — | sí | sí | user-secrets |
| `Email:Smtp:Port` | `Email__Smtp__Port` | Puerto SMTP. | `587` | no | no | no hace falta |
| `Email:Smtp:Security` | `Email__Smtp__Security` | Seguridad de la conexión SMTP; solo se admite StartTls o SslOnConnect. | `StartTls` | no | no | no hace falta |
| `Email:Smtp:UserName` | `Email__Smtp__UserName` | Usuario de la cuenta SMTP. | — | no | sí | user-secrets |

## Cuotas

| Clave | Variable | Para qué | Por defecto | Secreta | Obligatoria en producción | En local |
|---|---|---|---|---|---|---|
| `RateLimiting:AssistantConversation:PermitLimit` | `RateLimiting__AssistantConversation__PermitLimit` | Pedidos admitidos en la ventana del perfil AssistantConversation; solo siembra la configuración de Plataforma la primera vez, después manda la pantalla. | `10` | no | no | no hace falta |
| `RateLimiting:AssistantConversation:WindowSeconds` | `RateLimiting__AssistantConversation__WindowSeconds` | Ventana en segundos del perfil AssistantConversation; solo siembra la configuración de Plataforma la primera vez. | `60` | no | no | no hace falta |
| `RateLimiting:AssistantNewKey:PermitLimit` | `RateLimiting__AssistantNewKey__PermitLimit` | Pedidos admitidos en la ventana del perfil AssistantNewKey; solo siembra la configuración de Plataforma la primera vez, después manda la pantalla. | `3` | no | no | no hace falta |
| `RateLimiting:AssistantNewKey:WindowSeconds` | `RateLimiting__AssistantNewKey__WindowSeconds` | Ventana en segundos del perfil AssistantNewKey; solo siembra la configuración de Plataforma la primera vez. | `900` | no | no | no hace falta |
| `RateLimiting:AssistantQuickQuery:PermitLimit` | `RateLimiting__AssistantQuickQuery__PermitLimit` | Pedidos admitidos en la ventana del perfil AssistantQuickQuery; solo siembra la configuración de Plataforma la primera vez, después manda la pantalla. | `20` | no | no | no hace falta |
| `RateLimiting:AssistantQuickQuery:WindowSeconds` | `RateLimiting__AssistantQuickQuery__WindowSeconds` | Ventana en segundos del perfil AssistantQuickQuery; solo siembra la configuración de Plataforma la primera vez. | `60` | no | no | no hace falta |
| `RateLimiting:Identity:PermitLimit` | `RateLimiting__Identity__PermitLimit` | Pedidos admitidos en la ventana del perfil Identity; solo siembra la configuración de Plataforma la primera vez, después manda la pantalla. | `120` | no | no | no hace falta |
| `RateLimiting:Identity:WindowSeconds` | `RateLimiting__Identity__WindowSeconds` | Ventana en segundos del perfil Identity; solo siembra la configuración de Plataforma la primera vez. | `60` | no | no | no hace falta |
| `RateLimiting:IntegrationCall:PermitLimit` | `RateLimiting__IntegrationCall__PermitLimit` | Pedidos admitidos en la ventana del perfil IntegrationCall; solo siembra la configuración de Plataforma la primera vez, después manda la pantalla. | `120` | no | no | no hace falta |
| `RateLimiting:IntegrationCall:WindowSeconds` | `RateLimiting__IntegrationCall__WindowSeconds` | Ventana en segundos del perfil IntegrationCall; solo siembra la configuración de Plataforma la primera vez. | `60` | no | no | no hace falta |
| `RateLimiting:InvitationAccept:PermitLimit` | `RateLimiting__InvitationAccept__PermitLimit` | Pedidos admitidos en la ventana del perfil InvitationAccept; solo siembra la configuración de Plataforma la primera vez, después manda la pantalla. | `10` | no | no | no hace falta |
| `RateLimiting:InvitationAccept:WindowSeconds` | `RateLimiting__InvitationAccept__WindowSeconds` | Ventana en segundos del perfil InvitationAccept; solo siembra la configuración de Plataforma la primera vez. | `900` | no | no | no hace falta |
| `RateLimiting:InvitationPreview:PermitLimit` | `RateLimiting__InvitationPreview__PermitLimit` | Pedidos admitidos en la ventana del perfil InvitationPreview; solo siembra la configuración de Plataforma la primera vez, después manda la pantalla. | `60` | no | no | no hace falta |
| `RateLimiting:InvitationPreview:WindowSeconds` | `RateLimiting__InvitationPreview__WindowSeconds` | Ventana en segundos del perfil InvitationPreview; solo siembra la configuración de Plataforma la primera vez. | `900` | no | no | no hace falta |
| `RateLimiting:Ip:PermitLimit` | `RateLimiting__Ip__PermitLimit` | Pedidos admitidos en la ventana del perfil Ip; solo siembra la configuración de Plataforma la primera vez, después manda la pantalla. | `300` | no | no | no hace falta |
| `RateLimiting:Ip:WindowSeconds` | `RateLimiting__Ip__WindowSeconds` | Ventana en segundos del perfil Ip; solo siembra la configuración de Plataforma la primera vez. | `60` | no | no | no hace falta |
| `RateLimiting:LoginCode:PermitLimit` | `RateLimiting__LoginCode__PermitLimit` | Pedidos admitidos en la ventana del perfil LoginCode; solo siembra la configuración de Plataforma la primera vez, después manda la pantalla. | `20` | no | no | no hace falta |
| `RateLimiting:LoginCode:WindowSeconds` | `RateLimiting__LoginCode__WindowSeconds` | Ventana en segundos del perfil LoginCode; solo siembra la configuración de Plataforma la primera vez. | `900` | no | no | no hace falta |
| `RateLimiting:LoginVerify:PermitLimit` | `RateLimiting__LoginVerify__PermitLimit` | Pedidos admitidos en la ventana del perfil LoginVerify; solo siembra la configuración de Plataforma la primera vez, después manda la pantalla. | `30` | no | no | no hace falta |
| `RateLimiting:LoginVerify:WindowSeconds` | `RateLimiting__LoginVerify__WindowSeconds` | Ventana en segundos del perfil LoginVerify; solo siembra la configuración de Plataforma la primera vez. | `900` | no | no | no hace falta |
| `RateLimiting:PublicIp:PermitLimit` | `RateLimiting__PublicIp__PermitLimit` | Pedidos admitidos en la ventana del perfil PublicIp; solo siembra la configuración de Plataforma la primera vez, después manda la pantalla. | `60` | no | no | no hace falta |
| `RateLimiting:PublicIp:WindowSeconds` | `RateLimiting__PublicIp__WindowSeconds` | Ventana en segundos del perfil PublicIp; solo siembra la configuración de Plataforma la primera vez. | `60` | no | no | no hace falta |
| `RateLimiting:Tenant:PermitLimit` | `RateLimiting__Tenant__PermitLimit` | Pedidos admitidos en la ventana del perfil Tenant; solo siembra la configuración de Plataforma la primera vez, después manda la pantalla. | `600` | no | no | no hace falta |
| `RateLimiting:Tenant:WindowSeconds` | `RateLimiting__Tenant__WindowSeconds` | Ventana en segundos del perfil Tenant; solo siembra la configuración de Plataforma la primera vez. | `60` | no | no | no hace falta |
| `RateLimiting:WhatsAppWebhook:PermitLimit` | `RateLimiting__WhatsAppWebhook__PermitLimit` | Pedidos admitidos en la ventana del perfil WhatsAppWebhook; solo siembra la configuración de Plataforma la primera vez, después manda la pantalla. | `3000` | no | no | no hace falta |
| `RateLimiting:WhatsAppWebhook:WindowSeconds` | `RateLimiting__WhatsAppWebhook__WindowSeconds` | Ventana en segundos del perfil WhatsAppWebhook; solo siembra la configuración de Plataforma la primera vez. | `60` | no | no | no hace falta |

## Formularios

| Clave | Variable | Para qué | Por defecto | Secreta | Obligatoria en producción | En local |
|---|---|---|---|---|---|---|
| `Forms:ActionWorkerEnabled` | `Forms__ActionWorkerEnabled` | Si esta copia ejecuta las acciones y los documentos de formularios en segundo plano (cola forms, aparte de las publicaciones). | `true` | no | no | no hace falta |
| `Forms:CatalogFiles:BodyTimeout` | `Forms__CatalogFiles__BodyTimeout` | Plazo para recibir una planilla de catálogo. | `00:02:00` | no | no | no hace falta |
| `Forms:CatalogFiles:MaxPerInstallation` | `Forms__CatalogFiles__MaxPerInstallation` | Operaciones de archivo de catálogos y exportaciones de respuestas a la vez en toda la instalación. | `4` | no | no | no hace falta |
| `Forms:CatalogFiles:MaxPerOrganization` | `Forms__CatalogFiles__MaxPerOrganization` | Operaciones de archivo de catálogos y exportaciones de respuestas a la vez por organización, entre todas las copias. | `2` | no | no | no hace falta |
| `Forms:CatalogFiles:RequestTimeout` | `Forms__CatalogFiles__RequestTimeout` | Plazo total de una subida o exportación de catálogo. | `00:03:00` | no | no | no hace falta |
| `Forms:DocumentReadsPerOrganizationPerDay` | `Forms__DocumentReadsPerOrganizationPerDay` | Documentos que una organización puede hacer leer por día (1–10000). | `50` | no | no | no hace falta |
| `Forms:DocumentReadsPerPersonPerDay` | `Forms__DocumentReadsPerPersonPerDay` | Documentos que una persona puede hacer leer por día (1–10000). | `10` | no | no | no hace falta |
| `Forms:EnableDocumentNotices` | `Forms__EnableDocumentNotices` | Abre los avisos con adjuntos cuando los despachadores admitidos leen documentos. | `false` | no | no | no hace falta |
| `Forms:MetaCalls:PerOrganizationPerMinute` | `Forms__MetaCalls__PerOrganizationPerMinute` | Consultas interactivas a Meta por organización y minuto. | `20` | no | no | no hace falta |
| `Forms:PublicationLeaseDuration` | `Forms__PublicationLeaseDuration` | Cuánto retiene una copia una publicación que está ejecutando. | `00:02:00` | no | no | no hace falta |
| `Forms:PublicationWorkerEnabled` | `Forms__PublicationWorkerEnabled` | Si esta copia ejecuta las publicaciones de formularios en segundo plano (cola formpublications). | `true` | no | no | no hace falta |
| `Forms:RecordExports:Budget` | `Forms__RecordExports__Budget` | Plazo del Excel de respuestas de un formulario. | `00:00:30` | no | no | no hace falta |
| `Forms:Uploads:BodyTimeout` | `Forms__Uploads__BodyTimeout` | Plazo para recibir el cuerpo de una subida. | `00:02:00` | no | no | no hace falta |
| `Forms:Uploads:ConcurrencyLimit` | `Forms__Uploads__ConcurrencyLimit` | Subidas de la carga web que corren a la vez en cada copia. | `2` | no | no | no hace falta |
| `Forms:Uploads:QueueLimit` | `Forms__Uploads__QueueLimit` | Subidas de la carga web que pueden esperar en cada copia. | `8` | no | no | no hace falta |
| `Forms:Uploads:QueuePerOrganization` | `Forms__Uploads__QueuePerOrganization` | Lugares de la espera que puede ocupar una organización. | `2` | no | no | no hace falta |

## Front

| Clave | Variable | Para qué | Por defecto | Secreta | Obligatoria en producción | En local |
|---|---|---|---|---|---|---|
| `VITE_AUTH_ISSUER` | — | Issuer OIDC (dominio principal) que el front fija al compilar; tiene que ser idéntico a Authentication:Issuer. | `https://localtest.me:5174/` | no | sí | AppHost |

## Hosting

| Clave | Variable | Para qué | Por defecto | Secreta | Obligatoria en producción | En local |
|---|---|---|---|---|---|---|
| `ASPNETCORE_ENVIRONMENT` | `ASPNETCORE_ENVIRONMENT` | Ambiente del host (Development, Testing, E2E u otro); decide el bootstrap, los certificados, Data Protection, RabbitMQ y varias validaciones. | `Production (si falta)` | no | sí | AppHost |
| `AllowedHosts` | `AllowedHosts` | Hosts que acepta Kestrel (filtro estándar de ASP.NET Core). | `*` | no | no | no hace falta |

## Identidad

| Clave | Variable | Para qué | Por defecto | Secreta | Obligatoria en producción | En local |
|---|---|---|---|---|---|---|
| `Authentication:Certificates:Encryption:Base64` | `Authentication__Certificates__Encryption__Base64` | PFX en base64 del certificado de cifrado de OpenIddict; gana sobre Path. Obligatorio fuera de Development y Testing (o Path). | — | sí | sí | no hace falta |
| `Authentication:Certificates:Encryption:Password` | `Authentication__Certificates__Encryption__Password` | Contraseña del PFX de cifrado de OpenIddict, si tiene. | — | sí | no | no hace falta |
| `Authentication:Certificates:Encryption:Path` | `Authentication__Certificates__Encryption__Path` | Ruta a un PFX de cifrado de OpenIddict, si no se usa Base64. | — | no | no | no hace falta |
| `Authentication:Certificates:Encryption:Previous` (planeada, B4) | `Authentication__Certificates__Encryption__Previous` | Certificados de cifrado anteriores (&#123;Base64, Password&#125;) que se seguirán aceptando durante una rotación. | — | sí | no | no hace falta |
| `Authentication:Certificates:Signing:Base64` | `Authentication__Certificates__Signing__Base64` | PFX en base64 del certificado de firma de OpenIddict; gana sobre Path. Obligatorio fuera de Development y Testing (o Path). | — | sí | sí | no hace falta |
| `Authentication:Certificates:Signing:Password` | `Authentication__Certificates__Signing__Password` | Contraseña del PFX de firma de OpenIddict, si tiene. | — | sí | no | no hace falta |
| `Authentication:Certificates:Signing:Path` | `Authentication__Certificates__Signing__Path` | Ruta a un PFX de firma de OpenIddict, si no se usa Base64. | — | no | no | no hace falta |
| `Authentication:Certificates:Signing:Previous` (planeada, B4) | `Authentication__Certificates__Signing__Previous` | Certificados de firma anteriores (&#123;Base64, Password&#125;) que se seguirán aceptando durante una rotación. | — | sí | no | no hace falta |
| `Authentication:Clients:Web:PostLogoutRedirectUris` | `Authentication__Clients__Web__PostLogoutRedirectUris` | URI admitidas después de cerrar sesión. | — | no | sí | appsettings.Development.json |
| `Authentication:Clients:Web:RedirectUris` | `Authentication__Clients__Web__RedirectUris` | URI de vuelta del cliente OIDC web (auth/callback y silent-renew.html del dominio principal). | — | no | sí | appsettings.Development.json |
| `Authentication:Google:ClientId` | `Authentication__Google__ClientId` | Cliente OAuth de Google; sin él no aparece el ingreso con Google. | — | no | no | user-secrets |
| `Authentication:Google:ClientSecret` | `Authentication__Google__ClientSecret` | Secreto del cliente OAuth de Google; obligatorio si hay ClientId. | — | sí | no | user-secrets |
| `Authentication:Invitations:LifetimeDays` | `Authentication__Invitations__LifetimeDays` | Días que vale una invitación (1–30). | `7` | no | no | no hace falta |
| `Authentication:Issuer` | `Authentication__Issuer` | Origen público que ve el navegador: issuer de OpenIddict y dominio principal para resolver los subdominios. Si falta, OpenIddict lo deduce del pedido y los subdominios no se resuelven. | `https://localtest.me:5174/` | no | sí | AppHost |
| `Authentication:Lifetimes:AccessTokenMinutes` | `Authentication__Lifetimes__AccessTokenMinutes` | Vida del access token (1–60). | `15` | no | no | no hace falta |
| `Authentication:Lifetimes:AuthorizationCodeMinutes` | `Authentication__Lifetimes__AuthorizationCodeMinutes` | Vida del código de autorización OIDC (1–10). | `5` | no | no | no hace falta |
| `Authentication:Lifetimes:BrowserCookieDays` | `Authentication__Lifetimes__BrowserCookieDays` | Vida de la cookie de sesión del navegador (1–90). | `30` | no | no | no hace falta |
| `Authentication:Lifetimes:RefreshTokenDays` | `Authentication__Lifetimes__RefreshTokenDays` | Vida del refresh token (1–90). | `30` | no | no | no hace falta |
| `Authentication:LoginCode:HashKey` | `Authentication__LoginCode__HashKey` | Clave HMAC (32 bytes o más, en base64) con la que se guardan los códigos de ingreso. Se valida al primer uso, no al arrancar. | — | sí | sí | user-secrets |
| `Authentication:LoginCode:Length` | `Authentication__LoginCode__Length` | Dígitos del código de ingreso (4–10). | `6` | no | no | no hace falta |
| `Authentication:LoginCode:LifetimeMinutes` | `Authentication__LoginCode__LifetimeMinutes` | Vigencia del código (1–60); con WhatsApp instalado tiene que ser 10. | `10` | no | no | no hace falta |
| `Authentication:LoginCode:LockoutMaxFailedAttempts` | `Authentication__LoginCode__LockoutMaxFailedAttempts` | Fallas seguidas que bloquean la cuenta (1–100). | `10` | no | no | no hace falta |
| `Authentication:LoginCode:LockoutMinutes` | `Authentication__LoginCode__LockoutMinutes` | Minutos de bloqueo (1–1440). | `15` | no | no | no hace falta |
| `Authentication:LoginCode:MaxAttempts` | `Authentication__LoginCode__MaxAttempts` | Intentos por código (1–20). | `5` | no | no | no hace falta |
| `Authentication:LoginCode:MaxRequestsPerWindow` | `Authentication__LoginCode__MaxRequestsPerWindow` | Pedidos de código por ventana (1–100). | `5` | no | no | no hace falta |
| `Authentication:LoginCode:RequestWindowMinutes` | `Authentication__LoginCode__RequestWindowMinutes` | Ventana de los pedidos de código (1–1440). | `15` | no | no | no hace falta |
| `Authentication:LoginCode:ResendCooldownSeconds` | `Authentication__LoginCode__ResendCooldownSeconds` | Espera para pedir otro código (0–3600). | `60` | no | no | no hace falta |
| `Authentication:PlatformRecovery:HashKey` | `Authentication__PlatformRecovery__HashKey` | Clave HMAC (32 bytes o más, en base64) de los códigos de recuperación de los operadores de Plataforma. | — | sí | sí | user-secrets |
| `Authentication:PlatformRecovery:PreviousKeys` | `Authentication__PlatformRecovery__PreviousKeys` | Claves anteriores que se siguen aceptando durante una rotación en dos despliegues. | — | sí | no | no hace falta |
| `DataProtection:Certificate:Base64` | `DataProtection__Certificate__Base64` | PFX en base64, con clave privada, que cifra el anillo de Data Protection; obligatorio fuera de Development y Testing. Perderlo vuelve ilegibles los datos cifrados. | — | sí | sí | user-secrets |
| `DataProtection:Certificate:Password` | `DataProtection__Certificate__Password` | Contraseña del PFX de Data Protection, si tiene. | — | sí | no | user-secrets |
| `DataProtection:Certificate:Previous` (planeada, B4) | `DataProtection__Certificate__Previous` | Certificados de Data Protection anteriores (&#123;Base64, Password&#125;) para descifrar durante una rotación. | — | sí | no | no hace falta |
| `Seed:PlatformOwner:DisplayName` | `Seed__PlatformOwner__DisplayName` | Forma vieja del nombre del operador; solo se usa si faltan FirstName y LastName. | — | no | no | user-secrets |
| `Seed:PlatformOwner:Email` | `Seed__PlatformOwner__Email` | Correo del primer operador de Plataforma; el seed lo exige mientras no haya ningún operador (salvo en Testing). | — | no | sí | user-secrets |
| `Seed:PlatformOwner:FirstName` | `Seed__PlatformOwner__FirstName` | Nombre del primer operador. | — | no | no | user-secrets |
| `Seed:PlatformOwner:LastName` | `Seed__PlatformOwner__LastName` | Apellido del primer operador. | — | no | no | user-secrets |
| `Seed:PlatformOwner:Phone` | `Seed__PlatformOwner__Phone` | Celular internacional del primer operador (opcional). | — | no | no | user-secrets |

## Logs y telemetría

| Clave | Variable | Para qué | Por defecto | Secreta | Obligatoria en producción | En local |
|---|---|---|---|---|---|---|
| `Logging:Debug:LogLevel:Default` | `Logging__Debug__LogLevel__Default` | Nivel mínimo de log para lo que no tenga un nivel propio (proveedor Debug, en Development). | `Warning` | no | no | no hace falta |
| `Logging:LogLevel:ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services.AssistantTurnDiscoveryService` | `Logging__LogLevel__ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services.AssistantTurnDiscoveryService` | Nivel mínimo de log para ArquitecturaBaseMultitenant.Application.Modules.Assistant.Services.AssistantTurnDiscoveryService. | `Warning` | no | no | no hace falta |
| `Logging:LogLevel:ArquitecturaBaseMultitenant.Application.Services.Auth.AccountRecoveryNoticeService` | `Logging__LogLevel__ArquitecturaBaseMultitenant.Application.Services.Auth.AccountRecoveryNoticeService` | Nivel mínimo de log para ArquitecturaBaseMultitenant.Application.Services.Auth.AccountRecoveryNoticeService. | `Warning` | no | no | no hace falta |
| `Logging:LogLevel:ArquitecturaBaseMultitenant.Application.Services.Messaging.OutboxDispatchService` | `Logging__LogLevel__ArquitecturaBaseMultitenant.Application.Services.Messaging.OutboxDispatchService` | Nivel mínimo de log para ArquitecturaBaseMultitenant.Application.Services.Messaging.OutboxDispatchService. | `Warning` | no | no | no hace falta |
| `Logging:LogLevel:Default` | `Logging__LogLevel__Default` | Nivel mínimo de log para lo que no tenga un nivel propio. | `Information` | no | no | no hace falta |
| `Logging:LogLevel:Hangfire` | `Logging__LogLevel__Hangfire` | Nivel mínimo de log para Hangfire. | `Warning` | no | no | no hace falta |
| `Logging:LogLevel:Microsoft.AspNetCore` | `Logging__LogLevel__Microsoft.AspNetCore` | Nivel mínimo de log para Microsoft.AspNetCore. | `Warning` | no | no | no hace falta |
| `OTEL_EXPORTER_OTLP_ENDPOINT` | `OTEL_EXPORTER_OTLP_ENDPOINT` | Si existe, la Api exporta trazas, métricas y logs por OTLP a ese destino; Aspire la pone en local. | — | no | no | AppHost |

## Módulos

| Clave | Variable | Para qué | Por defecto | Secreta | Obligatoria en producción | En local |
|---|---|---|---|---|---|---|
| `FeatureManagement:assistant` | `FeatureManagement__assistant` | Interruptor de emergencia del módulo Asistente: con false se apaga para todas las organizaciones sin borrar datos. | — | no | no | no hace falta |
| `FeatureManagement:forms` | `FeatureManagement__forms` | Interruptor de emergencia del módulo Formularios: con false se apaga para todas las organizaciones sin borrar datos. | — | no | no | no hace falta |
| `FeatureManagement:helpdesk` | `FeatureManagement__helpdesk` | Interruptor de emergencia de Soporte. Con false se apaga para todas las organizaciones sin borrar datos. | — | no | no | no hace falta |
| `FeatureManagement:integrations` | `FeatureManagement__integrations` | Interruptor de emergencia del módulo Integraciones: con false se apaga para todas las organizaciones sin borrar datos. | — | no | no | no hace falta |
| `FeatureManagement:whatsapp` | `FeatureManagement__whatsapp` | Interruptor de emergencia del módulo WhatsApp: con false se apaga para todas las organizaciones sin borrar datos. | — | no | no | no hace falta |
| `Integrations:Views:ConfirmingCredentials` | `Integrations__Views__ConfirmingCredentials` | Credenciales que pueden confirmar una acción desde la vista de otro programa, cada una como identificador:prefijo (los ocho caracteres públicos que siguen a abmi_ en el secreto). Vacía, solo se revisa. Sumá una cuando comprobaste con ese programa que la IA no recibe el borrador ni el comprobante y no puede confirmar. Al rotar la credencial deja de valer hasta verificar de nuevo. Un valor mal escrito no deja arrancar. | — | no | no | user-secrets |
| `Integrations:Views:FilePath` | `Integrations__Views__FilePath` | Ruta del archivo compilado de la vista de acciones. Sin ella se usa wwwroot/mcp-views/accion.html, que trae el build del front. Si falta, la dirección de vistas contesta en texto. | — | no | no | user-secrets |

## Soporte

| Clave | Variable | Para qué | Por defecto | Secreta | Obligatoria en producción | En local |
|---|---|---|---|---|---|---|
| `Helpdesk:Classification:CompletionPricePerMillion` | `Helpdesk__Classification__CompletionPricePerMillion` | Precio máximo por millón de tokens de salida, en la moneda de OpenRouter. Si el proveedor cobra más, no atiende y el pedido sale sin clasificar. | `0.55` | no | no | no hace falta |
| `Helpdesk:Classification:MaxCompletionTokens` | `Helpdesk__Classification__MaxCompletionTokens` | Tope de tokens de la respuesta al clasificar un pedido. Entra en la reserva de cada consulta. | `300` | no | no | no hace falta |
| `Helpdesk:Classification:MaxPromptTokens` | `Helpdesk__Classification__MaxPromptTokens` | Tope de tokens que se envían al clasificar un pedido. Uno más grande sale sin clasificar. | `24000` | no | no | no hace falta |
| `Helpdesk:Classification:Model` | `Helpdesk__Classification__Model` | Modelo de OpenRouter que ordena los pedidos de Soporte. No enciende la función: hacen falta la conexión y los presupuestos. | `anthropic/claude-haiku-5.5` | no | no | no hace falta |
| `Helpdesk:Classification:PromptPricePerMillion` | `Helpdesk__Classification__PromptPricePerMillion` | Precio máximo por millón de tokens de entrada, en la moneda de OpenRouter. | `0.11` | no | no | no hace falta |
| `Helpdesk:Classification:Provider` | `Helpdesk__Classification__Provider` | Único proveedor de OpenRouter admitido para clasificar. Sin reemplazo automático. | `anthropic` | no | no | no hace falta |
| `Helpdesk:CustomerLabel` | `Helpdesk__CustomerLabel` | Etiqueta que distingue esta instalación en el proyecto compartido. Usá cliente- y entre 2 y 12 letras minúsculas o dígitos, con una letra al inicio del nombre. | — | no | no | user-secrets |
| `Helpdesk:IncidentWritesEnabled` | `Helpdesk__IncidentWritesEnabled` | Crea y actualiza en Jira los incidentes de las fallas automáticas, con referencias internas y un resumen fijo. Apagada, las fallas se siguen registrando y mostrando en la aplicación. | `false` | no | no | no hace falta |
| `Helpdesk:Jira:AccountEmail` | `Helpdesk__Jira__AccountEmail` | Correo de la cuenta de servicio de Jira del equipo de soporte. | — | no | no | user-secrets |
| `Helpdesk:Jira:ApiToken` | `Helpdesk__Jira__ApiToken` | Token de la cuenta de servicio de Jira. | — | sí | no | user-secrets |
| `Helpdesk:Jira:BaseUrl` | `Helpdesk__Jira__BaseUrl` | Dirección HTTPS del sitio de Jira, sin ruta ni credenciales. Sin dirección no se ofrece Soporte. Al indicarla, completá los datos de conexión y la etiqueta de instalación. | — | no | no | user-secrets |
| `Helpdesk:Jira:ImprovementIssueTypeId` | `Helpdesk__Jira__ImprovementIssueTypeId` | Identificador del tipo de incidencia de Jira para mejoras. | — | no | no | user-secrets |
| `Helpdesk:Jira:ProblemIssueTypeId` | `Helpdesk__Jira__ProblemIssueTypeId` | Identificador del tipo de incidencia de Jira para problemas. | — | no | no | user-secrets |
| `Helpdesk:Jira:ProjectKey` | `Helpdesk__Jira__ProjectKey` | Clave SOP del proyecto de soporte compartido por las organizaciones. | — | no | no | user-secrets |
| `Helpdesk:Jira:WebhookSecret` | `Helpdesk__Jira__WebhookSecret` | Secreto de firma de las señales de Jira. Sin él se pueden enviar pedidos, pero la ruta de recepción responde 404. | — | sí | no | user-secrets |
| `Helpdesk:JoinWritesEnabled` | `Helpdesk__JoinWritesEnabled` | Permite ofrecer y guardar adhesiones a pedidos compartidos. Activar solo en el despliegue siguiente, cuando todos los despachadores reconozcan IsJoin. Al desactivarla se conservan las adhesiones anteriores. | `false` | no | no | no hace falta |
| `Helpdesk:SyncWorkerEnabled` | `Helpdesk__SyncWorkerEnabled` | Permite a esta copia consumir la cola helpdesk si Soporte está configurado. Las otras copias pueden seguir recibiendo pedidos. | `true` | no | no | no hace falta |

## WhatsApp

| Clave | Variable | Para qué | Por defecto | Secreta | Obligatoria en producción | En local |
|---|---|---|---|---|---|---|
| `WhatsApp:AccessToken` | `WhatsApp__AccessToken` | Token de la API de Meta para el número de Plataforma. | — | sí | no | user-secrets |
| `WhatsApp:AllowedCountries` | `WhatsApp__AllowedCountries` | Países (ISO alfa-2) que reciben códigos; respaldo hasta que Plataforma guarde los suyos en pantalla. | `AR` | no | no | no hace falta |
| `WhatsApp:AppId` | `WhatsApp__AppId` | Id de la app de Meta para el alta embebida («Conectar número»); va junto con EmbeddedSignupConfigId. | — | no | no | user-secrets |
| `WhatsApp:AppSecret` | `WhatsApp__AppSecret` | Secreto de la app de Meta para verificar la firma del webhook; va junto con VerifyToken. | — | sí | no | user-secrets |
| `WhatsApp:BusinessAccountId` | `WhatsApp__BusinessAccountId` | Cuenta de WhatsApp Business (WABA) del número de Plataforma. | — | no | no | appsettings.Development.json |
| `WhatsApp:ChannelRefreshSeconds` | `WhatsApp__ChannelRefreshSeconds` | Cada cuánto se refresca el estado de los números. | `30` | no | no | no hace falta |
| `WhatsApp:ChatUploads:BodyTimeout` | `WhatsApp__ChatUploads__BodyTimeout` | Plazo para recibir una subida (hasta 5 minutos). | `00:01:30` | no | no | no hace falta |
| `WhatsApp:ChatUploads:ConcurrencyLimit` | `WhatsApp__ChatUploads__ConcurrencyLimit` | Subidas al chat que corren a la vez en cada copia. | `2` | no | no | no hace falta |
| `WhatsApp:ChatUploads:QueueLimit` | `WhatsApp__ChatUploads__QueueLimit` | Subidas al chat que pueden esperar en cada copia. | `8` | no | no | no hace falta |
| `WhatsApp:ChatUploads:QueuePerOrganization` | `WhatsApp__ChatUploads__QueuePerOrganization` | Lugares de la espera que puede ocupar una organización. | `2` | no | no | no hace falta |
| `WhatsApp:DailyAccountCodeLimit` | `WhatsApp__DailyAccountCodeLimit` | Códigos que una cuenta pide desde Mi cuenta en 24 horas. | `10` | no | no | no hace falta |
| `WhatsApp:DailyAuthCodeLimit` | `WhatsApp__DailyAuthCodeLimit` | Códigos de ingreso por WhatsApp por día UTC, en el número de Plataforma. | `100` | no | no | no hace falta |
| `WhatsApp:DailyNewAuthCodeIpLimit` | `WhatsApp__DailyNewAuthCodeIpLimit` | Códigos a números nuevos por dirección IP y por día UTC. | `20` | no | no | no hace falta |
| `WhatsApp:DisplayPhoneNumber` | `WhatsApp__DisplayPhoneNumber` | Número visible del número de Plataforma. | — | no | no | appsettings.Development.json |
| `WhatsApp:EmbeddedSignupConfigId` | `WhatsApp__EmbeddedSignupConfigId` | Configuración de Facebook Login for Business del alta embebida. | — | no | no | user-secrets |
| `WhatsApp:EnableDocumentTemplateCreation` | `WhatsApp__EnableDocumentTemplateCreation` | Abre el alta de plantillas con PDF. | `false` | no | no | no hace falta |
| `WhatsApp:GraphApiVersion` | `WhatsApp__GraphApiVersion` | Versión de la Graph API de Meta (con forma v26.0). | `v26.0` | no | no | no hace falta |
| `WhatsApp:InboundLeaseSeconds` | `WhatsApp__InboundLeaseSeconds` | Cuánto retiene una copia un mensaje entrante. | `120` | no | no | no hace falta |
| `WhatsApp:InboundMaxAttempts` | `WhatsApp__InboundMaxAttempts` | Intentos de procesar un mensaje entrante. | `8` | no | no | no hace falta |
| `WhatsApp:MediaHosts` | `WhatsApp__MediaHosts` | Hosts HTTPS (exactos o *.dominio) a los que se manda el token al bajar medios. | `lookaside.fbsbx.com, *.fbcdn.net, mmg.whatsapp.net` | no | no | no hace falta |
| `WhatsApp:PhoneNumberId` | `WhatsApp__PhoneNumberId` | Id del número de WhatsApp de Plataforma en Meta; sin él, Plataforma no tiene número propio. Exige AccessToken. | — | no | no | user-secrets |
| `WhatsApp:ProcessInboundInBackground` | `WhatsApp__ProcessInboundInBackground` | Si esta copia procesa en segundo plano las colas de WhatsApp, el reenvío de Flow perdido y los avisos de chats en espera. | `true` | no | no | no hace falta |
| `WhatsApp:ProtectedAuthCodeFraction` | `WhatsApp__ProtectedAuthCodeFraction` | Fracción del tope reservada para números ya conocidos (0–1). | `0.2` | no | no | no hace falta |
| `WhatsApp:Quotas:DailyInvitationLimit` | `WhatsApp__Quotas__DailyInvitationLimit` | Invitaciones por WhatsApp en 24 horas entre todos. | `200` | no | no | no hace falta |
| `WhatsApp:Quotas:DailyInvitationLimitPerOrganization` | `WhatsApp__Quotas__DailyInvitationLimitPerOrganization` | Invitaciones por WhatsApp de una organización en 24 horas. | `100` | no | no | no hace falta |
| `WhatsApp:RetryDelaySeconds` | `WhatsApp__RetryDelaySeconds` | Espera entre reintentos de envío (6–300). | `6` | no | no | no hace falta |
| `WhatsApp:SendArgentineMobilesWithoutNine` | `WhatsApp__SendArgentineMobilesWithoutNine` | Manda a los celulares argentinos sin el 9 (lo que exige el número de prueba de Meta). | `false` | no | no | appsettings.Development.json |
| `WhatsApp:Templates:AccountDeleted` | `WhatsApp__Templates__AccountDeleted` | Nombre de la plantilla de Meta para el aviso AccountDeleted (minúsculas, números y _). | `cuenta_eliminada` | no | no | no hace falta |
| `WhatsApp:Templates:DeletionCancelled` | `WhatsApp__Templates__DeletionCancelled` | Nombre de la plantilla de Meta para el aviso DeletionCancelled (minúsculas, números y _). | `baja_cuenta_cancelada` | no | no | no hace falta |
| `WhatsApp:Templates:DeletionRequested` | `WhatsApp__Templates__DeletionRequested` | Nombre de la plantilla de Meta para el aviso DeletionRequested (minúsculas, números y _). | `baja_cuenta_pedida` | no | no | no hace falta |
| `WhatsApp:Templates:DeletionRequestedByPlatform` | `WhatsApp__Templates__DeletionRequestedByPlatform` | Nombre de la plantilla de Meta para el aviso DeletionRequestedByPlatform (minúsculas, números y _). | `baja_cuenta_plataforma` | no | no | no hace falta |
| `WhatsApp:Templates:DeletionRequestedSuspended` | `WhatsApp__Templates__DeletionRequestedSuspended` | Nombre de la plantilla de Meta para el aviso DeletionRequestedSuspended (minúsculas, números y _). | `baja_cuenta_plataforma_suspendida` | no | no | no hace falta |
| `WhatsApp:Templates:HelpdeskUpdate` | `WhatsApp__Templates__HelpdeskUpdate` | Nombre de la plantilla de Meta para el aviso de novedades de Soporte (minúsculas, números y _). | `soporte_novedad` | no | no | no hace falta |
| `WhatsApp:Templates:Invitation` | `WhatsApp__Templates__Invitation` | Nombre de la plantilla de Meta para el aviso Invitation (minúsculas, números y _). | `invitacion_organizacion` | no | no | no hace falta |
| `WhatsApp:Templates:LoginCode` | `WhatsApp__Templates__LoginCode` | Nombre de la plantilla de Meta para el aviso LoginCode (minúsculas, números y _). | `codigo_ingreso` | no | no | no hace falta |
| `WhatsApp:Templates:LoginMethodChanged` | `WhatsApp__Templates__LoginMethodChanged` | Nombre de la plantilla de Meta para el aviso LoginMethodChanged (minúsculas, números y _). | `aviso_metodo_ingreso` | no | no | no hace falta |
| `WhatsApp:Templates:OrganizationApproved` | `WhatsApp__Templates__OrganizationApproved` | Nombre de la plantilla de Meta para el aviso OrganizationApproved (minúsculas, números y _). | `organizacion_aprobada` | no | no | no hace falta |
| `WhatsApp:Templates:OrganizationRejected` | `WhatsApp__Templates__OrganizationRejected` | Nombre de la plantilla de Meta para el aviso OrganizationRejected (minúsculas, números y _). | `organizacion_rechazada` | no | no | no hace falta |
| `WhatsApp:Templates:PublicPageModerated` | `WhatsApp__Templates__PublicPageModerated` | Nombre de la plantilla de Meta para el aviso PublicPageModerated (minúsculas, números y _). | `pagina_publica_moderada` | no | no | no hace falta |
| `WhatsApp:Templates:RecoveryApproved` | `WhatsApp__Templates__RecoveryApproved` | Nombre de la plantilla de Meta para el aviso RecoveryApproved (minúsculas, números y _). | `recuperacion_aprobada` | no | no | no hace falta |
| `WhatsApp:Templates:RecoveryReceived` | `WhatsApp__Templates__RecoveryReceived` | Nombre de la plantilla de Meta para el aviso RecoveryReceived (minúsculas, números y _). | `recuperacion_recibida` | no | no | no hace falta |
| `WhatsApp:Templates:RecoveryRejected` | `WhatsApp__Templates__RecoveryRejected` | Nombre de la plantilla de Meta para el aviso RecoveryRejected (minúsculas, números y _). | `recuperacion_rechazada` | no | no | no hace falta |
| `WhatsApp:Templates:RecoveryRequested` | `WhatsApp__Templates__RecoveryRequested` | Nombre de la plantilla de Meta para el aviso RecoveryRequested (minúsculas, números y _). | `recuperacion_aviso_cuenta` | no | no | no hace falta |
| `WhatsApp:Templates:ReviewLoginMethods` | `WhatsApp__Templates__ReviewLoginMethods` | Nombre de la plantilla de Meta para el aviso ReviewLoginMethods (minúsculas, números y _). | `revisa_metodos_ingreso` | no | no | no hace falta |
| `WhatsApp:VerifyToken` | `WhatsApp__VerifyToken` | Token de verificación del webhook (32 caracteres o más fuera de Development y Testing); va junto con AppSecret. | — | sí | no | user-secrets |
