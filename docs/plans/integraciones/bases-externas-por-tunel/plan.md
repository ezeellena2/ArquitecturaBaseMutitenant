# Bases externas de solo lectura por túnel (borrador para estudiar)

_Fecha de origen · 2026-12-07_

**Estado:** insumo · se retira cuando el Spike `K0` (`KAN-477`) valide los nueve ensayos de §9 y su aceptación adicional, incluidos los cinco bloqueantes de arquitectura y su contenido pase a la ADR definitiva y al plan ejecutable de `/plan-etapa`. Adapta al multitenant la idea de túneles de solo lectura sin abrir el puerto 1433 en el cliente.

## 1. Qué se busca

Cada organización conecta de 1 a N bases SQL Server **de solo lectura**: el ERP central o una por empresa o sucursal. Pueden estar en un servidor Windows detrás de NAT, en una LAN o en un VPS. Nunca se abre el 1433 a internet en el cliente, y una oficina sin internet no afecta a ninguna otra organización ni a las copias de la Api.

## 2. Lo que decidió el usuario

| | Decisión |
|---|---|
| D1 | **Hay dos modos de túnel, y los dos funcionan desde el principio** (2026-12-07): el **túnel propio** (la organización lo crea en su cuenta de Cloudflare y carga los datos) y el **túnel de la plataforma** (la plataforma lo crea por la API de Cloudflare en su cuenta y le da a la organización un comando para instalar). |
| D2 | Los secretos (el login SQL y, en el túnel propio, la llave de Cloudflare) los escribe quien administra la conexión y **nadie los vuelve a ver**: ni el Dueño ni un operador. |
| D3 | **Enmienda aprobada el 16/12/2026, sujeta a K0.** Adoptar un constructor declarativo de tabla o vista, columnas y filtros tipados. Reemplaza la carga manual de un `SELECT` por cliente. Consumir únicamente definiciones revisadas, parametrizadas y selladas por revisión y hash. Sin SQL libre para usuarios, operadores ni IA (0053, 0074). |
| D4 | En la organización, quien tiene `externaldatabases.manage` (el Dueño, de entrada) administra sus conexiones en `/org/configuracion` › Bases externas. Para una conexión restringida exigir además acceso efectivo a la empresa, incluido descubrimiento y prueba. Recurso ajeno devuelve 404. Administrar no concede lectura de datos. Comprobar en K0 que acceder solo a Norte no autoriza a ampliar el alcance a toda la organización. Antes de K1 precisar la autoridad organizacional requerida para crear o ampliar ese alcance. Plataforma puede hacer lo mismo a pedido, con motivo, 2FA reciente, `SecurityEvent` e `ITenantScope.Enter`, y además suspenderla. |

## 3. La idea que hace que los dos modos anden igual

**Los dos modos terminan en lo mismo:** un nombre de Cloudflare (`erp-xxxx.<dominio>`) protegido por Access con un service token (Client ID y Client Secret), y un `cloudflared` corriendo en el servidor del cliente. Cambia solo **quién crea** esas cuatro cosas.

- En el túnel propio, las crea la organización y nos las carga.
- En el túnel de la plataforma, las crea nuestra Api por la API de Cloudflare.

**Desde ahí el camino es uno solo,** el mismo código para los dos: la Api se conecta a ese nombre con esa llave. Se prueba una vez y vale para los dos. Lo que se prueba aparte es solo el alta de cada modo.

```
Servidor del cliente                 Cloudflare                       Copia de la Api (ACA)
SQL Server 127.0.0.1:1433  <-  cloudflared (saliente)  <=>  nombre + Access  <=>  cloudflared access tcp
                                                          (Service Auth)          en 127.0.0.1:<puerto>
                                                                                  <- SqlClient
```

## 4. Transporte candidato para el ensayo

El diagrama y los pasos siguientes describen la variante de subproceso en la API. Compararla en SQL-K0 con el transporte en proceso. Elegir tras medir seguridad, memoria, latencia y recuperación en ambos modos. El agente en la red del cliente se conserva.

- La imagen de la Api trae el binario `cloudflared` con una versión fija, como cualquier dependencia. Se actualiza con un PR, nunca solo.
- **Una copia de la Api levanta un proceso por conexión en uso,** cuando hace falta: `cloudflared access tcp --hostname <nombre> --url 127.0.0.1:<puerto libre> --service-token-id … --service-token-secret …`. El ID y el secreto van por variables de entorno del proceso hijo (`TUNNEL_SERVICE_TOKEN_ID` y `TUNNEL_SERVICE_TOKEN_SECRET`), nunca en la línea de comandos, que se ve en la lista de procesos.
- El proceso se apaga solo después de unos minutos sin uso, y al apagarse la copia.
- **No hay sidecar por cliente ni gateway aparte,** y un alta nueva no necesita un despliegue.
- El proceso pertenece a la clave (organización, conexión, revisión). Una revisión nueva (pausar, suspender o rotar) apaga el proceso viejo y limpia su pool.
- **Por qué no un gateway compartido:** es un componente más que operar, y un mapa puerto↔organización mal armado cruza organizaciones.
- **Por qué no WARP:** no corre en Azure Container Apps de consumo, porque necesita una interfaz de red con privilegios.
- Medir recursos por conexión en §9.

### ¿Sirve para cualquier túnel?

**No, y no lo prometemos.** Sirve para **Cloudflare Tunnel, en cualquiera de las dos cuentas**. El transporte va detrás de un puerto, `IExternalDatabaseTransport`, cuyo contrato es «dame un puerto local para esta conexión». Cualquier túnel cuyo cliente pueda abrir un puerto local sin privilegios del sistema entra con un adaptador nuevo, que lleva su propio spike y su ADR.

| Tipo | Estado |
|---|---|
| Cloudflare Tunnel, cuenta de la organización | En este plan |
| Cloudflare Tunnel, cuenta de la plataforma | En este plan |
| TLS directo a un VPS con lista de IP permitidas | Más adelante, otro adaptador. Necesita una IP de salida fija para ACA (workload profiles y NAT Gateway, unos US$ 30–40 por mes) y TDS 8 `Strict` con un certificado válido |
| Tailscale, ngrok, VPN de sitio a sitio | Fuera. Una VPN de sitio a sitio choca con los rangos repetidos de las LAN de distintas organizaciones y cuesta un gateway de Azure |

## 5. Los dos altas

### Túnel propio (cuenta de Cloudflare de la organización)

1. **Lo que necesita la organización:**
   - una cuenta de Cloudflare (el plan gratis alcanza);
   - **un dominio cargado en esa cuenta**, sin el cual no hay nombre público;
   - alguien técnico.

   La pantalla lo dice antes de empezar.
2. **Lo que hace en su Cloudflare:** crea el túnel y lo instala en su servidor; publica el nombre con servicio `tcp://localhost:1433`; crea una aplicación de Access para ese nombre, con una política **Service Auth** y un service token.
3. **Lo que carga en nuestra pantalla:** el nombre, el Client ID, el Client Secret, la base, y el usuario y la contraseña del login lector.
4. **«Probar»** corre los controles de §6, incluido el que intenta entrar **sin** la llave. Si Cloudflare deja pasar sin llave, el nombre está abierto a internet: no se guarda y se explica por qué.

### Túnel de la plataforma

1. Plataforma configura una vez su cuenta de Cloudflare: el ID de la cuenta, la zona del dominio y un token de la API con los permisos de túnel, DNS y Access. Lo carga el usuario en la pantalla de configuración; ninguna clave pasa por un agente. **Desde el principio se admiten varias cuentas**, por el límite de §7.
2. En `/org/configuracion` › Bases externas, «Crear túnel» hace en Cloudflare, en orden:
   - crea el túnel administrado remotamente;
   - le pone la ruta `tcp://localhost:1433`;
   - crea el registro DNS;
   - crea la aplicación de Access con su política Service Auth y **un service token de esa organización**.

   Guarda los identificadores para poder deshacer cada paso.
3. La organización recibe **un solo comando**, `cloudflared service install <token del túnel>`, que se ve una vez, y lo pega en su servidor. Después carga el login SQL lector.
4. Si un paso falla a mitad, se deshacen los anteriores. Cada recurso lleva en su nombre el id de la conexión, así un reintento no duplica nada (idempotencia).
5. **La baja de la conexión o de la organización** borra en Cloudflare lo que se creó. Va por el puerto común de mensajería con reintentos, porque Cloudflare puede no responder en ese momento.

## 6. Seguridad (vale para los dos modos)

- **Solo lectura, comprobado al probar:**
  - rechaza `sysadmin` (`IS_SRVROLEMEMBER`), `db_owner`, `db_datawriter` y `db_ddladmin` (`IS_ROLEMEMBER`) y `CONTROL SERVER` (`HAS_PERMS_BY_NAME`);
  - con `fn_my_permissions`, rechaza `INSERT`, `UPDATE`, `DELETE`, `ALTER`, `CONTROL` y **`EXECUTE`**, porque un procedimiento puede escribir por encadenamiento de propietarios;
  - lo vuelve a comprobar cada copia en el primer uso de cada revisión;
  - cada consulta corre dentro de una transacción que siempre termina en `ROLLBACK`.
- **Cifrado.** Protector propio de `IDataProtectionProvider` con el propósito `ExternalDatabases.Credential.v1` y el subpropósito `{tenantId}:{connectionId}`, que ata el secreto a la organización y a la conexión. El token de la API de Cloudflare de la plataforma va en la configuración de Plataforma, cifrado igual, sin organización.
- **Datos:**
  - `tenant.ExternalDatabaseConnections`: `ITenantOwned`, `FORCE RLS`, `IVersioned`, `Revision`, `CompanyId` opcional y el modo (`OwnTunnel` o `PlatformTunnel`);
  - `tenant.ExternalDatabaseQueries`: la definición tipada, ámbito, revisión de conexión, esquema comprobado, aprobación y hash;
  - lo que se creó en Cloudflare, para poder borrarlo.
- **Pools aislados:** `Application Name=abmt-{connectionId}-r{revision}` le da a cada revisión su pool, con `Max Pool Size` chico (3) y `Connection Lifetime` de unos 5 minutos, así el pool renueva conexiones que Cloudflare pudo cortar. Al cambiar la revisión, su generación en caché ([cache](../../../rules/cache.md)) hace que cada copia apague su proceso y llame a `ClearPool`. Eso no necesita difusión ni polling.
- **Plazos cortos:** `Connect Timeout=5`, `ConnectRetryCount=0`, 15 s por consulta, tope de filas y de bytes, y un cortacircuito por conexión. Una oficina caída responde en 5 s con «no responde» y no ocupa hilos de nadie más.
- **Identidad de SQL en ambos túneles.** `Encrypt=Mandatory`, `TrustServerCertificate=false`. Verificar el certificado exportado por el administrador sin clave privada o contrastar su identidad por un canal independiente. Una inspección inicial por red no autoriza credenciales. Si la identidad cambia, detener y exigir nueva aprobación. El túnel y su pasarela no acreditan el servidor SQL.
- **Cuotas:** no hay un perfil nuevo. `ExternalDatabases:QueriesPerOrganizationPerMinute` es una cuota de negocio compartida, como `Forms:MetaCalls`. Además hay un tope de consultas simultáneas por organización en cada copia, que cuida sus hilos y va como excepción escrita en [cuotas](../../../rules/cuotas.md), igual que los limitadores de subidas.
- **Logs:** nunca el nombre completo, la llave ni la cadena de conexión.

## 7. Límites de Cloudflare que cambian el diseño

Los [límites de una cuenta](https://developers.cloudflare.com/cloudflare-one/account-limits/):
- **50 service tokens;**
- 500 aplicaciones de Access;
- 1.000 túneles.

- **Túnel propio:** no nos afecta, porque cada organización usa su cuenta.
- **Túnel de la plataforma:** con un token por organización, una cuenta alcanza para **50 organizaciones**. No se comparte una llave entre organizaciones, porque se pierde la defensa de Access. Por eso el diseño admite varias cuentas de Cloudflare de la plataforma desde el principio: cada túnel guarda en qué cuenta vive, y al llegar a 45 la pantalla de Plataforma avisa. La otra salida es pedirle a Cloudflare que suba el límite.

## 8. Cómo puede fallar y qué pasa

Esta es la parte que faltó con los workers: cada falla con su respuesta, antes de programar.

| Falla | Qué pasa | Cómo se nota |
|---|---|---|
| Se corta internet en la oficina | Conectar falla en 5 s y el cortacircuito abre esa conexión sola | Estado «No responde» con la última vez que anduvo; las demás organizaciones no se enteran |
| Cloudflare corta un WebSocket (reinicio del borde) | Falla una consulta. Como es lectura, se reintenta una vez con otra conexión | Nada, salvo que falle dos veces |
| El proceso `cloudflared` muere | Se vuelve a levantar en el próximo uso | Un log con la conexión, sin secretos |
| Vence el service token | Cloudflare rechaza con 403 | Estado «La llave venció». En el modo plataforma, se rota por la API. En el propio, se avisa a quien la administra |
| Alguien deja el nombre sin Access (túnel propio) | «Probar» lo detecta, porque entra sin llave | No se guarda |
| El login tiene permisos de escritura | «Probar» lo rechaza y nombra el permiso | No se guarda |
| Se cae la copia de la Api | Mueren sus procesos hijos con ella | Otra copia atiende |
| Muchas organizaciones activas a la vez | Más procesos `cloudflared` | Lo mide K0; hay un tope de procesos por copia |
| Una copia con una revisión vieja | La generación en caché la hace apagar su proceso y limpiar el pool | Nada |
| La API de Cloudflare falla a mitad del alta | Se deshacen los pasos hechos; la baja reintenta por el puerto común | «No se pudo crear; probá de nuevo» |

## 9. K0: el spike que da la seguridad de que anda

**KAN-477 y KAN-784 · T23, 28/12/2026.** En K0 probar ambos túneles con catálogo de tempdb ocupado por otra sesión. Verificar privilegios sin enumerar ese catálogo, cancelación y timeout. Ensayar cadena PEM de 16 KiB y borde superior, y borrado con versión vieja. Mantener partición impuesta y red restringida. La prueba del SELECT de origen solo es evidencia para P0. Comparar con [P0](../../inteligencia-artificial/etapas/ia-p0-preparacion/spec.md) sobre dos empresas que comparten base y dos organizaciones. Impedir lectura fuera de partición aun con sentencia autorizada. Una lectura fija de módulo se evalúa en D3 solo con uso concreto.

**[Orden aprobado](../../plan-de-desarrollo.md#orden-aprobado-del-traspaso-22).** KAN-341 está verificada. Se puede iniciar K0 de KAN-477 en paralelo con el cierre del bloque y con KAN-476. Incluir desde K0 el caso de dos empresas de KAN-784. Tras aprobar los nueve ensayos y la aceptación adicional de esta sección, cerrar la ADR y preparar el plan y el contrato K1. Antes de fijar persistencia y entrega comprobar la clasificación de H01 y la recuperación por conexión y revisión. KAN-803/804 reutilizarán después ese alcance para sincronización y catálogos. La prueba de N10 con dobles se conserva si falta el conector.

La ADR depende del resultado íntegro de SQL-K0. El laboratorio opcional de DAB se evalúa por separado para IA-LECTURAS. Lo ideal es correrlo con una VM Windows con SQL Server Express, porque es lo que tienen los clientes, y con una cuenta de prueba de Cloudflare. **Pasa solo si cumple todo:**

1. Los dos modos: con el túnel creado a mano y con el creado por la API, la misma conexión de SqlClient lee con el service token, sin navegador.
2. Sin la llave, Cloudflare rechaza (`302`/`403`), y ese control «sin llave» también puede repetirse de forma liviana en conexiones `OwnTunnel` para detectar si alguien desactivó Access después del alta.
3. Un resultado de 10.000 filas llega bien, y una conexión quieta más de 100 s (el corte ocioso de Cloudflare) y 10 minutos se recupera.
4. Cortar internet del servidor: la Api responde en 5 s o menos, y otra conexión de otra «organización» sigue andando (tomando el semáforo de concurrencia antes de `SqlConnection.OpenAsync` para no abrir el cortacircuito por espera local de pool).
5. **Comparar y medir transporte en contenedor Linux (bloqueante 4 de la revisión, `KAN-477`):** medir `ClientWebSocket` en proceso (`KeepAliveInterval = 30 s`, puente TCP local efímero o stream hacia `SqlClient`, consumo en KB y detección inmediata de códigos HTTP `302`/`403` en el handshake) contra levantar un subproceso Go `cloudflared access tcp` por conexión dentro de los límites de RAM/CPU de Azure Container Apps.
6. **Aislamiento del pool PostgreSQL `App = 10` (bloqueante 1, `KAN-477`):** comprobar que toda lectura `SqlClient` corre **fuera** de `CapabilityReadOnlyScope` y sin retener ninguna conexión de `ApplicationDbContext` (`RequireNoTransaction`).
7. **Sonda real de solo lectura y AST (bloqueante 2, `KAN-477`):** validar la sonda por esquema/objeto (`HAS_PERMS_BY_NAME`, bloqueando `db_owner`, `db_datawriter`, `ALTER`, `CONTROL` y `xp_cmdshell`), el parseo AST con `Microsoft.SqlServer.TransactSql.ScriptDom` (un único `QuerySpecification` sin `INTO`, `OPENROWSET`/`OPENDATASOURCE` ni procedimientos), y `SET LOCK_TIMEOUT` sobre el SQL parametrizado generado por D3, sin aceptar texto libre. Retirar `ApplicationIntent=ReadOnly`, que selecciona rutas sin garantizar permisos.
8. **Guardia anti-SSRF en `OwnTunnel` (bloqueante 3, `KAN-477`):** bloquear dominios propios o internos de ACA/plataforma y verificar el destino efectivo en cada conexión y reconexión para ambos candidatos. Comprobar cambios de DNS, identidad TLS del servidor previsto y rechazo de destinos internos. Si el subproceso resuelve por su cuenta, demostrar el control de egreso o descartar esa variante.
9. **Orden seguro y cupo de 50 service tokens en la API de Cloudflare (bloqueante 5, `KAN-477`):** validar un service token por `(organización, cuenta Cloudflare)` con `duration = "forever"` o `/refresh`, el orden `Service Token → Access non_identity → Tunnel + http_status:404 → DNS CNAME` en dos UoW cortas, la limpieza de `/connections` antes de borrar el túnel, `ITenantClosureParticipant` al cerrar una organización y el cifrado con un protector propio de `IDataProtectionProvider`.

Si algo no pasa, se frena y se vuelve a decidir con el usuario, antes de escribir código de la etapa.

### Aceptación adicional de K0 en KAN-477

Ampliar los nueve ensayos anteriores con el [contraste de origen](../../traspasos/22/plan.md#kan-477--sql-server). Ninguna de estas pruebas sustituye la medición del túnel ni la validación de cierre de la organización.

| Parte del estudio | Resultado exigido antes de cerrar K0 |
|---|---|
| Identidad del servidor y salida | Reproducir en ambos modos los casos de `ExternalDatabaseLoginRedirectTests` de Base (AB-353/357). Comprobar que un certificado ajeno no recibe credenciales y que la política de egreso impide salir del destino autorizado ante redirección TDS `ENVCHANGE`, incluso sin `ApplicationIntent`. Sin reconexión implícita. Invalidar la verificación al cambiar destino, puerto, instancia o certificado. Si no se demuestra la contención, K0 queda abierto. |
| Sonda de lectura | Probar permisos efectivos en servidor, bases accesibles, esquemas, objetos y servidores vinculados. Incluir permisos heredados y escrituras fuera de la base elegida. Con visibilidad insuficiente, incluso sin VIEW ANY DATABASE, mostrar «Sin verificar» y no habilitar lecturas. No pedir permisos de escritura para completar el diagnóstico. La sonda no reemplaza la validación de cada consulta. |
| Constructor D3 | Probar descubrimiento acotado al alcance autorizado, objeto o columna no permitidos, filtros obligatorios, tipos incompatibles y límites. Generar SQL con identificadores del esquema validado y valores parametrizados. Si cambia el esquema, la conexión, el ámbito o la definición, bloquear la lectura hasta revalidar y aprobar. Contrastar con la propuesta 0047 de Base. Si falla K0, registrar el impedimento sin volver a SQL manual. |
| Tiempo, aislamiento y operación | Simular destino lento, bloqueo SQL, cancelación y pérdida del túnel mientras otra organización lee. Medir presupuesto total, sesiones PostgreSQL liberadas, conexiones remotas y costo en reposo en ambos modos. Probar rotación y baja durante una lectura, sin reutilizar una sesión de otra revisión o destino tras traslado. |
| Configuración | En lista y detalle, lectura sin secretos. Separar editar, validar identidad y probar. Mantener borrador ante 409. El resultado pertenece a la revisión probada, se descarta si llega tarde. Probar la [restricción aprobada en KAN-784](#kan-784--alcance-por-empresa). Catálogo local y fuente aprobada se verifican en KAN-803 y KAN-804. |

## 10. Trabajo de fondo (0076 y 0083)

- No hay workers que pregunten a la base.
- Para la baja usar [ADR 0083](../../../decisions/0083-transporte-rabbitmq.md), outbox y señal a RabbitMQ por conexión y revisión. Conciliar con Cloudflare antes de repetir una operación incierta.
- Programar el aviso en la campana según el vencimiento conocido del token de Plataforma.
- La sincronización de los catálogos externos (más adelante, decisión 76) usa el calendario aprobado y encola por catálogo, empresa y revisión mediante el mismo puerto. Aplicar plazos cortos al ERP.

## 11. Tareas (gruesas; el plan ejecutable las detalla)

| Tarea | Qué |
|---|---|
| K0 | El spike de §9 |
| K1 | Contrato: rutas de la organización (`[FeatureGate("external-databases")]` y `externaldatabases.manage`) y de Plataforma (con motivo); matriz de administración, aprobación, asistencia y consumo por empresa, textos y el módulo en el catálogo |
| B1 | Entidades, tablas, RLS y migración; cifrado de secretos |
| B2 | `IExternalDatabaseTransport` según la ADR posterior a K0, con pools, plazos y cortacircuito |
| B3 | «Probar»: conexión, privilegios y el control «sin llave» |
| B4 | El alta del túnel de la plataforma por la API de Cloudflare, con varias cuentas, deshacer y la baja por el puerto común |
| B5 | Constructor D3, aprobación y lectura acotada por `IExternalDatasetSource`. Validar revisión, hash y alcance en cada consumo. Probar revocación y modificación concurrente. |
| B6 | Inicio usa `CapabilityInvoker` sobre lecturas aprobadas. Compartir con MCP el [presupuesto y aislamiento de herramientas externas](../../traspasos/22/plan.md#kan-476--mcp-saliente). Probar ambos órdenes y reanudación. |
| F1 | `/org/configuracion` › Bases externas, con los dos modos y el constructor autorizado por D3/D4 |
| F2 | La pestaña «Bases externas» en `/plataforma/organizaciones/:id`, y la configuración de las cuentas de Cloudflare de Plataforma |
| F3 | La fila del módulo y el área del permiso en el editor de roles |

Las tareas de datos, permisos, efectos fuera del sistema y aislamiento (B1 a B5) llevan revisión adversarial.

## 12. Tableros aprobados

El [lienzo BX del 8/12](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/e3da0f55/docs/design/lienzo/canvas-bx.json#L186) resolvió la elección del modo. La organización elige en BX-Conexion y el túnel de Plataforma se muestra deshabilitado con el motivo si no está habilitado para esa organización. Mantener los pares de escritorio y teléfono. Para KAN-784 se suman los [cuatro pares de la decisión 322 aprobados con condición de K0](../../traspasos/22/spec.md#diseño-aprobado-del-traspaso-22) del 16/12/2026. Usar `T22R-Bases` en la lista, `T22R-Conexion` para alcance, certificado, prueba y suspensión, `T22R-Consulta` para el constructor declarativo y `T22R-Asistencia` para el operador autorizado. Para la presentación vigente usar V6B (§ siguiente) con los pasos de conexión separados. BX y T22R conservan los requisitos funcionales. Tras K0, contrastar identidad y visibilidad con BX-Probar y estas vistas. Presentar solo diferencias nuevas.

- `/org/configuracion` › Bases externas:
  - lista vacía y con datos;
  - elegir el modo, con lo que necesita cada uno;
  - el alta del túnel propio;
  - «Crear túnel», con el comando que se ve una vez;
  - el login SQL;
  - «Probar», con cada resultado (anda, no responde, sin Access, con permisos de escritura, llave vencida);
  - pausar.
- Plataforma conserva la asistencia con motivo, las definiciones permitidas y el uso de cuentas Cloudflare (n de 50). La aprobación visual en cuatro marcas y ambos tamaños no cierra K0. Validar sus cinco puntos, incluidos los supuestos de identidad y del constructor. Si se cumplen sin cambios visibles, conservar los pares BX y T22R sin repetir la aprobación. Si cambia una vista, presentar solo la diferencia antes de implementarla.
- La fila del módulo y el área del permiso.

## 13. ADR y enmiendas

- Al cerrar K0, numerar «Bases externas de solo lectura por túnel» según el [índice vigente](../../../decisions/README.md). La referencia histórica de KAN-477 a 0080 corresponde a otra decisión. Incluir D3 enmendada, fallas de §8 y resultados de §9.
- Enmiendas a [modulos-habilitados](../../../rules/modulos-habilitados.md) (la clave nueva), [cuotas](../../../rules/cuotas.md) y [multitenancy](../../../rules/multitenancy.md).
- Una ficha nueva, `docs/rules/bases-externas.md`, y su feature, `docs/features/bases-externas.md`.

## KAN-784 · Alcance por empresa

**Aprobado el 16/12/2026 · [decisión 322](../../formularios/hoja-de-ruta.md#decisiones-del-traspaso-22).** Incorporar a KAN-477. K0 conserva sus cinco bloqueantes. El modo de túnel y el alcance son independientes.

- **K1, B1 y F1–F3.** En BX-Conexion y su par móvil, elegir toda la organización o una empresa activa accesible. Mostrar el alcance en lista, edición, prueba y asistencia de Plataforma. Identidad de organización solo del contexto autorizado. Validar que empresa y conexión pertenezcan a la misma organización, también en base. `CompanyId` nulo identifica la elección general. Prohibir que quitar la empresa lo convierta en nulo. El acceso general sigue exigiendo módulo, permiso y autorización de la consulta.
- **B2–B6.** Aplicar alcance efectivo al listar, editar, probar, sincronizar, leer la copia local y consultar desde Inicio. Revalidar al guardar el resultado y al entregarlo. El mandato programado incluye organización, empresa, conexión y revisión. La clave de caché y la copia de catálogo conservan esa separación (KAN-803/804). Un formulario compartido no publica opciones de una empresa a otra ni a un contacto sin autorización.
- **Baja y traslado.** Si se retira la empresa, suspender el vínculo, sus mandatos y el uso de su copia local. No reasignar, borrar el ámbito ni rescatar automáticamente la conexión. Cambiar el alcance requiere acción explícita autorizada, revisión nueva y volver a verificar antes de consultar. Nunca ampliar por omisión de un campo desde un cliente anterior. Descartar resultados tardíos de la revisión o destino anterior.
- **Prueba.** Con dos organizaciones y empresas Norte y Sur, comparar conexión general y restringida. Una persona de Norte no descubre ni obtiene datos de Sur por id, búsqueda, catálogo, formulario, Asistente o [N10](../../notificaciones/etapas/n10-fuentes-externas/spec.md). Revocar durante la consulta y retirar la empresa durante la sincronización. Verificar cero publicaciones cruzadas y continuidad de Norte. Repetir con Redis caído, dos réplicas y traslado.

## Revisión visual V6B

**[Aprobación visual del 18/12/2026](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/aff44018b30ede5ba62858c5b97df3e5111bb235/docs/design/estudio/V6B-Bases/README.md).** [Inventario y pasos de las doce tareas](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/aff44018b30ede5ba62858c5b97df3e5111bb235/docs/design/estudio/inventario-v6.md#v6b). Los recorridos aprobados del Estudio incluyen 240 situaciones por tamaño en Genérico, Nexobyte, Tower Travel y Del Sud para ambos tamaños. Las pantallas usan ejemplos independientes. Mantener el diagnóstico técnico, la aprobación del diseño y la autorización efectiva de producto como comprobaciones separadas.

| Secuencia | Aceptación visual | Comprobación pendiente en producto |
| --- | --- | --- |
| B01–B03 · Organización | Separar pausa, borrador, baja y suspensión. Ofrecer instalación de una sola entrega o renovación. Indicar la causa del bloqueo sin revelar credenciales. | Probar los dos túneles, Access abierto, usuario con escritura o ejecución, visibilidad insuficiente y resultado anterior. No publicar al fallar ni recuperar secretos. |
| B04–B05 · Intervención | Distinguir ficha, pedido vigente y revisión. Mostrar solo metadatos y pedir motivo e identidad. El antecedente con edición libre queda sustituido por D3. | Con permiso individual y autorización vigente registrar antes de entrar al ámbito. Revocar entre vista y confirmación. Rechazar sin efectos ni fuga de filas o valores. |
| B06–B08 · Administración | Distinguir consumo de muestra, rotación, retiro con dependencias, permiso de gestión, operador e invitación. | Validar la llave nueva antes de reemplazar, proteger los vínculos y comprobar el permiso al guardar. No heredar administración de Plataforma desde un rol. |
| B09–B10 · Alcance e identidad | Cruzar toda la organización y Norte con los dos túneles. Volver a contrastar el certificado si cambia el destino. | Probar Norte y Sur con pertenencia retirada, revisión vieja y redirección. Cero credenciales al destino ajeno, cero ampliaciones implícitas. |
| B11–B12 · Lectura y asistencia | Inspeccionar columnas, filtros tipados, revisión, destino y autorización con vencimiento. Distinguir aprobación, permiso de consumo y mandato de soporte. | Invalidar ante cambio de esquema y revocar durante la lectura. Descartar la entrega tardía y comprobar la separación de copias y mandatos en dos réplicas. |

La referencia visual no resuelve los cinco bloqueantes de K0 de KAN-477. Conservar el orden de §9 y la prueba de N10 con dobles mientras falte el conector.

## Fuentes

- [Arbitrary TCP con Access](https://developers.cloudflare.com/cloudflare-one/access-controls/applications/non-http/cloudflared-authentication/arbitrary-tcp/)
- [Service tokens](https://developers.cloudflare.com/cloudflare-one/access-controls/service-credentials/service-tokens/)
- [Crear un túnel por la API](https://developers.cloudflare.com/cloudflare-one/networks/connectors/cloudflare-tunnel/get-started/create-remote-tunnel-api/)
- [Límites de la cuenta](https://developers.cloudflare.com/cloudflare-one/account-limits/)
- [cloudflared #1104](https://github.com/cloudflare/cloudflared/issues/1104): el service token en `access tcp` va en el handshake del WebSocket, y la política tiene que ser Service Auth.
