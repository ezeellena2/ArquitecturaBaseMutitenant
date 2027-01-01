# Seguridad por operación

Para quien desarrolla, revisa o programa con IA en cualquiera de los dos repositorios. Ejecutá desde el back, con el front al lado.

```sh
node scripts/arneses/arnes.mjs seguridad --detectar
node scripts/arneses/seguridad/guia.mjs archivo whatsapp permiso
node --test scripts/arneses/seguridad/catalogo.test.mjs
```

El primer comando comprueba la integridad del [catálogo](catalogo.mjs) y la presencia de las referencias en cada índice. Un hallazgo requiere revisar la pareja de copias o reparar el catálogo. Un resultado limpio acredita únicamente el inventario. El segundo imprime la guía de los temas indicados. Sin argumentos muestra los 52 casos y todas las señales. El tercero ensaya la [política](politica.mjs) con datos ficticios. Ninguno llama proveedores, lee credenciales, corrige código ni ejecuta las pruebas de producto.

## Para cada desarrollo

1. En la [matriz](../../../docs/guides/nuevo-desarrollo.md#matriz-por-operación) identificá operación, acceso, ámbito, canal, efecto y entrega. Incluí el contrato del otro repositorio, consumidores indirectos, trabajos diferidos y el retiro de funciones. Para un arreglo, usá la prueba del cambio. Para una edición puramente editorial revisá las referencias.
2. Reuní las señales de todos esos puntos. Consultá la guía y vinculá pregunta, caso, responsable y prueba a la tarea. Una señal desconocida requiere clasificación. Revisá el catálogo completo ante dudas. La guía no deduce aún el alcance desde Git.
3. Leé las aserciones del antecedente. Registrá qué falta. Probá con identidades ficticias tanto el uso permitido como la denegación. Compará respuesta, datos finales, entregas y costo. Validá de nuevo si los permisos cambian mientras se prepara la respuesta.
4. Al cerrar comprobá la revisión de ambos repositorios, el entorno, las variantes y las aserciones realmente ejecutadas. Una omisión, una simulación o un resultado anterior deja pendiente el control real. La revisión de excepciones es independiente. El autor no puede excluir una protección necesaria para una operación habilitada.

**Ejemplo.** Al enviar un archivo por WhatsApp, `archivo whatsapp permiso` combina Q01, Q07, Q08 y Q09. Contrastá el envío autorizado con una revocación previa a la entrega. Verificá que el destinatario autorizado reciba el archivo correcto y que tras la revocación no salgan bytes ni enlaces. Si intervienen cuotas, eventos de proveedor o reintentos, sumá `cuota evento reintento`.

## Revisión del sistema existente

Revisá también operaciones que no cambiaron. Para cada grupo recorré el inventario completo al adoptar el control. Después repetí lo afectado en cada PR y lo dependiente del entorno antes de habilitarlo y tras un cambio de configuración. Usá los [límites de auditoría](../../../docs/operations/auditoria-tecnica.md#límites-aprobados) para las mediciones. Conservá las salidas técnicas redactadas en `.local/`.

| Superficie | Punto de partida | Qué falta acreditar y quién lo toma |
|---|---|---|
| Acceso y aislamiento · Q01–Q03, Q09 | [Cadena de la API](../../../src/ArquitecturaBaseMultitenant.Api/Program.cs), políticas y [RLS](../../../docs/rules/multitenancy.md) | Back cruza rutas y permisos con filas, empresas, sesiones, conexiones reutilizadas y pérdida de Redis. Probar revocación entre réplicas aun con una petición en curso. |
| Datos, efectos y costo · Q04–Q06 | Validación, transacciones, idempotencia y [cuotas](../../../docs/rules/cuotas.md) | Back compara saldo y efectos tras reintentos, concurrencia y errores entre copias. Operación contrasta consumo y alertas por organización con A16.4. |
| Archivos · Q07 | [Ingreso de archivos](../../../src/ArquitecturaBaseMultitenant.Infrastructure/Files/FileIntake.cs) y [despliegue](../../../docs/despliegue/archivos.md) | Antes de recibir archivos de clientes, Operación debe activar y verificar el análisis de malware. Back debe comprobar retención del original y derivados mientras el veredicto falte o sea adverso. La inspección de formato cubre solo parte de V10. |
| Asistente, canales y proveedores · Q08, Q10 | [Asistente](../../../docs/features/asistente.md), [MCP](../../../docs/features/mcp.md) y [colas](../../../docs/rules/rabbitmq.md) | Back contrasta descubrimiento, ejecución y entrega por canal. Incluye confirmación, revocación, destinatarios, destinos de red y reentregas. Usar adaptadores simulados. Registrar un cliente HTTP solo cubre la configuración de A32. |
| Navegador y borde · Q11, Q03, Q06 | Cookies, cabeceras y cuotas en la API. [Configuración prevista del borde](../../../docs/despliegue/azure.md) | Front verifica cambio de organización, respuestas tardías y renderizado. Operación comprueba origen restringido, firewall web, límites y tráfico legítimo de Meta y MCP en destino. La configuración efectiva queda por comprobar. |
| Entrega de software · Q12 | Flujos de secretos y compilación de ambos repositorios | Responsables de CI contrastan el paquete publicado, secretos, permisos del proceso, dependencias, imágenes y licencias con A04.2–4. Una ruta YAML existente no acredita una corrida. |
| Detección y recuperación · Q13 | [Alertas y atención](../../../docs/operations/auditoria-tecnica.md#alertas-y-atención) | Operación ensaya aviso crítico a un receptor en hasta 120 s, contención, rotación y recuperación. Restaurar en aislamiento en hasta 60 min con pérdida máxima de 5 min. Verificar permisos y ausencia de reenvíos. Aplican A16.3 y A15.4. |

**Primero** comprobar V02, V08, V09, V10, V12, A02, A07, A26 y A30 en el sistema actual. En paralelo, resolver condiciones necesarias de despliegue. Una regresión del producto lleva su propio arreglo y prueba. Un problema de clasificación se corrige en el arnés. Mantener explícitas las comprobaciones pendientes de Operación.

### Qué contrastar en la primera tanda

La columna central describe aserciones de los antecedentes registrados. La última marca el alcance que hay que demostrar antes de aprobar el caso, aunque algunas variantes ya estén en otra suite.

| Caso | Qué comprueba el antecedente | Qué exigir al cerrar la operación |
|---|---|---|
| V02 | `CrossTenantIsolationTests` distingue las filas de los accesos personal y empresarial. | Probar también por HTTP la lectura y la edición. Comparar el 404 de un recurso ajeno y verificar que la ficha quedó intacta. |
| V08 | `LoginCodeConcurrencyTests` espera un solo éxito y un segundo resultado de código usado. | Sumar vencimiento, límite de intentos y recuento final de sesiones. Contrastar la cuota distribuida de A35. |
| V09 | `AssistantToolsExecutionTests` comprueba disponibilidad y denegación de herramientas según permisos. | Simular una solicitud indebida del modelo. Medir efecto, datos devueltos e historial. |
| V10 | `FileIntakeTests` contrasta los metadatos del proveedor con el contenido y verifica límites de lectura. | Verificar que el análisis pendiente o adverso alcance a todas las copias. Separar simulación de validación del almacenamiento real. |
| V12 | `AssistantFinanceTests` compara consumos y reservas entre hosts y ante finalizaciones repetidas. | Incluir audio, chat y reintentos, verificar la facturación y la recepción del aviso por quien corresponde. |
| A02 | `RlsBarrierTests` comprueba invisibilidad, cero filas ajenas modificadas y rechazo de escritura fuera del ámbito. | Contrastar además el acceso sin contexto y la reutilización de conexión con el rol de aplicación. |
| A07 | `RolePermissionCacheIsolationTests` comprueba la pérdida del permiso en una organización y su conservación en otra. | Repetir en una segunda réplica al interrumpir y recuperar la caché. |
| A26 | `AssistantTurnRevocationTests` verifica que una herramienta retirada no se ofrezca ni deje resultados y que se corte la entrega. | Cubrir cada punto de revocación, la reanudación y el estado de los efectos pendientes. |
| A30 | `WhatsAppAssistantAccessTests` revalida permisos y vinculación para entregar. | Repetir la misma operación por los demás canales habilitados y comprobar también las exclusiones. |

## Mantenimiento

Editá solo `catalogo.mjs` para cambiar la redacción. Conservá IDs y actualizá versión y política si cambia el contrato. Las claves `SEG-<ID>` identifican muestras sintéticas. El ejecutor de pruebas reales y su registro de selectores de confianza son trabajo posterior. El dictamen `coincide` solo expresa que una muestra en memoria coincide con su contrato. Nunca usarlo para habilitar un despliegue.

Mientras exista el plan SEG, ejecutá `node scripts/arneses/seguridad/guia.mjs preguntas` y reemplazá el bloque entre las dos marcas `<!-- catálogo -->` del anexo correspondiente. Repetí con `casos` y `canales`. El test compara las tres proyecciones. Al retirar el plan se conservan esta guía, la consulta por señales y los tests de integridad.
