# Seguridad por operación y controles automáticos

> Premisas · 🔴 0 · 🟡 0

**Estado:** en curso · SEG · 2026-12-31 · Seguridad transversal para desarrollos nuevos y cambios de ambos repositorios.

**Spec:** [Contrato](spec.md) · [Preguntas por operación](spec-parte-preguntas.md) · [Casos V01 a A16](spec-parte-casos.md) · [Casos A17 a A40](spec-parte-canales.md)

**Objetivo.** Que quien programa reciba la regla, un ejemplo y la prueba antes de cambiar una operación. Que el PR detecte una omisión aun cuando se haya omitido el hook local. Conservar los 52 controles originales, con 13 preguntas condicionadas por la operación. Las premisas SG describen la herramienta. Los casos V y A evalúan el producto.

## Forma de trabajo

Contrato primero. Luego back y front en paralelo en copias con reservas compatibles. Cada tarea incluye prueba roja por la conducta faltante, verde, build pertinente y revisión del cambio. El conductor coordina programación, revisión, arreglos, última lectura y cierre. Después verifica el corte en otra copia. Turno común para trabajo pesado. Suites completas solo en GitHub.

| Fase | Alcance | Condición de salida |
|---|---|---|
| 0 | K0 y K1 | El programa reconoce los cuatro archivos de especificación y el catálogo tiene pruebas de integridad. |
| 1 | B1, B2 y F1. Luego B3 | Primera tanda en modo informativo. V02, V08, V09, V10, V12, A02, A07, A26 y A30. Separar problemas del producto y de la herramienta. |
| 2 | B4–B9 y F2 tras B2 | Cubrir los demás casos de orden 2 y después 3 por familia. Registrar límites de cada prueba y de cada entorno. |
| 3 | B10 tras las anteriores | Activar por familia comprobada en los dos CI y verificar que el cambio incorrecto falle. |

Las tareas con † requieren revisión adversarial de autorización, datos, efectos, aislamiento o integridad de CI. Las rutas de arneses son relativas a `scripts/arneses/` del back. Los archivos nuevos se identifican por su tarea.

## Contrato

Sin rutas, cuerpos HTTP, tablas, permisos ni dependencias nuevas del producto. Ver [entradas, salidas y criterios](spec.md#contrato). No mezclar las salidas del detector compartido y del verificador de fase.

| Tarea | Trabajo, referencia y prueba dirigida | Estado |
|---|---|---|
| K0 | Registrar SEG en `coordinador/etapas.mjs` tras AUD y `seguridad` en `comun/planes.mjs` para `auditoria/seguridad`. Enlazar la hoja general. Tomar Soporte como ejemplo. Extender `coordinador/programa.test.mjs` y `alinear-etapas/catalogos.test.mjs`. Exigir SEG-01 incluso si se omite un enlace y queda el archivo. | Hecha |
| K1 † | SG1–3, SG5–6, SG46–48. Crear `seguridad/arnes.json`, `instrucciones.md`, catálogo, política y fixtures. Copiar el manifiesto de alineación, detectores sin escritura y el aislamiento de `regresiones`. En `seguridad/catalogo.test.mjs` probar referencias, versión, duplicados, exclusiones y pérdida de un ID. | Hecha |

K0 registra SEG. La [guía transversal](../../../../scripts/arneses/seguridad/instrucciones.md) cruza prevención, alertas y recuperación. B3 empieza también por las operaciones existentes, aunque no hayan cambiado. `programa.mjs --plan` comprueba el registro, los anexos y las premisas. K1 reutiliza Node, CI e inventarios existentes en lugar de contratar un servicio. Reabrir la decisión ante incompatibilidad demostrada.

**Texto para Contrato**

> Prepará K0 en una copia del back. Confirmá el fallo por falta de registro y el reconocimiento de SEG y sus partes. Después de habilitar la etapa, hacé K1. Entregá identificadores, entradas válidas e inválidas, comparadores y pruebas. No habilites todavía bloqueos globales.

## Back

| Tarea | Archivos, ejemplo y prueba dirigida | Estado |
|---|---|---|
| B1 | SG14 y SG52. Extender `alinear-etapas/premisas.mjs`, plantilla, guía y skills de ambos agentes. Reusar `preguntas.mjs`. En `premisas.test.mjs` probar SEG-02 y SEG-08. Actualizar dos veces sin perder decisiones. | Pendiente |
| B2 † | SG9–10, SG45. Crear detectores de alcance y resultados, con sus `.test.mjs`. Copiar los lectores de `conformidad` y `reglas/detectores/cambio.mjs`. Cruzar ExplicitRouteInventoryTests, registros de capacidad y selectores de tocado. Probar SEG-03 y SEG-06. | Pendiente |
| B3 † | SG39–41. Crear `seguridad/primera.test.mjs` con las nueve parejas. Contrastar RlsBarrierTests, LoginCodeConcurrencyTests, AssistantFinanceTests, AssistantTurnRevocationTests y FileIntakeTests. Incorporar las variantes faltantes en cada proyecto de prueba. Separar escaneo en destino de validación local. | Pendiente |
| B4 † | Identidad, RLS, sesión y roles en `Api.IntegrationTests`, con LoginCodeEnumerationTests y RouteIsolationMatrixTests. Medir qué ocurre al retornar una conexión al grupo y suspender una cuenta. Mantener ADR 0043. | Pendiente |
| B5 † | SG12, SG42. Archivos, privacidad y exportación en Files y Modules/Forms. Copiar StoredFileServiceTests y FormExcelRevocationTests. Comprobar permisos al final, vínculos activos, campos libres y bytes entregados. | Pendiente |
| B6 † | SG16–17. Extender las pruebas de Modules/Assistant con AssistantConversationIsolationTests y AssistantPersonalMonthlyBudgetTests. Probar contexto, confirmación, costo del lado servidor y separación entre claves. | Pendiente |
| B7 † | SG37. Integraciones, Redis y colas. Partir de WhatsAppWebhookTests e IntegrationCredentialIsolationTests. Probar caída parcial, reconexión, destino de salida y reentrega sin duplicar efectos. | Pendiente |
| B8 † | SG15. API y dominio. Extender IdempotencyTests y validadores de las áreas elegidas. Comparar efecto único, edición simultánea y propiedad protegida. | Pendiente |
| B9 † | SG13, SG44. Consumir resultados redactados de `secretos.yml` en ambos repos y límites de `scripts/auditoria/limites.mjs`. Crear `seguridad/operacion.test.mjs`. Contrastar borde, origen, análisis de archivos, alerta a destinatario y recuperación con Operación. La prueba detecta marcador, corte distinto y restauración sin mediciones. | Pendiente |
| B10 † | SG51 y SG53. Conectar `seguridad/verificar.mjs` con reglas, hooks, tocado y `.github/workflows/ci.yml`. Pruebas en `seguridad/verificar.test.mjs` y `reglas/reglas.test.mjs`. Probar SEG-06 a SEG-09, revisión de excepción y regreso a la última configuración válida. | Pendiente |

B4–B9 aportan un comparador y prueba de omisión por ID de sus anexos. Mantener archivos por familia para trabajar en paralelo. Acordar propiedad de archivos compartidos antes de dividir el trabajo. Si hay un defecto en la aplicación, conservar la reproducción aislada y derivar el arreglo por su flujo. Nunca simular un verde.

**Texto para Back**

> Tomá solo tu fila y los identificadores asignados en los anexos. Leé el caso y la regla, ubicá la aserción concreta y registrá qué parte falta. Prepará el control permitido, rechazo, resultado ausente y contraejemplo. Usá cuentas ficticias y dobles. Informá qué se comprobó y qué sigue pendiente en destino.

## Front

| Tarea | Archivos, ejemplo y prueba dirigida | Estado |
|---|---|---|
| F1 † | A14–A17. Extender `src/tenancy/useSwitchAccess.test.tsx`, `src/auth/AccessRoute.test.tsx` y el recorrido de navegador con un cambio en vuelo. Comparar con SecurityHeadersTests del back. Ningún dato previo aparece al cambiar acceso. | Pendiente |
| F2 † | Llevar el selector de impacto a `scripts/tocado.mjs` y `.github/workflows/ci.yml` del front. Usar su selección vigente. Probar cambio solo web, PR emparejado y ausencia de contrato en `scripts/seguridad.test.mjs`. Reusar la política del back, sin duplicar catálogo. | Pendiente |

**Texto para Front**

> Usá el contrato K1 y las operaciones afectadas de B2. Empezá por F1 con los ejemplos acordados mientras se prepara B2. Para F2 compará los dos commits, incluidos cambios solo de UI. Mostrá el rechazo de una respuesta tardía y la selección de pruebas sin depender de la visibilidad de botones.

## IA, reportes y MCP de la etapa

Solo herramienta local y CI. La [matriz](spec.md#acciones-del-asistente) justifica las exclusiones. La IA de programación recibe la misma información que una persona y carece de facultad para levantar el bloqueo.

## Casos y responsables

| Caso | Tareas responsables |
|---|---|
| [SEG-01](spec.md#aceptación-de-contrato) | K0 |
| [SEG-02](spec.md#aceptación-de-contrato) | K1, B1 |
| [SEG-03](spec.md#aceptación-de-contrato) | B2, F2 |
| [SEG-04](spec.md#aceptación-de-contrato) | B3 |
| [SEG-05](spec.md#aceptación-de-contrato) | B4–B9, F1 |
| [SEG-06](spec.md#aceptación-de-contrato) | B2, B10, F2 |
| [SEG-07](spec.md#aceptación-de-contrato) | B10, F2 |
| [SEG-08](spec.md#aceptación-de-contrato) | K1, B1, B10 |
| [SEG-09](spec.md#aceptación-de-contrato) | B9, B10 |

## Revisión y cierre

Verificar que cada control detecte su propio fallo, que el motivo de exclusión sea cierto, que el resumen no filtre secretos y que los diagnósticos sean iguales sin IA. Actualizar fichas técnicas, instrucciones de carpeta, plantilla y guías en la misma entrega de cada regla. No cambia el manual de producto. Revisar publicación de las guías técnicas en Mintlify después de integrar. Completar cada «Sí» con archivo, prueba y observación real antes de declarar **Código listo**.

## Verificación de la etapa

En otra copia, ejecutar los nueve casos SEG sobre el par fijado y la selección por ID. Verificar variantes omitidas, diferencias entre commits, CI sin hook y reversión. F1 recorre con datos ficticios a 1440, 390 y 320 px. Sin lienzo nuevo ni proveedor real. Publicar los recuentos por estado y perfil y distinguir el hito **Verificada** de la autorización de lanzamiento. Conservar esta sección en el backlog al retirar el plan.

## Relación con otras etapas

**Usa de las anteriores.** AUD, las pruebas de aislamiento existentes, el inventario de rutas y el flujo de premisas.

**Deja para las siguientes.** Catálogo extensible, controles de entrada y salida, validación de destino y modelo de adopción por operación. Las integraciones comerciales incorporarán sus pruebas al definir el contrato correspondiente.

## Cambios al contrato

## Para decidir

No cambia el producto. La experiencia visible de un archivo retenido y la contratación de un proveedor quedan fuera de SEG. V10 mantiene pendiente la comprobación de destino.


## 1. Qué es

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Qué resuelve y para quién](../../../rules/documentacion.md) | Sí | SG1 · Definir el control para autores, revisores e IA de programación | premisas.mjs | Plan incompleto identifica la decisión faltante | Hecho · scripts/arneses/seguridad/guia.mjs · scripts/arneses/seguridad/catalogo.test.mjs · Señal desconocida pide clasificar y la unión devuelve todas las preguntas |
| ★ [Qué queda afuera](../../../rules/capas-y-flujo.md) | Sí | SG2 · Delimitar auditoría, cambio y despliegue | limites.mjs | Medición sin contexto no acredita una entrega | Hecho · scripts/arneses/seguridad/detectores/catalogo.mjs · scripts/arneses/seguridad/catalogo.test.mjs · El inventario separa antecedentes de controles acreditados |
| ★ [Qué puede fallar](../../../rules/result-y-errores.md) | Sí | SG3 · Distinguir faltante, fallo, exclusión y prueba ajena | premisas.test.mjs | Un resultado de otra revisión no aprueba | Hecho · scripts/arneses/seguridad/politica.mjs · scripts/arneses/seguridad/catalogo.test.mjs · Una revisión ajena quedó incompleta y una desviación prevaleció sobre la omisión |

## 2. Módulo

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Va en el núcleo o es un módulo](../../../rules/modulos.md) | No | Herramienta de ingeniería fuera del producto y de sus módulos. |  |  | Revisado · Herramienta de ingeniería fuera del producto y de sus módulos. |
| ★ [Se quita sin romper nada](../../../rules/modulos.md) | Sí | SG5 · Retirar el ejecutor de laboratorio sin dependencias en la app | arnes.json | Composición del producto intacta y CI detecta control ausente | Hecho · scripts/arneses/seguridad/arnes.json · scripts/arneses/arnes.test.mjs · El manifiesto registró las dos copias sin permisos de escritura |
| ★ [A quién necesita y quién lo necesita](../../../rules/modulos.md) | Sí | SG6 · Conectar catálogo, inventarios, selección y ejecutor | programa.mjs | Una referencia huérfana detiene la selección | Hecho · scripts/arneses/seguridad/catalogo.mjs · scripts/arneses/seguridad/catalogo.test.mjs · Un caso huérfano impidió seleccionar y una referencia ausente identificó A02 |
| ☆ [Se prende por organización](../../../rules/modulos-habilitados.md) | No | No se ofrece a organizaciones ni se cobra. |  |  | Revisado · No se ofrece a organizaciones ni se cobra. |
| ☆ [Podría separarse como servicio](../../../rules/capas-y-flujo.md) | No | El proceso local y CI no necesitan servidor ni datos persistentes. |  |  | Revisado · El proceso local y CI no necesitan servidor ni datos persistentes. |

## 3. Datos y seguridad

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [De quién es cada dato](../../../rules/multitenancy.md) | Sí | SG9 · Limitar las entradas al corte, cambios y datos sintéticos | fuentes.mjs | Una salida con datos privados se rechaza |  |
| ★ [Permisos](../../../rules/permisos.md) | Sí | SG10 · Separar autoridad de modificación y revisión | AccessDeclarationTests.cs | Una operación sin dueño no obtiene conformidad |  |
| ★ [Base y migración, con dos versiones a la vez](../../../rules/persistencia-ef.md) | No | No cambia el esquema. La compatibilidad se verifica como riesgo de los cambios analizados. |  |  | Revisado · No cambia el esquema. La compatibilidad se verifica como riesgo de los cambios analizados. |
| ★ [Datos personales, exportar, baja de la cuenta y fin de la membresía](../../../rules/datos-personales.md) | Sí | SG12 · Comprobar retención, exportación y desvinculación sin datos reales | FormExcelRevocationTests.cs | La revocación cancela la entrega |  |
| ★ [Auditoría](../../../rules/auditoria.md) | Sí | SG13 · Conservar resultado por control y corte sin contenido sensible | informe.mjs | El resumen explica el fallo sin volcar la entrada |  |

## 4. Reglas del negocio

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Validaciones y errores](../../../rules/validacion.md) | Sí | SG14 · Validar identificadores, referencias y resultados | preguntas.mjs | Fila duplicada o decisión vacía bloquea |  |
| ★ [Dos personas a la vez y no repetir](../../../rules/concurrencia.md) | Sí | SG15 · Aislar corridas y exigir prueba de efecto único | IdempotencyTests.cs | Dos entregas producen un solo efecto |  |
| ☆ [Fechas, montos, monedas, teléfonos e identificación fiscal](../../../rules/fechas-y-zonas.md) | Sí | SG16 · Activar límites de dominio al manejar importes o datos formateados | validacion.md | Un precio enviado por el navegador no fija el costo |  |
| ☆ [Límites que se cambian en pantalla](../../../rules/validacion.md) | Sí | SG17 · Referenciar límites configurados por el sistema | AssistantLimitGuard.cs | El límite vigente rige en ambas réplicas |  |

## 5. Pantallas

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Diseño aprobado](../../../rules/documentacion.md) | No | No hay pantalla de producto ni tablero nuevo. |  |  | Revisado · No hay pantalla de producto ni tablero nuevo. |
| ★ [Textos y traducciones](../../../rules/textos-y-traducciones.md) | No | El informe interno está en español. No se agregan cadenas de interfaz. |  |  | Revisado · El informe interno está en español. No se agregan cadenas de interfaz. |
| ★ [Paginado, búsqueda y filtros](../../../rules/paginado-y-busqueda.md) | No | No hay listado de negocio. Se recorren solo archivos y resultados del corte. |  |  | Revisado · No hay listado de negocio. Se recorren solo archivos y resultados del corte. |
| ★ [Celular y accesibilidad](../../../rules/tests.md) | No | No hay interfaz nueva. F1 controla la existente en los anchos previstos. |  |  | Revisado · No hay interfaz nueva. F1 controla la existente en los anchos previstos. |
| ☆ [Marca](../../../rules/integrarse-con-lo-comun.md) | No | El diagnóstico es independiente del tema visual. |  |  | Revisado · El diagnóstico es independiente del tema visual. |
| ☆ [Inicio](../../../rules/integrarse-con-lo-comun.md) | No | No aporta tarjetas ni accesos al Inicio. |  |  | Revisado · No aporta tarjetas ni accesos al Inicio. |
| ☆ [Ver cambios sin recargar](../../../rules/concurrencia.md) | No | El resultado corresponde a una revisión fija sin notificaciones en vivo. |  |  | Revisado · El resultado corresponde a una revisión fija sin notificaciones en vivo. |

## 6. Avisos

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Campana y «Para resolver»](../../../rules/integrarse-con-lo-comun.md) | No | El destinatario es el autor en terminal o CI, fuera de la campana y de Para resolver. |  |  | Revisado · El destinatario es el autor en terminal o CI, fuera de la campana y de Para resolver. |
| ☆ [Correo](../../../rules/emails.md) | No | El arnés no envía mensajes. Las pruebas usan dobles locales. |  |  | Revisado · El arnés no envía mensajes. Las pruebas usan dobles locales. |
| ☆ [WhatsApp](../../../rules/integrarse-con-lo-comun.md) | No | No usa líneas reales ni plantillas para enviar alertas. |  |  | Revisado · No usa líneas reales ni plantillas para enviar alertas. |
| ☆ [Recordatorios y demoras](../../../rules/trabajos-de-fondo.md) | No | Se ejecuta por cambio o verificación solicitada, sin calendario adicional. |  |  | Revisado · Se ejecuta por cambio o verificación solicitada, sin calendario adicional. |

## 7. IA

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Preguntar](../../../rules/capas-y-flujo.md) | No | Los resultados internos del repositorio no pertenecen al contexto de un usuario del producto. |  |  | Revisado · Los resultados internos del repositorio no pertenecen al contexto de un usuario del producto. |
| ★ [Pedir que lo haga](../../../rules/capas-y-flujo.md) | No | No autoriza operaciones de negocio ni corre comandos a pedido del modelo. |  |  | Revisado · No autoriza operaciones de negocio ni corre comandos a pedido del modelo. |
| ★ [Ícono en la pantalla](../../../rules/capas-y-flujo.md) | No | No se agregan pantallas al producto. |  |  | Revisado · No se agregan pantallas al producto. |
| ★ [Usarlo desde Claude u otra IA](../../../rules/integrarse-con-lo-comun.md) | No | El agente del desarrollador recibe instrucciones locales. Ninguna operación del arnés se ofrece como herramienta externa. |  |  | Revisado · El agente del desarrollador recibe instrucciones locales. Ninguna operación del arnés se ofrece como herramienta externa. |
| ★ [Ayuda](../../../rules/documentacion.md) | No | La asistencia al autor vive en guías de desarrollo, fuera de la ayuda del producto. |  |  | Revisado · La asistencia al autor vive en guías de desarrollo, fuera de la ayuda del producto. |
| ★ [MCP](../../../rules/api-http.md) | No | No se expone el repositorio, el resultado ni el ejecutor mediante MCP. |  |  | Revisado · No se expone el repositorio, el resultado ni el ejecutor mediante MCP. |
| ☆ [Por WhatsApp](../../../rules/permisos.md) | No | No hay usuario final que consulte diagnósticos por teléfono. |  |  | Revisado · No hay usuario final que consulte diagnósticos por teléfono. |
| ☆ [Reportes](../../../rules/paginado-y-busqueda.md) | No | El resumen técnico no aporta un conjunto de datos de negocio. |  |  | Revisado · El resumen técnico no aporta un conjunto de datos de negocio. |

## 8. Por detrás

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ☆ [RabbitMQ](../../../rules/rabbitmq.md) | Sí | SG37 · Cubrir reentrega y retiro de permisos con mensajes simulados | rabbitmq.md | La entrega repetida no repite la escritura |  |
| ☆ [Hangfire](../../../rules/trabajos-de-fondo.md) | No | El arnés no crea calendarios ni sondea trabajos. |  |  | Revisado · El arnés no crea calendarios ni sondea trabajos. |
| ☆ [Caché en Redis](../../../rules/cache.md) | Sí | SG39 · Exigir prueba compartida al cambiar permisos cacheados | RolePermissionCacheIsolationTests.cs | Una réplica recuperada no restaura acceso |  |
| ☆ [Cuotas](../../../rules/cuotas.md) | Sí | SG40 · Distinguir límites de tráfico y costo del proveedor | cuotas.md | Dos réplicas comparten un único límite |  |
| ☆ [Archivos](../../../rules/archivos.md) | Sí | SG41 · Separar inspección de formato y veredicto de seguridad | FileIntake.cs | Un formato válido no acredita el análisis de malware |  |
| ☆ [Formularios](../../../rules/integrarse-con-lo-comun.md) | Sí | SG42 · Usar la exportación como prueba de revocación | FormExcelRevocationTests.cs | Sin permiso no se entrega el libro |  |
| ★ [Paneles de Plataforma, si hay trabajos](../../../rules/trabajos-de-fondo.md) | No | La ejecución pertenece a CI. No crea trabajos de Plataforma. |  |  | Revisado · La ejecución pertenece a CI. No crea trabajos de Plataforma. |
| ★ [Registros](../../../rules/logs.md) | Sí | SG44 · Enmascarar resultados y enlazar solo archivos de código | logs.md | El marcador sintético no se imprime |  |
| ★ [Volumen y varias copias](../../../rules/rendimiento.md) | Sí | SG45 · Seleccionar por impacto y deduplicar pruebas | tocado.mjs | Mil referencias iguales ejecutan una vez por perfil y corte |  |

## 9. Código

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Capas](../../../rules/capas-y-flujo.md) | Sí | SG46 · Separar catálogo, detección, ejecución y resumen | reglas.mjs | La detección no invoca procesos ni escribe código | Hecho · scripts/arneses/seguridad/detectores/catalogo.mjs · scripts/arneses/seguridad/catalogo.test.mjs · El detector funcionó solo con índices sin lectura del contenido |
| ★ [SOLID y responsabilidades](../../../rules/capas-y-flujo.md) | Sí | SG47 · Aislar la política de la lectura de archivos | preguntas.mjs | La misma entrada obtiene el mismo dictamen | Hecho · scripts/arneses/seguridad/politica.mjs · scripts/arneses/seguridad/catalogo.test.mjs · Las muestras contrastaron permitido, denegado, fallo, omisión y exclusión independiente |
| ★ [Patrones y piezas que ya existen](../../../rules/duplicacion.md) | Sí | SG48 · Reusar lectores y controles existentes | planes.mjs | Se reconocen plan, spec y anexos sin otro analizador | Hecho · scripts/arneses/coordinador/programa.mjs · scripts/arneses/coordinador/programa.test.mjs · SEG-01 identificó el anexo omitido aun sin enlace |
| ★ [Inyección de dependencias](../../../rules/capas-y-flujo.md) | No | No hay servicios de aplicación. Los detectores reciben el contexto del motor. |  |  | Revisado · No hay servicios de aplicación. Los detectores reciben el contexto del motor. |
| ☆ [Librería antes que código propio](../../../rules/duplicacion.md) | No | Se aprovecha Node y el ejecutor instalado. No se añade paquete. |  |  | Revisado · Se aprovecha Node y el ejecutor instalado. No se añade paquete. |

## 10. Cierre

| Pregunta | Decisión | Tarea o motivo | Ejemplo | Cómo se comprueba | Cierre |
|---|---|---|---|---|---|
| ★ [Pruebas que pueden fallar](../../../rules/tests.md) | Sí | SG51 · Probar un ejemplo correcto y otro incompleto por control | premisas.test.mjs | La omisión falla por su identificador |  |
| ★ [Manual y documentación](../../../rules/documentacion.md) | Sí | SG52 · Vincular instrucciones, ficha y prueba dirigida | nuevo-desarrollo.md | Un enlace roto impide publicar la guía |  |
| ★ [Qué se le muestra a Ezequiel](../../../rules/tests.md) | Sí | SG53 · Presentar casos por estado, responsable y motivo | informe.mjs | El resumen distingue prueba aprobada de control pendiente |  |
