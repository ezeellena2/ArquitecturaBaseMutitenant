# P2 · Proveedores, privacidad y consumo

> Premisas · 🔴 0 · 🟡 0

_Fecha de origen · 2026-12-18_

**Estado:** en curso · OpenRouter con dobles desde el 30/12/2026, en paralelo con Soporte. [Plan maestro](../../plan-maestro.md).

**Spec:** [P2 · contrato y escenarios](spec.md)

Elegir modelo, origen de fondos y privacidad, con gasto controlado por organización. Alcance original · IA-02 · B5/F5 y B6/F6.

## OpenRouter

**Decisión del 30/12/2026.** Como Jira, OpenRouter se configurará en **Plataforma → Configuración → Integraciones → OpenRouter**. El Asistente, Soporte y los demás módulos que necesiten IA usarán esa conexión común. Debe funcionar aunque el Asistente esté apagado o se retire.

Cada organización podrá cargar su propia clave de OpenRouter. En cada uso se comprobarán el titular, la credencial vigente, los permisos, la finalidad y los límites. El consumo de una organización quedará separado del de las demás y del de Plataforma. Si una clave se revoca o se agota un límite, se detendrá esa operación sin recurrir a otra cuenta.

**Clasificación de Soporte · 31/12/2026.** Tanto en el ensayo como en producción paga Plataforma, con su conexión general y dos topes configurables para esta tarea, diario y mensual. La reserva debe caber en ambos. El cambio de día conserva lo consumido y reservado del mes en curso. Si falta un tope, se agotó o no se puede comprobar, Soporte recibe el pedido una vez sin clasificarlo. Nunca usa la clave, el saldo o el cupo de la organización. Los importes del ensayo no fijan los límites de producción. Los dos topes se revisan juntos debajo de Pedidos en la configuración de Soporte, en computadora y celular. Guardarlos exige permiso de configuración de Plataforma y motivo. El evento del operador registra ambos cambios.

**Conexión instalada · 1/1/2027.** La conexión de Plataforma, sus rutas y la clasificación de Soporte están registradas en la aplicación. Nacen sin efecto hasta que un operador carga la clave y los dos topes. El cargo se acredita con la consulta de costo por generación y nunca con el importe de la respuesta. La ruta y los precios máximos van en `Helpdesk:Classification:*`. La clave por organización sigue sin transporte ni consumidor.

Se conservan las conexiones directas y el orden de 318. Los agentes solo tienen autorizada la simulación. Quedan fuera la activación, las claves reales, los gastos y el prepago.

### Primer tramo autorizado

- **Conexión de Plataforma.** Traspaso prepara el estado, la prueba y el guardado con el [contrato de servidor](spec.md#conexión-y-titular), sin red ni claves reales. Tomar como referencia la conexión de Jira de Soporte S2. Probar rotación, permisos, vencimiento y sesión distinta.
- **Titular y consumo.** Avisos prepara la política aislada de selección y revalidación. Probar dos organizaciones y una conexión de Plataforma. Al cambiar una autorización, descartar la entrega y atribuir lo ya consumido al titular original.
- **Contrato y diseño.** El 31/12/2026 se aprobaron los diseños de escritorio y celular de OpenRouter. IA implementa el componente común y la conexión general en Configuración → Integraciones de Plataforma, junto a Jira. Traspaso incorpora la clave opcional debajo de los datos de la organización. Probar con datos ficticios. La persistencia, el registro y los contratos generados requieren el turno compartido. La aprobación no incluye activar conexiones, cargar claves reales ni gastar.

## Forma de trabajo

Tras autorización, contrato primero y luego back y front en paralelo. Seguir las cinco fases de [conducción](../../../../guides/conducir-una-etapa.md) y los dos hitos del maestro. Cada tarea lleva test dirigido y build del repo afectado. Referencias de partida · AssistantUsageService y OrganizationAssistantUsagePage.

## Contrato

**Aceptación T23 · 28/12/2026.** Añadir al ensayo de proveedores una falla de costos mientras el catálogo responde. Comprobar cuota y gasto sin duplicar consumo al recuperar una llamada.

Aplicar el [contrato transversal de identidad por canal](../ia-p1-capacidades/spec-parte-identidad.md) en la tarea «Titular».

Aplicar [un motor de preguntas, varios canales](../../plan-maestro.md#un-motor-de-preguntas-varios-canales). Ver la tarea Salida y el alcance específico de la spec. Se conserva la funcionalidad del área con el panel cerrado o el módulo apagado.

Aplicar el [contrato de la spec](spec.md#contrato-) y el [contrato común](../../plan-maestro.md#contrato-común). En K1 cotejar rutas, cuerpos, errores, cuotas, permisos, versiones y estados del front con OpenAPI. Mantener el comportamiento anterior hasta habilitar la capacidad.

## Tareas

| ID | Responsable | Trabajo y prueba de aceptación | Estado |
|---|---|---|---|
| K0 | Contrato | Contrastar OrganizationAssistantUsageController, AssistantUsagePolicy, AssistantUsageReader, registration.ts y semántica de permisos implícitos. Preservar acceso de configuradores. El nuevo permiso aislado no concede uso del chat. Confirmar tarifas y retención vigentes antes de habilitar un proveedor. | Pendiente |
| K1 | Contrato y diseño | Separar contrato de modelo, transcripción, credencial y fondos. Contrastar AssistantFinanceTests y AssistantUsagePage.test.tsx con corte antes y después de facturar, cambio de titular y devolución única. Aprobar las diferencias de diseño antes de programar la pantalla. | En curso · OpenRouter |
| Uso | Back y front B6/F6 | Modificar Permissions, resources, seed, AssistantUsagePolicy, controlador y registration.ts. Ampliar AssistantUsageAuthorizationTests y las dos UsagePage con Clara, configuración vigente, operador y acceso por URL ajena. | Pendiente |
| Fondos | Back B6 | En AssistantUsageService, lector y persistencia reservar antes de activar nuevos adaptadores. Ampliar AssistantUsageFinanceTests con dos réplicas, mil solicitudes al último saldo, corte, devolución, moneda, conciliación repetida y clave rotada. | Pendiente |
| Proveedor | Back B5 | Probar con dobles la conexión de Soporte sin el Asistente y dos organizaciones con claves y límites distintos. Verificar que revocar una clave no desvíe llamadas ni cargos. En AssistantProviderCatalog e IChatClientFactory comprobar propósito, destino fijo y ruta denegada. | En curso · OpenRouter |
| Privacidad | Back y front B5/F5 | En política de salida y AssistantSettingsEditor probar cambio a estricta a mitad del turno, historial y salida efectiva a cada destino. Bloquear propagación al segundo proveedor. | Pendiente |
| Panel | Front F5/F6 | En ModelSelect y OrganizationAssistantUsagePage y PlatformAssistantUsagePage probar desglose sin doble conteo, fuente y hora, pendiente, saldo desconocido, presupuesto agotado, conflicto y navegación sin permisos. | Pendiente |
| Salida | Política y experiencia | En la política de salida y las vistas de Uso distinguir titular, propósito y fuente de cada paso. Inspeccionar el cuerpo exacto en dobles para título, contexto, audio, herramienta y reintento. Verificar que abrir, quitar o cambiar referencia no consume IA. | Pendiente |
| Titular | Consumo e identidad | Resolver con OpenRouterUsagePolicy antes de la llamada y revalidar antes de entregar. El Asistente vincula cada reserva al titular, propósito, actor y canal resueltos. Bloquear la siguiente llamada si se revoca el acceso. Liquidar solo las ya realizadas y probar que una clave nunca identifica a la persona. | En curso · OpenRouter |
| Cierre | Responsables de área | Actualizar asistente-configuracion, consumo por acceso y operación de claves. Comprobar enlaces, caso «Para probar», manual por acceso y publicación en Mintlify cuando se entregue la funcionalidad. | Pendiente |

## Texto para los chats

**En cada tarea, también al retomarla.** Aplicar [revisión previa y alternativas](../ia-p0-preparacion/spec.md#revisión-previa-por-tarea) para P2. Leer las fichas de las rutas tocadas y vincular la operación con un ejemplo real, su prueba y el control manual que falte. Conservar las decisiones vigentes.

- **Contrato.** «Leé el maestro, ia-p2-proveedores y sus referencias. Confirmá K0 y K1 del tramo autorizado. Detené solo el tramo sin evidencia o decisión, sin ampliar alcance».
- **Back.** «Aplicá el contrato para los permisos, las reservas y los proveedores. Seguí las filas de back y compartidas. Probá denegación y recuperación en la capa dueña. No uses proveedores reales sin permiso».
- **Front.** «Usá el contrato y las guías admin, flujoorg, flujoplat. Cubrí los estados asignados a P2 en ambos anchos, permisos y errores, preservando los tableros aprobados. Probá también la navegación directa.»

## Revisión y cierre

Revisar uso real, entradas hostiles, volumen, reglas y diferencias con la spec. Revisión adversarial de las filas que toquen identidad, permisos, efectos externos, datos o aislamiento. Aplicar [cierre común](../../plan-maestro.md#cierre-y-regresiones). No acreditar un caso pendiente con un doble de proveedor.

## Verificación de la etapa

Comprobar IdCuenta e IdOperador, junto a CtxCosto en las guías ia-identidad-escritorio e ia-identidad-telefono. Verificar la denegación con permisos retirados en el caso de esta etapa.

Sumar CtxCosto en las guías ia-contexto-escritorio y ia-contexto-telefono del Estudio. Probar volver y quitar referencia sin guardar ni perder filtros. Contrastar interfaz, voz y texto con la misma autorización donde corresponda. Distinguir simulación, experiencia en dispositivo y prueba real.

Configurar una cuenta ficticia, simular una prueba facturable y una respuesta tardía, conciliar, entrar como Clara y cambiar a otra organización. Inspeccionar peticiones salientes con dobles en los dos modos.

Usar en el front scripts/test-e2e-real-assistant.mjs, scripts/recorrido-usuario.mjs y scripts/capturar-etapa.mjs. Incorporar antes el mapeo de ia-p2-proveedores a las guías y tableros del inventario, sin asumir que el selector ya admite la clave. Galería a 1440, 390 y 320, con revisión intermedia a 768.

## Relación con otras etapas

OpenRouter de P2 y [318](../../../traspasos/22/plan.md#asistente-conexiones-y-gobierno) comienza ahora en paralelo con Soporte. Ya se integraron el visor 324, los catálogos 320 y KAN-667 para 321. Se mantiene el orden del resto de 318 y 321 en paralelo y luego 317. La conexión común debe poder usarse en Soporte S5 sin depender del Asistente. Los controles de gasto y privacidad de P2 sirven a P3–P6.

## Cambios al contrato

## Para decidir

Queda por decidir la modalidad comercial, incluido cualquier prepago y su administración. Evaluar la provisión manual de subclaves frente a la gestión automatizada. Ambas requieren reservas, conciliación y autorización específica antes de mover fondos.


## 1. Qué es

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Qué resuelve y para quién](../../../../rules/documentacion.md) | Sí | P2-1 · Conexión de Plataforma compartida por Asistente, Soporte y otros módulos. Clave opcional por organización. | JiraConnectionService.cs | Dos organizaciones usan credenciales separadas sin mezclar consumo. |  |
| ★ [Qué queda afuera](../../../../rules/capas-y-flujo.md) | No | Sin activar proveedores reales, cobrar, retirar proveedores directos ni habilitar prepago. La clasificación S5 se prueba solo en simulación. |  |  |  |
| ★ [Qué puede fallar](../../../../rules/result-y-errores.md) | Sí | P2-3 · Detener el intento si falta autorización, configuración, crédito conocido cuando se exige o destino permitido. | AssistantProviderIssuePolicy.cs | Una falla de costos mantiene el catálogo y bloquea la llamada que no puede autorizarse. |  |

## 2. Módulo

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Va en el núcleo o es un módulo](../../../../rules/modulos.md) | Sí | P2-4 · La conexión es del núcleo. Los consumidores se retiran por separado. | JiraConnectionModels.cs | Compilar sin Asistente y mantener la administración de Plataforma. |  |
| ★ [Se quita sin romper nada](../../../../rules/modulos.md) | Sí | P2-5 · Retirar cada módulo elimina sus operaciones, sugerencias y llamadas pendientes. | HelpdeskModule.cs | Al quitar Asistente, Soporte conserva solo sus usos autorizados. |  |
| ★ [A quién necesita y quién lo necesita](../../../../rules/modulos.md) | Sí | P2-6 · Puertos del núcleo para selección y transporte. Sin dependencias entre módulos. | IJiraAccountClient.cs | Un doble atiende dos consumidores sin importar sus implementaciones. |  |
| ☆ [Se prende por organización](../../../../rules/modulos-habilitados.md) | Sí | P2-7 · Comprobar habilitación del consumidor y modalidad de clave por organización. | HelpdeskAccessGuard.cs | Apagar Soporte impide el siguiente intento sin afectar otra organización. |  |
| ☆ [Podría separarse como servicio](../../../../rules/capas-y-flujo.md) | No | Se conserva una conexión interna. Separar otro servicio agregaría transporte sin necesidad. |  |  |  |

## 3. Datos y seguridad

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [De quién es cada dato](../../../../rules/multitenancy.md) | Sí | P2-9 · Separar configuración de Plataforma, clave de organización y consumo del titular. | AssistantUsagePolicy.cs | Un identificador ajeno no selecciona credencial ni revela saldo. |  |
| ★ [Permisos](../../../../rules/permisos.md) | Sí | P2-10 · Administrar con settings.manage o platform.settings.manage en el ámbito correspondiente. Usar requiere permiso del consumidor. | Permissions.cs | Un administrador sin acceso al módulo no puede usarlo y un usuario no puede rotar claves. |  |
| ★ [Base y migración, con dos versiones a la vez](../../../../rules/persistencia-ef.md) | Sí | P2-11 · El esquema espera turno. Agregar lectores compatibles antes de escribir y conservar ajustes directos. | migracion.md | La versión anterior sigue operando con su configuración. |  |
| ★ [Datos personales, exportar, baja de la cuenta y fin de la membresía](../../../../rules/datos-personales.md) | Sí | P2-12 · Proteger el secreto y limitar referencias personales al actor y período necesarios. | HelpdeskAccessGuard.cs | Finalizar la membresía invalida pruebas y usos posteriores, también al reingresar. |  |
| ★ [Auditoría](../../../../rules/auditoria.md) | Sí | P2-13 · Registrar actor, ámbito, propósito, revisión, resultado y motivo sin claves ni contenido. | JiraConnectionService.cs | Un rechazo no revela la clave en auditoría ni en errores. |  |
| ★ [Crecimiento e históricos a diez años](../../../../rules/ciclo-de-vida.md) | Sí | P2-54 · B6 · Crecimiento ilimitado del consumo. Hipótesis de 2 KiB por operación con reserva, comprobante e índices, sin contenido ni adjuntos. Permiso de envío efímero sin filas adicionales · Escala 10 años a 1.000 operaciones diarias, 3,65 millones de operaciones y 6,96 GiB por copia antes de purgas · Operación reservar y conciliar una sola vez por titular e intento, con límites diarios y mensuales UTC · Historia consultar por período y reconstruir totales desde los cargos conciliados · Índices titular, período e identificador de operación, con referencia única de comprobante · Retención H01 y R08, anonimizar la cuenta al darla de baja y conservar los hechos de gasto según política vigente · Aislamiento por titular, organización y permisos revalidados antes de enviar y entregar. Soporte usa exclusivamente Plataforma | OpenRouterUsageService.cs y AssistantUsageFinanceTests.cs | Volumen B6/R08 con 3,65 millones de operaciones, 90 % en una organización y mil solicitudes concurrentes al último saldo. Medir tamaño e índices en PostgreSQL, comprobar consultas acotadas, dos réplicas sin sobregiro ni doble cargo y continuidad de los demás titulares. |  |

## 4. Reglas del negocio

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Validaciones y errores](../../../../rules/validacion.md) | Sí | P2-14 · Validar destino fijo, finalidad, modelo, titular y vigencia. Devolver Result. | AssistantProviderIssuePolicy.cs | Una prueba vencida o de otra sesión no rota la conexión. |  |
| ★ [Dos personas a la vez y no repetir](../../../../rules/concurrencia.md) | Sí | P2-15 · Prueba temporal por sesión y versión, guardado con concurrencia y liquidación única por intento. | JiraConnectionGuard.cs | Dos guardados con la misma prueba no reemplazan dos veces la clave. |  |
| ☆ [Fechas, montos, monedas, teléfonos e identificación fiscal](../../../../rules/fechas-y-zonas.md) | Sí | P2-16 · Fechas UTC y montos Money con moneda ISO. Separar estimación y cargo. | Money.cs | Un dato ausente sigue desconocido y el cargo confirmado sustituye la estimación. |  |
| ☆ [Límites que se cambian en pantalla](../../../../rules/validacion.md) | Sí | P2-17 · Consultar topes del titular. La política respeta configuración vigente sin valores de negocio fijos. | AssistantUsageService.cs | Al agotar un límite no cambia la cuenta de pago. |  |

## 5. Pantallas

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Diseño aprobado](../../../../rules/documentacion.md) | Sí | P2-18 · Diseños de OpenRouter aprobados el 31/12/2026 para Plataforma y Organización. | [Conexión y titular](spec.md#conexión-y-titular) | Contrastar ambos ámbitos a 1440 y 390 con alta, prueba, conexión vigente, renovación, rechazo y conflicto. Verificar descarte ante cambio de sesión o pérdida del permiso. |  |
| ★ [Textos y traducciones](../../../../rules/textos-y-traducciones.md) | Sí | P2-19 · Localizar estados, errores y etiquetas en español e inglés. | Errors.resx | Misma explicación sin credenciales en ambos idiomas. |  |
| ★ [Paginado, búsqueda y filtros](../../../../rules/paginado-y-busqueda.md) | Sí | P2-20 · Reutilizar paginado de Uso para el detalle de consumo autorizado. | AssistantUsageReader.cs | Dos páginas sin repetición ni datos ajenos. |  |
| ★ [Celular y accesibilidad](../../../../rules/tests.md) | Sí | P2-21 · Diseñar foco, lectura de errores y ocultación de la clave en ambos tamaños. | plan-maestro.md | Verificar teclado y móvil sin mostrar el secreto guardado. |  |
| ☆ [Marca](../../../../rules/integrarse-con-lo-comun.md) | No | La configuración interna no crea una superficie de marca propia. |  |  |  |
| ☆ [Inicio](../../../../rules/integrarse-con-lo-comun.md) | No | La operación pertenece a Integraciones y no suma tarjetas de inicio. |  |  |  |
| ☆ [Ver cambios sin recargar](../../../../rules/concurrencia.md) | No | Se comprueba versión al probar y guardar. No se necesita emisión en vivo. |  |  |  |

## 6. Avisos

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Campana y «Para resolver»](../../../../rules/integrarse-con-lo-comun.md) | No | El administrador recibe el resultado en la operación. No hay una tarea de bandeja. |  |  |  |
| ☆ [Correo](../../../../rules/emails.md) | No | No se envían claves ni avisos de esta operación por correo. |  |  |  |
| ☆ [WhatsApp](../../../../rules/integrarse-con-lo-comun.md) | No | La gestión de claves no tiene destinatarios de WhatsApp. |  |  |  |
| ☆ [Recordatorios y demoras](../../../../rules/trabajos-de-fondo.md) | No | No hay recordatorios ni envíos programados. |  |  |  |

## 7. IA

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Preguntar](../../../../rules/capas-y-flujo.md) | Sí | P2-29 · Mantener consultas autorizadas de uso y ayuda. Excluir credenciales y pruebas de conexión. | AssistantUsagePolicy.cs | Una consulta de consumo no devuelve secretos ni cambia configuración. |  |
| ★ [Pedir que lo haga](../../../../rules/capas-y-flujo.md) | No | Configurar, probar y rotar quedan en pantalla por secreto, posible gasto y verificación reciente. |  |  |  |
| ★ [Ícono en la pantalla](../../../../rules/capas-y-flujo.md) | Sí | P2-31 · Solo ayuda de la pantalla autorizada, sin enviar campos sensibles al contexto. | AssistantScreenContextResolver.cs | El contexto nunca incluye una clave ni una prueba temporal. |  |
| ★ [Usarlo desde Claude u otra IA](../../../../rules/integrarse-con-lo-comun.md) | No | No para consultar el estado administrativo, probar, guardar, rotar o conciliar por Claude. Son operaciones reservadas al titular en pantalla por credenciales y costo. Sin vista MCP. |  |  |  |
| ★ [Ayuda](../../../../rules/documentacion.md) | Sí | P2-33 · Explicar en ambos idiomas quién configura, quién usa y qué ocurre si falla. | asistente-configuracion.md | La ayuda distingue uso y administración sin sugerir claves en el chat. |  |
| ★ [MCP](../../../../rules/api-http.md) | No | Sin lectura de claves, prueba, rotación ni conciliación por MCP. La cuota de la integración es independiente. |  |  |  |
| ☆ [Por WhatsApp](../../../../rules/permisos.md) | No | La administración queda en web. Los usos de otros canales conservan su autorización y finalidad propias. |  |  |  |
| ☆ [Reportes](../../../../rules/paginado-y-busqueda.md) | No | No hay informe nuevo. El detalle de gasto mantiene su acceso propio y no exporta secretos. |  |  |  |

## 8. Por detrás

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ☆ [RabbitMQ](../../../../rules/rabbitmq.md) | No | Las pruebas de conexión son sincrónicas y no generan trabajos de cola. |  |  |  |
| ☆ [Hangfire](../../../../rules/trabajos-de-fondo.md) | No | No se crea un trabajo periódico ni sondeo. |  |  |  |
| ☆ [Caché en Redis](../../../../rules/cache.md) | Sí | P2-39 · No conservar claves en caché. Comprobar la vigencia en cada réplica. | AssistantSettingsService.cs | Tras rotar, otra réplica rechaza la revisión anterior. |  |
| ☆ [Cuotas](../../../../rules/cuotas.md) | Sí | P2-40 · Separar cuota de prueba y límite de uso del titular antes de llamar. | AssistantUsageService.cs | Un reintento no elude el límite ni duplica un cargo. |  |
| ☆ [Archivos](../../../../rules/archivos.md) | No | La conexión no admite adjuntos. El consumidor decide qué puede enviar. |  |  |  |
| ☆ [Formularios](../../../../rules/integrarse-con-lo-comun.md) | No | La configuración no crea ni lee formularios. Los usos autorizados conservan su propio acceso. |  |  |  |
| ★ [Paneles de Plataforma, si hay trabajos](../../../../rules/trabajos-de-fondo.md) | No | No hay trabajos nuevos que requieran un panel. |  |  |  |
| ★ [Registros](../../../../rules/logs.md) | Sí | P2-44 · Correlacionar por intento y resultado sin cuerpos, claves ni identificadores de prueba reutilizables. | JiraConnectionService.cs | Revisar que el error simulado no filtre contenido. |  |
| ★ [Volumen y varias copias](../../../../rules/rendimiento.md) | Sí | P2-45 · Coordinar reservas y revisiones entre réplicas sin estado exclusivo de proceso. | AssistantUsageService.cs | Dos réplicas no gastan dos veces el último saldo. |  |

## 9. Código

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Capas](../../../../rules/capas-y-flujo.md) | Sí | P2-46 · Separar servicio de configuración, política de uso y adaptador por puertos. | IJiraConnectionService.cs | Application compila sin transporte ni módulos consumidores. |  |
| ★ [SOLID y responsabilidades](../../../../rules/capas-y-flujo.md) | Sí | P2-47 · Resolver titular antes de consultar la clave. El adaptador no elige pagador. | AssistantModelCompatibilityPolicy.cs | Un error no dispara sustitución automática. |  |
| ★ [Patrones y piezas que ya existen](../../../../rules/duplicacion.md) | Sí | P2-48 · Reusar el patrón de Integraciones de Jira, prueba temporal y guardado auditado. | JiraConnectionGuard.cs | Cambiar de sesión invalida el comprobante. |  |
| ★ [Inyección de dependencias](../../../../rules/capas-y-flujo.md) | Sí | P2-49 · Registrar la conexión fuera de los módulos opcionales al integrar. | DependencyInjection.cs | Resolver con y sin Asistente sin duplicar registros. |  |
| ☆ [Librería antes que código propio](../../../../rules/duplicacion.md) | Sí | P2-50 · Evaluar adaptadores compatibles antes de sumar paquetes. Mantener el destino permitido. | IChatClientFactory.cs | El doble comprueba selección y rechazo antes de cualquier envío. |  |

## 10. Cierre

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Pruebas que pueden fallar](../../../../rules/tests.md) | Sí | P2-51 · Cubrir rotación, revocación durante el turno y dominios separados con dobles. | HelpdeskAccessFixture.cs | Una respuesta tardía se descarta al perder permiso, sin trasladar consumo. |  |
| ★ [Manual y documentación](../../../../rules/documentacion.md) | Sí | P2-52 · Actualizar guía de Integraciones y uso cuando exista funcionalidad visible. | asistente-configuracion.md | Validar enlaces y ejemplo reproducible sin claves reales. |  |
| ★ [Qué se le muestra a Ezequiel](../../../../rules/tests.md) | Sí | P2-53 · Demostrar conexión con dobles y dos organizaciones, una revocada. | plan-maestro.md | Mostrar aislamiento y continuidad de la otra sin consumo externo. |  |
