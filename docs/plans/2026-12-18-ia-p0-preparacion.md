# P0 · Preparación, diseño y pruebas técnicas

**Estado:** pendiente · propuesta sin autorización de implementación. [Plan maestro](2026-12-18-ia-plan-maestro.md).

**Spec:** [P0 · contrato y escenarios](formularios/ia-p0-preparacion.md)

Separar las decisiones que necesitan evidencia y conservar cada recorrido al unificar pantallas. Alcance original · Transversal · K0 y K1.

## Forma de trabajo

Preparación documental y pruebas aisladas cuando se autoricen. Cada prueba tiene su propia salida. Sin activar clientes ni cambiar el producto. Referencias de partida · canvas.json y los detectores de scripts/arneses.

## Contrato

Aplicar el [contrato transversal de identidad por canal](formularios/ia-p1-capacidades-parte-identidad.md) en la tarea «Base de identidad».

Aplicar [un motor de preguntas, varios canales](2026-12-18-ia-plan-maestro.md#un-motor-de-preguntas-varios-canales). Ver la tarea Mapa de contexto y el alcance específico de la spec. Se conserva la funcionalidad del área con el panel cerrado o el módulo apagado.

El protocolo de cada comparación y los criterios de rechazo están en la spec. El resultado no autoriza implementación.

## Tareas

| ID | Responsable | Trabajo y prueba de aceptación | Estado |
|---|---|---|---|
| K0 | Contrato | Comparar los SHA del informe con main, cotejar contratos, inventario del front y dependencias del coordinador. Contrastar las fichas de Asistente, Plataforma, Reportes, Roles y WhatsApp con el código si estado-docs marca cambios posteriores. Confirmar evidencia reproducible y autorización por entorno. | Pendiente |
| K1 | Contrato y diseño | Antes de medir, fijar protocolo, presupuesto, límites y descarte por alternativa. Contrastar el arnés de planes y sus pruebas con el inventario real sin cambiar el orden aprobado. Fijar el contrato, la matriz y las diferencias de diseño antes de dividir tareas. | Pendiente |
| Mapa | Diseño · front | En docs/design/estudio y recorridos vincular cada estado con conservar, integrar o reemplazar y destino equivalente. Comprobar 134 pares, 1.036 pasos y aprobación de diferencias. No borrar referencias. | Pendiente |
| Control | Back · herramientas | Al convertir una propuesta en etapa, registrar clave y dependencias. Migrar la referencia del detector de propuestas a la etapa y probar la selección de spec y partes por conformidad. Mantener cobertura de escritorio y teléfono y de FRM/WA. H-09. | Pendiente |
| Datos | Back · arquitectura | En el inventario H01 de E10-H clasificar datos de P1–P6, secretos, reservas y evidencias. Revisar H07 para entrega, reintento y cambio de destino. Probar que la recuperación usa el destino vigente. | Pendiente |
| SQL | Back · K0-SQL | KAN-477 y KAN-784 en laboratorio descartable. Ejecutar pasos 1–3 y comparar con consulta de control. Emitir ADR para 322 solo con aislamiento, exactitud, costo y latencia aceptados. Si falla, bloquear solo la variante afectada. | Pendiente |
| OAuth | Back y front · K0-OAuth-MCP | Ensayar paso 4 con entorno de identidad separado. Confirmar matriz cliente × método × acceso, consentimiento y revocación. Un fallo conserva la vía técnica admitida. | Pendiente |
| Code Mode | Back · arquitectura y seguridad | Evaluar en [laboratorio de solo lectura](formularios/ia-p0-preparacion.md#code-mode-en-el-asistente) qué preguntas nuevas resuelve el Asistente al combinar herramientas mediante código generado. Comparar con selección bajo demanda y operaciones tipadas. Exigir aislamiento, revocación en curso y apagado seguro. Entregar a K1 una recomendación con evidencia, costo y límites. | Pendiente |
| Cruce de fuentes | Back · arquitectura y seguridad | Evaluar [datos internos y MCP externos por empresa](formularios/ia-p0-preparacion.md#cruce-de-datos-internos-y-mcp-externos-por-empresa) con dobles. Comparar un cruce tipado con Code Mode aislado. Comprobar permisos por fuente, exactitud y ausencia de transferencias entre orígenes. Entregar a K1 un dictamen independiente y las decisiones que exigiría ampliar KAN-476. | Pendiente |
| WhatsApp Internos | Back · WhatsApp, IA y seguridad | Evaluar [consultas de empleados por texto y audio](formularios/ia-p0-preparacion.md#consultas-de-empleados-por-whatsapp) sobre datos internos y MCP externos simulados. Comparar con Inicio para cada empleado. Entregar a K1 un dictamen por modalidad y política de privacidad, con las restricciones de entrega y los cambios que requeriría ampliar KAN-476. | Pendiente |
| Voz a pedido | Back · WhatsApp, IA y seguridad | Evaluar [respuestas por nota de voz](formularios/ia-p0-preparacion.md#respuestas-por-nota-de-voz-a-pedido) en WhatsApp Internos cuando el formato autorizado sea audio. Comparar síntesis local y proveedores compatibles con P2. Entregar a K1 un dictamen de privacidad, fidelidad en español rioplatense, latencia y costo por organización. | Pendiente |
| Preferencia de respuesta | Back y front · identidad y WhatsApp | Evaluar en [Mi cuenta por organización](formularios/ia-p0-preparacion.md#preferencia-de-respuesta-por-organización) cómo elegir audio, texto o el mismo formato de la consulta. Simular cambio, restablecimiento y excepción puntual. Entregar a K1 la matriz de formatos permitidos, restricciones y casos que requieren aclaración. | Pendiente |
| Cambio por WhatsApp | Back y front · identidad y WhatsApp | Evaluar [cambiar la preferencia propia desde Internos](formularios/ia-p0-preparacion.md#cambio-por-whatsapp) por texto o audio sin abrir el portal. Comparar la confirmación en el chat con Mi cuenta. Entregar a K1 los riesgos, las condiciones de rechazo y la enmienda que requeriría esta excepción a la ADR 0068. | Pendiente |
| Elección de voz | Back y front · identidad, IA y WhatsApp | Evaluar [la voz por empleado y organización](formularios/ia-p0-preparacion.md#elección-de-voz) desde Mi cuenta y WhatsApp Internos por texto o audio. Comparar muestras pregeneradas con síntesis a pedido. Entregar a K1 criterios de privacidad, calidad del español rioplatense, licencias, costo y retiro de voces. | Pendiente |
| Salida | Contrato y diseño | Consolidar resultados en ADR, contrato y diferencias de los tableros afectados. Verificar que cada decisión libera únicamente las tareas correspondientes. | Pendiente |
| Mapa de contexto | Diseño y arquitectura | Clasificar pantallas por acceso y módulo, con fuente aprobada, permiso, operación, referencia, manual y retorno. Conservar cada guía anterior. Revisar las ocho parejas de contexto, los 41 estados y las cuatro marcas. | Pendiente |
| Base de identidad | Arquitectura y diseño | Cruzar las nueve parejas Id, sus 46 estados y las reglas de identidad con las fichas y contratos de ambos repos. En K0-OAuth-MCP probar cliente personal, retorno, renovación, revocación y audiencia sin reutilizar al cliente web. | Pendiente |
| Cierre | Responsables de área | Actualizar decisiones, guía de túnel y guía de desarrollo. Comprobar enlaces, caso «Para probar», manual por acceso y publicación en Mintlify cuando se entregue la funcionalidad. | Pendiente |

## Texto para los chats

**En cada tarea, también al retomarla.** Aplicar [revisión previa y alternativas](formularios/ia-p0-preparacion.md#revisión-previa-por-tarea) para P0. Leer las fichas de las rutas tocadas y vincular la operación con un ejemplo real, su prueba y el control manual que falte. Conservar las decisiones vigentes.

- **Contrato.** «Leé el maestro, ia-p0-preparacion y sus referencias. Confirmá K0 y K1 del tramo autorizado. Detené solo el tramo sin evidencia o decisión, sin ampliar alcance».
- **Back.** «Aplicá el contrato para el mapa y la evidencia de cada prueba. Seguí las filas de back y compartidas. Probá denegación y recuperación en la capa dueña. No uses proveedores reales sin permiso».
- **Front.** «Usá el contrato y las guías propio, operacion, constructor, mcp, dueno, empleado, admin, flujoorg, flujoplat, datosorg, datosplat, atencion, operador, agente. Cubrí los estados asignados a P0 en ambos anchos, permisos y errores, preservando los tableros aprobados. Entregá el mapa sin tocar el producto.»

## Revisión y cierre

Revisar uso real, entradas hostiles, volumen, reglas y diferencias con la spec. Revisión adversarial de las filas que toquen identidad, permisos, efectos externos, datos o aislamiento. Aplicar [cierre común](2026-12-18-ia-plan-maestro.md#cierre-y-regresiones). Una prueba inconclusa sigue pendiente.

## Verificación de la etapa

Comprobar IdMapa e IdAutorizar en las guías ia-identidad-escritorio e ia-identidad-telefono. Verificar la denegación con permisos retirados en el caso de esta etapa.

Sumar CtxRol, CtxLista, CtxBorrador, CtxCosto, CtxCanal, CtxOrigen, CtxDatos y CtxPersona en las guías ia-contexto-escritorio y ia-contexto-telefono del Estudio. Probar volver y quitar referencia sin guardar ni perder filtros. Contrastar interfaz, voz y texto con la misma autorización donde corresponda. Distinguir simulación, experiencia en dispositivo y prueba real.

Reproducir fallo de aislamiento, cliente delegado incompatible y referencia móvil rota. El control detiene la entrega afectada y conserva disponibles las demás.

En Code Mode contrastar la respuesta con el cálculo independiente, retirar el permiso entre dos lecturas y antes de entregar, y agotar el presupuesto de una organización mientras otra consulta. Desactivar el ejecutor y comprobar que siguen disponibles las consultas habituales.

En Cruce de fuentes inspeccionar qué recibió cada MCP simulado y el modelo. Repetir con identificadores iguales en dos empresas, una fuente incompleta y un permiso revocado en otra réplica. Verificar que el Asistente distingue «sin reserva» de «no se pudo comprobar» sin revelar datos ajenos.

En WhatsApp Internos repetir la misma consulta escrita y grabada con dos empleados de distinto alcance. Revocar el vínculo durante la transcripción y un permiso cuando la respuesta ya está en cola. Comprobar que ninguna entrega tardía, reanudación o copia en la bandeja revela información privada.

En Voz a pedido probar «respondeme por audio» por escrito y hablado y el regreso al formato habitual en el turno siguiente. Inspeccionar qué reciben el sintetizador y Meta simulados. Revocar durante la síntesis y después de subir el audio, antes de enviarlo. Exigir cero envíos indebidos y cero cargos duplicados.

En Preferencia de respuesta probar las tres opciones con texto, audio y ráfagas mixtas. La misma persona elige audio en una organización y texto en otra. Cambiar una elección mientras hay una respuesta en cola y verificar que no afecta a la otra organización ni a otro empleado. Deshabilitar voz, agotar presupuesto y suspender la membresía en pruebas separadas.

En Cambio por WhatsApp simular «desde ahora respondeme por audio en Norte» y «esta vez por audio» por escrito y por voz. Solo el primer pedido propone guardar. Probar también consultar, elegir texto, seguir el formato de entrada y restablecer el valor de la organización. Verificar desde Mi cuenta que el cambio confirmado aparece una sola vez y que Sur conserva su preferencia. Repetir en sentido inverso.

Probar transcripción dudosa, instrucciones incrustadas en datos externos, remitente ajeno, canal Clientes, vínculo vencido, cancelación, propuesta reemplazada y confirmación reenviada o tardía. Cambiar la preferencia desde el portal o retirar el permiso en otra réplica antes de confirmar. Exigir cero cambios indebidos. Ante duplicados o respuesta perdida, recuperar el resultado autorizado sin repetir el guardado, el aviso ni el cargo. Mantener la confirmación en el portal si el chat no acredita identidad, intención y alcance.

En Elección de voz simular un catálogo de voces sintéticas aprobado por Plataforma. Cada organización habilita un subconjunto y elige una predeterminada. Excluir clonación y grabaciones personales. Probar muestras con una frase ficticia fija, sin historial, datos del empleado ni texto libre. Comprobar permisos, presupuesto y límites de reproducción y envío antes de ofrecerlas.

Elegir una voz en Mi cuenta para Norte y otra por WhatsApp para Sur. Comprobar ambas elecciones desde los dos canales y restablecer solo Norte. Escuchar una muestra no guarda cambios. Ante «elegí la segunda», verificar la lista presentada y su versión. Si cambió, volver a ofrecerla. Probar referencias de otra organización, suplantación, confirmación duplicada y edición simultánea. Exigir que nadie cambie la voz de otro empleado ni active respuestas de audio al elegirla.

Retirar la voz antes de confirmar, durante la síntesis y con el mensaje en cola. Descartar la salida afectada y conciliar el costo una sola vez. Evaluar ofrecer la predeterminada vigente con confirmación o texto autorizado, sin sustituir proveedor ni enviar datos a otro destino. Verificar que, si se revoca el acceso, se bloquean las muestras y la respuesta privada.

Validar manifiestos y guías existentes. No corresponde E2E de aplicación para el laboratorio.

## Relación con otras etapas

E10-H para las decisiones de datos. Diseño, pruebas SQL, herramientas, OAuth y Code Mode avanzan de forma independiente. P0 entrega a cada plan solo su requisito.

## Cambios al contrato

## Para decidir

Recomiendo una entrada por tarea y conservar los detalles en opciones avanzadas. La alternativa de tres entradas paralelas duplica recorridos. Aprobar las diferencias antes de programar cada pantalla.
