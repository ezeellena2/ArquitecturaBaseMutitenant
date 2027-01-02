# Módulos y suscripciones · plan por entregas

> Premisas · 🔴 0 · 🟡 0

_Fecha de origen · 2026-12-16_

**Estado:** en curso · entrega 1 integrada · entrega 2 pendiente · 28/12/2026.

**Quién:** lo programa Codex, esta entrega y las que siguen. Lo revisa quien escribió el plan, contra la especificación y la [condición de cierre](../../guides/condicion-de-cierre.md). Para cada entrega pendiente esperar el sí de Ezequiel en el corte del 3/1 y el turno que avise el coordinador. B13 ya tiene autorización del 31/12/2026 solo para corte técnico temporal o mantenimiento.

**Spec:** [Módulos y suscripciones](spec.md) · [Detalle de tareas](spec-parte-tareas.md) · [Casos](spec-parte-casos.md) · [Canales y preguntas](spec-parte-canales.md) · [Datos y contrato, entregas 2 a 5](spec-parte-datos-y-contrato.md) · [Invariantes](spec-parte-invariantes.md) · [Pasos y verificar](spec-parte-pasos-y-verificar.md) · [Cómo se cierra](spec-parte-cierre.md).

[ADR 0069](../../decisions/0069-modulos-y-suscripciones.md) · [Diseño](diseno.md) · [Hoja de ruta](../plan-de-desarrollo.md)

## Las entregas

| Entrega | Qué puede hacer la gente al terminar | Arranca con |
|---|---|---|
| **1 · Ver y pedir** | La organización ve sus módulos y pide uno. Plataforma decide | Integrada en #262 y front #105 |
| **2 · Prueba, precios y topes** | Probar gratis, ver cuánto sale y qué límite rige, y enterarse antes de que un módulo se termine | En marcha por partes independientes. Coordinar base y catálogo. B12 espera el historial de Avisos |
| **3 · WhatsApp apagado y de vuelta** | Retomar tras un corte técnico o mantenimiento, sin duplicar respuestas | Autorizado el 31/12/2026 solo B13 para la pausa técnica. B14, B15 y F12 siguen pendientes |
| **4 · Mercado Pago en Prueba** | Suscribirse, cambiar la tarjeta y darse de baja, sin plata real | Entrega 2 en `main`. K2, con la cuenta de prueba |
| **5 · Exportar y borrar** | Llevarse los datos de un módulo apagado | La decisión de KAN-573 |

Cada una es un PR del back, con su migración, y otro del front. Entran seguidos: el front lee del back los permisos y las rutas. Si se habilitan ambas, la 2 y la 3 pueden avanzar a la par. Rehacer la segunda migración sobre la primera integrada.

## Forma de trabajo

Contrato primero (K1). Después, back y front a la par, con la prueba dirigida de cada fila. **R** marca lo que la revisión del final mira con lupa: permisos, aislamiento, el derecho de uso y la plata. Cada commit que toca `src/` trae su prueba y su página del manual, o la línea `QA-interno: <motivo>`.

**Vale para todas las tareas:**

- **«Copia de» es la forma, no el bloque.** Cien tokens iguales rompen `DuplicateCodeTests` y su par del front. Lo que la bandeja y la decisión comparten con Recuperaciones se saca antes a una pieza común.
- **Los ejemplos** de cada respuesta y de cada error los graba la prueba de quien hace la ruta, en `docs/contracts/examples/modules.json`. F1 los valida.
- **Registros.** Lo que dice la [spec](spec.md#datos-), en cada método de un servicio nuevo.
- **Una tabla nueva** lleva su `GRANT` a `mt_app` y deja en verde `RuntimeRoleTableGrantsTests`, además de las listas que nombra cada tarea. Una carpeta nueva del back, su `AGENTS.md`, su `CLAUDE.md` y su fila en `arbol.md`. Ninguna línea base sube.
- **Un resumen arriba** de cada clase nueva y de cada archivo del front con lógica. Una o dos líneas: para qué existe y por qué.

## Entrega 1 · Ver y pedir

El contrato y los datos están en la [spec](spec.md#contrato-), y los casos VP-01 a VP-14, en [su parte](spec-parte-casos.md).

### Back

Se conservan el [detalle técnico](spec-parte-tareas.md#back) y las [condiciones por canal](spec-parte-canales.md). Reusar el escritor de derechos y el catálogo instalados. La entrega 1 no habilita cobros.

| Tarea | Prueba |
|---|---|
| K0 · Lo que entró antes | [Dependencias integradas](spec-parte-tareas.md#antes-de-separar-back-y-front) |
| K1 · R · Contrato y permisos | [Permisos separados](spec-parte-tareas.md#antes-de-separar-back-y-front) |
| B1 · Los textos los trae el módulo | [Textos por idioma](spec-parte-tareas.md#back) |
| B2 · R · Un solo escritor del derecho | [Vigencia por vía](spec-parte-tareas.md#back) |
| B3 · Qué se ofrece | [Oferta retirada](spec-parte-tareas.md#back) |
| B4 · R · Consultar, pedir y cancelar | [Pedido simultáneo](spec-parte-tareas.md#back) |
| B5 · R · Bandeja y decisión | [Resolución concurrente](spec-parte-tareas.md#back) |
| B6 · R · La ficha | [Dos vías activas](spec-parte-tareas.md#back) |
| B7 · R · Correo, campana y pendientes | [Destinatarios vigentes](spec-parte-tareas.md#back) |
| B8 · R · Canales | [Canal deshabilitado](spec-parte-tareas.md#back) |

### Front

Reusar las [pantallas y sus pruebas](spec-parte-tareas.md#front) de organización y Plataforma.

| Tarea | Prueba |
|---|---|
| F1 · Contrato | [Contrato generado](spec-parte-tareas.md#front) |
| F2 · R · Módulos | [Lista accesible](spec-parte-tareas.md#front) |
| F3 · R · Pedir y cancelar | [Confirmación repetida](spec-parte-tareas.md#front) |
| F4 · Catálogo | [Oferta actualizada](spec-parte-tareas.md#front) |
| F5 · R · Pedidos | [Decisión simultánea](spec-parte-tareas.md#front) |
| F6 · R · La ficha | [Historia de accesos](spec-parte-tareas.md#front) |

### Quién responde por cada caso

| Caso | Tareas responsables |
|---|---|
| [VP-01](spec-parte-casos.md#aceptación-de-contrato) | B4, B7, F3 |
| [VP-02](spec-parte-casos.md#aceptación-de-contrato) | B4, B5, B6, F5 |
| [VP-03](spec-parte-casos.md#aceptación-de-contrato) | B2, B4, B6, F6 |
| [VP-04](spec-parte-casos.md#aceptación-de-contrato) | B6, F6 |
| [VP-05](spec-parte-casos.md#aceptación-de-contrato) | B3, B4, B5, F2 |
| [VP-06](spec-parte-casos.md#aceptación-de-contrato) | K1, B4, B5, F2, F3 |
| [VP-07](spec-parte-casos.md#aceptación-de-contrato) | B5, B6, F5 |
| [VP-08](spec-parte-casos.md#aceptación-de-contrato) | B5 |
| [VP-09](spec-parte-casos.md#aceptación-de-contrato) | B2 |
| [VP-10](spec-parte-casos.md#aceptación-de-contrato) | B1, B3, B8 |
| [VP-11](spec-parte-casos.md#aceptación-de-contrato) | B8 |
| [VP-12](spec-parte-casos.md#aceptación-de-contrato) | B7 |
| [VP-13](spec-parte-casos.md#aceptación-de-contrato) | B4, B5, F3 |
| [VP-14](spec-parte-casos.md#aceptación-de-contrato) | B5, B8, F5 |

## Entrega 2 · Prueba, precios y topes

**Primer tramo de B11.** En `34947e146`, `ModuleLimitResolver` solo lee el máximo de Plataforma e ignora la organización tanto en `ResolveAsync` como en `ResolveManyAsync`. Probar por separado `ModuleLimitPolicy` con lecturas simuladas de la misma clave y organización. Luego conectar ambos caminos con la misma regla. Con excepción 800, plan 500 y máximo 2.000, vencer la excepción debe devolver 500. Si baja el máximo a 350, ambos caminos devuelven 350.

**Antes de ampliar canales.** `OrganizationModuleReadSource` ya publica `org_modules@1`. Actualizar descripción, ayuda, contrato y ejemplos junto con la versión 2. Conservar la lectura anterior durante la convivencia. Medir espacio del catálogo con `AssistantTurnRoomTests` y coordinar la selección de herramientas con IA. Respetar [la matriz](spec-parte-canales.md) y [los cuatro hechos de la entrega](spec-parte-invariantes.md#avisos). Sin proveedor real ni cobro.

Contrato y tablas, en [datos y contrato](spec-parte-datos-y-contrato.md). Un plazo entra a Configuración con lo que lo usa: acá, los días de prueba y los de aviso de precio.

| Tarea | Qué hace | Prueba |
|---|---|---|
| B9 · R · Precios y plazos | `ModulePrices`, que nunca se edita, P02 y P04, con los topes incluidos. P16 y P17 fijan los plazos. Toda vigencia empieza a las 00:00 de Buenos Aires. Sellar el instante y el preaviso sin cambiar la cobertura pagada | Fecha y moneda, dos precios futuros, uno repetido y uno que se intenta cambiar. Un plazo se lee sin poder guardarlo, y lo prometido no cambia |
| B10 · R · Prueba gratis | O01 anticipa el último día. O05 confirma y conserva la promesa en `ModuleTrials` y `SelfTrial`. Uso inmediato y días completos en la zona de la organización. Al vencer, un mensaje con entrega diferida avisa. El corte lo hace el reloj, no el mensaje. «Apagar», en la ficha, termina también la prueba | Dos personas a la vez: una prueba. Una cortesía de Plataforma no la gasta. Con RabbitMQ caído se corta igual |
| B11 · R · Topes | `ModuleLimitResolver` mira la excepción, el plan y el máximo. P13 a P15. Cada módulo dice qué topes se muestran, con nombre y unidad | Excepción vencida, máximo que baja, dos últimas reservas a la vez y Redis cortado en una copia |
| B12 · Avisos y canales | `ModuleTrialEnded`, `ModulePriceChanging` y los dos de P4, `ModuleAccessEnding` y `ModuleAccessEnded`, con el mismo mensaje diferido. `org_modules@2` con precio y topes, las acciones de la ficha y, para Plataforma, a quién se le termina pronto. La marca «Se puede pedir» se separa de la oferta | Las preguntas 1 y 9 con precio. Sin importes de cobros. El aviso de precio con cientos de organizaciones |
| F8 · Módulos con precio y prueba | Precio en hora de Buenos Aires, topes y «Probar gratis» con último día incluido antes y después de aceptar | Prueba ya usada, precio que viene y módulo sin precio |
| F9 · Ficha y precio nuevo | `MS-Ficha` y `MS-Precio` con zona de vigencia y fecha mínima del servidor | No se edita, y la ayuda se lee con teclado y con el dedo |
| F10 · Topes de una organización | La vista «Topes» de la ficha | Motivo, vencimiento, 409 y valor que rige |
| F11 · Plazos | Dos plazos en Configuración de Plataforma | Mínimos, máximos y lo prometido que no cambia |

**Dependencias.** Reservar solo los plazos de P16 y P17 en `MS-Configuracion`. Para cambiar `PlatformSettings` acordar turno con el panel de trabajos, Marca y Soporte. B12 puede probar las reglas con dobles. Para registrar una vez cada hecho por período en la misma transacción necesita N1 B3 y B4. B5, B6 y B8 cubren lectura autorizada, campana y señal, B9 el plazo y B10 la consulta del historial. Reusar ese historial.

### Cómo arrancar cada parte

Avanzar por partes independientes. La conexión con los datos espera su turno de base.

**Back.** Confirmar B9–B12 con el contrato vigente y reservar el turno de base. Reusar `TenantFeatureWriter` y las políticas de oferta. Probar con dos réplicas, cambio de permiso entre consulta y escritura, otra organización y reentrega.

**Front.** Verificar primero las piezas aprobadas de F8 y F9 con dobles. Al recibir el pase de contrato, regenerar tipos y conectar F8–F11. Contrastar `ModulesPage.tsx`, `CatalogPage.tsx` y `OrganizationModulesTab.tsx` con los tableros en escritorio y celular. Verificar teclado, versiones anteriores y plazos solo de lectura.

## Entrega 3 · WhatsApp apagado y de vuelta

[Tareas, pruebas y condiciones de inicio](spec-parte-tareas.md#entrega-3--whatsapp-apagado-y-de-vuelta).

| Tarea | Prueba |
|---|---|
| B13 · R · Apagado de emergencia | [Corte y reanudación](spec-parte-tareas.md#entrega-3--whatsapp-apagado-y-de-vuelta) · `WhatsAppInboundPauseTests` verifica orden por conversación entre copias y revalidación al despachar |
| B14 · R · Desde cuándo estuvo apagado | [Último derecho](spec-parte-tareas.md#entrega-3--whatsapp-apagado-y-de-vuelta) |
| B15 · R · Lo que quedó esperando | [Recepción única](spec-parte-tareas.md#entrega-3--whatsapp-apagado-y-de-vuelta) |
| F12 · Reactivar y pendientes | [Pendientes al volver](spec-parte-tareas.md#entrega-3--whatsapp-apagado-y-de-vuelta) |

## Entrega 4 · Mercado Pago en Prueba

[Tareas, pruebas y condiciones de inicio](spec-parte-tareas.md#entrega-4--mercado-pago-en-prueba).

| Tarea | Prueba |
|---|---|
| K2 · Calificar el proveedor | [Proveedor simulado](spec-parte-tareas.md#entrega-4--mercado-pago-en-prueba) |
| B16 · R · Conexión | [Rotación de claves](spec-parte-tareas.md#entrega-4--mercado-pago-en-prueba) |
| B17 · R · Alta, tarjeta y baja | [Doble alta](spec-parte-tareas.md#entrega-4--mercado-pago-en-prueba) |
| B18 · R · Aviso firmado | [Firma inválida](spec-parte-tareas.md#entrega-4--mercado-pago-en-prueba) |
| B19 · R · Conciliar | [Reconciliación repetida](spec-parte-tareas.md#entrega-4--mercado-pago-en-prueba) |
| B20 · Avisos | [Aviso único](spec-parte-tareas.md#entrega-4--mercado-pago-en-prueba) |
| F13 · R · Suscribirme, tarjeta y baja | [Regreso manipulado](spec-parte-tareas.md#entrega-4--mercado-pago-en-prueba) |
| F14 · Suscripciones y cobros | [Cobro repetido](spec-parte-tareas.md#entrega-4--mercado-pago-en-prueba) |
| F15 · Conexión y plazos | [Conexión de prueba](spec-parte-tareas.md#entrega-4--mercado-pago-en-prueba) |

## Entrega 5 · Exportar y borrar

[Tareas, pruebas y condiciones de inicio](spec-parte-tareas.md#entrega-5--exportar-y-borrar).

| Tarea | Prueba |
|---|---|
| B21 · R · Exportar | [Solicitante autorizado](spec-parte-tareas.md#entrega-5--exportar-y-borrar) |
| B22 · R · Guardar y borrar | [Baja interrumpida](spec-parte-tareas.md#entrega-5--exportar-y-borrar) |
| F16 · Exportar | [Archivo fallido](spec-parte-tareas.md#entrega-5--exportar-y-borrar) |

## Revisión y cierre

Aplicar [las reglas de cierre](spec-parte-cierre.md) y la [revisión de aislamiento, derechos y canales](spec-parte-tareas.md#revisión-y-cierre-de-la-entrega-1). Conservar MS-10 como exclusión de la mudanza de base mientras siga frenada. Verificar las tareas y premisas de la entrega con código y resultados reales. No cerrar el plan entero con una entrega parcial.

## Verificación de la entrega 1

[Recorrido y controles que se deben conservar](spec-parte-tareas.md#verificación-de-la-entrega-1).

## Relación con las otras áreas

Módulos les deja:

- **A Soporte y Automatizaciones,** cómo se vende un módulo: [los cuatro puntos](spec.md#qué-trae-un-módulo-para-poder-venderse).
- **A Notificaciones,** los [diez hechos con su identidad](spec-parte-invariantes.md#avisos), y la lista de destinatarios por permiso.

## Cambios al contrato

[Decisiones y compatibilidad de la primera entrega](spec-parte-tareas.md#cambios-al-contrato-de-la-entrega-1).

## Para decidir

Lo de la entrega 1 está [decidido](spec.md#qué-está-decidido). Decisiones por entrega:

1. **Entrega 3 · Resuelta el 31/12/2026.** Retomar en orden por conversación, sin duplicar respuestas. Aplicar la [decisión 2](../almacenamiento/10-almacenamiento-hibrido/inventario.md#decisiones-de-producto) también en mantenimiento. La baja del módulo por organización sigue aparte.
2. **Antes de la 4 · ¿Qué pasa con el cobro de una organización suspendida?** Mi recomendación está en [esa entrega](spec-parte-tareas.md#entrega-4--mercado-pago-en-prueba).
3. **Antes de la 5 · ¿Cuánto se guardan los datos de un módulo apagado?** KAN-573.

Las premisas siguientes corresponden a B9–B12 y F8–F11. Las tareas de las demás entregas conservan su alcance y se revisan al retomarlas.

## 1. Qué es

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Qué resuelve y para quién](../../rules/documentacion.md) | Sí | F8-vista · Mostrar precio, prueba y topes | `ModulesPage.tsx` | Administrador y lector ven opciones distintas |  |
| ★ [Qué queda afuera](../../rules/capas-y-flujo.md) | No | Cobro en entrega 4. Exportación en 5 |  |  |  |
| ★ [Qué puede fallar](../../rules/result-y-errores.md) | Sí | B10-corte · Calcular vigencia con reloj | `TenantFeature.cs` | Sin cola vence igualmente |  |

## 2. Módulo

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Va en el núcleo o es un módulo](../../rules/modulos.md) | Sí | B10-nucleo · Reusar derechos centrales | `TenantFeatureWriter.cs` | La prueba no sustituye otra vía |  |
| ★ [Se quita sin romper nada](../../rules/modulos.md) | Sí | B11-retiro · Usar aportes instalados | `IModuleLimitContributor.cs` | Apagar o quitar elimina sus claves y sus acciones en Claude y el Asistente |  |
| ★ [A quién necesita y quién lo necesita](../../rules/modulos.md) | Sí | B9-cruce · Coordinar PlatformSettings | `PlatformSettingsService.cs` | Migración sobre la última integrada |  |
| ☆ [Se prende por organización](../../rules/modulos-habilitados.md) | Sí | B10-acceso · Verificar oferta y organización | `OrganizationModuleStatePolicy.cs` | Retirar oferta impide probar |  |
| ☆ [Podría separarse como servicio](../../rules/capas-y-flujo.md) | No | La escritura del derecho exige transacción local |  |  |  |

## 3. Datos y seguridad

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [De quién es cada dato](../../rules/multitenancy.md) | Sí | B11-aislar · Separar precios globales y excepciones privadas | `ModuleOfferConfiguration.cs` | Otra organización no obtiene la excepción |  |
| ★ [Permisos](../../rules/permisos.md) | Sí | B10-permiso · Exigir modules.manage | `OrganizationModulesController.cs` | Solo lectura no inicia O05 |  |
| ★ [Base y migración, con dos versiones a la vez](../../rules/persistencia-ef.md) | Sí | B9-version · Agregar antes de escribir | `ModuleOffer.cs` | La versión anterior sigue leyendo ofertas |  |
| ★ [Datos personales, exportar, baja de la cuenta y fin de la membresía](../../rules/datos-personales.md) | Sí | B10-baja · Revisar autor y destinatarios al salir | `IMemberReader.cs` | Salir no restablece la prueba ni deja avisos personales |  |
| ★ [Auditoría](../../rules/auditoria.md) | Sí | B11-audit · Registrar motivo y cambio | `PlatformSettingsAuditWriter.cs` | Auditoría distingue operador y organización |  |
| ★ [Crecimiento e históricos a diez años](../../rules/ciclo-de-vida.md) | Sí | B9-historia · Crecimiento ilimitado, 250 bytes por derecho, prueba o excepción y 1 KiB por precio, período o cobro con índices. Limitado en `TenantFeatures`, `ModuleTrials` y `TenantLimitOverrides` (una fila por organización y módulo o tope, para siempre) y en una exportación vigente por módulo. Ilimitado en `ModulePrices`, `SubscriptionPeriods`, `SubscriptionCharges`, `PaymentOperations`, `PaymentWebhookInbox` y los ciclos de `ModuleDataRetentions`. B13 no agrega filas, solo cinco columnas nulas · Escala hipótesis de 10.000 organizaciones con 3 módulos pagos durante diez años, 3,6 M de períodos y hasta 5,4 M de cobros con reintentos, a 1 KiB con índices unos 9 GiB. Bandeja a 3 avisos por cobro, cerca de 135.000 filas vivas con 30 días. 1 M de pruebas de 250 bytes con 100.000 organizaciones y 10 módulos. Precios, 6.000 con 50 módulos y uno por mes. Auditoría de precios y excepciones, diez mil eventos diarios de 2 KiB, unos 70 GiB · Operación estado y precio vigentes por clave, sin leer la historia. Cada vencimiento es un mensaje diferido, sin sondeo · Historia precios, períodos y cobros inmutables. El contrato guarda la revisión aceptada y el fin cubierto en su fila, así el derecho no se reconstruye · Índices (FeatureKey, StartsAtUtc), (TenantId, FeatureKey), (SubscriptionId, PeriodStartUtc), (TenantId, ChargedAtUtc) y (Status, NextAttemptAtUtc) · Retención precios, pruebas, contratos y cobros se conservan como evidencia comercial. La bandeja procesada se purga a los 30 días. El borrado de un módulo apagado va por lotes, apagado de entrada, y nunca alcanza comprobantes · Aislamiento lo comercial es central y se lee con la organización del contexto. Exportación y avance del borrado van con RLS forzada, por turnos para que una organización grande no demore a otra | `ModulePriceReader.cs` | Volumen 5.000 precios de un módulo y 20.000 organizaciones con excepción, dos lecturas por índice sin recorrer la serie. En la 4, 100.000 cobros de una organización con página estable. En la 5, borrado de 10.000 respuestas de una organización por lotes, con una vecina que avanza a la par. Medir bytes reales al crear cada tabla |  |

## 4. Reglas del negocio

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Validaciones y errores](../../rules/validacion.md) | Sí | B10-error · Validar uso anterior | `ModuleRequestErrors.cs` | Segundo intento distinto devuelve 409 |  |
| ★ [Dos personas a la vez y no repetir](../../rules/concurrencia.md) | Sí | B10-carrera · Asegurar unicidad y recibo | `OrganizationModuleWriter.cs` | Dos réplicas otorgan una prueba |  |
| ☆ [Fechas, montos, monedas, teléfonos e identificación fiscal](../../rules/fechas-y-zonas.md) | Sí | B9-moneda · Usar ARS y vigencia civil | `Money.cs` | Cambio de día sin adelantar precio |  |
| ☆ [Límites que se cambian en pantalla](../../rules/validacion.md) | Sí | F11-plazos · Configurar ambos plazos | `PlatformSettingsController.cs` | Cambiar mañana conserva lo prometido |  |

## 5. Pantallas

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Diseño aprobado](../../rules/documentacion.md) | Sí | F9-diseno · Cotejar ficha y precio | `diseno.md` | Comparar MS-Ficha y MS-Precio |  |
| ★ [Textos y traducciones](../../rules/textos-y-traducciones.md) | Sí | F8-texto · Localizar precio y estado | `ModulesPage.tsx` | Importe y período en ambos idiomas |  |
| ★ [Paginado, búsqueda y filtros](../../rules/paginado-y-busqueda.md) | Sí | B9-lista · Paginar precios de P02 | `PlatformModulesController.cs` | Orden estable sin repeticiones |  |
| ★ [Celular y accesibilidad](../../rules/tests.md) | Sí | F10-movil · Probar ficha angosta | `OrganizationModulesTab.test.tsx` | Teclado y 320 px sin recorte |  |
| ☆ [Marca](../../rules/integrarse-con-lo-comun.md) | Sí | F8-marca · Mantener estilos aprobados | `ModulesPage.tsx` | Cambiar organización no arrastra estilos |  |
| ☆ [Inicio](../../rules/integrarse-con-lo-comun.md) | No | La entrega no agrega tarjeta al inicio |  |  |  |
| ☆ [Ver cambios sin recargar](../../rules/concurrencia.md) | No | No se definió un flujo en vivo nuevo para precios |  |  |  |

## 6. Avisos

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Campana y «Para resolver»](../../rules/integrarse-con-lo-comun.md) | No | Se conserva la campana de pedidos. P4 usa correo |  |  |  |
| ☆ [Correo](../../rules/emails.md) | Sí | B12-correo · Revisar vigencia y destinatarios | `ModuleRequestNotifier.cs` | Otra vía vigente impide avisar corte |  |
| ☆ [WhatsApp](../../rules/integrarse-con-lo-comun.md) | Sí | B12-plantillas · Aplicar matriz de avisos | `spec-parte-invariantes.md` | Prueba y precio con plantilla habilitada. P4 solo correo |  |
| ☆ [Recordatorios y demoras](../../rules/trabajos-de-fondo.md) | Sí | B12-demora · Programar vencimientos por hecho | `IOutbox.cs` | Reprogramar evita aviso obsoleto |  |

## 7. IA

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Preguntar](../../rules/capas-y-flujo.md) | Sí | B12-leer · Ampliar org_modules a v2 | `OrganizationModuleReadSource.cs` | Preguntas 1 y 9 distinguen precio y cobro |  |
| ★ [Pedir que lo haga](../../rules/capas-y-flujo.md) | Sí | B12-accion · Derivar prueba y cambios a pantalla | `ModuleActionSource.cs` | O05 nunca ejecuta por chat |  |
| ★ [Ícono en la pantalla](../../rules/capas-y-flujo.md) | Sí | B12-contexto · Respetar ficha activa | `ModuleScreenSource.cs` | Cambiar ámbito descarta el contexto |  |
| ★ [Ayuda](../../rules/documentacion.md) | Sí | B12-ayuda · Actualizar ayuda de precio y prueba | `spec-parte-canales.md` | Explicar sin prometer suscripción |  |
| ★ [MCP](../../rules/api-http.md) | Sí | B12-mcp · Revalidar lecturas del catálogo | `ModuleChannelQuestionsTests.cs` | Permiso revocado deniega. O05 excluida |  |
| ☆ [Por WhatsApp](../../rules/permisos.md) | Sí | B12-canal · Respetar habilitación de E2 | `spec-parte-canales.md` | Empleado vinculado y autorizado. Cliente excluido |  |
| ☆ [Reportes](../../rules/paginado-y-busqueda.md) | Sí | B12-reporte · Comprobar vencimientos de Plataforma | `PlatformModuleReadSource.cs` | Sin importes cobrados ni acceso de organización |  |
| ★ [Usarlo desde Claude u otra IA](../../rules/integrarse-con-lo-comun.md) | Sí | B12-vista · Empresa autorizada consulta oferta, precio y topes como lectura común. No iniciar O05 ni cambiar condiciones por MCP de Empresa, requieren confirmación personal en pantalla. Cambios de Plataforma después, con P2 y P5 | `ModuleChannelQuestionsTests.cs` | Comparar moneda y tope con la web. O05 no se ofrece ni se ejecuta |  |

## 8. Por detrás

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ☆ [RabbitMQ](../../rules/rabbitmq.md) | Sí | B12-cola · Reusar transporte de avisos | `IOutbox.cs` | Reentrega no duplica el correo |  |
| ☆ [Hangfire](../../rules/trabajos-de-fondo.md) | No | La entrega diferida evita sondear vencimientos |  |  |  |
| ☆ [Caché en Redis](../../rules/cache.md) | Sí | B11-cache · Mantener autoridad en PostgreSQL | `ModuleLimitResolverTests.cs` | Caída parcial sin exceder el límite |  |
| ☆ [Cuotas](../../rules/cuotas.md) | Sí | B11-cuota · Disputar última unidad | `ModuleLimitResolver.cs` | Solo una reserva al límite |  |
| ☆ [Archivos](../../rules/archivos.md) | No | Sin adjuntos. El ZIP corresponde a la entrega 5 |  |  |  |
| ☆ [Formularios](../../rules/integrarse-con-lo-comun.md) | No | Los módulos declaran límites sin crear formularios |  |  |  |
| ★ [Paneles de Plataforma, si hay trabajos](../../rules/trabajos-de-fondo.md) | Sí | B12-panel · Revisar operación con controles existentes | `ModuleRequestNotifier.cs` | Distinguir entrega pendiente de derecho vencido |  |
| ★ [Registros](../../rules/logs.md) | Sí | B10-log · Conservar trazabilidad sin datos privados | `OrganizationModuleService.cs` | Sin motivos ni datos personales en logs |  |
| ★ [Volumen y varias copias](../../rules/rendimiento.md) | Sí | B11-lote · Extender ResolveManyAsync | `ModuleLimitResolver.cs` | Mismo resultado individual y por lote sin lecturas por fila |  |

## 9. Código

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Capas](../../rules/capas-y-flujo.md) | Sí | B9-capas · Separar contrato y persistencia | `PlatformModulesController.cs` | Sin EF en el controlador |  |
| ★ [SOLID y responsabilidades](../../rules/capas-y-flujo.md) | Sí | B10-escritor · Mantener un escritor por derecho | `TenantFeatureWriter.cs` | Al vencer una vía, otra vigente mantiene acceso |  |
| ★ [Patrones y piezas que ya existen](../../rules/duplicacion.md) | Sí | B11-piezas · Extender el resolutor actual | `ModuleLimitResolverTests.cs` | Excepción vencida vuelve al plan |  |
| ★ [Inyección de dependencias](../../rules/capas-y-flujo.md) | Sí | B11-di · Registrar aportes por interfaz | `IModuleLimitContributor.cs` | Rechazar claves repetidas |  |
| ☆ [Librería antes que código propio](../../rules/duplicacion.md) | No | Money y el transporte existente cubren esta entrega |  |  |  |

## 10. Cierre

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Pruebas que pueden fallar](../../rules/tests.md) | Sí | B10-prueba · Probar doble inicio y vencimiento | `OrganizationModuleTests.cs` | Falla si una cortesía consume la prueba |  |
| ★ [Manual y documentación](../../rules/documentacion.md) | Sí | F8-guia · Actualizar ficha y manual | `modulos.mdx` | El ejemplo distingue probar de pagar |  |
| ★ [Qué se le muestra a Ezequiel](../../rules/tests.md) | Sí | F8-recorrido · Mostrar prueba y precio | `ModulesPage.test.tsx` | Dos organizaciones y una excepción vencida |  |
