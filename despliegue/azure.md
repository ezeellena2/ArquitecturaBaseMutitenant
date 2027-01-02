---
title: "Despliegue en Azure (plan)"
sidebarTitle: "Azure (plan)"
icon: "cloud"
description: "Cómo se va a publicar. Todavía no existe."
---

> **Toda esta página es plan.** Hoy no hay imagen de contenedor, Dockerfile, infraestructura como código, scripts de despliegue ni workflow que publique: los únicos workflows son el CI, los bots y la web de la documentación. Lo que sigue es lo decidido y lo planeado en la [Etapa 10](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/despliegue/10-despliegue/plan.md) y sus dos partes, [Arranque, varias copias y nube portable](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/despliegue/10-arranque-y-copias/plan.md) y [Borde y bots](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/despliegue/10-borde-y-bots/plan.md). Cada paso nombra su tarea.

El objetivo es una sola imagen con la Api y el front en Azure Container Apps, con Cloudflare delante. El código no usa nada propio de Azure: mudarse a otra nube es escribir otros scripts y un adaptador de archivos.

## Cómo va a quedar

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#FFF7ED','primaryBorderColor':'#EA580C','primaryTextColor':'#7C2D12','lineColor':'#EA580C','edgeLabelBackground':'#FFF7ED','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["El navegador"] --> B["Cloudflare: dominio, certificado y filtro"]
  B --> C["La Api y el front, en una sola imagen de Azure Container Apps"]
  C --> D["En la misma nube: PostgreSQL, Redis, RabbitMQ y los archivos"]
  C --> E["Afuera: Meta, el correo y la IA"]
```

**Por ejemplo:** para publicar una versión, primero un comando aparte cambia la base y después entra la Api nueva. La anterior sigue atendiendo mientras tanto, así que cada cambio de la base tiene que servirles a las dos.

## Lo decidido

| Pieza | Decisión |
|---|---|
| Cómputo | Azure Container Apps en consumo, con una copia mínima siempre activa. Priorizar East US 2 por costo. Confirmar latencia desde Argentina, residencia de datos, disponibilidad y cotización. |
| Base | Azure Database for PostgreSQL Flexible Server 18 con respaldo automático. Revisar el perfil B1ms inicial frente a propósito general con carga real. Antes, probar ICU `es-AR`. |
| RabbitMQ | Una VM privada de 2 vCPU dedicada al broker y las diez familias del [inventario](/architecture/trabajos-de-fondo#2-mensajes). Los consumidores arrancan en la API. |
| Caché | Redis en una Container App interna del mismo entorno, sin puerto en Internet, con contraseña, `noeviction` y sin TLS. |
| Archivos | Azure Blob privado compartido, con claves opacas. Inventario, exportación, recuperación y borrado por organización y función según vínculos y permisos. Comparar Hot LRS con ZRS. |
| Dominio | Propio, con DNS en Cloudflare y el proxy prendido; certificado comodín en el origen. |
| Correo | Servicio transaccional con dominio verificado desde el primer cliente. |
| WhatsApp | Prendido en producción, con una app de Meta y un número propios. |
| Repos | Públicos. Antes del primer despliegue, proteger `main` (PR aprobado y CI en verde), que hoy no lo está. Producción pide aprobación en el environment de GitHub. |

## RabbitMQ y capacidad de salida

**Elección para el primer despliegue (20/12/2026).** Producción con clientes desde el inicio, aceptando interrupciones ante fallas. Preparar RabbitMQ 4.4 en una VM sin IP pública, con AMQPS, disco de datos persistente y monitoreo de memoria, espacio libre, latencia de disco y antigüedad del trabajo vencido. Usar un espacio virtual por ambiente y origen operativo. Verificar rutas, permisos y consumidores reales antes de admitir tráfico. Con todos los módulos se esperan diez colas principales, diez de fallidos y dos auxiliares de `work`. No se multiplican por acceso ni por cliente.

Un nodo puede quedar fuera de servicio. Las 2 vCPU son un punto de partida para carga baja, por debajo de los [cuatro núcleos recomendados](https://www.rabbitmq.com/docs/production-checklist). B11 e I1 deben comprobar el margen y la [recuperación de mensajes](/despliegue/base-de-datos#pérdida-de-las-colas-con-publicaciones-confirmadas) con pérdida total del broker, entregas diferidas y envíos sin confirmar. Si el nodo no alcanza, redimensionar. Si se necesita tolerar la caída de uno, evaluar tres nodos en zonas distintas y tres miembros por cola quorum.

### Qué hace cada pieza

Al pedir un código por correo, el backend guarda la salida en `platform.OutboxMessages`. Esta tabla registra correos y mensajes de WhatsApp. Los datos de negocio quedan en sus tablas. La [unidad de trabajo](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/UnitOfWork.cs) registra también la señal de despacho en la misma transacción. Los trabajos técnicos tienen su propio registro en `dispatch.dispatch_events`.

Después del commit, un publicador envía una referencia a RabbitMQ. La cola `dispatch.outbox` avisa al consumidor que puede haber envíos pendientes. Una señal puede despertar muchas entregas. El distribuidor es la parte del backend que elige, reserva y procesa cada salida. [OutboxDispatchStore](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Messaging/OutboxDispatchStore.cs) busca la siguiente fila elegible. [OutboxDeliveryProcessor](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Messaging/OutboxDeliveryProcessor.cs) coordina la llamada al proveedor y registra el resultado.

Una lectura por MCP, un turno de IA en `assistant` y una actualización en vivo de la aplicación siguen recorridos propios. Si una acción autorizada origina un correo o WhatsApp, esa salida usa el mismo reparto, venga de la pantalla, una herramienta o el Asistente. Las cuotas de HTTP, IA y envíos protegen recursos distintos. La API, Redis y PostgreSQL siguen siendo recursos compartidos.

### Propuesta de ensayo para B6, B7 e I1

Hoy `outbox` despierta el despacho de correo y WhatsApp. Cada copia espera una llamada antes de tomar la siguiente en [OutboxDrain](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Messaging/OutboxDrain.cs). La [rotación vigente](/decisions/0066-lo-que-no-se-sabe-si-salio) elige primero respuestas y después avisos. Una entrega lenta ya iniciada puede demorar a los demás.

**Política elegida · préstamo controlado con seguridad siempre protegida.** Se aplica dentro de la familia `outbox`. Un lugar representa permiso para un intento de envío simultáneo, desde su reserva hasta cerrar el intento de forma segura. Lo controla el backend entre todas sus copias. Las cuatro clases identifican la finalidad del envío. Los valores siguientes son un ejemplo para medir, independiente de las diez familias de RabbitMQ. Implementación y topes definitivos pendientes.

| Clase | Ejemplos | Base | Mínimo protegido | Máximo por grupo |
|---|---|---:|---:|---:|
| Seguridad | Códigos, verificaciones, recuperación | 2 | 2 | 1 |
| Atención | Respuesta del operador, bot y confirmación interactiva | 4 | 3 | 2 |
| Avisos | Avisos operativos, invitaciones con cuota protegida y alertas | 2 | 1 | 1 |
| Campañas | Difusiones y comunicaciones masivas | 2 | 2 | 1 propio y hasta 1 prestado |

En este ensayo, Atención y Avisos pueden prestar a Campañas un lugar libre cada uno mientras no tengan trabajo elegible esperando. La capacidad de seguridad nunca se presta. Primero dar turno a los grupos sin lugar y después repartir los préstamos por rotación. Al volver la demanda del dueño, frenar nuevas cesiones y devolver el lugar en cuanto termine el intento en curso. Nunca cortar una llamada para recuperar el lugar. Con cuatro campañas simultáneas se conservan dos lugares para seguridad, tres para atención y uno para avisos.

- Clasificar desde la operación autorizada antes de encolar. Mantener `Reply` y `Notice` y el orden por destino. La clase expresa qué capacidad puede usar cada entrega. Una respuesta elegible va primero cuando compite por el mismo recurso. Revisar la convivencia con lectores anteriores antes de activar la clasificación.
- Rotar por organización entre grupos elegibles de cada clase. Todas las empresas, operadores y campañas de una organización comparten su tope. En el espacio personal repartir por cuenta y, antes del ingreso, por identificador opaco bajo las cuotas de identidad. Separar el trabajo general de Plataforma. La clave de reparto nunca concede acceso.
- Controlar por separado llamadas en curso, inicios por intervalo y consumo acumulado por canal, cuenta de proveedor y remitente. Aplicar todos los límites antes de reservar. Proteger también el ritmo y el saldo de seguridad y las reservas vigentes de invitaciones. Solo se presta simultaneidad. Un envío consumido de una cuota diaria no se puede devolver. Limitar la preparación por páginas y las reservas futuras de una campaña. Si el proveedor comparte un único cupo agotado, hacen falta cuotas o remitentes independientes para garantizar la separación.
- Verificar la reserva global al reclamar el trabajo en una transacción breve. Despertar el despacho ante altas, liberaciones y vencimientos conocidos. Evitar sondeo y esperas de red con una conexión a PostgreSQL ocupada. Revalidar permisos, consentimiento, canal y vigencia antes de enviar. Si el proveedor pudo aceptar el envío, conciliar antes de repetirlo.
- Comparar con y sin una difusión de 100.000 destinatarios, con proveedores simulados, dos revisiones, varias empresas de A, chat y campaña de B, código personal y alerta de Plataforma. Medir por separado espera interna y demora del proveedor. Ensayar un aumento máximo del 20 % del P95 de espera interna de seguridad y atención de terceros, además de sus plazos funcionales. Verificar progreso de cada grupo elegible, orden dentro del chat y cero cruces o efectos duplicados. Repetir el caso con cuotas agotadas, caída de Redis y reinicio tras aceptación incierta. Contrastar con `OutboxReservationTests`, `OutboxClaimVolumeTests` y `OutboxLeaseTests`.

### Configuración propuesta en Plataforma

En [Configuración](/despliegue/en-pantalla) ya existen las vigencias de salida y los límites de solicitudes. Los topes técnicos de correo y WhatsApp de la instalación siguen siendo techos. Para el reparto, proponer una sección **Capacidad de envíos** con cuatro vistas.

| Vista | Qué permitiría controlar |
|---|---|
| Capacidad | Total simultáneo entre copias, base por clase, mínimo protegido y préstamos permitidos. Rechazar una suma incompatible o cualquier préstamo desde Seguridad. |
| Organizaciones | Perfil común por clase y canal, tope simultáneo, ritmo y presupuesto por período. Excepción acotada con motivo y vencimiento. Una organización con cinco empresas conserva un solo cupo. |
| Proveedores | Cuenta, canal y remitente, ventana real, techo técnico de solo lectura y límite operativo inferior con reservas. Mostrar el saldo compartido aunque haya varios remitentes. |
| Estado | Uso, préstamos, demoras y motivo de espera por clase, organización y proveedor. Distinguir falta de lugar, cuota agotada, orden de conversación y aceptación incierta. |

Verificar permiso individual, motivo, versión, auditoría y efecto sobre pendientes antes de aplicar cambios. Al bajar un límite se frenan nuevas reservas hasta respetarlo. Controlar el mismo permiso por los canales habilitados. Simular dos revisiones, reinicio y devolución de préstamos sin duplicar capacidad. La configuración no puede ampliar los límites del proveedor ni revelar secretos.

### Presupuesto de inicio pendiente de aprobación

Estimación del 20/12/2026 con [tarifas públicas de Azure](https://learn.microsoft.com/en-us/rest/api/cost-management/retail-prices/azure-retail-prices) en East US 2. Una D2as v5 Linux a USD 0,086/h durante 730 horas y discos P4 y P6 suma **USD 76,86 al mes**. Revisar IOPS, respaldo y guardias antes del alta. Para el conjunto se evalúan USD 300–400 al mes. El máximo vigente de USD 150 y los [objetivos de recuperación y capacidad](/operations/auditoria-tecnica#límites-aprobados) requieren revisión antes de contratar.

El modelo de referencia da **USD 372–411 al mes** según se facture activa la API del 30 al 100 % del tiempo. Incluye la VM, una API de 1 vCPU y 2 GiB, PostgreSQL GP Ddsv5 de 2 vCPU y 64 GB sin réplica de espera, Redis interno, 50 GB de Blob ZRS, análisis de 10 GB, 50 GB de salida, dos GB de logs, un millón de solicitudes, registro de imágenes y USD 70 de previsión sin cotizar para red, alertas, respaldos y picos. Excluye impuestos, guardias, ambientes adicionales, dominios, IA, correo y Meta. Medir el efecto del nuevo paralelismo sobre la facturación de la API.

## Los pasos planeados

1. **Probar la base antes de comprar nada más** (I1): un servidor de descarte, crear la base con `LOCALE_PROVIDER icu ICU_LOCALE 'es-AR'` y correr la validación de roles. Si falla, se frena y se decide.
2. **Crear la infraestructura con un script que se puede volver a correr** (`scripts/deploy/proveer`, tarea B4). Genera adentro de Azure las contraseñas, la clave HMAC y los PFX como secretos, sin regenerar nunca un PFX. GitHub no guarda secretos.
3. **Preparar PostgreSQL** (tarea B7): los roles `mt_owner` y `mt_app`, la base con ICU `es-AR`, y las extensiones `unaccent`, `pg_trgm` y `btree_gist` permitidas en `azure.extensions` antes de la primera migración ([Base de datos](/despliegue/base-de-datos)).
4. **Armar la imagen** (tarea B4) con `dotnet publish /t:PublishContainer`, sin Dockerfile, sobre la imagen `aspnet` completa (trae ICU). Antes se compila el front con `VITE_AUTH_ISSUER` de producción y se copia a `wwwroot` ([El front](/despliegue/front)).
5. **Migrar antes de cada revisión** (tarea B11): un comando de la misma imagen corre como `mt_owner`, con su conexión en `Migrations__ConnectionString`, aplica las migraciones de EF y después crea el esquema de Hangfire. La Api corre solo como `mt_app` y nunca migra.
6. **Desplegar** (tarea B4) con `.github/workflows/deploy.yml` y `scripts/deploy/desplegar`: acceso a Azure por OIDC sin claves permanentes; el mismo artefacto verificado se promueve por digest, sin recompilar; el despliegue corta si faltan las tres pruebas (arranque y vida en `/alive`, disponibilidad en `/health`) y da 45 segundos de gracia al apagar.
7. **Cargar los secretos** de cada página: conexiones, emisor, certificados, correo y WhatsApp ([Secretos](/despliegue/secretos)). Dos excepciones propias de Container Apps: `ForwardedHeaders:TrustAll=true` y `Cache:AllowInsecureInternalConnection=true` ([Dominios y proxies](/despliegue/dominios-y-proxies), [Redis y caché](/despliegue/redis-y-cache)).
8. **Poner Cloudflare delante** (tareas B8, B9 y B10): el origen cerrado a sus IP, `ForwardedHeaders:EdgeNetworks` para la IP real, Turnstile en los pedidos de código y las alertas de seguridad.
9. **WhatsApp de producción**: la app de Meta de la plataforma, el número real, las 16 plantillas aprobadas y el alta embebida en el dominio principal ([WhatsApp y Meta](/despliegue/whatsapp-y-meta)).
10. **Probar de punta a punta** (I1), incluidos backup, restauración y volver a la imagen anterior: `/alive` y `/health`, el ingreso del operador con TOTP, Google, una persona y una organización, un subdominio publicado y uno sin publicar, un correo recibido y un archivo privado subido y bajado. Se promueve el mismo digest que pasó la prueba, sin recompilar. Volver a la imagen anterior solo se puede con un esquema compatible: las migraciones no se revierten solas ([ADR 0060](/decisions/0060-dos-versiones-conviven)).

## El borde: Cloudflare

Plan de las tareas B8 a B10 ([borde y bots](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/despliegue/10-borde-y-bots/plan.md)), en el plan gratis:

- **DNS:** el dominio y `*` con el proxy prendido. Universal SSL cubre el dominio y el primer nivel de subdominios, donde viven las organizaciones.
- **TLS:** modo Full (strict) y «Always Use HTTPS». En el origen, un certificado de Cloudflare Origin CA subido a Container Apps: dura hasta 15 años, y el certificado administrado de Container Apps no cubre `*.dominio`.
- **Origen cerrado:** el ingreso de Container Apps acepta solo los rangos IPv4 publicados de Cloudflare; si no, se lo saltea pegándole a `*.azurecontainerapps.io`. Lo carga `scripts/deploy`, que avisa si la lista publicada cambió.
- **IP real:** una clave nueva, `ForwardedHeaders:EdgeNetworks`, con los mismos rangos, para que las cuotas cuenten la IP del navegador y no la de Cloudflare.
- **Seguridad:** el WAF administrado y «Block AI bots» prendidos; «Bot Fight Mode» apagado, porque no admite excepciones y frenaría el webhook de Meta y los clientes de `POST /mcp`. Ninguna regla de desafío sobre `/api`, `/connect`, `/signin-google`, `/webhooks` ni `/mcp`. Un límite en el borde: más de 30 `POST` a `/api/auth/*` en 10 segundos desde una IP la bloquea 10 segundos.
- **Caché:** la de siempre, que incluye el `Host` en la clave; ninguna regla «Cache Everything», porque el logo público y el HTML cambian según el subdominio.
- **Turnstile:** un widget «managed» para el dominio y el comodín, con `Security:Turnstile:SiteKey` y la secreta en `Security__Turnstile__SecretKey`.
- **Antes de abrir:** la política de privacidad nombra a Cloudflare como proveedor.

## WhatsApp en producción

Plan de la decisión P8: la app de Meta de desarrollo queda para desarrollo, y producción usa una app nueva del portafolio de la plataforma, porque una app tiene una sola URL de webhook y Meta firma cada aviso con su secreto. El aviso de un alta terminada (`account_update`) y el estado de las plantillas van siempre a la URL de la app, aunque haya un webhook propio por cuenta o por número.

- **La app de producción:** el webhook en el dominio principal con los campos y el `VerifyToken` de [WhatsApp y Meta](/despliegue/whatsapp-y-meta); Facebook Login for Business con los seis interruptores, el dominio principal exacto en los dominios permitidos y una configuración del alta embebida v4 con un acceso que no vence.
- **El número de la plataforma:** real, con código de área, que reciba SMS o llamadas y no esté en WhatsApp; con PIN de 6 dígitos, nombre visible y medio de pago en su cuenta. Antes de abrir, las 16 plantillas del sistema creadas y aprobadas en esa cuenta.
- **Los límites de Meta:** hasta verificar la empresa, 10 organizaciones nuevas cada 7 días, 250 destinatarios por día fuera de la ventana de 24 horas y 2 números; con la verificación y App Review, 200 organizaciones por semana, 2.000 destinatarios y 20 números. App Review pide acceso avanzado a `whatsapp_business_messaging` y `whatsapp_business_management`, con dos videos: un mensaje enviado y recibido, y la creación de una plantilla.
- **Los secretos** van por nombre en el gestor del ambiente, con los valores de la app y de la cuenta de producción.

## La restauración

El plan suma un interruptor único, `BackgroundExecution:Enabled` (tarea B6), que apaga Hangfire y los consumidores de RabbitMQ para levantar una copia sobre una base restaurada. Hoy hay solo los interruptores de cada trabajo ([Base de datos](/despliegue/base-de-datos#backup-y-restauración)), y los trabajos programados no tienen. Se restaura la base entera: recuperar una sola organización o mudarla a otra base es del plan de [almacenamiento híbrido](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/almacenamiento/10-almacenamiento-hibrido/plan.md#en-pausa), en pausa.

## Al lanzar un producto

Lo que tiene que hacer cada producto que salga de esta plantilla antes de abrir al público:

1. **Países:** la plantilla trae solo Argentina en [`habilitados.json`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/scripts/datos-de-referencia/habilitados.json). Se habilitan los del producto con el generador de datos de referencia y sus tests, y después los que reciben códigos por WhatsApp, en `/plataforma/whatsapp`: habilitar un país no lo habilita para WhatsApp.
2. **Tech Provider propio en Meta:** cada producto con su marca tramita su app, la verificación de su empresa y App Review; la app de desarrollo de la plantilla no sirve. Se registran solo el `AppId`, el `config_id` y los identificadores públicos; el `AppSecret` y los tokens van al gestor de secretos.
3. **Invitación por WhatsApp en español:** Meta la clasifica Marketing; se presupuesta así, sin cambiar el catálogo de plantillas para forzar otra categoría.
4. **Acceso del alta embebida:** con acceso que no vence, se comprueba igual que siga válido; con acceso de 60 días, se renueva antes con responsable y fecha anotados fuera de los secretos.
5. **Correo:** un producto real deja el Gmail compartido y pasa a un servicio transaccional con su dominio verificado (SPF, DKIM y DMARC). Es solo configuración ([Correo](/despliegue/correo)).
6. **Antivirus del almacenamiento:** antes de recibir archivos de clientes reales, activar el análisis de malware y decidir qué pasa con un archivo marcado ([Archivos](/despliegue/archivos)).

## Mudarse de proveedor

El código no usa nada propio de Azure: PostgreSQL, Redis, SMTP y OTLP son estándar. Lo propio de Azure queda en `scripts/deploy` y en dos excepciones de configuración: `ForwardedHeaders:TrustAll` (en otro host vuelve a `KnownNetworks`) y `Cache:AllowInsecureInternalConnection` (con un Redis administrado con TLS se apaga).

- **En AWS:** Container Apps → ECS Fargate con ALB; PostgreSQL Flexible → RDS PostgreSQL; Blob → S3, un adaptador nuevo que pasa la misma suite de los puertos; Redis → ElastiCache con TLS; secretos → Secrets Manager; OIDC de GitHub → un rol de IAM. Sin comprobar: PostgreSQL 18 con ICU `es-AR` en RDS, y si RDS Proxy convive con el `set_config` de sesión del tenant.
- **Los datos:** la base nueva con ICU `es-AR` y las tres extensiones, `pg_dump` y restauración como `mt_owner`, los archivos copiados con `rclone`, los mismos PFX (el anillo de Data Protection viaja con la base) y el cambio de DNS en Cloudflare.

## Qué frena hoy un despliegue fuera de desarrollo

Aunque se armara la imagen a mano, hoy:

- **Una base nueva no arranca.** Fuera de Development la Api no aplica migraciones ni crea el esquema de Hangfire: solo valida los roles y los esquemas (entre ellos `hangfire` y `messaging`), y en una base nueva no están. Falta el migrador (tarea B11).
- **RabbitMQ.** Antes de habilitar tráfico verificá el origen, los permisos del broker y las rutas de [mensajería](/despliegue/base-de-datos).
- **Los archivos quedan en el disco de la copia** ([Archivos](/despliegue/archivos)), hasta el adaptador de Blob (tarea B3).
- **Nada exige declarar el proxy**, y sin eso todas las personas comparten una cuota (tarea B6).
- **Los certificados no se pueden rotar** hasta las listas `Previous` (tarea B4).

## Dónde está en el código

- El plan y sus tareas: [Etapa 10](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/despliegue/10-despliegue/plan.md).
- Lo que ya existe y sirve al despliegue: [`Program.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Api/Program.cs) (validación de roles al arrancar, salud, SPA), [`RuntimeRoleValidator.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Persistence/Rls/RuntimeRoleValidator.cs), [`QueuesRegistration.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Queues/QueuesRegistration.cs) y el CI en [`.github/workflows/ci.yml`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/.github/workflows/ci.yml).
- Dos versiones conviven en cada despliegue: [ADR 0060](/decisions/0060-dos-versiones-conviven).
