# P0 · Preparación, diseño y pruebas técnicas · Especificación

**Estado:** pendiente · propuesta de diseño. [Plan](plan.md) · [Plan maestro](../../plan-maestro.md).

## Qué leer ✓

[Almacenamiento híbrido](../../../almacenamiento/10-almacenamiento-hibrido/plan.md), [túnel y cinco bloqueantes](../../../integraciones/bases-externas-por-tunel/plan.md#9-k0-el-spike-que-da-la-seguridad-de-que-anda), [validaciones MCP](../../../integraciones/validaciones-mcp.md) y [traspaso 22](../../../traspasos/22/spec.md). Aplicar el contrato común del maestro y la [guía de desarrollo](../../../../guides/nuevo-desarrollo.md).

## Qué se construye

Separar las decisiones que necesitan evidencia y conservar cada recorrido al unificar pantallas.

Antigravity detectó H-03 y H-09. El ensayo de DAB 2.1.7 con LocalDB midió medianas en frío de 1,61 / 6,64 / 28,57 s a 10 / 50 / 100 clientes. En caliente fueron 4,49 / 21,41 / 32,38 ms. El pico privado a 100 rondó 3.505 MiB. Falta medir el entorno objetivo bajo límites, túnel y fallas reales. El detector de IA revisa las propuestas por separado de las etapas habilitadas. La conversión de cada propuesta al programa sigue pendiente.

## Pantallas ✓

**Identidad por canal.** IdMapa e IdAutorizar, en escritorio y celular. Propuesta pendiente de aprobación.

**Contexto.** CtxRol, CtxLista, CtxBorrador, CtxCosto, CtxCanal, CtxOrigen, CtxDatos y CtxPersona. Usar la familia IA-Ctx del [inventario](../../plan-maestro.md#inventario-de-diseño) y sus pares móviles. Propuesta sujeta a revisión visual.

Usar el inventario completo del maestro. Contrastar cada pareja con T22R, BX, V1E, V2G, V3A y canvas-mcp.json. Presentar solo diferencias en el Estudio. Faltantes a resolver antes de la tarea afectada incluyen elección de empresa en Internos, desafío personal, ayuda a demanda y decisión de canal estricto.

Guías de escritorio y teléfono en el [inventario de diseño](../../plan-maestro.md#inventario-de-diseño) · propio, operacion, constructor, mcp, dueno, empleado, admin, flujoorg, flujoplat, datosorg, datosplat, atencion, operador, agente.

## Contrato ✓

**Aceptación T23 · 28/12/2026.** Comparar la misma pregunta y resultados con constructor, DAB y texto a SQL restringido, solo en laboratorio sintético de K0. Registrar exactitud, costo, demoras y denegaciones en dos empresas de dos organizaciones. Un SELECT válido sobre objetos descritos por turno (origen 35308d1) no garantiza partición. Denegar alcance ambiguo incluso con cuenta de solo lectura. Sin SQL libre, ni habilitación por el resultado del ensayo.

[Identidad por canal](../ia-p1-capacidades/spec-parte-identidad.md). Inventariar las relaciones entre cuenta, acceso, miembro, rol, empresa y credencial. Contrastar SystemRoles, ActiveMemberPhoneReader, IntegrationCredentialAuthenticationHandler y el vínculo de historial. No dar por cubierto B2C con RunForLinkedAccountAsync. Registrar incompatibilidades por cliente y las diferencias que exijan ADR. El inventario de canales distingue cliente externo, proveedor del modelo y transporte. H01 clasifica concesiones y actividad.

**Coordinación de canales.** Antes de K1 inventariar por área API, lectura, propuesta, reporte, publicación y ayuda. Separar disponible, pendiente y exclusión justificada. Contrastar AssistantHome y useAssistantSession con SendAssistantMessageRequest. Hoy faltan referencias estructuradas de pantalla. Probar el recorrido con dobles y el módulo de IA desactivado. Ninguna comparación de SQL u OAuth bloquea la ficha de Roles.

Cada prueba entrega una decisión independiente con opciones medidas, límite aceptado antes de correr, fallos, costo por cliente activo y consecuencia sobre la interfaz. Sin ruta pública de laboratorio. Para SQL, comparar el mismo pedido tipado (origen, empresa resuelta, operación, proyección, condiciones, orden, tope y cursor) y la misma salida (filas o conteo, alcance, criterios aplicados, continuidad y rechazo).

Para OAuth, cliente, recurso, audiencia, usuario, acceso, empresa, permisos concedidos y vencimiento forman un vínculo revocable. Descubrimiento del recurso protegido, consentimiento, PKCE y revocación separados del cliente web. Probar clientes locales y remotos por separado.

**Resultado mínimo por alternativa.** Entregar versión, entorno, instalación, escenarios ejecutados, valores esperados y observados, presupuesto y veredicto por escenario. Decidir entre apta, descartada por evidencia o pendiente de prueba. Documentar también los costos de inactividad y la degradación ante diez arranques simultáneos. El antecedente local bajó a 9,83 s de mediana fría para cien clientes al limitar arranques. Verificar la hipótesis sin convertirla en valor fijo de producción.

### Límites de la comparación

Aplicar ADR 0053 y el contrato de lectura. Text-to-SQL queda limitado a experimentación aislada con datos sintéticos. En producto el modelo propone operaciones estructuradas y el código de confianza impone los filtros y arma consultas parametrizadas. No conectar un ejecutor de SQL arbitrario al agente. Medir por separado lo que cuesta descubrir, consultar y redactar.

## Revisión previa por tarea

**Una sola pasada al planificar.** Usar [evaluar-alternativas](../../../../../.agents/skills/evaluar-alternativas/SKILL.md) en K0 y registrar la elección en K1. Aplicar la [matriz de desarrollo](../../../../guides/nuevo-desarrollo.md#matriz-por-operación) y las [reglas del back](../../../../rules/README.md) y del front según cada camino. Una pregunta de producto pendiente limita únicamente su operación. Ninguna prueba autoriza por sí misma a activar una integración.

**Al empezar o retomar.** Antes de la primera edición, revisar AGENTS.md de raíz y carpetas, fichas vigentes, ADR, contrato y anexos del área. Tomar de la matriz la fila de la tarea y comprobar qué test existente fallaría ante una regresión. Si falta cobertura, preparar primero el caso dirigido. En la verificación de la tarea indicar regla, prueba y resultado o revisión manual pendiente. Ante rutas nuevas ampliar solo lo afectado. Al cambiar una regla revisar y ajustar el arnés del cambio. No repetir una investigación vigente.

| Plan | Riesgo y fichas prioritarias del back | Front y prueba que falta demostrar |
|---|---|---|
| P0 | Tests, documentación, rendimiento. Controlar evidencias y versiones idénticas por alternativa | Estructura y responsive. Vincular guía, estado y par de pantallas sin perder aprobaciones |
| P1 | Capas y flujo, permisos, módulos, multitenancy, rendimiento. Capacidad nueva sin modificar el agente | Accesos y permisos, datos y API. Quitar contexto y volver sin perder borrador, incluso con IA desactivada |
| P2 | Números y moneda, cuotas, guardado, idempotencia, logs y datos personales. Sin doble cargo en dos réplicas | Formatos y accesos. Solo consumo sin claves ni edición. En modo estricto ni las filas ni sus valores salen al modelo |
| P3 | Teléfonos, trabajos de fondo, concurrencia e idempotencia. Una sola respuesta tras toma humana y reentrega | Teléfonos, accesibilidad y errores. Sugerencia privada, audio y relevo entre asesores |
| P4 | Datos personales, permisos, archivos y validación. Verificar titular por recurso antes de entregar | Personal y formularios. Separar saludo, vínculo y confirmación. Un rechazo conserva ayuda humana |
| P5 | API HTTP, módulos habilitados, permisos, logs y rendimiento. Separar invocación técnica, personal y salida externa | Formularios, errores y accesos. Vínculo revocado, cambio de esquema y proveedor caído |
| P6 | Multitenancy, caché, paginado y búsqueda, persistencia EF. Misma partición en cada página y repregunta | Paginado y listados, formularios y permisos. Mostrar fuente y filtros, pedir aclaración si no hay evidencia. La definición propuesta espera aprobación del administrador de lectura |
| P7 | Tests, concurrencia y recuperación. Comparar alcance real entre canales y corte en vuelo | Tests, responsive y accesibilidad. Verificar los estados afectados y el recorrido integral al cierre |

**Cómo comprobar la preparación.** Desde el back ejecutar `node scripts/arneses/arnes.mjs alinear-etapas --detectar` al revisar planes. Revisar los hallazgos de IA y la presencia del front. Este control estructural no certifica la conducta del producto, la aprobación visual ni el cumplimiento de una regla por un agente. Antes de programar una etapa comprobar también su registro y dependencias. En el commit se mantienen los controles acotados al cambio.

## Selección técnica del programa

Se conserva el núcleo modular. La aplicación decide identidad, permisos, operación y confirmación. Un modelo elige una herramienta mediante tool calling. MCP permite ofrecerla o consumirla entre sistemas. Traducir una pregunta a una lectura de datos es una capacidad del catálogo. Saludar, explicar una pantalla o invitar un usuario no exige acceso SQL.

| Alcance | Recomendación y fundamento | Cuándo reconsiderar |
|---|---|---|
| P1 y P2 | Mantener el ciclo de AssistantTurnRunner y los adaptadores sobre [Microsoft.Extensions.AI](https://learn.microsoft.com/en-us/dotnet/ai/microsoft-extensions-ai). Conservar un único dueño de los límites, el presupuesto y la recuperación. Calificar por proveedor y propósito antes de habilitar voz o herramientas | Probar otro orquestador solo si un caso reproducible requiere agentes independientes y falla el ciclo actual. Medir llamadas, latencia, costo y calidad en los mismos turnos |
| P1 y P5 | Filtrar por usuario y canal antes de buscar por módulo, descripción y esquema. Presentar al modelo solo las candidatas relevantes. Con dos orígenes ambiguos preguntar | Comparar búsqueda semántica si falla la elección con nombres parecidos, sinónimos y muchos conectores. Medir aciertos, herramientas incorrectas y tokens sin exponer herramientas prohibidas |
| P2 y P3 | API para configuración y comprobaciones breves. Mantener el transporte y colas existentes para turnos, ráfagas y entregas. PostgreSQL conserva la verdad y Redis acelera. Evitar un segundo flujo de mensajes | Si una espera bloquea a otra organización, medir ocupación de consumidores, conexiones y tiempo en cola. Aislar primero la carga en la familia adecuada. Extraer un servicio solo si requiere escalar, fallar o desplegar de forma independiente |
| P5 | Probar el [SDK oficial C# de MCP](https://github.com/modelcontextprotocol/csharp-sdk) ya usado en el servidor también como cliente detrás de un puerto. Verificar dependencias de la versión instalada. Conservar el transporte seguro, las herramientas de lectura aprobadas y las restricciones de ADR 0079 | Si el transporte no permite aplicar la política de salida, descartar esa integración hasta disponer de un adaptador seguro. Un puente local requiere aislamiento y aprobación propios |
| P6 | Evaluar [SQL MCP de Microsoft](https://learn.microsoft.com/en-us/azure/data-api-builder/mcp/overview) como proceso privado aislado del API. Reutilizar el conector por motor con credenciales y alcance propios por conexión. Comparar las tres alternativas de los pasos 1–3 antes de adoptar otra dependencia | Una fuga o lectura sin filtro descarta la variante. Medir costo de inactividad, inicio en frío y pico. Acreditar SQL Server, PostgreSQL y MySQL por separado. La prueba de un motor no habilita otro |

La [separación en microservicios](https://learn.microsoft.com/en-us/azure/architecture/guide/architecture-styles/microservices) requiere justificar red, observabilidad, credenciales, consistencia y recuperación. Para este alcance no se recomienda dividir permisos, chat, proveedores ni catálogo en servicios independientes. Un proceso externo para DAB o el puente puede aislar fallos sin duplicar reglas de negocio. K1 comunica cualquier nueva dependencia y su costo operativo antes de incorporarla.

## Datos ✓

Solo entornos efímeros con datos sintéticos. Para cada futura entidad indicar dueño, base operativa, RLS, clasificación, conservación, exportación, borrado y recuperación. H01 precede a fijar persistencia. Evitar dependencias transaccionales entre bases.

## Pasos ✓

1. Comparar en Linux con 1 GiB por unidad D3 declarativo parametrizado, DAB junto a SQL Server y DAB privado alojado bajo demanda. Incluir Text-to-SQL restringido en entorno aislado como comparación, sin publicar un ejecutor de SQL libre. Comparar instalación guiada frente a instalar solo el túnel. Medir arranque, reutilización, expulsión y cierre sin reciclar credenciales entre clientes.
2. Probar alta propia y de Plataforma, ambos transportes del plan de túnel, destino DNS y redirecciones, TLS/TDS, credencial, sonda de lectura efectiva en servidor/base/objeto, bloqueo de escritura y ejecución, validación estructural de consulta, límites y baja de Cloudflare. Rechazar identidad incierta. Aplicar íntegra la aceptación de KAN-477, incluida interrupción en hasta cinco segundos, recuperación ociosa y 10.000 filas solo para transporte.
3. Para 10, 50 y 100 simultáneos registrar p50/p95, espera, errores, CPU, memoria privada y total, conexiones, reintentos, rondas y costo de cómputo, túnel e inferencia por separado. Declarar tarifa, región y actividad asumida. El agotamiento cuenta como fallo. Ejecutar los controles de P6 con resultados ocultos al modelo. Una fuga, permiso excesivo o respuesta falsa en la batería impide habilitar esa variante.
4. Probar autorización en Codex, Claude Code y conectores remotos de Claude y ChatGPT. Comprobar retorno local dinámico limitado a loopback o callback remoto registrado, cambio de recurso, código repetido, cancelación, revocación y token web. Documentar incompatibilidad por cliente sin ampliar redirecciones generales.

### Code Mode en el Asistente

**Objetivo.** Medir cuántas preguntas nuevas puede resolver correctamente Inicio al generar un programa que combina lecturas existentes, sin agregar una función específica por pregunta. Conservar MCP y el catálogo de capacidades. Ensayar en un entorno descartable con cuentas, herramientas y datos ficticios. Usar dobles de proveedor y conectores. Una prueba con proveedor real requiere autorización previa.

1. **Comparar con el mismo alcance.** Usar la oferta actual, la [selección bajo demanda de P1](../ia-p1-capacidades/spec.md), el mejor reporte u operación compuesta tipada y Code Mode. Incluir una consulta simple y otra que exija cruzar datos, por ejemplo, de los clientes ficticios con más de tres compras el año pasado, identificar cuáles llevan 90 días sin comprar y tienen saldo vencido. Fijar fecha, empresa y resultado de control por fuera del modelo. Reservar variantes inéditas hasta cerrar el catálogo. Repetir con 5, 20 y 200 herramientas.
2. **Evaluar dónde ejecutar.** Comparar un proceso aislado propio con [Cloudflare Code Mode](https://blog.cloudflare.com/code-mode-mcp/) y [Programmatic Tool Calling](https://platform.claude.com/docs/en/agents-and-tools/tool-use/programmatic-tool-calling) como referencias. Examinar compatibilidad por modelo, portabilidad, datos que salen incluso en resultados intermedios, retención, costo y operación. Descartar antes del ensayo cualquier destino incompatible con la política de privacidad de P2. Mantener el contrato de lectura independiente del proveedor.
3. **Aislar cada tarea.** Ejecutar fuera de la API en un entorno efímero, sin acceso directo a bases, SQL, red libre, secretos, archivos del anfitrión ni estado de otras tareas. Permitir únicamente llamadas tipadas de lectura a través de la aplicación. Imponer desde fuera del programa límites acumulados de CPU, memoria, tiempo, concurrencia, llamadas, filas, bytes y gasto por tarea y organización. Cancelar y destruir el entorno al finalizar, vencer o revocar. Liberar conexiones y transacciones antes de esperar.
4. **Autorizar cada paso.** El servidor resuelve cuenta autenticada, acceso, organización, empresa, canal, módulo y permisos vigentes. Revalidar antes de descubrir, en cada lectura y página, al retomar y antes de entregar resultados o derivados al modelo y al usuario. Mantener RLS, filtros de campos y límites de agregación. Ante revocación en otra réplica, descartar también parciales y recibos privados. Tratar las respuestas como datos. Respetar la [tanda única de KAN-476](../../../traspasos/22/plan.md#kan-476--mcp-saliente), sin encadenar llamadas externas según resultados ni mezclar lecturas internas sensibles. Sin ampliar WhatsApp, N9, N10 ni publicar el ejecutor por MCP.
5. **Impedir efectos.** Denegar escrituras, envíos y aprobaciones incluso por invocación directa. Una modificación requiere salir del ejecutor y pasar por la [propuesta y confirmación humana](../../../../decisions/0068-acciones-del-asistente.md) en la pantalla habitual, con autorización vigente, versión e idempotencia según la operación. Auditar tarea y subllamadas con actor, ámbito, herramienta, versión, decisión, consumo y resultado operativo. Excluir código, argumentos, datos y secretos de los registros.
6. **Intentar romper el aislamiento.** Probar cambio de empresa, reutilización entre organizaciones, instrucciones incrustadas en una fila, salida por errores, acceso prohibido, bucle sin fin, cancelación y reentrega tras respuesta incierta. Exigir cero filtraciones, efectos, entregas revocadas y cobros duplicados. Verificar que otra organización sigue operando y que apagar Code Mode conserva el circuito habitual sin reintentar una operación denegada.

**Decisión en K1.** Fijar antes de medir el mínimo de tareas adicionales correctas y los máximos de costo y latencia. Comparar aciertos sobre el total de casos inéditos, errores, rondas, tokens, p50/p95 y costo total por tarea correcta, incluidos fallos, ejecución e inferencia. Recomendar avanzar solo si supera al mejor control dentro del presupuesto y pasa todas las pruebas de seguridad. Una infracción descarta la variante. Con evidencia insuficiente, dejarla pendiente. Distinguir simulación de medición real. El ensayo no habilita el producto ni condiciona P1.

### Cruce de datos internos y MCP externos por empresa

**Pregunta de prueba.** «¿Quiénes completaron el formulario de viajes a Brasil el mes pasado y no tienen reserva ni compra registrada al cierre?». Simular Formularios, un MCP de reservas y otro de ventas conectados por la empresa. Usar solo datos ficticios y los controles de aislamiento de Code Mode. Fijar fecha de corte y respuesta esperada con un cálculo independiente.

**Límite vigente.** Comprobar primero que [ADR 0079](../../../../decisions/0079-conexiones-mcp-salientes-del-asistente.md) y [KAN-476](../../../traspasos/22/plan.md#kan-476--mcp-saliente) excluyen del turno externo las lecturas internas sensibles. Evaluar el cruce únicamente como hipótesis de laboratorio, separado de ese turno. Mantener la restricción en producto. Cualquier ampliación requiere decisión explícita, enmienda de la ADR y pruebas previas.

1. **Autorizar la combinación.** Denegar por defecto. Simular una autorización revocable por empresa, finalidad, canal, fuentes, versiones de herramientas, campos de enlace y datos que puede recibir cada destino. Exigir además los permisos vigentes de la persona sobre cada fuente, fila y campo. Poder consultar ambas por separado no concede permiso para cruzarlas. Revalidar antes de descubrir, leer, combinar y entregar, incluso al paginar o reanudar.
2. **Separar la obtención del cálculo.** La aplicación fija de antemano una sola tanda de lecturas externas aprobadas. Ningún origen recibe identificadores, filtros ni resultados derivados de otro. Cerrar el acceso remoto antes del cruce local. Comparar una operación tipada con código aislado sin red ni herramientas sobre las mismas proyecciones mínimas y efímeras. Resolver equivalencias mediante una clave aprobada dentro de la empresa y usar referencias opacas por tarea. No inferir identidad por nombre o teléfono.
3. **Controlar la salida.** La aplicación valida la salida contra un esquema cerrado y comprueba qué puede revelar el cruce, incluidas ausencias, grupos pequeños y conteos. En privacidad estricta mostrar el resultado autorizado solo en el portal. En los demás casos enviar al modelo únicamente la proyección permitida. Revisar solicitudes, errores, historial, cachés y auditoría con valores ficticios distinguibles por origen. Descartar copias y derivados al revocar o terminar.
4. **Comprobar fallos.** Repetir claves en Norte y Sur y en otra organización. Probar duplicados, identidad ambigua, datos vencidos, página faltante, cambio de esquema, instrucciones incrustadas y revocación de una fuente o del cruce antes de entregar. Ante cobertura insuficiente indicar que falta verificar, sin clasificar a nadie como cliente sin reserva o compra. Ante pérdida de autorización bloquear también resultados parciales y relecturas.

**Salida para K1.** Comparar coincidencias correctas, falsos positivos y negativos, casos indeterminados, volumen transferido por destino, costo y latencia. Exigir cero cruces entre ámbitos, divulgaciones indebidas o conclusiones de ausencia sin evidencia completa. Documentar qué combinaciones son viables, cuáles quedan bloqueadas y qué aporta el código generado frente al cruce tipado. El resultado no condiciona la evaluación de Code Mode sobre lecturas internas.

### Consultas de empleados por WhatsApp

**Solo laboratorio.** Repetir la consulta de Formularios, reservas y ventas por texto y nota de voz en WhatsApp Internos simulado. Usar datos y audios ficticios y dobles de Meta, transcripción, modelo y MCP. Aplicar todos los controles de [Code Mode](#code-mode-en-el-asistente) y [cruce de fuentes](#cruce-de-datos-internos-y-mcp-externos-por-empresa). Verificar que KAN-476 sigue limitado a Inicio. Esta hipótesis de ampliación requiere decisión y enmienda previas a su habilitación.

1. **Identificar al empleado.** Aplicar [identidad por canal](../ia-p1-capacidades/spec-parte-identidad.md) y [atención interna](../ia-p3-atencion/spec.md). Validar canal de la organización, remitente, vínculo vigente con la cuenta autenticada desde Mi cuenta, membresía activa y habilitación de Internos. Denegar ante número desconocido, compartido, reasignado o desvinculado. La voz no acredita identidad. Si hay varias empresas posibles, aclarar antes de consultar. Al cambiar de empresa descartar el contexto anterior.
2. **Comparar texto y audio.** Autorizar el destino de transcripción según [P2](../ia-p2-proveedores/spec.md) antes de enviar audio. Limitar tamaño, duración, retención y gasto. Si falta autorización, falla la transcripción o hay dudas sobre empresa, fechas o identificadores, pedir texto o aclaración sin ejecutar. Probar que el audio y su transcripción no llegan a los MCP ni a registros de diagnóstico.
3. **Limitar lectura y entrega.** Intersectar permisos vigentes del empleado por empresa, fuente, cruce, fila y campo con los del asistente, canal y destino. Revalidar antes de descubrir, en cada lectura, al reanudar y justo antes de enviar al destinatario verificado. En privacidad estricta derivar la consulta externa al portal autenticado. En conversacional entregar solo datos permitidos para toda la audiencia de la bandeja. Si el resultado es sensible o la audiencia es incierta, reservarlo al portal con nueva autorización, sin adelantar nombres ni conteos en el chat.
4. **Probar cortes.** Comparar Inicio, texto y audio con un empleado limitado a sus registros y otro con acceso al equipo. Probar la misma petición desde Clientes, cambio de bandeja, baja en otra réplica, transcripción tardía, webhook duplicado y envío incierto. Invalidar pendientes y derivados al perder autorización. Conciliar sin repetir envíos ni cargos. Exigir cero ampliaciones de acceso y cero filtraciones. Medir aciertos, aclaraciones, latencia y costo por modalidad, incluida la transcripción. Separar resultados simulados de los que requieran prueba real autorizada.

### Preferencia de respuesta por organización

Simular en Mi cuenta que cada empleado autenticado consulta, cambia o restablece únicamente su preferencia de WhatsApp Internos en la organización activa. Vincularla a cuenta y organización verificadas por el servidor. Validar membresía, versión y titular al guardar. Auditar cambios sin contenido. Probar edición ajena, concurrente y desde otra organización.

Evaluar las opciones **audio**, **texto** y **mismo formato**. En la última, responder al audio con voz y al texto por escrito según la entrada original, incluso después de transcribirla. Ante una ráfaga ambigua pedir aclaración sin sintetizar.

Aplicar primero permisos, privacidad, política de voz y presupuesto. Entre formatos permitidos priorizar el pedido puntual, luego la preferencia personal y finalmente el valor de la organización. «Esta vez por escrito» solo afecta ese turno. Si falta configuración o la voz está bloqueada, evaluar texto solo si está autorizado. Revalidar también la elección antes de generar y enviar. Descartar salidas obsoletas sin duplicar cargos. Una revocación de acceso bloquea toda respuesta privada.

### Cambio por WhatsApp

Simular en Internos el cambio o restablecimiento de la misma preferencia de Mi cuenta, sin abrir el portal. Mantener los controles de identidad, privacidad y audio. Solo el pedido explícito del titular por texto o voz puede iniciar una propuesta. Aclarar ambigüedades sin guardar.

Mostrar organización, valor actual y nuevo con botones Confirmar y Cancelar. Vincular la propuesta de uso único y vigencia breve a cuenta, organización, vínculo, chat, operación, valor y versión. Un audio o un «sí» aislado no confirman. El modelo solo propone. Al confirmar, simular el mismo servicio que en Mi cuenta. Revalidar titular, vínculo, membresía, permisos, política y versión. Guardar con idempotencia y auditoría sin contenido. Reautorizar antes de entregar el recibo.

Evaluar exclusivamente esta excepción en laboratorio. Hasta aprobarla y enmendar la [ADR 0068](../../../../decisions/0068-acciones-del-asistente.md), la confirmación sigue en el portal.

### Elección de voz

Simular una elección compartida por Mi cuenta y WhatsApp Internos, independiente del formato de respuesta. El titular puede escuchar muestras, elegir una voz habilitada o volver a la predeterminada de su organización. Aplicar los controles de [cambio por WhatsApp](#cambio-por-whatsapp), incluida la confirmación vinculada a la voz y versión del catálogo. Revalidar permisos, voz, proveedor y destino al listar, reproducir, guardar, sintetizar, subir y enviar.

### Respuestas por nota de voz a pedido

En el laboratorio de WhatsApp Internos aplicar los mismos controles de salida al audio solicitado para un turno y al elegido por preferencia. Exigir voz habilitada en ambos casos.

1. Revalidar vínculo, empresa, permisos sobre cada fuente y cruce, audiencia y destinatario antes de sintetizar, subir y enviar. Comprobar la [ventana de envío](../../../../features/whatsapp-entrega.md) y el presupuesto. Reservar datos sensibles al portal. Enviar al sintetizador autorizado por [P2](../ia-p2-proveedores/spec.md) solo el texto final permitido para voz, sin historial ni resultados intermedios.
2. Cifrar copias temporales, limitar duración y retención, y purgar al vencer o revocar. Auditar sin contenido. Distinguir copias propias de las ya entregadas a terceros. Probar cancelación, síntesis fallida, ventana vencida y envío incierto. Conciliar sin duplicar síntesis, cargos ni mensajes. Ante fallo confirmado ofrecer texto solo si sigue autorizado.
3. Comparar la nota con la respuesta aprobada, incluidos montos, fechas y negaciones. Medir comprensión, demora y costo por respuesta. Reservar la validación real de voz y entrega para una prueba autorizada.

## Acciones del asistente ✓

| Operación y ruta | Acceso, dueño, módulo y permiso | Acción del asistente y confirmación | Lectura interna y reporte | MCP externo | Prueba y tarea |
|---|---|---|---|---|---|
| Comparar conectores en laboratorio | Equipo técnico, infraestructura aislada | Sin acción pública | Control independiente sin dataset | Sin publicación | SQL · certificado y cruce |
| Ensayar autorización | Usuarios ficticios y cliente registrado | Consentimiento explícito | Sin lectura de negocio | Recurso de prueba | OAuth · audiencia errónea |
| Combinar lecturas en Inicio simulado | Cuenta de prueba con permisos por empresa y canal | Solo análisis, sin guardado ni envío | Lecturas tipadas y cálculo independiente | Sin publicar el ejecutor | Code Mode · revocar entre lecturas y antes de entregar |
| Cruzar Formularios con reservas y ventas simuladas | Empresa y persona autorizadas para el cruce y cada fuente | Solo consulta en laboratorio | Proyección mínima y control independiente | Dos MCP simulados sin transferencia entre fuentes | Cruce de fuentes · retirar una fuente en vuelo y distinguir ausencia de datos incompletos |
| Consultar por texto o audio en WhatsApp Internos | Empleado vinculado, empresa inequívoca y permisos vigentes por fuente y canal | Solo lectura simulada, datos sensibles en portal | Comparar alcance con Inicio por empleado | MCP simulados sin exposición al canal real | WhatsApp Internos · revocar durante la transcripción y antes del envío |
| Elegir formato en Mi cuenta | Titular y membresía activa por organización | Confirmar cambio en el portal simulado | Solo preferencia propia | Sin publicación | Preferencia de respuesta · impedir cambios cruzados |
| Cambiar o restablecer formato por texto o audio | Titular vinculado en Internos y organización verificada | Confirmación simulada en el chat | Solo preferencia propia, sin reporte | Sin publicación | Cambio por WhatsApp · revocar antes de confirmar y repetir el evento |
| Probar, elegir o restablecer voz | Titular por organización | Mi cuenta o confirmación simulada en Internos | Catálogo autorizado y elección propia | Sin publicación | Elección de voz · retirar voz en cola y aislar organizaciones |
| Responder por audio al empleado | Internos y voz habilitados, empleado vinculado | Formato permitido para el turno | Solo texto autorizado | Sin nuevas llamadas MCP | Voz a pedido · revocar entre síntesis y envío |
| Revisar diseños y cobertura | Diseño y responsables técnicos | Sin acción | Solo artefactos versionados | Sin exposición | Mapa · detectar omisión |
| Inventariar pantallas y capacidades | Diseño y equipo técnico por acceso | Sin efectos | Material ficticio y manual aprobado | Auditar listas permitidas | Mapa de contexto · Ausencia de par o fuente |
| Verificar cliente y actor | Solo laboratorio y cuentas de prueba | Consentimiento de ejemplo | Sin historial real | Recurso de prueba | Base de identidad · Otro emisor o audiencia |

## Qué verificar al arrancar ✓

Comparar los SHA del informe con main, cotejar contratos, inventario del front y dependencias del coordinador. Confirmar qué K0 ya tiene evidencia reproducible y autorización para cada entorno.

## Decisiones tomadas

Conservar las alternativas y la aprobación previa de diferencias visuales. La prueba decide viabilidad técnica, sin sustituir decisiones de producto. Las alternativas de producto siguen en [Para decidir](plan.md#para-decidir).

## Fuera de esta etapa

Elección anticipada de proveedor o motor, datos productivos, nuevas pantallas en la aplicación o cambios en el cliente OAuth web.

## Cómo se cierra ✓

Reproducir fallo de aislamiento, cliente delegado incompatible y referencia móvil rota. El control detiene la entrega afectada y conserva disponibles las demás. Aplicar los controles de regresión del maestro y trasladar a documentación vigente únicamente lo comprobado.

## Requisitos previos

E10-H para las decisiones de datos. Diseño, pruebas SQL, herramientas, OAuth y Code Mode avanzan de forma independiente. P0 entrega a cada plan solo su requisito.
