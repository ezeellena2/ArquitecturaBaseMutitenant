# P2 · Proveedores, privacidad y consumo · Especificación

**Estado:** en curso · contrato inicial de OpenRouter desde el 30/12/2026. El resto sigue propuesto. [Plan](plan.md) · [Plan maestro](../../plan-maestro.md).

## Qué leer ✓

[Configuración](../../../../features/asistente-configuracion.md), [costos y controles](../../ia-empresas/plan.md#costos-de-openrouter-y-proveedores-directos), [matriz original](../../ia-empresas/spec.md) y [318](../../../traspasos/22/spec.md). Aplicar el contrato común del maestro y la [guía de desarrollo](../../../../guides/nuevo-desarrollo.md).

## Qué se construye

Elegir modelo, origen de fondos y privacidad, con gasto controlado por organización.

Ya hay proveedor, clave propia o de Plataforma, topes locales y consumos. AssistantUsagePolicy y la navegación de Uso requieren revisar la dependencia de assistant.configure. Un tope mensual local y los créditos disponibles en el proveedor representan magnitudes diferentes.

## Pantallas ✓

**Identidad por canal.** IdCuenta e IdOperador, junto a CtxCosto, en escritorio y celular. Propuesta pendiente de aprobación.

**Contexto.** CtxCosto. Usar la familia IA-Ctx del [inventario](../../plan-maestro.md#inventario-de-diseño) y sus pares móviles. Propuesta sujeta a revisión visual.

Contrastar T22R-Proveedor y Modelos con [V6D aprobada el 18/12/2026](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/2e88e4f2d5dd5e945f29871ba07db8ff78fbb46a/docs/design/estudio/V6D-IA/README.md) y los circuitos 23–30 de [V6](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/2e88e4f2d5dd5e945f29871ba07db8ff78fbb46a/docs/design/estudio/revision-v6.md). D01 cubre organización, personal, consulta de consumo y vista agregada de operadores. D02 distingue catálogo, calificación por uso y revisión de tarifas. Los valores ilustrativos no fijan precios, límites ni modelos disponibles. Integrar privacidad, destinos, prueba, clave protegida, gasto por canal y motivo, hora y fuente del último dato, tope, reservado, liquidado, estimación, saldo externo desconocido o pendiente. En Solo consumo ocultar configuración, claves, cambios de topes y actualización remota.

Guías de escritorio y teléfono en el [inventario de diseño](../../plan-maestro.md#inventario-de-diseño) · admin, flujoorg, flujoplat.

## Contrato ✓

### Conexión y titular

**[OpenRouter · decisión del 30/12/2026](plan.md#openrouter).** La conexión común pertenece a Plataforma. Los módulos usan un puerto del núcleo y conservan sus propias autorizaciones. La configuración de la clave de una organización solo alcanza a esa organización. Resolver titular y credencial en el servidor y mostrar únicamente su estado. Elegir un modelo no concede acceso a las claves.

Con dobles, retirar el Asistente y comprobar que Soporte conserva la conexión autorizada. En dos organizaciones, revocar una clave entre la selección y la llamada. Verificar que la otra sigue operando, que no se usa la clave de Plataforma como reemplazo y que cada límite y cada consumo quedan en su ámbito. Repetir el control al reintentar.

| Ámbito | Ruta base propuesta | Autorización para administrar |
|---|---|---|
| Plataforma | `/api/platform/settings/integrations/openrouter` | Operador con `platform.settings.manage` |
| Organización | `/api/organization/settings/integrations/openrouter` | Cuenta empresarial activa con `settings.manage`, en la organización y el período de la sesión |

`IOpenRouterConnectionService` de Plataforma sigue el patrón de Jira. Cada método recibe cancelación y devuelve un `Result<T>`. La organización tiene un acceso separado con la misma forma. Nunca aceptar el titular, la organización ni una URL de proveedor en el cuerpo.

| Operación | Entrada | Resultado autorizado |
|---|---|---|
| GET · GetAsync | Sesión vigente | Version, Configured, LastTestedAtUtc, LastTestSucceeded y ChangedAtUtc |
| POST /test · TestAsync | Version, ApiKey | Success, TestedAtUtc y TestId temporal solo si la prueba fue válida |
| PUT · SaveAsync | Version, TestId, Reason | Estado actualizado sin devolver la clave |

Exigir autenticación reciente para probar y guardar. Proteger el secreto. Vincular la prueba al ámbito, actor, sesión y versión, además del período en la organización. Verificar vencimiento y uso único. Si falla la rotación conservar la conexión anterior. Auditar sin claves ni comprobantes. El primer tramo verifica estos contratos con dobles. Las rutas HTTP definitivas y sus lectores esperan el turno de integración.

`OpenRouterUsagePolicy.Resolve(request, current)` devuelve un `Result<OpenRouterUsageBinding>`. El pedido indica finalidad, modelo y opción explícita. El servidor aporta identidad, organización y período cuando corresponda, permisos del consumidor, canal, disponibilidad, titular, revisión y límites. El vínculo guarda las referencias necesarias sin secreto. `Revalidate(binding, current)` devuelve un `Result` antes de usar, reintentar o entregar. La pérdida de acceso impide exponer el resultado. No redirigir el cargo, repetir una llamada de resultado incierto ni sustituir proveedor o clave.

**B5 · Uso reservado.** Para iniciar, exigir cupo y presupuesto libres. Una vez hecha la reserva, el servidor identifica la operación y cada intento con `OpenRouterUsageAttempt`. En cada fase relee el ámbito y la reserva vigente de esa operación. `OpenRouterReservedUsagePolicy.Revalidate` exige el vínculo original completo y cobertura de cuota y presupuesto aunque el saldo libre haya llegado a cero. El vencimiento es exclusivo. Antes de despachar, exigir una reserva sin tomar. Para entregar, incluso en diferido, exigir que la haya tomado ese intento. La apertura debe comprobar la misma conexión que va a usar, con titular, ámbito, identificador, versión y permiso de inferencia vigentes.

Dos intentos pueden pasar la comprobación previa. B6 debe resolver la toma atómica antes de enviar, conservar la atribución original y conciliar una sola vez. Una toma incierta impide repetir el envío. La comprobación de B5 por sí sola no habilita llamadas.

**B6 · Reserva por llamada.** El módulo Asistente puede retirarse. Su servicio de consulta de uso no es el libro de la conexión común. En el núcleo, `IOpenRouterUsageService` usa el vínculo de B5 y el máximo calculado en el servidor para el turno, tarifa y período originales. Cada llamada facturable tiene una operación. El repositorio debe bloquear la operación, el cupo y el presupuesto antes de releerlos. Reservar dos veces la misma operación no consume dos unidades.

Tras abrir la conexión exacta, solo una toma confirmada permite salir de la transacción e iniciar el envío. El vencimiento libera la reserva sin toma. Si hubo toma, incluso sin respuesta, se mantiene el máximo hasta recibir un comprobante definitivo autorizado. La referencia se aplica una sola vez en la cuenta original. El importe confirmado sustituye la reserva aunque la clave se haya rotado. Conciliar no da permiso para entregar. Antes de conectar el servicio faltan el almacenamiento compartido, los lectores de tarifas y comprobantes y la prueba entre réplicas reales.

`IOpenRouterReservedUsageSource` relee el asiento del intento exacto y los permisos vigentes al abrir y entregar, sin tomar ni renovar la reserva. Si la última unidad quedó reservada, ese intento conserva su cobertura. Después de conciliar, solo el cargo acreditado para el mismo intento permite mantener la cobertura de entrega hasta el vencimiento original. No habilita otro envío.

El repositorio local relee la autorización de la tarifa para el intento al reservar, abrir, tomar y entregar. La vigencia incluye el inicio y excluye el fin en UTC. Para conciliar, exige autorización contable y un comprobante definitivo de ese intento que coincida con las condiciones originales de turno, tarifa, período, conexión y máximo. Una rotación posterior no cambia la atribución. Ante una discrepancia se conserva la reserva. Se aplica la [precisión técnica](../../../../decisions/0051-precision-tecnica-de-costos-ia.md) sin redondear a centavos.

**Soporte S5 · 31/12/2026.** Para `helpdesk.classification`, usar solo la conexión general y el presupuesto de clasificación de Plataforma en el período vigente. El origen del pedido sirve para comprobar autorización. Jamás consultar o reservar crédito, clave ni cupo de la organización. Los otros usos conservan sus opciones de titular.

La configuración de Soporte conserva permiso, versión, motivo obligatorio y auditoría. La lectura indica la moneda de Plataforma en `classificationCurrency` aunque aún no se hayan configurado importes. Al editar, un importe omitido o nulo conserva el valor anterior y cero deshabilita la clasificación. `dailyClassificationBudget` y `monthlyClassificationBudget` son importes en la misma moneda, sin valores predeterminados. Si alguno falta, es cero, es incompatible o resulta insuficiente se omite la clasificación. El ensayo no fija los importes de producción.

Usar el día y el mes calendario UTC de Plataforma. Bloquear operación, mes y día en orden estable y reservar el mismo máximo en ambos contadores en una sola transacción. El mes conserva sus pendientes al cambiar de día. Cada operación identifica su fecha original al liberar o conciliar, incluso pasado el cambio de mes. El cargo es único y se refleja en ambos acumulados sin sumarlos entre sí.

`IPlatformClassificationBudget.TryClaimAsync` vincula la organización de origen, el pedido y su autorización al único intento de alta. El pedido fija la operación aunque cambie la autorización. `CanDeliverAsync` comprueba la toma, la autorización y la cobertura originales. Agotar la última unidad al reservarla no invalida esa entrega. Ante rechazo o indisponibilidad, continuar una sola vez sin sugerencia si se mantiene el permiso para recibir el pedido. Probar con `PlatformClassificationBudgetTests` y dos copias simuladas.

### Privacidad y consumo

**Aceptación T23 · 28/12/2026.** Para OpenRouter separar catálogo público, destinos y modelos permitidos de las credenciales. Lectura del gasto real independiente, con su propio error y fecha. El catálogo no espera por el saldo. Probar cuota diaria por pagador, proveedores sin dato, dos réplicas y clave de organización revocada. No mostrar gasto de Plataforma a la organización.

[Identidad por canal](../ia-p1-capacidades/spec-parte-identidad.md). El proveedor de IA procesa un pedido permitido. Tener una API key no autoriza a entrar en la aplicación. Distinguir gasto de organización, clave propia y operación exclusiva de Plataforma. Si se retira el permiso durante una respuesta cobrada, descartarla y conciliar el cargo técnico una sola vez. Una lectura MCP directa con modelo del cliente consume su cuota técnica, sin inferencia propia por defecto. Restringir el detalle de actividad a la persona o administrador habilitado.

**Coordinación de canales.** En Solo consumo abrir la vista de diciembre y preguntar por el canal de mayor gasto. Responder con datos permitidos del período. Rechazar el cambio de tope incluso por voz. El operador ve solo su agregado. Tratar filtros y títulos como contenido potencialmente sensible. Aplicar privacidad antes de formar el mensaje y de resumir. Si un modo impide la salida, mostrar el dato localmente o pedir reformular. Un paso con saldo incierto bloquea las siguientes llamadas facturables, preserva el trabajo manual y evita redoblar reservas.

Conservar GET y PUT de assistant/settings, checks y seguimiento por requestId del anexo. GET assistant/usage y detalle por acceso, período y página. POST assistant/usage/refresh solo con permiso de administración, idempotente y limitado. El DTO de gasto excluye textos, credenciales y referencias reutilizables.

La política resuelve titular, canal, propósito, proveedor, modelo/versionado, destino permitido, modalidad de privacidad y origen de pago. Clave de inferencia propia o administrada por Plataforma, separada de gestión. Una modalidad por organización cubre todas sus empresas. Recomendación conversacional con consentimiento y campos aprobados por destino. Estricta entrega al modelo solo pregunta y estructura autorizada. Aplicar a respuestas, resúmenes, títulos, errores, reintentos e historial.

**Separación de permisos.** Reutilizar `/api/organization/assistant/usage` y `/api/platform/assistant/usage`. Devolver período, moneda, consumo, reservado, pendiente, fuente, última actualización y tope. Un dato ausente se informa como desconocido. Probar que el acceso de solo consumo tampoco permite entrar por URL a ajustes o refrescar la cuenta del proveedor. La prueba de clave debe responder compatibilidad por propósito sin devolver su valor.

### Compatibilidad por propósito

En la ficha del adaptador indicar si admite chat, herramientas tipadas, entrada de audio, transcripción separada, respuesta hablada opcional y modelo local. Validar cada combinación con preguntas, repreguntas, ambigüedad, límites y errores antes de ofrecerla en un canal. No exigir al proveedor de chat que sea también el de voz. Someter cada destino a la misma política. Si falta una capacidad, ofrecer texto o la tarea manual e indicar la limitación. Incluir el costo de audio y de cada invocación del agente, sin duplicar cargos por entrega.

## Datos ✓

Extender AssistantBudgetMonth y libro de consumo. Identificar titular, turno, propósito, intento, clave/versionado, moneda ISO, tarifa, reserva, importe técnico y referencia. Proteger secretos, rotar sin perder trazabilidad y separar cuenta de operador. Usar Money y decimal. Paginación y agregados por período. Nunca sumar liquidación a su estimación.

## Pasos ✓

1. Conservar Anthropic y el circuito de voz. Incorporar primero chat OpenAI y después Gemini en 318. Para la conexión común de OpenRouter exigir destino fijo y lista explícita de rutas y modelos compatibles. Probar capacidades, herramientas, límites, audio y privacidad por combinación. Sin sustitución silenciosa de proveedor, clave o modelo.
2. Mantener cuenta propia de organización o Plataforma. Solo si se aprueba el prepago de Plataforma, evaluar una clave separada por organización y mantener desactivada la recarga automática. No mostrar el saldo común como saldo individual. Si no puede verificarse la política o el crédito, bloquear ese modo y mostrar el motivo.
3. Antes de llamar reservar atómicamente el máximo por titular y, si se autorizara prepago compartido, también contra disponibilidad global. Si hay bases distintas, asegurar ambas reservas por la misma operación y compensar reservas huérfanas antes de reusar saldo. Salir de transacción antes de llamar. Liquidar una vez, mantener incierto ante corte y conciliar por referencia. Contemplar caché, herramientas facturadas, reintentos, devoluciones y errores cobrados.
4. Clara ve consumo y topes sin tocar configuración. El operador ve su agregado con permiso individual. La llamada directa a /mcp usa cuota de integración. Solo se registra inferencia propia cuando el sistema realmente invoca un modelo.

## Acciones del asistente ✓

| Operación y ruta | Acceso, dueño, módulo y permiso | Acción del asistente y confirmación | Lectura interna y reporte | MCP externo | Prueba y tarea |
|---|---|---|---|---|---|
| Configurar y probar proveedor | Para OpenRouter, settings.manage o platform.settings.manage en su ámbito | Pantalla y confirmación de prueba facturable | Sin reporte de claves | Prohibido | Proveedor · rotación |
| Consultar uso y detalle | assistant.configure o assistant.usage.read propuesto, platform.assistant.read separado | Solo lectura de pantalla | Agregado restringido, sin texto libre | Sin exposición | Uso · acceso directo |
| Refrescar o conciliar | Configurador o servicio con titular resuelto | Confirmar actualización, sin recarga | Movimiento técnico interno | Sin exposición | Fondos · duplicado |
| Aplicar política al turno | Usuario habilitado y destino aprobado | Consentimiento administrativo | Detalle mínimo según modo | P5/P6 aplican restricción | Privacidad · inspeccionar salida |
| Explicar consumo visible | Solo consumo o administración del ámbito | Consulta sin cambio de tope | Agregado permitido y fuente | Sin claves ni exportación implícita | Salida · Cambio de permiso durante resumen |
| Vincular gasto al turno | Titular de pago y consulta de gasto según permiso propio | Sin edición por ver consumo | Período y agregado del ámbito | No revelar usuario o saldo al cliente | Titular · Revocación después de facturar |

## Qué verificar al arrancar ✓

Contrastar OrganizationAssistantUsageController, AssistantUsagePolicy, AssistantUsageReader, registration.ts y semántica de permisos implícitos. Preservar acceso de configuradores. El nuevo permiso aislado no concede uso del chat. Confirmar tarifas y retención vigentes antes de habilitar un proveedor.

## Decisiones tomadas

Privacidad única para la organización, consulta de gasto independiente y [conexión común de OpenRouter con opción de clave propia](plan.md#openrouter). La modalidad comercial sigue en [Para decidir](plan.md#para-decidir).

## Fuera de esta etapa

Facturar o revender créditos, recargar automáticamente, mover fondos reales en pruebas o garantizar un saldo externo que el proveedor no informa.

## Cómo se cierra ✓

Configurar una cuenta ficticia, simular una prueba facturable y una respuesta tardía, conciliar, entrar como Clara y cambiar a otra organización. Inspeccionar peticiones salientes con dobles en los dos modos. Aplicar los controles de regresión del maestro y trasladar a documentación vigente únicamente lo comprobado.

## Requisitos previos

Ver [orden y dependencias de 318 y P2](plan.md#relación-con-otras-etapas).
