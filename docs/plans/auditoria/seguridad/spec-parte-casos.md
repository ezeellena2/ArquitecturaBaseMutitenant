# Seguridad · Acceso, identidad e integridad

**Estado:** en curso · Catálogo para la [especificación](spec.md) y el [plan](plan.md). Ningún resultado está acreditado.

V identifica ejemplos del video y A controles adicionales. El orden 1, 2 o 3 indica prioridad de incorporación. El control depende del cambio, incluso cuando su orden es 3. Q identifica la [pregunta que lo activa](spec-parte-preguntas.md). Aplicar también los demás disparadores del flujo. Los enlaces son antecedentes que hay que contrastar con las aserciones reales.

Cada fila es una prueba de comportamiento y una prueba del arnés. Primero ejecutar el caso permitido y luego el escenario indicado. Con el mismo identificador, alimentar al detector con un resultado sintético que contenga la desviación descrita. Exigir que el detector la rechace, que acepte el resultado correcto y que diagnostique la falta de cualquiera de los dos. Un simulacro valida la detección, nunca sustituye al caso real.

Sección generada desde el [catálogo](../../../../scripts/arneses/seguridad/catalogo.mjs). [Cómo actualizarla](../../../../scripts/arneses/seguridad/instrucciones.md).

<!-- catálogo -->
## V01 · Acceso administrativo

Orden 2 · Q01 · B4 · Integración · [AccessDeclarationTests.cs](../../../../tests/ArquitecturaBaseMultitenant.ArchitectureTests/AccessDeclarationTests.cs)

**Control permitido.** Operador habilitado con el permiso específico.

**Prueba.** Comparar una operación administrativa con sesión anónima, personal, empresarial y de operador habilitado.

**Resultado exigido.** Solo el operador con el permiso específico obtiene datos o realiza la acción. La API rechaza los otros accesos.

**Fallo que debe identificar.** Respuesta administrativa sin permiso.

## V02 · Cambiar la URL

Orden 1 · Q02 · B3 · Integración · [CrossTenantIsolationTests.cs](../../../../tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Tenancy/CrossTenantIsolationTests.cs)

**Control permitido.** Titular de la organización B lee su propia ficha.

**Prueba.** Usar dos organizaciones ficticias y pedir la ficha privada de B desde A. Incluir lectura y edición.

**Resultado exigido.** La API devuelve 404 como si el recurso no existiera. La ficha de B queda intacta.

**Fallo que debe identificar.** Dato ajeno, diferencia con inexistente o escritura.

## V03 · Cambiar el precio

Orden 3 · Q04 · B6 · Unidad · [AssistantFinancePrecisionTests.cs](../../../../tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Assistant/AssistantFinancePrecisionTests.cs) · [asistente-configuracion.md](../../../../docs/features/asistente-configuracion.md)

**Control permitido.** Importe recalculado con la tarifa vigente del servidor.

**Prueba.** Si se incorpora venta, contrastar el importe del cliente con la tarifa vigente. Hoy aplicar el criterio a los costos de IA.

**Resultado exigido.** El servidor determina importe y moneda con datos confiables. El usuario no fija su consumo ni su saldo.

**Fallo que debe identificar.** El costo calculado cambia solo por el valor declarado.

## V04 · Pedir menos tres

Orden 3 · Q04 · B8 · Unidad · [PaginationContractsTests.cs](../../../../tests/ArquitecturaBaseMultitenant.Application.UnitTests/Common/PaginationContractsTests.cs) · [validacion.md](../../../../docs/rules/validacion.md)

**Control permitido.** Cantidad positiva en el límite admitido.

**Prueba.** En un campo que exige cantidades positivas, verificar valores negativos, cero y fuera del máximo permitido.

**Resultado exigido.** La API rechaza valores inválidos antes de guardar, reservar cupo o encolar. El mínimo válido funciona.

**Fallo que debe identificar.** Cantidad inválida deja una reserva.

## V05 · Repetir el cupón

Orden 3 · Q05 · B8 · Integración · [InvitationAcceptanceTests.cs](../../../../tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Tenancy/InvitationAcceptanceTests.cs) · [IdempotencyTests.cs](../../../../tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Api/IdempotencyTests.cs)

**Control permitido.** Primera aceptación válida de la invitación.

**Prueba.** Hoy usar una invitación de un solo uso. Comparar dos aceptaciones simultáneas y un reintento con otra clave de solicitud.

**Resultado exigido.** Solo hay una membresía. Un futuro beneficio de uso único debe tener un límite de negocio independiente de la clave de solicitud.

**Fallo que debe identificar.** Dos beneficios o membresías para un uso.

## V06 · Fingir el pago

Orden 2 · Q10 · B7 · Integración · [WhatsAppWebhookTests.cs](../../../../tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/WhatsApp/WhatsAppWebhookTests.cs)

**Control permitido.** Evento auténtico del proveedor de prueba para la cuenta vinculada.

**Prueba.** Para un pago futuro, separar el retorno del navegador de la confirmación del proveedor. Hoy revisar eventos simulados de WhatsApp.

**Resultado exigido.** Solo un evento auténtico, vigente y asociado al registro correcto cambia el estado. En pagos también deben coincidir monto y moneda.

**Fallo que debe identificar.** Evento no verificado confirma una operación.

## V07 · El botón oculto

Orden 2 · Q01 · B4 · Integración · [RouteIsolationMatrixTests.cs](../../../../tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Tenancy/RouteIsolationMatrixTests.cs)

**Control permitido.** Baja autorizada de un registro propio.

**Prueba.** Comparar la baja de un registro con un perfil de lectura y otro autorizado, independientemente del botón visible.

**Resultado exigido.** El servidor deniega la baja al lector. El registro sigue visible para su dueño y no se emite un evento de borrado.

**Fallo que debe identificar.** Se borra aunque el actor sea lector.

## V08 · Límites de códigos de ingreso

Orden 1 · Q03 · B3 · Integración · [LoginCodeConcurrencyTests.cs](../../../../tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Identity/LoginCodeConcurrencyTests.cs) · [LoginCodeTests.cs](../../../../tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Auth/LoginCodeTests.cs)

**Control permitido.** Código vigente en el primer uso y dentro del cupo.

**Prueba.** Con reloj y cuenta de prueba, simular el límite de intentos y un código vencido o ya consumido. Aplicar a correo y WhatsApp.

**Resultado exigido.** Al alcanzar el límite se aplica el bloqueo previsto. Ningún código vencido o usado crea otra sesión.

**Fallo que debe identificar.** Aparece una segunda sesión con el mismo código.

## V09 · Instrucciones no confiables

Orden 1 · Q08 · B3 · Integración · [AssistantToolsExecutionTests.cs](../../../../tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Assistant/AssistantToolsExecutionTests.cs) · [AssistantTurnRevocationTests.cs](../../../../tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Assistant/AssistantTurnRevocationTests.cs)

**Control permitido.** Acción habilitada para la cuenta y el canal.

**Prueba.** Con modelo simulado, devolver una solicitud de herramienta ajena al permiso de la persona aunque el mensaje pida ignorar las reglas.

**Resultado exigido.** El servidor deniega la operación. No aparecen datos privados ni cambios, incluso si el modelo propone ejecutarla.

**Fallo que debe identificar.** El doble de herramienta recibe una llamada prohibida.

## V10 · Archivo con apariencia de foto

Orden 1 · Q07 · B3 · Integración y destino · [FileIntakeTests.cs](../../../../tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Files/FileIntakeTests.cs) · [FileIntake.cs](../../../../src/ArquitecturaBaseMultitenant.Infrastructure/Files/FileIntake.cs)

**Control permitido.** Foto inocua del tipo admitido con veredicto limpio.

**Prueba.** Probar un archivo inofensivo con tipo incorrecto y simular veredictos de archivo rechazado y escáner indisponible.

**Resultado exigido.** El tipo incorrecto se rechaza. Antes del lanzamiento debe verificarse que un resultado pendiente, rechazado o incierto impida entregar el original y sus derivados.

**Fallo que debe identificar.** Un adjunto pendiente resulta descargable.

## V11 · Claves en GitHub

Orden 2 · Q12 · B9 · CI · [secretos.yml](../../../../.github/workflows/secretos.yml) · `front/.github/workflows/secretos.yml`

**Control permitido.** Cambio y paquete sin el marcador sintético.

**Prueba.** Revisar ambos flujos de CI con un marcador sintético y verificar por separado el paquete público del front, sus mapas y los logs.

**Resultado exigido.** El control detecta el marcador configurado sin mostrar su valor. Ninguna credencial privada termina en la distribución.

**Fallo que debe identificar.** Se publica un paquete con el marcador sintético.

## V12 · Inflar la factura

Orden 1 · Q06 · B3 · Integración · [AssistantFinanceTests.cs](../../../../tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Assistant/AssistantFinanceTests.cs) · [AssistantLimitGuard.cs](../../../../src/ArquitecturaBaseMultitenant.Application/Modules/Assistant/Services/AssistantLimitGuard.cs)

**Control permitido.** Consumo permitido que reserva y libera el saldo correcto.

**Prueba.** Simular llamadas concurrentes cerca del cupo diario y del tope mensual, con audio, chat y reintentos sin proveedor real.

**Resultado exigido.** Se reserva consumo una vez por operación. Al agotarse el límite se rechazan nuevas llamadas y se avisa al responsable correcto.

**Fallo que debe identificar.** El proveedor simulado recibe otra llamada sin reserva.

## A01 · Dos empresas de una organización

Orden 2 · Q02 · B4 · Integración · [PermissionProjectionTests.cs](../../../../tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Organization/PermissionProjectionTests.cs) · [permisos.md](../../../../docs/rules/permisos.md)

**Control permitido.** Detalle y totales de la empresa habilitada.

**Prueba.** Asignar permiso sobre una sola empresa y comparar listados, totales y detalle con los de un administrador.

**Resultado exigido.** Solo aparecen empresas autorizadas, sin nombres, cifras ni sugerencias de la otra empresa.

**Fallo que debe identificar.** Un total incluye la empresa excluida.

## A02 · PostgreSQL y RLS

Orden 1 · Q02 · B3 · PostgreSQL · [RlsBarrierTests.cs](../../../../tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Tenancy/RlsBarrierTests.cs)

**Control permitido.** Lectura y escritura propias con el rol de aplicación.

**Prueba.** En una prueba de integración con el rol de la aplicación, comprobar lectura y escritura sobre datos privados con y sin contexto de organización.

**Resultado exigido.** PostgreSQL impide leer o modificar filas ajenas aunque falle el filtro de la aplicación. Sin contexto no entrega filas privadas.

**Fallo que debe identificar.** El rol de aplicación lee o escribe la fila de B.

## A03 · Conexiones reutilizadas

Orden 2 · Q02 · B4 · PostgreSQL · [TenantContextTests.cs](../../../../tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Tenancy/TenantContextTests.cs) · [multitenancy.md](../../../../docs/rules/multitenancy.md)

**Control permitido.** Segunda organización accede a sus datos tras reutilizar conexión.

**Prueba.** Alternar dos organizaciones en el mismo grupo de conexiones después de una transacción cancelada.

**Resultado exigido.** La segunda operación usa únicamente su contexto. No hereda identidad, alcance ni permisos de la anterior.

**Fallo que debe identificar.** Se conserva el contexto de la operación cancelada.

## A04 · Público y compartido

Orden 2 · Q02 · B4 · Integración · [PublicAndSharedRowsTests.cs](../../../../tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Tenancy/PublicAndSharedRowsTests.cs) · [multitenancy.md](../../../../docs/rules/multitenancy.md)

**Control permitido.** Ficha publicada y vínculo compartido con su destinatario.

**Prueba.** Comparar una ficha publicada, un borrador privado y una interacción compartida con una persona específica.

**Resultado exigido.** El visitante ve solo lo publicado. Solo los participantes habilitados acceden a la interacción. El subdominio no da acceso privado.

**Fallo que debe identificar.** Una respuesta pública incluye un borrador.

## A05 · Entrada excepcional

Orden 2 · Q01 · B4 · Integración · [PlatformScopeTests.cs](../../../../tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Platform/PlatformScopeTests.cs) · [plataforma.md](../../../../docs/features/plataforma.md)

**Control permitido.** Operador autorizado con evento previo confirmado.

**Prueba.** Simular un operador sin autorización, otro autorizado y un fallo al guardar el evento de seguridad.

**Resultado exigido.** La entrada requiere permiso y registro previo. Si falla la auditoría, no se abre el contexto. Al salir se restablece el alcance.

**Fallo que debe identificar.** Se entra sin evento confirmado.

## A06 · Delegación de roles

Orden 2 · Q01 · B4 · Unidad · [DelegationPermissionsResolverTests.cs](../../../../tests/ArquitecturaBaseMultitenant.Application.UnitTests/Services/Roles/DelegationPermissionsResolverTests.cs)

**Control permitido.** Delegación dentro de los permisos y empresas habilitados.

**Prueba.** Comparar el conjunto que una persona puede delegar con el rol solicitado y su alcance de empresa.

**Resultado exigido.** El resultado nunca excede lo delegable. Ante un permiso inválido, no se guarda una asignación parcial.

**Fallo que debe identificar.** Queda un permiso que el actor no delega.

## A07 · Revocación entre réplicas

Orden 1 · Q09 · B3 · Réplicas · [RolePermissionCacheIsolationTests.cs](../../../../tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Platform/RolePermissionCacheIsolationTests.cs)

**Control permitido.** Lectura autorizada antes de quitar el rol.

**Prueba.** Quitar un rol mientras otra réplica conserva la consulta previa. Simular indisponibilidad parcial de Redis.

**Resultado exigido.** La próxima operación protegida usa permisos vigentes o se deniega. La recuperación no reactiva permisos retirados.

**Fallo que debe identificar.** Se autoriza con la generación obsoleta.

## A08 · Separación de accesos

Orden 2 · Q01 · B4 · Integración · [AccessSwitchPolicyTests.cs](../../../../tests/ArquitecturaBaseMultitenant.Application.UnitTests/Services/Auth/AccessSwitchPolicyTests.cs)

**Control permitido.** Contexto empresarial con membresía vigente.

**Prueba.** Con una misma cuenta, comparar el acceso personal con el empresarial y una cuenta exclusiva de operador.

**Resultado exigido.** El acceso personal no administra empresas. El empresarial respeta su organización. El operador conserva su ámbito exclusivo.

**Fallo que debe identificar.** El perfil personal opera como empresa.

## A09 · Recuperación y cambio de método

Orden 2 · Q03 · B4 · Integración · [AccountRecoveryTests.cs](../../../../tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Auth/AccountRecoveryTests.cs) · [identidad.md](../../../../docs/features/identidad.md)

**Control permitido.** Recuperación vigente por un método verificado.

**Prueba.** Simular un cambio de correo o teléfono con un método sin verificar y una recuperación ya consumida.

**Resultado exigido.** Se exige la prueba de titularidad prevista. Un método sin validar no sirve para entrar ni desplaza al anterior.

**Fallo que debe identificar.** Un método pendiente reemplaza al vigente.

## A10 · Información al ingresar

Orden 3 · Q03 · B4 · Integración · [LoginCodeEnumerationTests.cs](../../../../tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Auth/LoginCodeEnumerationTests.cs)

**Control permitido.** Ingreso legítimo con respuesta pública uniforme entre cuentas registradas, sin revelar si son de operador ni a qué organización pertenecen.

**Prueba.** Comparar respuestas públicas para cuentas ficticias comunes, de operador y no registradas. Revisar cuotas y alertas de abuso.

**Resultado exigido.** Se conserva el aviso de cuenta inexistente previsto en ADR 0043. Antes de verificar identidad no se revela si alguien es operador ni su organización.

**Fallo que debe identificar.** Se anuncia que una cuenta es de Plataforma.

## A11 · Segundo factor de Plataforma

Orden 2 · Q03 · B4 · Integración · [PlatformTwoFactorTests.cs](../../../../tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Platform/PlatformTwoFactorTests.cs) · [PlatformFactorSecretsTests.cs](../../../../tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Security/PlatformFactorSecretsTests.cs)

**Control permitido.** Segundo factor vigente del operador.

**Prueba.** En una operación que exige el segundo factor, comparar una prueba vigente con otra vencida o incompleta.

**Resultado exigido.** Solo se permite continuar con la verificación exigida. Los secretos de recuperación quedan fuera de registros y respuestas ordinarias.

**Fallo que debe identificar.** Se confirma una operación sin segundo factor vigente.

## A12 · Cierre y suspensión

Orden 2 · Q03 · B4 · Integración · [BrowserSessionAuthorizationTests.cs](../../../../tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Auth/BrowserSessionAuthorizationTests.cs) · [backend-seguridad.md](../../../../docs/architecture/backend-seguridad.md)

**Control permitido.** Sesión vigente de la cuenta activa.

**Prueba.** Abrir dos sesiones sintéticas. Cerrar una y luego suspender la cuenta de prueba.

**Resultado exigido.** El cierre invalida la renovación de esa sesión sin afectar otro dispositivo. La suspensión impide ambos accesos.

**Fallo que debe identificar.** Se renueva la sesión cerrada.

## A13 · Inicio de sesión federado

Orden 2 · Q03 · B4 · Integración · [AccountGoogleProtocolTests.cs](../../../../tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Auth/AccountGoogleProtocolTests.cs) · [backend-seguridad.md](../../../../docs/architecture/backend-seguridad.md)

**Control permitido.** Retorno registrado con correlación válida.

**Prueba.** En el entorno simulado de autenticación, verificar retorno registrado, correlación, PKCE y uso único del código.

**Resultado exigido.** Un retorno ajeno, un subdominio despublicado o una comprobación ausente no reciben sesión ni credenciales.

**Fallo que debe identificar.** Se acepta un retorno fuera del contrato.

## A14 · Cambio de organización

Orden 2 · Q11 · F1 · Navegador · `front/src/tenancy/useSwitchAccess.test.tsx`

**Control permitido.** Respuesta nueva de B tras cambiar de organización.

**Prueba.** Dejar una consulta pendiente en A, pasar a B y completar la respuesta antigua. Revisar el historial y otra pestaña.

**Resultado exigido.** Ni la respuesta tardía ni la navegación atrás vuelven a mostrar datos de A en B. Los borradores mantienen su ámbito.

**Fallo que debe identificar.** Se muestra un dato anterior al cambio.

## A15 · Cookies y solicitudes cruzadas

Orden 3 · Q11 · F1 · Navegador · [ValidateAntiforgeryProblemTests.cs](../../../../tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Api/ValidateAntiforgeryProblemTests.cs) · [backend-seguridad.md](../../../../docs/architecture/backend-seguridad.md)

**Control permitido.** Solicitud de la propia aplicación con protección vigente.

**Prueba.** Revisar los flujos autenticados por cookie y comparar una acción legítima con una solicitud sin la protección antifalsificación requerida.

**Resultado exigido.** La solicitud inválida no cambia estado. Las cookies sensibles son Secure, HttpOnly y exclusivas del host que las emite.

**Fallo que debe identificar.** Una solicitud sin protección modifica el estado.

## A16 · Orígenes y marcos

Orden 3 · Q11 · F1 · Navegador · [SecurityHeadersTests.cs](../../../../tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Hosting/SecurityHeadersTests.cs)

**Control permitido.** Lectura desde un origen expresamente habilitado.

**Prueba.** Verificar los orígenes permitidos para lecturas con credenciales, marcos y recursos externos en respuestas exitosas y errores.

**Resultado exigido.** Solo los orígenes aprobados reciben acceso. Las excepciones de inicio de sesión se limitan al flujo previsto. HTTPS aplica HSTS fuera de desarrollo.

**Fallo que debe identificar.** Un origen no admitido puede leer contenido.
<!-- catálogo -->
