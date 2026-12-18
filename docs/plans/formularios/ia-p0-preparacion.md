# P0 · Preparación, diseño y pruebas técnicas · Especificación

**Estado:** pendiente · propuesta de diseño. [Plan](../2026-12-18-ia-p0-preparacion.md) · [Plan maestro](../2026-12-18-ia-plan-maestro.md).

## Qué leer ✓

[Almacenamiento híbrido](../2026-12-12-etapa-10-almacenamiento-hibrido.md), [túnel y cinco bloqueantes](../2026-12-07-bases-externas-por-tunel.md#9-k0-el-spike-que-da-la-seguridad-de-que-anda), [validaciones MCP](../2026-12-17-validaciones-mcp.md) y [traspaso 22](ampliaciones-traspaso-22.md). Aplicar el contrato común del maestro y la [guía de desarrollo](../../guides/nuevo-desarrollo.md).

## Qué se construye

Separar las decisiones que necesitan evidencia y conservar cada recorrido al unificar pantallas.

Antigravity detectó H-03 y H-09. El ensayo de DAB 2.1.7 con LocalDB midió medianas en frío de 1,61 / 6,64 / 28,57 s a 10 / 50 / 100 clientes. En caliente fueron 4,49 / 21,41 / 32,38 ms. El pico privado a 100 rondó 3.505 MiB. Falta medir el entorno objetivo bajo límites, túnel y fallas reales. El detector de alineación descubre etapas numeradas o registradas y reconoce familias acotadas de tableros. Las propuestas todavía no forman parte de ese programa.

## Pantallas ✓

**Identidad por canal.** IdMapa e IdAutorizar, en escritorio y celular. Propuesta pendiente de aprobación.

**Contexto.** CtxRol, CtxLista, CtxBorrador, CtxCosto, CtxCanal, CtxOrigen, CtxDatos y CtxPersona. Usar la familia IA-Ctx del [inventario](../2026-12-18-ia-plan-maestro.md#inventario-de-diseño) y sus pares móviles. Propuesta sujeta a revisión visual.

Usar el inventario completo del maestro. Contrastar cada pareja con T22R, BX, V1E, V2G, V3A y canvas-mcp.json. Presentar solo diferencias en el Estudio. Faltantes a resolver antes de la tarea afectada incluyen elección de empresa en Internos, desafío personal, ayuda a demanda y decisión de canal estricto.

Guías de escritorio y teléfono en el [inventario de diseño](../2026-12-18-ia-plan-maestro.md#inventario-de-diseño) · propio, operacion, constructor, mcp, dueno, empleado, admin, flujoorg, flujoplat, datosorg, datosplat, atencion, operador, agente.

## Contrato ✓

[Identidad por canal](ia-p1-capacidades-parte-identidad.md). Inventariar las relaciones entre cuenta, acceso, miembro, rol, empresa y credencial. Contrastar SystemRoles, ActiveMemberPhoneReader, IntegrationCredentialAuthenticationHandler y el vínculo de historial. No dar por cubierto B2C con RunForLinkedAccountAsync. Registrar incompatibilidades por cliente y las diferencias que exijan ADR. El inventario de canales distingue cliente externo, proveedor del modelo y transporte. H01 clasifica concesiones y actividad.

**Coordinación de canales.** Antes de K1 inventariar por área API, lectura, propuesta, reporte, publicación y ayuda. Separar disponible, pendiente y exclusión justificada. Contrastar AssistantHome y useAssistantSession con SendAssistantMessageRequest. Hoy faltan referencias estructuradas de pantalla. Probar el recorrido con dobles y el módulo de IA desactivado. Ninguna comparación de SQL u OAuth bloquea la ficha de Roles.

Cada prueba entrega una decisión independiente con opciones medidas, límite aceptado antes de correr, fallos, costo por cliente activo y consecuencia sobre la interfaz. Sin ruta pública de laboratorio. Para SQL, comparar el mismo pedido tipado (origen, empresa resuelta, operación, proyección, condiciones, orden, tope y cursor) y la misma salida (filas o conteo, alcance, criterios aplicados, continuidad y rechazo).

Para OAuth, cliente, recurso, audiencia, usuario, acceso, empresa, permisos concedidos y vencimiento forman un vínculo revocable. Descubrimiento del recurso protegido, consentimiento, PKCE y revocación separados del cliente web. Probar clientes locales y remotos por separado.

**Resultado mínimo por alternativa.** Entregar versión, entorno, instalación, escenarios ejecutados, valores esperados y observados, presupuesto y veredicto por escenario. Decidir entre apta, descartada por evidencia o pendiente de prueba. Documentar también los costos de inactividad y la degradación ante diez arranques simultáneos. El antecedente local bajó a 9,83 s de mediana fría para cien clientes al limitar arranques. Verificar la hipótesis sin convertirla en valor fijo de producción.

### Límites de la comparación

Aplicar ADR 0053 y el contrato de lectura. Text-to-SQL queda limitado a experimentación aislada con datos sintéticos. En producto el modelo propone operaciones estructuradas y el código de confianza impone los filtros y arma consultas parametrizadas. No conectar un ejecutor de SQL arbitrario al agente. Medir por separado lo que cuesta descubrir, consultar y redactar.

## Datos ✓

Solo entornos efímeros con datos sintéticos. Para cada futura entidad indicar dueño, base operativa, RLS, clasificación, conservación, exportación, borrado y recuperación tras mudanza. H01 precede a fijar persistencia y H07 al uso de trabajo durable afectado. Evitar dependencias transaccionales entre bases.

## Pasos ✓

1. Comparar en Linux con 1 GiB por unidad D3 declarativo parametrizado, DAB junto a SQL Server y DAB privado alojado bajo demanda. Incluir Text-to-SQL restringido en entorno aislado como comparación, sin publicar un ejecutor de SQL libre. Comparar instalación guiada frente a instalar solo el túnel. Medir arranque, reutilización, expulsión y cierre sin reciclar credenciales entre clientes.
2. Probar alta propia y de Plataforma, ambos transportes del plan de túnel, destino DNS y redirecciones, TLS/TDS, credencial, sonda de lectura efectiva en servidor/base/objeto, bloqueo de escritura y ejecución, validación estructural de consulta, límites y baja de Cloudflare. Rechazar identidad incierta. Aplicar íntegra la aceptación de KAN-477, incluida interrupción en hasta cinco segundos, recuperación ociosa y 10.000 filas solo para transporte.
3. Para 10, 50 y 100 simultáneos registrar p50/p95, espera, errores, CPU, memoria privada y total, conexiones, reintentos, rondas y costo de cómputo, túnel e inferencia por separado. Declarar tarifa, región y actividad asumida. El agotamiento cuenta como fallo. Ejecutar los controles de P6 con resultados ocultos al modelo. Una fuga, permiso excesivo o respuesta falsa en la batería impide habilitar esa variante.
4. Probar autorización en Codex, Claude Code y conectores remotos de Claude y ChatGPT. Comprobar retorno local dinámico limitado a loopback o callback remoto registrado, cambio de recurso, código repetido, cancelación, revocación y token web. Documentar incompatibilidad por cliente sin ampliar redirecciones generales.

## Acciones del asistente ✓

| Operación y ruta | Acceso, dueño, módulo y permiso | Acción del asistente y confirmación | Lectura interna y reporte | MCP externo | Prueba y tarea |
|---|---|---|---|---|---|
| Comparar conectores en laboratorio | Equipo técnico, infraestructura aislada | Sin acción pública | Control independiente sin dataset | Sin publicación | SQL · certificado y cruce |
| Ensayar autorización | Usuarios ficticios y cliente registrado | Consentimiento explícito | Sin lectura de negocio | Recurso de prueba | OAuth · audiencia errónea |
| Revisar diseños y cobertura | Diseño y responsables técnicos | Sin acción | Solo artefactos versionados | Sin exposición | Mapa · detectar omisión |
| Inventariar pantallas y capacidades | Diseño y equipo técnico por acceso | Sin efectos | Material ficticio y manual aprobado | Auditar listas permitidas | Mapa de contexto · Ausencia de par o fuente |
| Verificar cliente y actor | Solo laboratorio y cuentas de prueba | Consentimiento de ejemplo | Sin historial real | Recurso de prueba | Base de identidad · Otro emisor o audiencia |

## Qué verificar al arrancar ✓

Comparar los SHA del informe con main, cotejar contratos, inventario del front y dependencias del coordinador. Confirmar qué K0 ya tiene evidencia reproducible y autorización para cada entorno.

## Decisiones tomadas

Conservar las alternativas y la aprobación previa de diferencias visuales. La prueba decide viabilidad técnica, sin sustituir decisiones de producto. Las alternativas de producto siguen en [Para decidir](../2026-12-18-ia-p0-preparacion.md#para-decidir).

## Fuera de esta etapa

Elección anticipada de proveedor o motor, datos productivos, nuevas pantallas en la aplicación o cambios en el cliente OAuth web.

## Cómo se cierra ✓

Reproducir fallo de aislamiento, cliente delegado incompatible y referencia móvil rota. El control detiene la entrega afectada y conserva disponibles las demás. Aplicar los controles de regresión del maestro y trasladar a documentación vigente únicamente lo comprobado.

## Requisitos previos

E10-H para las decisiones de datos. Diseño, pruebas SQL, herramientas y OAuth avanzan de forma independiente. P0 entrega a cada plan solo su requisito.
