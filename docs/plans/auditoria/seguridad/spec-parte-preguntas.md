# Seguridad · Preguntas por operación

**Estado:** en curso · Catálogo de K1 y aplicación prevista en B1 del [plan](plan.md). Los diez pasos actuales siguen vigentes.

## Cuándo se pregunta

El autor enumera operaciones y dependencias en la matriz del plan. El detector contrasta los cambios reales y agrega preguntas por unión de señales. Una ruta aporta también los riesgos del servicio y sus consumidores. Una edición de front sigue el contrato hacia la API. Un archivo compartido activa todos sus consumidores registrados. Si el inventario queda incompleto se pide clasificarlo. Una ruta nueva no queda exenta por no tener historial.

Antes de programar, cada pregunta activa debe tener una respuesta y una tarea con prueba. Al cerrar se exige el resultado de esa prueba. Las 13 preguntas siguientes se ubican dentro de los pasos vigentes. Si una premisa ya contiene parte de la respuesta, se enlaza su tarea. No se copia el texto. Las referencias V y A llevan al [primer grupo](spec-parte-casos.md) y al [segundo](spec-parte-canales.md).

Sección generada desde el [catálogo](../../../../scripts/arneses/seguridad/catalogo.mjs). [Cómo actualizarla](../../../../scripts/arneses/seguridad/instrucciones.md).

<!-- catálogo -->
## Q01 · ¿Quién autoriza cada verbo y hasta dónde puede delegar?

**Paso 3.** Rutas, cambios de rol o acceso de Plataforma. Casos principales V01, V07, A05, A06, A08.

**Respuesta exigida.** Acceso, permiso efectivo, empresa, titular, segundo factor y evento previo donde corresponda. La API decide aunque el botón no aparezca.

**Comprobación.** El lector no borra. La falla del registro de entrada impide abrir el ámbito de Plataforma.

**Señales.** ruta, rol, plataforma, permiso · `docs/rules/permisos.md`

## Q02 · ¿Qué aísla filas, propiedades y totales al cambiar de persona, empresa u organización?

**Paso 3.** Identificador, filtro, consulta, tabla o publicación. Casos principales V02, A01, A02, A03, A04.

**Respuesta exigida.** Clasificación privada, pública o compartida. Nombrar claim, política RLS, filtro y alcance del participante. Explicar las diferencias entre acceso personal, empresarial y sitio público.

**Comprobación.** Comparar recurso propio, ajeno e inexistente y dos empresas en A. Repetir con el rol real de PostgreSQL y una conexión reutilizada.

**Señales.** identificador, consulta, tabla, publicacion, filtro · `docs/rules/multitenancy.md`

## Q03 · ¿Qué prueba titularidad y qué deja de servir al vencer, consumir, suspender o salir?

**Paso 3.** Ingreso, recuperación, métodos o sesión. Casos principales V08, A09, A10, A11, A12, A13.

**Respuesta exigida.** Destino, propósito, expiración, contador, bloqueo y sesiones afectadas. Mantener ADR 0043 y evitar que se reconozca al operador antes de verificar.

**Comprobación.** Con reloj de prueba, contrastar el instante previo y el de vencimiento. Dos verificaciones concurrentes crean a lo sumo una sesión.

**Señales.** ingreso, recuperacion, sesion · `docs/rules/api-http.md`

## Q04 · ¿Qué valores decide el servidor y qué límites impone a lo que recibe?

**Paso 4.** Importes, filtros, cambios de dueño, lotes o parámetros. Casos principales V03, V04, A18, A19.

**Respuesta exigida.** Fuente autorizada de costo, moneda, estado y propietario. Campos editables, validador, error y tope configurable. Listas permitidas para orden y filtros.

**Comprobación.** Comparar límite válido y primer valor fuera de rango. Revisar persistencia, totales y ausencia de efectos al rechazar.

**Señales.** importe, filtro, lote, parametro · `docs/rules/validacion.md`

## Q05 · ¿Qué impide repetir el efecto con otra clave, otra copia o una versión vieja?

**Paso 4.** Creación, envío, edición, reintento o reentrega. Casos principales V05, A20, A21, A34.

**Respuesta exigida.** Identidad de negocio separada de la clave de reintento, versión, ámbito, transacción, reserva y recuperación tras fallar la confirmación.

**Comprobación.** Dos solicitudes concurrentes producen un efecto. Verificar también reintento tras commit y cuerpo distinto con la misma clave.

**Señales.** creacion, envio, edicion, reintento · `docs/rules/idempotencia.md`

## Q06 · ¿Quién paga, qué se reserva y cómo se recupera el presupuesto?

**Paso 8.** Operación con costo o cuota. Casos principales V12, A35.

**Respuesta exigida.** Persona, organización, clave financiadora, ventana y zona, autoridad, concurrencia y consumo incierto. Nombrar el origen del límite y a quién llega la alerta.

**Comprobación.** Con un lugar disponible, dos réplicas compiten. Comprobar admisión, contador y llamadas al doble. Cambiar la zona no regala otro cupo.

**Señales.** costo, cuota · `docs/rules/cuotas.md`

## Q07 · ¿Quién puede recibir cada copia y qué ocurre hasta conocer su seguridad?

**Paso 8.** Archivo, audio, exportación, derivado o eliminación. Casos principales V10, A22, A23, A24, A25, A37.

**Respuesta exigida.** Uso, tamaño, tipo real, veredicto, limpieza, permisos al abrir y entregar, retención, miniatura y última referencia. En Excel incluir tipos de celda.

**Comprobación.** Separar formato válido de veredicto favorable. Revocar durante la apertura y comprobar que no sale contenido nuevo.

**Señales.** archivo, audio, exportacion, eliminacion · `docs/rules/archivos.md`

## Q08 · ¿Qué puede descubrir, ejecutar y recibir cada identidad por cada canal?

**Paso 7.** Asistente, documentos, acciones, reportes, voz, WhatsApp o MCP. Casos principales V09, A26, A27, A28, A29, A30.

**Respuesta exigida.** Identidad registrada, sesión o delegación vigente, módulo, permiso, contexto permitido, confirmación ligada al contenido y destinatario. Separar datos externos de instrucciones.

**Comprobación.** Con proveedor simulado retirar acceso en cada barrera, apagar el módulo e invocar por nombre. Revisar historial, adjuntos y entregas diferidas.

**Señales.** asistente, accion, reporte, voz, whatsapp, mcp · `docs/rules/capas-y-flujo.md`

## Q09 · ¿Qué autoridad prevalece al perder Redis o recuperar un dato anterior?

**Paso 8.** Caché, permisos, sesión compartida o varias réplicas. Casos principales A07.

**Respuesta exigida.** Generación, clave con alcance, fuente durable y política de contingencia. Identificar qué copia deja de ver el cambio y cómo converge.

**Comprobación.** Revocar desde una copia y repetir desde la otra durante la caída y tras recuperar. Conservar la organización testigo.

**Señales.** cache, permiso, replicas · `docs/rules/cache.md`

## Q10 · ¿Cómo se acredita origen, destinatario, vigencia y destino de red?

**Paso 8.** Eventos de proveedor, URL remota o conector. Casos principales V06, A31, A32, A33.

**Respuesta exigida.** Contrato de autenticidad, orden de eventos, dueño de cada clave, política de salida y revisión de cada redirección. No reenviar credenciales a otro ámbito.

**Comprobación.** Comparar evento válido, rechazo, duplicado y fuera de orden. El adaptador simulado registra cero destinos prohibidos.

**Señales.** evento, url, conector · `docs/rules/modulos.md`

## Q11 · ¿Qué impide que el navegador mezcle accesos, confíe en contenido o permita acciones de otro origen?

**Paso 5.** Pantalla, navegación, autenticación web o respuesta con texto. Casos principales A14, A15, A16, A17.

**Respuesta exigida.** Cancelación de consultas, claves de caché, borradores, cookies por host, antifalsificación donde corresponda, orígenes, marcos y renderizado seguro.

**Comprobación.** Cambiar de organización con una consulta en vuelo. Inspeccionar también historial, otra pestaña, respuesta de error y accesibilidad del mensaje.

**Señales.** pantalla, navegacion, cookie, texto · `docs/rules/api-http.md`

## Q12 · ¿Qué datos salen en paquetes, diagnósticos y automatizaciones y quién podría leerlos?

**Paso 9.** Cambios de dependencias, compilación, secretos o telemetría. Casos principales V11, A36, A38.

**Respuesta exigida.** Origen del artefacto, permisos de CI, dependencia y licencia, variables de servidor y campos admitidos en logs. Solo marcadores ficticios.

**Comprobación.** Revisar binario distribuible, mapas, trazas y cola de fallos con datos sintéticos. Reportar clase y ubicación sin imprimir valores.

**Señales.** dependencia, compilacion, secreto, telemetria · `docs/rules/logs.md`

## Q13 · ¿Qué queda accesible tras restaurar o revocar y cómo se verifica el plazo?

**Paso 10.** Respaldo, operación crítica, recuperación o rotación. Casos principales A39, A40.

**Respuesta exigida.** Responsable, versión, entorno aislado, indicadores y límites aprobados, contención y reversión. Separar simulacro de verificación en destino.

**Comprobación.** Restaurar datos ficticios sin conexiones externas, comparar permisos y medir pérdida y tiempo. Rechazar evidencia de otro perfil.

**Señales.** respaldo, recuperacion, rotacion, incidente · `docs/rules/auditoria.md`
<!-- catálogo -->

## Ejemplo trabajado para el autor y su IA

Una persona de la organización A pide exportar registros de Formularios. Una segunda persona puede leer pero no exportar. Otra organización B tiene una fila testigo con el mismo texto de búsqueda. El pedido cruza Q01, Q02, Q04, Q07, Q09 y Q11. Si el contrato también permite solicitarlo por el Asistente, Q08 se comprueba por cada canal habilitado. El ejemplo no habilita esa acción.

| Momento | Decisión que debe escribirse | Cómo distinguir un fallo real |
|---|---|---|
| Antes de comenzar | Copiar el permiso efectivo, la ruta y las columnas desde el contrato vigente. Identificar el archivo de prueba de la exportación. | Si el permiso o la ruta no están en el inventario, falta clasificación. |
| Control permitido | Exportar desde A con permiso y comprobar filas, columnas y formato. | Una respuesta vacía en ambos casos no demuestra aislamiento. |
| Control rechazado | Comparar el lector sin permiso con un recurso de B. | El primero recibe el rechazo contractual. El segundo no revela existencia ni cifras. |
| Durante la generación | Detener la escritura con una barrera de prueba, revocar el permiso, confirmar la revocación y continuar. | A24 exige que no se entregue el archivo. Comprobar también que el cliente no muestre un enlace utilizable. |
| Reintento y cierre | Volver a autorizar el nuevo pedido y revisar archivos transitorios, contenido de celdas y registros. | A25 exige celdas de texto para entradas libres. Una prueba de revocación por sí sola no alcanza. |

## Aplicación de las preguntas al propio arnés

El proceso de ingeniería también tiene límites de confianza. Esta es la respuesta que deben respetar K1, B1, B2 y B10 al diseñarlo.

| Pregunta | Decisión para SEG | Prueba del arnés |
|---|---|---|
| Q01 | El autor propone, el revisor contrasta y CI verifica. Ningún texto del PR autoriza una excepción. | SEG-07 rechaza una exclusión que solo figura en el candidato. |
| Q02 | Los insumos pertenecen al par de repositorios y revisiones. No hay filas de clientes. | SEG-06 separa dos ramas con la misma ruta. |
| Q03 | Sin inicio de sesión del producto. El detector no necesita una credencial de cliente. | SEG-09 se ejecuta fuera de sesiones de usuario. |
| Q04 | ID, operación, ruta y selector pertenecen a listas validadas. Los límites de negocio se leen del contrato de cada caso. | SEG-02 rechaza un identificador duplicado o una ruta fuera del clon. |
| Q05 | El mismo corte produce las mismas selecciones aunque se repita la actualización. | SEG-02 y SEG-06 conservan respuestas y evitan duplicados. |
| Q06 | Sin llamadas a modelos o proveedores. Una prueba pesada compartida se asigna al ejecutor una sola vez por variante. | SEG-06 cruza mil referencias repetidas con el número de ejecuciones. |
| Q07 | Solo fuentes y resultados técnicos locales. No se ingieren adjuntos de personas. | SEG-06 rechaza referencias a archivos ajenos a la ejecución. |
| Q08 | El agente consume el diagnóstico. Carece de herramienta de producto para modificar el dictamen. | SEG-07 conserva la decisión aunque el texto indique que ya se aprobó. |
| Q09 | Sin Redis propio. Las corridas concurrentes usan directorios separados por ejecución y repositorio. | SEG-06 impide que una corrida lea el resultado de la otra. |
| Q10 | No sigue enlaces remotos del cambio ni inicia conexiones desde el detector. CI entrega los insumos verificados. | SEG-09 deja incompleta una dependencia ausente sin resolverla por red. |
| Q11 | Sin interfaz de producto. Tratar las etiquetas del informe como texto y acotar los enlaces a referencias de código. | SEG-06 conserva una etiqueta de ejemplo como texto sin interpretar instrucciones de CI. |
| Q12 | Ninguna salida libre de pruebas pasa directamente al resumen. Usar valores técnicos permitidos y fixtures sintéticos. | SEG-06 incluye el marcador de privacidad y verifica su ausencia en todas las salidas. |
| Q13 | Operación restablece el último catálogo probado junto con su lector compatible. Las regresiones siguen visibles. | SEG-09 compara el dictamen de la última pareja válida antes y después de recuperar. |
