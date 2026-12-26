# Base común de IA · Cómo se cierra

**Estado:** pendiente · parte de la [spec](spec.md).

## Condición de cierre, fila por fila

Qué tarea del [plan](plan.md) cumple cada regla de la [condición de cierre](../../../../guides/condicion-de-cierre.md). Al cerrar cada entrega se recorre fila por fila.

| Regla | Qué tarea la cumple |
|---|---|
| Arquitectura limpia y capas | A1, A3, W3 y H2: puertos en Application y módulos que no se nombran. «Reglas que cruzan las tareas» |
| SOLID, clean code y responsabilidades | H2 separa quién coordina de quién guarda; W4, clasificar de armar formularios |
| Patrones y helpers | Los dos nombres nuevos entran en la lista cerrada («Reglas»). A3 enmienda la regla de las direcciones del front |
| Guardado, errores y validación | H1 a H4 y O1: una transacción, recibo, versión, doble toque y dos copias |
| Organizaciones, permisos y datos personales | A1, A3, A4, A5, W1, W2, W5 y O1 a O3 |
| Paginado y volumen | B5, por páginas. Las listas cerradas, con su motivo («Reglas») |
| Textos, resources y traducciones | A2, B1 y cada tarea del front |
| Fechas, montos, teléfonos y formatos | W5, H4 y P1. `DisplayFormatter` («Reglas») |
| Asistente, WhatsApp y MCP | Es el desarrollo entero, y fija cómo cumplen los demás |
| Pantallas y diseño | F1 a F9. Galería en cuatro marcas y tres anchos; teclado y lector, en F3 |
| Módulos que se apagan o se quitan | A3, F3, W3, H2 y O3. Las cuatro guías para quitar («Reglas») |
| Trabajos de fondo, caché y cuotas | W5 y H4, por RabbitMQ. Cuotas y caídas, en «Reglas». No suma caché |
| Base de datos y migraciones | Una migración por entrega (E1b, ninguna), que solo agrega. Volver atrás, en «Reglas» |
| Registros | `OperationLog` y `ToString` sin datos («Reglas») |
| Carpetas con su `AGENTS.md` y `CLAUDE.md` | «Reglas», fila «Carpetas y archivos» |
| Resumen en cada archivo | «Reglas», fila «Carpetas y archivos», en todas las tareas |
| Documentación | «Revisión y cierre» del plan. El manual, en el mismo commit que la pantalla |
| Pruebas | Cada tarea trae la suya; B4 las prueba con una infracción de cada tipo |

## Dónde mirar con más cuidado

- **El front, E3 y E4 son lo menos revisado:** la revisión contra esta lista no llegó ahí. Conviene empezar la revisión por esas partes.
- **Sugerencia de respuesta en Internos.** Con Internos atendido por personas, hoy el asistente puede sugerirle una respuesta a quien atiende (`SuggestReplyAsync`). Por eso se promete que el mensaje de quien no lo permitió no se clasifica, y no que nunca llega a la IA.
- **El gasto de calificación autorizado** (USD 5 primero y hasta USD 60) cubre las 35 acciones de esta base. Las de Marca, Módulos y Soporte no entran en esa cuenta.
- Nada de esto se probó andando: no hay código, y no se usó IA, WhatsApp ni plata.
