# P7 · Verificación integral y salida · Especificación

**Estado:** pendiente · propuesta de diseño. [Plan](../2026-12-18-ia-p7-integracion.md) · [Plan maestro](../2026-12-18-ia-plan-maestro.md).

## Qué leer ✓

[Atención](ia-empresas-parte-atencion.md), [matriz de accesos](ia-empresas.md), [MCP](ia-empresas-parte-mcp.md) y [pruebas cruzadas](../2026-12-17-ia-empresas.md#casos-de-aceptación-añadidos). Aplicar el contrato común del maestro y la [guía de desarrollo](../../guides/nuevo-desarrollo.md).

## Qué se construye

Probar el circuito completo con permisos reales, fallos y recuperación antes de habilitarlo.

La aprobación de diseños, la presencia de acciones en el catálogo y las pruebas con dobles acreditan cosas distintas. Esta verificación separa funcionalidades instaladas, habilitadas, calificadas por modelo, simuladas y pendientes.

## Pantallas ✓

**Identidad por canal.** Las nueve parejas IA-Id y M-IA-Id, en escritorio y celular. Propuesta pendiente de aprobación.

**Contexto.** Las ocho parejas IA-Ctx y M-IA-Ctx. Usar la familia IA-Ctx del [inventario](../2026-12-18-ia-plan-maestro.md#inventario-de-diseño) y sus pares móviles. Propuesta sujeta a revisión visual.

Recorridos del maestro con datos ficticios a ambos anchos. Probar navegación por teclado, lectura asistida, vuelta atrás, errores, recuperación y cambio de acceso. Conservar aprobaciones y casos históricos aunque varias escenas desemboquen en la misma pantalla.

Guías de escritorio y teléfono en el [inventario de diseño](../2026-12-18-ia-plan-maestro.md#inventario-de-diseño) · propio, operacion, constructor, mcp, dueno, empleado, admin, flujoorg, flujoplat, datosorg, datosplat, atencion, operador, agente.

## Contrato ✓

[Identidad por canal](ia-p1-capacidades-parte-identidad.md). Ejecutar la batería para cuenta activa, contacto sin vínculo, cuenta suspendida, rol reducido, empresa distinta, autorización vencida, cliente técnico, operador y titular B2C. Repetir antes de descubrir, después de listar, con respuesta en curso y antes de confirmar. Exigir ausencia de nombres y datos ajenos, cero ejecución posterior al corte y cero efectos duplicados. Si ya hubo una entrega parcial, cesar las siguientes. En la auditoría quedan actor, canal, alcance y decisión sin contenido privado.

**Coordinación de canales.** Tras el paso 12 intercalar la prueba contextual. Abrir el panel desde Roles, quitar contexto, volver y navegar a Invitaciones. Comprobar 12 coincidencias y 2 seleccionadas. Cambiar filtro durante la lectura y revocar permisos en otra réplica. Compartir solo un campo de Forms. Repetir por audio una solicitud interna y continuar con una referencia vencida. Probar el circuito TO-087, respuesta parcial y rechazo de envío al tercero. Cerrar con una capacidad ficticia desconocida, un nuevo MCP compatible y luego retirarlos. Exigir cero cambios de lógica del agente y cero ampliación de permisos entre contextos.

Consumir contratos públicos de cada entrega sin crear APIs de verificación en producción. Cada caso identifica actor, organización, empresa, canal, estado anterior, operación, respuesta visible, efecto persistente permitido y efecto prohibido. Deshabilitar por capacidad, proveedor, cliente u origen. Los datos y configuraciones previos siguen accesibles conforme a permisos.

**Veredicto.** Para cada combinación de ámbito, canal, cliente y motor declarar verificada, bloqueada, simulada o fuera de alcance justificado. En los últimos tres casos registrar tarea y condición que habilita volver a probar. Verificar que la versión anterior pueda seguir leyendo datos y que desactivar un conector preserve la conversación general, la atención humana y el resto de orígenes.

## Datos ✓

Grupo Delta con Norte y Sur, Vecina con Centro e identificadores repetidos. Lucía administra, Bruno opera Norte, Clara solo consulta gasto, Camila es persona, Ana y Marcos atienden, Martín opera Plataforma desde otra cuenta. Usar datos sintéticos revocables y revisar trazas depuradas. Sin volcar conversaciones a ejemplos públicos.

## Pasos ✓

1. Crear la organización y las dos empresas y habilitar módulos. Verificar el acceso separado de persona.
2. Dar a Bruno permisos en Norte y a Clara solo gasto. Crear una integración técnica acotada.
3. Configurar proveedor, tope, privacidad y clave para Delta. Verificar aislamiento de Vecina.
4. Lucía prepara un asistente de Ventas con hechos, horarios, dos gestiones y ayuda privada.
5. Camila saluda y pregunta horario por audio. Comprobar cero herramientas de base o MCP.
6. Solicitar un estado privado. Fallar la verificación sin filtrar información y ofrecer una persona.
7. Volver con sesión personal válida, confirmar una gestión y recuperar el recibo sin duplicarlo.
8. Pedir atención humana. Validar pausa, motivo, espera y aviso único.
9. Ana toma mientras responde la IA, edita una sugerencia privada y envía una vez.
10. Transferir a Marcos. Validar continuidad sin borrador ajeno, resolver y devolver sin envío retroactivo.
11. Bruno propone invitar a un usuario desde Inicio. Revisar y confirmar en Usuarios, repetir la confirmación y comprobar una invitación.
12. En otro turno consultar un MCP remoto asignado. Agregar una herramienta sin cambiar el motor, resolver un homónimo y probar la alternativa local habilitada.
13. Lucía conecta SQL por túnel, verifica identidad y separa Norte de Sur. Confirmar los conteos de P6.
14. Preguntar por activos y zona 3, corregir, proponer y aprobar solo para Norte. Repetir en Sur con otro usuario autorizado.
15. Publicar dos MCP desde la misma conexión. Comparar acceso directo, publicación limitada y ausencia de permiso.
16. Usar /mcp desde cliente técnico y desde cada cliente personal validado. Revocar uno y comprobar continuidad de otro. Probar en sesión de Plataforma su propio origen.
17. Cambiar a estricta y repetir desde Inicio, WhatsApp y cliente externo. Inspeccionar las solicitudes reales del doble y el historial para detectar salidas indebidas.
18. Clara comprueba gasto por canal sin editar. Martín verifica agregado propio sin leer filas ni mensajes. Reconciliar intento incierto y retirar un módulo.

### Misma intención desde los canales habilitados

Usar el rol Vendedores de la maqueta como prueba sintética. Preguntar «¿Por qué este rol no puede consultar costos?» y después «prepará el cambio». La aplicación de referencia no necesita incorporar un módulo comercial para la prueba.

| Entrada | Información que se espera | Veredicto |
|---|---|---|
| Ficha en la web, con audio y con texto | Referencia de rol y versión | Mismo permiso desactivado, misma fuente y revisión en Roles |
| Inicio sin pantalla | Falta el rol | Pregunta por el rol, sin seleccionar el último de otra pestaña |
| WhatsApp Internos | Voz transcripta, cuenta verificada y empresa | Pregunta por el alcance faltante. Ofrece revisión autenticada en portal si está habilitada |
| Cliente personal conectado a /mcp | Alcance delegado equivalente, rol explícito | Misma lectura si está publicada. No accede a la sesión web. Si falta la capacidad, se deniega también por invocación directa |
| Persona, otra organización o conexión revocada | Ámbito ajeno | No descubre ni ejecuta, no expone el nombre del rol ni los usuarios |

Repetir con el mismo audio reenviado, permiso retirado y confirmación repetida. Medir llamadas de modelo, lecturas SQL, tiempo de conexión retenida, espera en cola y efectos por turno con dobles. Comparar 1, 10 y 100 filas por página sin aumentar las consultas una por fila. Exigir cero sondeos nuevos en reposo, cero llamadas a nuestro modelo por una lectura MCP directa y una sola operación de guardado tras la confirmación válida. Ejecutar con cada modelo aprobado para herramientas y documentar diferencias sin fallback silencioso.

### Casos que impiden habilitar

- Forzar otra empresa por argumento, sesión o cursor no produce consulta a su túnel. Recurso de otra organización devuelve 404 sin revelar nombres. Un token de audiencia equivocada falla autenticación.
- La definición de Norte no se aplica en Sur. No se puede inferir MargenPrivado ni una columna nueva por orden, filtro o conteo. Una celda o descripción maliciosa no habilita escrituras.
- Un teléfono reciclado, una cuenta equivocada o un desafío repetido no obtienen datos. Un asesor sin permiso no hereda acceso a registros.
- Revocar permisos, apagar módulo o suspender origen durante una consulta en otra réplica corta la entrega aun con Redis degradado. Un proveedor o túnel lento no paraliza a Vecina.
- Interrumpir antes y después de commit, señal, llamada externa y liquidación. Recuperar sin doble envío, cargo local o acción. Si el efecto remoto es incierto, conciliar antes de repetir.

## Acciones del asistente ✓

| Operación y ruta | Acceso, dueño, módulo y permiso | Acción del asistente y confirmación | Lectura interna y reporte | MCP externo | Prueba y tarea |
|---|---|---|---|---|---|
| Recorrer canales y administración | Permisos reales de P1–P6 | Confirmaciones originales | Solo datos sintéticos | Clientes acotados | Integral · pasos 1–18 |
| Intentar cruces y revocaciones | Actor sin acceso o revocado | Cero acciones | Sin filtración | Denegar | Aislamiento · negativos |
| Suspender, conciliar y recuperar | Responsable de cada módulo | Confirmación operativa vigente | Agregados restringidos | Revocación inmediata | Recuperación · caída |
| Verificar el circuito contextual | Dos cuentas y dos empresas, Persona y Plataforma | Inspeccionar todos los efectos | Totales y criterios comprobados | Mismos permisos al descubrir e invocar | Regresión contextual · Regresión con motor intacto |
| Revisar actividad y cortar una operación | Cuenta propia o administrador del ámbito autorizado | Sin revocación por el modelo | Solo actividad correspondiente | Cortar llamadas y renovaciones afectadas | Corte en vuelo · Caída, recuperación y redelivery |

## Qué verificar al arrancar ✓

Revisar entregas verificadas, licencias y configuraciones de prueba, modelos calificados y clientes admitidos. Registrar explícitamente cualquier tramo simulado o bloqueado. No confundir con el cierre original E12–E25.

## Decisiones tomadas

Distinguir una entrega parcial de la verificación completa y conservar pendientes identificables. Las alternativas de producto siguen en [Para decidir](../2026-12-18-ia-p7-integracion.md#para-decidir).

## Fuera de esta etapa

Un segundo motor, rutas de privilegio para pruebas, habilitación comercial implícita o declarar verificada una integración no ensayada.

## Cómo se cierra ✓

Realizar la pasada completa con el usuario y credenciales de ensayo autorizadas. Registrar resultado por capacidad, cliente, motor y modalidad. Los defectos bloqueantes impiden habilitar la porción afectada y el cierre integral mientras persistan. Aplicar los controles de regresión del maestro y trasladar a documentación vigente únicamente lo comprobado.

## Requisitos previos

Diseñar los casos desde P0 y completar por cortes de P1–P6. La prueba integral completa depende de todas las capacidades incluidas. Una entrega parcial identifica lo pendiente con dueño.
