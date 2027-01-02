# Configuración operativa del Asistente

**Estado:** en curso · pantalla aprobada el 2026-12-24; falta integrar los PR.

Pedido: administrar proveedores, modelos y ajustes operativos desde Plataforma sin desplegar por cada cambio. Los tiempos de coordinación quedan internos. La configuración propia de Anthropic de cada organización conserva su dueño y permisos.

## Alcance y decisión

Reutilizar `AssistantPlatformSettings`, su revisión, su repositorio y su auditoría. Agregar una política operativa nullable y una credencial protegida de transcripción con propósito distinto. Evita otra autoridad de configuración, infraestructura o dependencia. La política se lee de PostgreSQL al admitir trabajo nuevo; no se guarda una copia global en memoria. Las copias anteriores ignoran las columnas nuevas. Las reservas, cierre, latidos y gracia de archivos conservan valores internos coherentes.

La pestaña Funcionamiento conserva las pantallas de clave Anthropic, catálogo, cupos y presupuestos existentes. Agrupa modelos para preparar formularios/catálogos, atender WhatsApp y leer documentos; transcripción; y ajustes avanzados de tiempo y subidas. El diseño de escritorio y teléfono es propuesta para revisión, no aprobación visual implícita. Funcionamiento es la sexta sección de la configuración de Plataforma, entre «WhatsApp y retención» y «Catálogo».

Decisión del usuario: las tareas sin excepción heredan el modelo general de B2B o Plataforma incluso antes del primer guardado. La disponibilidad sigue sujeta a compatibilidad técnica, permisos, clave y presupuestos.

## Contrato y matriz

| Operación | Dueño y autorización | Resultado y control | Asistente y MCP | Verificación |
|---|---|---|---|---|
| GET `/api/platform/assistant/operations` | Plataforma, `platform.assistant.configure`, módulo instalado | Revisión, modelos, política, presencia y sufijo de clave; nunca secreto | La clave es exclusiva de la pantalla segura; no se entrega a un modelo ni credencial externa | Permiso, acceso B2B denegado, respuesta sin clave |
| PUT de la misma ruta | Misma autorización, motivo y revisión | Validación de límites/modelos, 409 ante revisión vieja, evento de seguridad y cifrado en una transacción | Entrada de credenciales excluida de IA/MCP; no se registra el secreto | Valores inválidos, conflicto, conservación/reemplazo/borrado y redacción |
| Uso por turnos y subidas | Identidad y permisos existentes de cada tarea | Leer política vigente al iniciar; no reiniciar ni cortar trabajo ya admitido | Comparte los mismos servicios y comprobaciones de cada canal | Nueva lectura ve cambio; reserva activa no libera capacidad duplicada |

Campos: `authoringModelId`, `channelModelId`, `documentModelId` (IDs del catálogo o null), `speechModel`, `turnTimeoutSeconds`, `providerTimeoutSeconds`, `uploadConcurrencyLimit`, `uploadQueueLimit`, `uploadQueuePerOrganization`, `uploadBodyTimeoutSeconds`. Escritura suma `speechKeyAction` (`keep`, `replace`, `clear`), `speechApiKey` solo al reemplazar, `reason` y `version`. Lectura suma `hasSpeechKey`, `maskedSpeechKeySuffix`, `hasStoredPolicy`, `isSpeechKeyUnreadable` y el modelo evaluado de cada tarea (`evaluated*ModelId`).

## Riesgos y límites

- Guardado y auditoría: reglas de guardado, concurrencia y auditoría; referencia `AssistantSettingsWriter` y `AssistantSettingsRepository`.
- Credenciales: Data Protection establecido y propósito exclusivo; sin llamadas pagas en pruebas. Presencia no significa conexión comprobada.
- Modelos: catálogo activo y proveedor/capacidad compatible; cambiar modelo no cambia la identidad ni los permisos.
- Subidas: conservar un único contador de capacidad por copia al bajar límites; no crear un limitador nuevo por revisión dejando vivo otro.
- Pruebas locales no acreditan carga, costos ni capacidad de Azure. No se crea infraestructura, no se publica ni se modifican secretos reales.
- Migración aditiva; no borrar datos ni credenciales anteriores. La retirada de respaldos de configuración respeta la convivencia de versiones.

## Estado

| Trabajo | Estado |
|---|---|
| Contrato y alcance | Definidos |
| Persistencia, lectura dinámica y credencial | Implementadas; migración aditiva y pruebas con base aislada |
| Aviso «Sin evaluar» al elegir un modelo, sin impedirlo (decisión del 2026-12-24) | Implementado con sus pruebas |
| Primer guardado sin cambio de conducta, clave ilegible y topes de espera | Implementados con sus pruebas |
| Pantalla de escritorio y teléfono | Implementada con el rediseño V2G; «Funcionamiento» aprobada por el usuario el 2026-12-24 |

Compilación de la solución sin advertencias y build del front correctos. Una prueba adicional de concurrencia del front comprueba que guardar Funcionamiento no adelante la revisión de General si sus datos vienen de una lectura distinta. Ambas pestañas invalidan su lectura relacionada al guardar. La versión de instalación requiere aplicar la migración una vez; las modificaciones posteriores se hacen desde pantalla. No se desplegó a Azure ni se probaron proveedores reales.
