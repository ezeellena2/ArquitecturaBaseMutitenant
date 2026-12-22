# N0 · Preparación, identidad y contratos de extensión (spec)

_Consolidación · 2026-12-20 · Clave `n0-cimientos`_

**Estado:** pendiente · [Plan de ejecución](plan.md) · [Programa de notificaciones](../../plan-maestro.md)

## Qué leer

1. [Arquitectura del arnés](../../../../architecture/arnes.md) y [orden de desarrollo](../../../plan-de-desarrollo.md).
2. Leer el [contrato común](../../contratos.md), las [decisiones aprobadas](../../plan-maestro.md#decisiones-y-alcance) y [orígenes e integraciones](../../../../features/notificaciones-integracion.md).
3. Fichas específicas para las tareas de esta etapa. [documentacion](../../../../rules/documentacion.md), [capas-y-flujo](../../../../rules/capas-y-flujo.md), [tests](../../../../rules/tests.md), [duplicacion](../../../../rules/duplicacion.md). Aplicar además las [reglas por frontera](../../verificacion.md).
4. Referencias verificadas en el árbol del proyecto. `Services/Notifications/NotificationService.cs`, `scripts/arneses/conformidad/etapa.mjs`, `layouts/notifications/NotificationsPage.tsx`. Las rutas de destino del plan se crean o adaptan durante la implementación.

5. [Reglas y avisos](../../reglas-y-avisos.md), [creación asistida](../../creacion-asistida.md) y [entrega programada](../../entrega-programada.md). Aplicar al alcance de N0 y a las funciones ya disponibles.

## Qué se construye

Conseguir que cada cambio pueda verificarse contra su spec y que el alta de un origen deje definidos propietario, período, permiso y recuperación antes de escribir el primer aviso.

Etapa técnica transversal

**Condición de seguridad.** El falso verde consiste en contar el plan como si fuera su propia spec. Ejecutar una prueba negativa por cada detector. No confundir aprobación de Diseño con existencia del nombre de un archivo.

## Pantallas

**Inventario de Diseño · [AV-00E](#aceptación-de-contrato) · F2–F3.** Sin interfaz de producto. El [inventario NA-Revision aprobado el 20/12/2026](../../diseno/general.md#inventario-visual-aprobado) comprende 25 parejas y ocho recorridos. Contrastar sus identificadores, el prefijo móvil y la pertenencia al recorrido. Para la negativa usar una propuesta ficticia. [Criterio de Diseño](../../diseno/general.md#ampliaciones-del-20-de-diciembre).

Sin interfaz nueva. El manifiesto del lienzo alternativo y los recorridos se verifican con referencias de prueba. El primer tablero de producto pertenece a N1.

## Contrato

Sin rutas HTTP nuevas ni cambios en OpenAPI. El contrato es interno, versionado y verificable.

| Pieza | Requisito | Rechazo |
|---|---|---|
| Índice | Clave única y plan con línea `Spec:`, resolución exacta aun si existe n10 | Duplicado, falta de archivo, referencia a una etapa ajena o parte sin principal |
| Origen | Identidad versionada, ámbito, operador permitido, comprobación por lote, clave causal, política de vencimiento y salida | Autoridad ausente o campo fuera del descriptor |
| Canal | Capacidades instaladas, prueba de destino, idempotencia, costo, recepción y conciliación por efecto | Canal sin certificación o sin evidencia de la señal solicitada |
| Membresía | Identidad de período emitida por la autoridad central y generación verificable | Período cerrado, asignación antigua o membresía suspendida |
| Destino | Ámbito vigente, asignación, linaje, barrera y generación. Una operación fija un solo destino | Cambio durante la operación. Volver a resolver antes de repetir |
| Cobertura | Clasificación de cada escritura según actor, acceso, acción, writer y exclusión HTTP | Una exclusión genérica o una acción declarada sin ruta |

**Compatibilidad.** La clave durable conserva tipo, versión, dueño y referencia causal. Para un productor nuevo se despliega antes un lector que puede ignorar de manera segura el tipo desconocido. El registro de UI verifica disponibilidad sin cargar la pantalla.

## Datos

Sin tablas nuevas. El inventario de H01 debe distinguir ubicación física de clasificación. La referencia de período se implementa en N1 y la aceptación entre destinos se valida con H07 antes de N3.

**Despliegue y reversión.** Hacer que un cambio de la clave o del nombre de la spec rompa el test. Los trece pares deben poder detectarse en el checkout y en el corte verificado.

**Carga y aislamiento.** El catálogo se valida una vez al componer. Las pruebas de generación no deben consultar una tabla por módulo ni abrir un pool por regla. Separar consumo de las dos versiones y reserva de administración.

## Pasos

1. Leer las trece parejas. La clave n1-bandeja se conserva junto a las etapas numéricas y no se confunde con n10. El índice distingue programada, cerrada y verificada. Una etapa sin spec, un nombre duplicado o un cierre sin código falla con ruta exacta.
2. Vincular con Diseño un manifiesto del lienzo independiente. Validar una referencia aprobada, otra propuesta y una ausente. Solo la aprobada habilita programación de UI. Una etapa técnica sin UI debe poder cerrar sin tablero falso.
3. Registrar hechos versionados con dueño único por DI. Verificar que una comunicación simple pueda existir sin Automations, Forms, WhatsApp o Integraciones. Reservar la clave `automations` al módulo comercial. `Notifications` sigue nombrando al núcleo.
4. Acordar con Identidad el comienzo del período en la transición legítima a activo, cierre al perder pertenencia y nueva identidad al reingresar. Acordar con E10 el contrato de idempotencia, destino, mantenimiento, baja y cierre. Cada requisito tiene una etapa consumidora, sin realizar un segundo desarrollo de transporte.
5. Clasificar cada operación por acceso, autoridad del origen, guardado humano o writer. Verificar el inventario calculado de excepciones con un ejemplo nuevo legítimo y otro sin razón. La propuesta de cobertura debe rechazar este último.

### Orden de implementación

El [plan de N0](plan.md#back) asigna archivos y pruebas por tarea. Después de K1, el orden del back comienza en `scripts/arneses/conformidad/etapa.mjs` y termina la parte específica en `tests/ArquitecturaBaseMultitenant.ArchitectureTests/CapabilityCoverageTests.cs`. En paralelo, el front comprueba manifiesto, recorridos y clave de cierre sin introducir funcionalidad.

## Acciones del asistente

No hay acciones de negocio, herramientas ni datasets para publicar. Definir el test de clasificación que diferencia sesión propia, edición estructurada, propuesta simple, operación con mandato y acción exclusiva humana. Probar que el alta de un writer sin acción y una ruta sin clasificación fallen.

## Aceptación de contrato

### AV-00A · Descubrimiento completo

El índice parte de la clave y la línea Spec del plan. Resolver la ruta exacta, el manifiesto separado NT y sus pares móviles antes de evaluar alineación, galería, recorrido y estado documental. Contar también lo esperado cuando la búsqueda devuelve cero.

**Prueba.** Sobre una copia de las 13 parejas y 24 recorridos, ocultar una spec, apuntar N1 a N10, quitar M-NT-Abrir y borrar el estado alternativo de la 41 en cuatro variantes distintas.

**Resultado exigido.** El control sano encuentra 13 pares, 122 tableros y 244 pasos. Cada variante falla por archivo, pareja, tablero o estado, con la clave precisa. Un plan solo nunca da conformidad.

Contar también por separado las parejas V3B–V3E y las 25 parejas de NA-Revision de AV-00E. En el recorrido de cada dispositivo resolver los 150 pasos de NA en sus cuatro grupos. Retirar un par o sustituir su identidad debe fallar aun cuando NT esté completo.

**Presentación vigente.** Además de los 24 recorridos de origen, cruzar el [índice de modernización](../../revision-transversal.md) con las 61 tareas F y sus pares. Las ocho guías V3B–E suman 2836 pasos entre ambos dispositivos. Los cuatro recorridos transversales reutilizan 264 de esos pasos contando repeticiones. No mezclarlos con el total NT. En una copia retirar solo la pareja móvil de 61 o la situación de hora repetida de V3D. El control debe identificar N12 F4 o N8 F3 aunque NT siga completo.

### AV-00B · Cierre sin colisiones

La clave lleva familia e identificador íntegros desde la extracción de tareas hasta el cierre. Leer formatos históricos sin reinterpretar un número de E como N. Resolver el conjunto explícito de cerradas por repo y comprobar la paridad, sin inferir cierres consecutivos.

**Prueba.** Cerrar E1 en la muestra, dejar N1 abierta e insertar un 501 temporal en N10. Seleccionar N0 y extraer las tareas de los dos carriles desde K1.

**Resultado exigido.** N1 sigue abierta. El 501 impide cerrar solo N10. N0 se valida sin inventar una pantalla. El conductor conserva las dependencias de cada tarea sin mezclar planes.

### AV-00C · Clasificación de capacidades

Cruzar verbo y plantilla normalizados con acceso efectivo, acción, adaptador del editor y writer. Incluir los accesos compartidos y Company con Business. Las excepciones humanas y lecturas con cuerpo deben ser exactas y tener motivo y prueba negativa. Contrastar contra el inventario de cada etapa al incorporarla.

**Prueba.** Quitar un writer declarado, publicar una confirmación humana, dejar un POST compartido sin clasificar e intentar usar una lectura para reservar un cupo.

**Resultado exigido.** Cada variación se rechaza por separado. GET tampoco concede una herramienta automáticamente. El límite de excepciones históricas se mantiene en 105. Registrar el recuento del corte en K0.

### AV-00D · Propiedad de cada origen

El descriptor declara tipo y versión, autoridad, ámbito, episodio, referencia causal, vigencia, política de visibilidad por lote y recuperación. Clasificar las nueve fuentes actuales según la ficha de Notificaciones. Una fuente calculada conserva la decisión en su área. El historial requiere una transición identificable y confirmada.

**Prueba.** Simular fuente ausente, respuesta parcial, versión futura, permiso retirado y pérdida de la señal tras el commit. Comparar dos copias y un lector anterior.

**Resultado exigido.** Un origen incompatible queda aislado. Parcial no significa cierre. Sin autorización no aparecen datos ni contadores. La recuperación usa la misma identidad. Sin módulo el núcleo sigue resolviendo los orígenes restantes.

### AV-00E · Autoridad y canales

Inventariar por operación las decisiones D1–D7, dueño del hecho, clasificación H01, comprobante H07 y productor único. En N0 usar dobles sin emitir. Verificar avisos protegidos de E10 sin programarlos de nuevo.

**Prueba y resultado exigido.** Retirar la prueba de denegación de un canal, duplicar un productor o quitar un origen certificado. El control detecta cada defecto. Un origen nuevo con otro esquema se incorpora por registro sin editar el motor.

**Control de referencias.** Probar con referencias ficticias que una variante o un solo ancho no se reconoce como pareja aprobada. Conservar el caso sin interfaz de N0.

## Qué verificar al arrancar

Comparar el corte del back, front y E10. Verificar compatibilidad de claves, catálogo de permisos, topología y lectores anteriores. La validación de N0 admite dobles. Ningún resultado simulado acredita capacidad productiva.

## Decisiones tomadas

Inventario N0–N12, claves alfanuméricas, lector de versiones y lienzo separado comprobables. Deja contratos de extensión, sin emisión.

Trazabilidad de los criterios en la [matriz de correcciones](../../trazabilidad.md). NOT-004, NOT-007, NOT-009, NOT-013, NOT-014, NOT-015, NOT-030.

## Fuera de esta etapa

Quedan fuera las pantallas funcionales, la elección de proveedores y la ejecución de traslados. E10 conserva la propiedad de transporte, aceptación entre destinos y barreras. N1 implementa el período acordado y sus tablas.

## Cómo se cierra

Retirar una referencia de spec en una copia controlada y esperar error. Restaurarla y resolver el plan y su única spec. Registrar un origen de ensayo dos veces y rechazar la composición. Probar reingreso, módulo retirado y receptor de otra generación con dobles.

| Dado | Cuando | Entonces |
|---|---|---|
| Una pareja bien formada | Cambiar solo el título de la etapa | La clave persiste y se leen ambos archivos |
| Una etapa cerrada con contrato temporal | Dejar un 501 en una copia | El control señala la acción y el dueño antes del cierre |
| Vigencias y entrega ensayadas | Cambiar asignación entre reserva y aceptación | Se consulta al mismo dueño del efecto sin admitir trabajo en el destino viejo |

## Requisitos previos

Mantener íntegros los controles de etapas anteriores y no ejecutar envíos. Registrar por separado los requisitos de E10, del catálogo comercial y de los conectores pendientes.
