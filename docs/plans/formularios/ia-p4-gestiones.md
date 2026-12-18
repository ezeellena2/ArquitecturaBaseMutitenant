# P4 · Identidad y gestiones guiadas · Especificación

**Estado:** pendiente · propuesta de diseño. [Plan](../2026-12-18-ia-p4-gestiones.md) · [Plan maestro](../2026-12-18-ia-plan-maestro.md).

## Qué leer ✓

[Contrato de atención](ia-empresas-parte-atencion.md), [Formularios](../../features/formularios.md), [personas](../../features/formularios-personas.md), [integración](../../features/formularios-integracion.md) y [317](ampliaciones-traspaso-22.md). Aplicar el contrato común del maestro y la [guía de desarrollo](../../guides/nuevo-desarrollo.md).

## Qué se construye

Completar una gestión y consultar datos propios con identidad comprobada.

RunForLinkedAccountAsync resuelve un miembro de empresa. Ese vínculo no acredita a un consumidor. Ya hay formularios, validación, reglas, archivos y Flows. H-06 requiere separar el titular autenticado del contacto y del empleado.

## Pantallas ✓

**Identidad por canal.** IdPersona e IdWhatsApp, en escritorio y celular. Propuesta pendiente de aprobación.

**Contexto.** CtxBorrador y CtxPersona. Usar la familia IA-Ctx del [inventario](../2026-12-18-ia-plan-maestro.md#inventario-de-diseño) y sus pares móviles. Propuesta sujeta a revisión visual.

AtIdentidad, AtConsulta, AtProceso, AtWeb y AtEnsayo. Completar ida y vuelta a portal personal, cuenta equivocada, rechazo, expiración, reintento, asistencia humana, confirmación, comprobante y corrección. Mantener Flow y carga tradicional disponibles.

Guías de escritorio y teléfono en el [inventario de diseño](../2026-12-18-ia-plan-maestro.md#inventario-de-diseño) · agente, atencion.

## Contrato ✓

[Identidad por canal](ia-p1-capacidades-parte-identidad.md). Conservar saludo público, horario y derivación sin exigir registro. Para acciones en nombre del titular resolver la misma cuenta registrada en acceso Persona. La membresía empresarial no concede acceso al objeto personal. Validar titular, operación, conversación y vigencia aun en la segunda consulta. Frente a una cuenta incorrecta, responder de forma uniforme en el canal sin modificar las reglas de identificación del login web. Conservar la atención humana incluso cuando se deniega el acceso privado.

**Coordinación de canales.** Distinguir “cómo agrego un teléfono” de “hacé obligatoria esta pregunta”. La ayuda usa el manual publicado para el acceso actual. Para asistir una edición mostrar antes qué fragmento saldrá. Excluir respuestas, archivos y campos no elegidos. Presentar una diferencia reversible. Aplicar al borrador no publica ni guarda la gestión. Una edición concurrente invalida la propuesta y conserva lo escrito. En Persona consultar exclusivamente el recurso del titular con verificación de P4. Ante cambio a Empresa limpiar la referencia.

Proponer emisión de desafío desde el canal y confirmación o rechazo en el portal con access=consumer. El servidor resuelve destinatario comprobable, canal, hilo, organización, empresa, operación, objeto, uso único y vencimiento. Para un primer vínculo exigir prueba independiente de titularidad. Si no existe, ofrecer gestión autenticada en portal o asistencia sin revelar registros.

La gestión referencia formulario publicado y versión, paso, valores validados, adjuntos, estado y revisión. Transiciones permitidas entre inicio, captura, revisión, confirmación, recibo, cancelación, vencimiento y pase. Conservar la API de respuestas del módulo. La consulta por titular devuelve la proyección mínima autorizada o requiere continuar en portal.

**Intercambio propuesto.** El canal recibe un identificador opaco, expiración y destino seguro, sin identidad declarada por el modelo. El portal resuelve el desafío para su propia sesión y acepta o rechaza una única operación. La respuesta al canal solo informa el siguiente paso permitido. Una gestión identifica formulario, versión de definición, revisión del borrador y paso actual. Al confirmar devuelve referencia al recibo previo o recién creado. Probar dos pestañas con versiones distintas y el acceso alternativo de una misma cuenta.

## Datos ✓

Separar desafío efímero protegido, evidencia mínima de confirmación y respuesta de Forms. Clasificar el vínculo de consumidor según engagement cuando corresponda y los datos privados por organización. Archivos referidos por StoredFiles. Expirar intentos y revocar al desvincular. Nunca registrar códigos, enlaces ni respuestas sensibles en logs, resumen o proveedor.

## Pasos ✓

1. En cualquier paso aceptar una solicitud humana. Para preguntas públicas continuar sin identidad. Para consultar «mi solicitud» ofrecer el portal seguro. No pedir documento, fecha ni contraseña por chat. Devolver mensaje uniforme ante error, cuenta equivocada o portal deshabilitado.
2. La persona inicia sesión y acepta el alcance puntual. Consumir una sola vez, verificar titularidad del objeto en servidor y revisar de nuevo antes de responder. Si el contenido no puede aparecer en la bandeja, mostrarlo únicamente en portal. Una repregunta no amplía el alcance ni revive un desafío.
3. Configurar sin código dos gestiones sobre formularios publicados del equipo. Elegir una, pedir solo información faltante, validar y permitir volver, corregir o cancelar. Versiones incompatibles obligan a revisar. La IA propone valores y el servicio de Formularios decide validez.
4. Revisar y confirmar desde la superficie permitida por 317. Crear una sola respuesta y un recibo recuperable. Tratar adjuntos tras texto. Reanudar según ventana y plantilla aprobada. Una derivación pausa la captura y no entrega campos privados al asesor sin autorización separada.

## Acciones del asistente ✓

| Operación y ruta | Acceso, dueño, módulo y permiso | Acción del asistente y confirmación | Lectura interna y reporte | MCP externo | Prueba y tarea |
|---|---|---|---|---|---|
| Solicitar y resolver desafío | Contacto y persona titular con sesión propia | Aceptar o rechazar en portal | Sin dataset de identidad | Prohibido | Vínculo · repetición |
| Consultar un trámite propio | Titular probado y proyección habilitada | Operación limitada | Solo su registro, sin reporte general | Sin acceso genérico | Lectura · otra cuenta |
| Configurar gestiones | Administración del perfil y formulario habilitado | Confirmación en pantalla | Catálogo publicado | Sin exposición nueva | Flujo · baja de versión |
| Capturar, corregir y confirmar | Participante autorizado por Forms | Revisión final obligatoria | Recibo propio, reportes existentes sin ampliación | Sin alta automática | Entrega · duplicado |
| Ayudar a editar una pregunta | Editor con permiso de formulario | Revisar diferencia y aplicar en borrador | Sin respuestas de participantes | No exponer el borrador | Edición asistida · Rechazo y versión anterior |
| Consultar solicitud propia por canal | Persona registrada y titular comprobada | Confirmación puntual en portal | Mínimo autorizado o detalle en portal | Sin herramienta de búsqueda general | Titularidad · Reutilización desde otra cuenta |

## Qué verificar al arrancar ✓

Revisar decisión 317, 321, IStructuredContactSource, límites de Formularios y WhatsApp, consentimiento y disponibilidad del portal. Identificar qué fuente puede demostrar titularidad. Verificar que la API de Persona no depende de permiso Business.

## Decisiones tomadas

Reusar Formularios y separar Persona de Empresa. El número de teléfono no demuestra titularidad. Las alternativas de producto siguen en [Para decidir](../2026-12-18-ia-p4-gestiones.md#para-decidir).

## Fuera de esta etapa

Motor paralelo de procesos, identificación solo por teléfono, búsqueda de cualquier cliente o acceso del consumidor al conector genérico.

## Cómo se cierra ✓

Completar dos gestiones, una por texto y otra con adjunto. Reutilizar el enlace desde otra cuenta, vencer durante la consulta y pedir una persona. Validar un único recibo tras una reentrega y ausencia de respuestas privadas en el pase. Aplicar los controles de regresión del maestro y trasladar a documentación vigente únicamente lo comprobado.

## Requisitos previos

Usa P3 para pausa y continuidad, 317 después de 321 en el orden aprobado. Puede usar Anthropic dentro de ventana. Lecturas de origen externo solo tras P5/P6 y habilitación expresa de una operación por titular.
