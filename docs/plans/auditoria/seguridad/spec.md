# SEG · Seguridad por operación

**Estado:** en curso · 2026-12-31 · Contrato para el [plan de trabajo](plan.md).

## Qué leer

- [Preguntas y ejemplo resuelto](spec-parte-preguntas.md), [casos V01–A16](spec-parte-casos.md) y [casos A17–A40](spec-parte-canales.md). Constituyen el catálogo inicial, conservando los identificadores del relevamiento.
- [Premisas y matriz](../../../guides/nuevo-desarrollo.md), [piezas comunes](../../../rules/integrarse-con-lo-comun.md), [tests](../../../rules/tests.md), [alta de arneses](../../../guides/agregar-un-arnes.md) y [auditoría](../../../operations/auditoria-tecnica.md).
- [Accesos](../../../architecture/backend-seguridad.md), [aislamiento](../../../architecture/multitenancy.md), [archivos](../../../rules/archivos.md), [Asistente](../../../features/asistente.md), [MCP](../../../features/mcp.md), [cuotas](../../../rules/cuotas.md), [Redis](../../../rules/cache.md) y [colas](../../../rules/rabbitmq.md).
- [Decisiones vigentes](../../../decisions/README.md) 0037, 0042, 0043, 0060, 0068, 0074, 0075 y 0083. Mantener las restricciones incluso donde haya dos versiones o una entrega diferida.

## Qué se construye

Un arnés de seguridad para ambos repositorios. Ante una operación nueva o modificada, explica qué reglas aplican, dónde están los ejemplos, qué aserciones faltan y qué impide integrar o desplegar. Separa una omisión de diseño, una regresión reproducida y una medición aún desconocida. El objetivo es que la decisión sea repetible tanto para quien programa como para su asistente de código.

```mermaid
flowchart TD
  A["Plan y operaciones declaradas"] --> C["Unir riesgos por operación"]
  B["Cambios en ambos repos e inventarios"] --> C
  C --> D{"¿Cada riesgo tiene respuesta y prueba?"}
  D -->|Falta algo| E["Indicar caso, responsable y corrección"]
  D -->|Completo| F["Ejecutar pruebas seleccionadas"]
  F --> G{"¿Coinciden resultado, alcance y versión?"}
  G -->|No| E
  G -->|Sí| H["Informar qué se comprobó"]
  H --> I["Separar requisitos de despliegue"]
```

## Pantallas

Sin pantallas ni cambios a permisos del producto. La interfaz es la terminal, el informe local y el resumen de CI. En cada error mostrar ID, etapa, operación, archivo y línea, observación, resultado exigido, regla, ejemplo y prueba dirigida. Explicar en español qué debe corregirse. Ejemplo de diagnóstico ficticio para A24.

> Exportación de Formularios. Hay prueba de lectura inicial, pero falta el resultado de revocar durante la escritura. Back debe cubrir la cancelación en FormExcelRevocationTests.cs. Front debe comprobar que no aparece un enlace. Hasta entonces la entrega sigue pendiente.

## Contrato

### Entradas y fuentes de autoridad

| Entrada | Autoridad | Qué valida |
|---|---|---|
| Decisión del producto | ADR, ficha y matriz por operación | Quién puede hacer qué, en qué ámbito y por cuál canal. Una contradicción vuelve al responsable de producto. |
| Operaciones realmente expuestas | Inventarios de rutas, contrato publicado, registros de acciones, reportes, MCP, consumidores y rutas del front | Diferencia entre base y candidato, incluidos retiros, cambios indirectos, renombres y archivos compartidos. |
| Catálogo ejecutable v1 | `scripts/arneses/seguridad/catalogo.mjs` | Versión, ID permanente, señales, pregunta, regla vinculada, control permitido y denegado, comparador, responsable, perfil y selector registrado. Un ID retirado no se recicla. |
| Respuestas | Diez pasos del plan y matriz. Para bugs, cambio y prueba dirigida del arreglo | Tarea, justificación, regla, archivo, ejemplo y resultado. El formulario no puede desactivar una señal de código. |
| Resultado | Ejecutor del repositorio y comprobaciones de CI de la revisión evaluada | Proyecto, clase o escenario exactos, variantes ejecutadas, observaciones permitidas y veredicto. Una ruta existente es solo un antecedente. |

La [guía de uso y revisión transversal](../../../../scripts/arneses/seguridad/instrucciones.md) enlaza la única fuente de preguntas y casos. Los anexos se generan desde el catálogo. En la fase 0 los selectores identifican muestras sintéticas y la tarea identifica al responsable de incorporar cada prueba. El registro de pruebas reales se conecta en las fases siguientes. Al retirar el plan se conservan catálogo, instrucciones y pruebas.

### Selección y controles

1. El generador conserva nombres, decisiones, IDs, orden, seis columnas y diez pasos de las premisas vigentes. El anexo del plan «Seguridad por operación» referencia la operación y el ID Q. No insertar filas desconocidas en las tablas actuales. Al actualizar se conservan respuestas, se señalan referencias obsoletas y se agregan solo los pares que faltan. Para planes antiguos usar diagnóstico hasta su adopción, sin reescribirlos en lote.
2. El alcance es la unión de lo declarado y lo detectado en el índice local o el rango del PR. Incluir el antes y el después, consumidores de piezas comunes y cambios en pruebas, políticas y workflows. Un cambio puramente editorial no exige suites de producto. Una superficie nueva sin clasificar bloquea su adopción automática. El autor debe clasificarla y cubrirla. Un clasificador caído o un repositorio requerido ausente no equivalen a cero riesgos.
3. Por operación guardar ID estable, acceso, dueño, canal, efecto, punto de entrega, Q, casos, decisión y tarea. **Sí** exige regla, ejemplo, prueba positiva y negativa, estado posterior y responsable. **No** exige un motivo específico compatible con inventarios. **Después** exige tarea y mantiene pendiente la parte afectada. No se permite diferir una protección necesaria para una operación habilitada. Una exclusión de canal también requiere verificar que no se puede invocar.
4. Detectar por reglas deterministas. Ejecutar solo selectores registrados en el código de pruebas de confianza. Los textos y rutas del cambio son datos. Nunca interpretarlos como comandos, patrones de ejecución o instrucciones para un modelo. Resolver rutas dentro del clon, rechazar salidas por enlaces y ocultar contenido sensible.
5. Antes de programar, devolver a cada autor las preguntas activas, dependencias, ejemplos y prueba que debe fallar. Al cambiar archivos recalcular. Al confirmar cambios, revisar estructura en los hooks. En el PR recalcular con la base aprobada, incluso sin hook local. Revisar aparte los cambios al arnés, sus permisos, sus selectores y las excepciones. Un PR no se concede una excepción ni elimina su control al modificar el catálogo.
6. Para una modificación coordinada identificar los dos commits y comparar productor y consumidor. Para un cambio unilateral identificar el commit compatible de la otra rama principal. Si cambia la pareja, invalidar solo evidencia afectada con equivalencia de entradas demostrable. Una repetición idéntica se deduplica por control, operación, variante, perfil, selector y huella de entradas. El mismo test puede satisfacer varios casos solo si tiene aserciones identificables para cada uno.
7. Emitir el informe sin red, correcciones, modelos ni secretos. Un revisor independiente valida el sentido de la prueba, las excepciones y los controles operativos. No inferir que un caso pasó por un nombre de archivo o un texto escrito por la IA.

### Modos y decisión

El comando `node scripts/arneses/arnes.mjs seguridad --detectar` informa sobre la integridad del inventario. La política de resultados se integrará con el adaptador previsto `node scripts/arneses/seguridad/verificar.mjs`. Este último recibe la fase (plan, índice, PR o destino) y el conjunto de entradas validado. Devolver 0 si la fase está satisfecha, 1 ante incumplimiento y 2 ante lectura o ejecución incompleta. En fase obligatoria ambos errores detienen el paso. El éxito del CLI de detección no implica autorización.

| Resultado por operación y variante | Interpretación | Efecto en el alcance aplicable |
|---|---|---|
| Aprobado | Prueba ejecutada sobre la revisión y el entorno exigidos con todas las aserciones | Cuenta una vez. |
| Falló | Desviación observable o protección eliminada | Bloquear el cambio afectado. Mostrar el control fallido aunque otros estén pendientes. |
| Incompleto | Cero tests, prueba omitida, resultado truncado, timeout, lectura imposible o revisión distinta | No aprobar. Distinguir causa del entorno y fallo de negocio. |
| Excluido | Motivo comprobable con revisión independiente | No suma aprobados. Reabrir al cambiar señal, dueño o contrato. |
| Pendiente de destino | Hace falta un proveedor o entorno que CI no acredita | Bloquea la habilitación afectada en destino. No invalida otros controles ya verificados. |

El resumen conserva el total seleccionado y los subtotales disjuntos, con detalle de todas las causas. En una ejecución incompleta con fallos conocidos prevalece salida 2 y se listan los fallos. Primer despliegue del arnés en modo informativo sobre el histórico. Para activar un grupo obligatorio, el revisor exige caso permitido, rechazo, omisión y fallo sintético detectado, vínculo a prueba y comparación de dos cortes. Los desvíos previos se registran por ID y operación con responsable y tarea. No se amplían por patrón ni amparan regresiones. Ante un falso positivo, mantener la protección previa y corregir el detector con un ejemplo de la clasificación equivocada.

## Datos

Sin tablas nuevas, migraciones, rutas HTTP, credenciales, efectos de negocio, Redis ni colas propios. Usar resultados temporales aislados por corrida en `.local/` y el resumen de CI permitido. Registrar identificadores técnicos, revisiones de ambos repos, perfil, versión de catálogo, operación, variante, selector, resultado, razón y tarea. Nunca incluir mensajes, archivos de cliente, cookies, tokens, enlaces privados ni datos de contacto. No publicar informes como documentación.

### Entorno mínimo por familia

- Dos organizaciones ficticias, dos empresas en A, titular personal con acceso empresarial, lector, editor autorizado, operador independiente y visitante. Marcas sintéticas distinguibles para probar que la respuesta es la correcta. Ejecutar 401 sin autenticación, 403 sin permiso y 404 para ajeno donde el contrato privado lo exija. Verificar también el éxito.
- Para permisos en vuelo usar barreras observables antes de descubrir, ejecutar y entregar. Revocar y confirmar antes de soltar la barrera. Revisar respuesta, base, cola, historial, archivos y costo. Conservar auditoría necesaria y consumo efectivamente incurrido. No deshacer un efecto ya confirmado solo porque se suspendió la entrega.
- Para cuotas y caché usar dos procesos, autoridad durable y caída parcial. Para RLS usar PostgreSQL con el rol de aplicación. Para RabbitMQ cortar tras guardar y antes del acuse, reentregar y constatar un efecto. No aceptar una prueba en memoria para acreditar una topología real.
- Para IA, mensajes y webhooks usar dobles locales y reloj controlado. V03, V05 y V06 verifican hoy costo, invitación y autenticidad de eventos. Las pruebas comerciales se activan al existir su contrato. Un éxito en WhatsApp no acredita pagos.
- Para V10 separar inspección de contenido, política de entrega y configuración del almacenamiento. El [despliegue](../../../despliegue/archivos.md) requiere análisis de malware. Un veredicto simulado nunca acredita la protección en destino. Mantener pendiente la habilitación real mientras falte comprobarla. Cualquier cambio visible al tratamiento de adjuntos se decide en la entrega de producto.

## Pasos

K0 registra el alcance. K1 fija esquema y pruebas del contrato. B1 y B2 leen preguntas e inventarios. B3 demuestra la primera tanda en aislamiento. B4–B9 y F1 completan las familias. F2 y B10 conectan la verificación de ambos repos. El [plan](plan.md) asigna archivos, dependencias y comandos.

## Aceptación de contrato

### SEG-01 · Registro

**Cambio.** Agregado

**Prueba.** Pedir al coordinador SEG con la spec y sus tres anexos. Omitir uno en la pareja de prueba.

**Resultado exigido.** La etapa completa se reconoce. La omisión identifica exactamente qué archivo falta.

### SEG-02 · Actualización

**Cambio.** Agregado

**Prueba.** Actualizar dos veces un plan antiguo con respuestas y una operación nueva.

**Resultado exigido.** Se conservan IDs, respuestas y diez pasos. Solo aparece una vez cada pregunta aplicable.

### SEG-03 · Cambio indirecto

**Cambio.** Agregado

**Prueba.** Modificar un consumidor web, una pieza común y una ruta retirada en casos separados.

**Resultado exigido.** Se incluyen dependencias de ambos lados y se advierte toda superficie sin clasificar.

### SEG-04 · Primera tanda

**Cambio.** Agregado

**Prueba.** Para los nueve controles iniciales comparar el par permitido y denegado, una omisión y una desviación sintética.

**Resultado exigido.** Cada control distingue los cuatro resultados e informa qué falta, incluyendo el requisito externo de V10.

### SEG-05 · Cobertura por familia

**Cambio.** Agregado

**Prueba.** Cruzar las referencias reales de V01–V12 y A01–A40 con sus variantes y comprobar que cada comparador rechaza su contraejemplo.

**Resultado exigido.** Una variante ausente impide acreditar el caso. Ningún caso queda sin responsable o sin prueba de detección.

### SEG-06 · Integridad del resultado

**Cambio.** Agregado

**Prueba.** Entregar pruebas omitidas, de otro commit, sin observaciones, repetidas y con un marcador sensible.

**Resultado exigido.** No hay aprobación falsa, dobles conteos ni marcador en el informe.

### SEG-07 · Control independiente

**Cambio.** Agregado

**Prueba.** Comparar un PR sin hooks y uno que modifica su propia regla o exclusión.

**Resultado exigido.** CI conserva los controles exigibles de la base y distingue el cambio que requiere revisión.

### SEG-08 · Compatibilidad

**Cambio.** Agregado

**Prueba.** Simular un arreglo sin plan, una edición documental, un plan antiguo y una entrega de producto adoptada.

**Resultado exigido.** El arreglo conserva su prueba sin crear plan. Los documentos no disparan suites ajenas. Las entregas adoptadas exigen la cobertura de su alcance.

### SEG-09 · Recuperación

**Cambio.** Agregado

**Prueba.** Ejecutar el control sin proveedor, sin resultado y con un fallo de infraestructura. Volver al último catálogo aprobado en el laboratorio.

**Resultado exigido.** La falta de evidencia no aprueba. La reversión conserva restricciones previas y registra las comprobaciones pendientes.

## Acciones del asistente

| Operación y ruta | Acceso, dueño, módulo y permiso | Acción y confirmación | Lectura y reporte | WhatsApp, cliente y empleado | MCP externo | Tarea y prueba |
|---|---|---|---|---|---|---|
| Preparar preguntas desde premisas | Autor con copia local, archivos del desarrollo | No se ofrece al usuario. Solo edición del plan elegido | Solo referencias del repositorio | No hay destinatario de producto | No se publica el árbol de código | B1, SEG-02 |
| Detectar y contrastar cambios | Autor o CI con lectura del corte | No hay acción del producto ni aprobación del modelo | Informe técnico sin dataset de negocio | Sin envío externo | Sin comandos remotos | B2, SEG-03 |
| Verificar pruebas y decidir | CI y revisor del repositorio | Un asistente de código puede explicar, nunca certificar su propio resultado | Resumen técnico restringido al repositorio | Sin entrega al teléfono | Sin herramienta con privilegios de CI | B10, SEG-06 y SEG-07 |

Para las operaciones de negocio evaluadas, contrastar API, interfaz, voz, chat, reportes de solo lectura, canales habilitados y MCP con el catálogo vigente. Distinguir lectura, alta, edición y baja. Al apagar o retirar el módulo, la función desaparece del catálogo y del descubrimiento por Claude y el Asistente. Por nombre o en curso no se entrega contenido restringido. El mismo usuario en B conserva sus capacidades vigentes. A30 incluye este caso.

## Qué verificar al arrancar

| Comprobación | Evidencia o dependencia | Responsable |
|---|---|---|
| Descubrimiento | El lector de escenarios recorre planes por ruta. El programa necesita además clave, carpeta y registro explícitos. | K0 con SEG-01 |
| Fuentes | El generador usa la tabla de la plantilla y exige diez pasos. El catálogo de rutas, las pruebas de aislamiento, Gitleaks y el informe de auditoría ya tienen responsabilidades distintas. | K1 y B2 contrastan versiones y cobertura, sin inferir resultados. |
| Estado de despliegue | V10, A39 y A40 no se satisfacen solo con el código. Confirmar el perfil, responsable y alcance del ensayo. | B9 y Operación |

## Decisiones tomadas

Se extiende el [motor común](../../../../scripts/arneses/README.md) con detectores de solo lectura y una función de decisión probada. La alternativa de un servicio autónomo agrega despliegue, secretos, permisos y mantenimiento para leer las mismas revisiones. Reconsiderar únicamente si un ensayo demuestra que el proceso aislado no cumple los límites vigentes. Sin paquete, licencia ni proveedor adicional. La auditoría existente sigue midiendo. Solo se hacen obligatorias comprobaciones reproducibles seleccionadas por impacto.

## Fuera de esta etapa

Corregir el comportamiento de la aplicación, elegir un proveedor antivirus, modificar ADR 0043, habilitar cobros, distribuir software o ejecutar acciones en producción. Un fallo real genera un arreglo acotado separado con prueba roja. No convertir una propuesta de este documento en permiso de producto.

## Cómo se cierra

Probar SEG-01 a SEG-09. Conciliar todos los IDs con observaciones y responsables. Distinguir arnés verificado, producto evaluado y destino habilitado. Ningún fallo descubierto queda oculto al cerrar la herramienta. La revisión comprueba las aserciones por muestreo de cada familia y todas las exclusiones. Conservar los controles en sus fuentes vivas.

| Perfil de [auditoría](../../../../scripts/auditoria/limites.mjs) | Muestra, unidad y responsable |
|---|---|
| A04.2–4 | B9 compara por componente versión, riesgo, avisos y licencia en ambos árboles. Una autorización interna no autoriza distribución. |
| A11.4 y A12.4 | B4 y F1 consumen las mediciones aplicables de conexiones con 50 operadores y ciclos de navegación por perfil. El detector no abre base ni navegador por sí mismo. |
| A15.4 y A16.3–4 | Operación contrasta tiempo y pérdida de recuperación, entrega de alertas, margen y costo por volumen con la unidad y meta del motor. Solo comparar mediciones del mismo corte y perfil. |

Probar reposo sin consultas periódicas nuevas, selección con mil referencias al mismo caso y dos corridas concurrentes sin compartir salidas. El costo de detección crece con archivos y relaciones recorridas, sin recursos de cliente ni esperas de red. Las pruebas pesadas respetan la fila común y las suites completas quedan en GitHub.

## Requisitos previos

Usar la base AUD y las decisiones vigentes. K0 precede al arranque por coordinador. Las verificaciones externas se separan del laboratorio y requieren autorización específica para proveedores reales.
