# Soporte · Cómo se cierra

**Estado:** pendiente · parte de la [spec](spec.md).

## Condición de cierre, fila por fila

Qué tarea del [plan](plan.md) cumple cada regla de la [condición de cierre](../../guides/condicion-de-cierre.md). Al cerrar cada entrega se recorre fila por fila.

| Regla | Qué tarea la cumple |
|---|---|
| Arquitectura limpia y capas | K1, B1 y B5. Quién ve un pedido lo decide una sola función; Jira queda detrás de un puerto |
| SOLID, clean code y responsabilidades | B4 a B7. El turno solo reparte y cada paso es un servicio |
| Patrones y helpers | Cada tarea dice de qué archivo copia. Ningún helper guarda |
| Guardado, errores y validación | B1 (doble envío, tope a la vez y textos limpios), B3 (dos operadores) y B5 (cortes; a Jira nunca con un guardado abierto) |
| Organizaciones, permisos y datos personales | K1, B1, B2, B4, B6, B7 y F2. El detalle, abajo |
| Paginado y volumen | B1 y B4, con 10.000 pedidos y otra organización que manda mil. Índice por quien pidió |
| Textos, resources y traducciones | K1 y F1. «Borrado», no «Eliminado» |
| Fechas, montos, teléfonos y formatos | B8a, F2 y F5, fechas siempre completas. No hay montos, y el teléfono no se guarda ni sale |
| Asistente, WhatsApp y MCP | B1b, B8a, B8b y B8c: la [matriz](spec-parte-matriz-y-auditoria.md), lo que queda afuera con su motivo, cuatro artículos de ayuda y el pedido hablado |
| Pantallas y diseño | F1 a F7, con teclado, a 320 y en las cuatro marcas. Los cuatro tableros nuevos están aprobados |
| Módulos que se apagan o se quitan | K1, B7 y B9 |
| Trabajos de fondo, caché y cuotas | B2 y B4 a B7. Un solo trabajo diario: primero lee Jira y después borra, salvo lo que falta releer |
| Base de datos y migraciones | Cada tarea trae la suya, probada de ida y vuelta. Para volver atrás se apaga el módulo |
| Registros | En todas. B1 y B5: ni títulos, ni textos, ni lo que contesta Jira |
| Carpetas con su `AGENTS.md` y `CLAUDE.md` | K1 y F1 |
| Resumen en cada archivo | «Vale en todas las tareas» |
| Documentación | Cada tarea, su página del manual. B2, la regla de archivos; B9, la ficha, el retiro, la privacidad y el procedimiento de datos personales |
| Pruebas | En todas. B1b evita una excepción temporal a la prueba de MCP |

**Lo que se mira sobre todo**

- **Desde otra organización** (SP-03, con la misma persona en dos): lista, búsqueda, enlace, captura, miniatura y aviso en vivo. B1, B6 y F2.
- **Después de volver a entrar** (SP-04): «Míos», totales, búsqueda, capturas, envío repetido, aviso en vivo, conversación, tarjeta y botón de WhatsApp. B1, B6, B8b y F2; necesita N0, que también borra el chat.
- **Capturas** (SP-09 y SP-15; B2, B4, B7 y F3): entran sin ubicación ni datos de la cámara, con el aviso de revisar que no muestren a otros. Se abren con sesión y permiso, y en Plataforma de a una y con registro. No van a Jira, a la IA, a WhatsApp ni a MCP. Se borran con el pedido y ninguna queda para siempre.
- **Videos** (S3; B24, B25 y F14): lo mismo, solo si la persona toca «Grabar» y sin micrófono.

## Dónde mirar con más cuidado

Lo último que se corrigió no lo volvió a mirar nadie. Es lo primero que se revisa:

1. La limpieza diaria no borra un pedido anotado para releer: pudo reabrirse sin que llegara la señal (B7, SP-15).
2. El plazo «sin cambios» nunca es menor que el de «después de cerrado», y está escrito qué cuenta como cambio (B3 y «Topes» de la spec).
3. El tablero de los topes, `Plat-SO-Limites`.
4. Un pedido se abre con cualquiera de los dos permisos y decide la regla de privacidad: K1 suma `HasAnyPermissionAttribute`, porque hoy ninguna ruta acepta «uno u otro».
5. Frases de la spec y sus partes que puedan haber quedado viejas respecto de esos cuatro.

Además, con una sola ruta para «Míos» y «De todos» el Asistente le ofrecería los de todos a cualquiera: van en dos. Nada se probó andando: no hay código.
