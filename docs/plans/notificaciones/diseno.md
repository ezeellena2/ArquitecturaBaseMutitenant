# Notificaciones · Diseño

**Estado:** pendiente · parte de la [spec](spec.md). Dice qué pantallas sirven y cuáles hay que ajustar.

**En una línea:** las 61 aprobadas el 17/12 y las 25 del 20/12 sirven. Ya tienen el aspecto de hoy y no hay que volver a dibujarlas. Las dos nuevas, chicas, las aprobó Ezequiel el 26/12. **No falta aprobar ninguna para N1 ni N2.**

## Lo que aprobó el 26/12

| Pantalla | Qué quedó decidido | Para | Capturas |
|---|---|---|---|
| **`NT1-Avisos`** | Avisos queda así: la lista de diciembre, con el menú de hoy, el selector de dos vistas, las fechas completas y solo lo que va a existir | la primera entrega ([N1](etapas/n01-bandeja/spec.md)) | [compu](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/docs/design/estudio/NT1-Avisos/capturas/nt1-1-novedades.jpg) · [celular](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/docs/design/estudio/NT1-Avisos/capturas/nt1-1-novedades-celular.jpg) · [todas](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/docs/design/estudio/NT1-Avisos/README.md) |
| **`NT2-Demora`** | quien aprueba o ve las respuestas puede pedir «avisame si se demora» para sí, desde Mis recordatorios | la segunda etapa ([N2](etapas/n02-escalamientos/spec.md) B) | [compu](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/docs/design/estudio/NT1-Avisos/capturas/nt2-1-avisarme-si-se-demora.jpg) · [celular](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/docs/design/estudio/NT1-Avisos/capturas/nt2-1-avisarme-si-se-demora-celular.jpg) |

En el chat y por WhatsApp se confirma con la tarjeta de la base común de IA, que se aprueba con ella.

## Qué sirve y qué se ajusta

«Compacta» es la lista aprobada el 19/12: manda sobre la fila. La pantalla V3, sobre lo demás.

| Etapa | Pantallas aprobadas | Compacta | Qué se ajusta al programarla |
|---|---|---|---|
| [N0](etapas/n00-cimientos/spec.md) | no tiene | — | — |
| [N1](etapas/n01-bandeja/spec.md) | 01 Avisos | `LC3-V3B-Bandeja` | sin Recordar, Preferencias ni Correo hasta que existan. Atención y Novedades, con el selector y no con pestañas. El plazo del historial es un campo más en Configuración de Plataforma |
| [N2](etapas/n02-escalamientos/spec.md) | 04–05 recordatorios · 06–09 reglas, prueba y agenda | `LC2-V3B-Recordatorios`, `LC2-V3B-Agenda`, `LC3-V3B-Reglas` | Reglas y Agenda entran por Administración. Los topes, en Configuración de Plataforma, sin tablero propio. En el editor, «Borrar borrador»: «Eliminar» ya no se usa |
| [N3](etapas/n03-correo/spec.md) | 02–03 y 10–14 · `NA-Entrega`, `NA-Campana` | `LC3-V3B-Entregas`, `LC3-V3B-Remitentes` | 02 y 03 se programan acá y no en N1. En Entregas y `NA-Entrega`, «En espera», «Omitido» y su hora pasan a «Quedó en la campana»: delataban el silencio de cada uno. Sale el contador de correos propios |
| [N4](etapas/n04-politicas/spec.md) | 15–22 · `NA-Revision`, `NA-Crear`, `NA-Seguimiento`, `NA-Aprobacion`, `NA-AprobacionP`, `NA-Impacto`, `NA-ImpactoP`, `NA-Baja`, `NA-Protegida` | `LC3-V3C-Plantillas`, `LC3-V3C-Operadores` | — |
| [N5](etapas/n05-plataforma/spec.md) | 23–27 · `NA-Comunicado` | `LC3-V3C-Comunicados` | — |
| [N6](etapas/n06-clientes/spec.md) | 28–35 | — | — |
| [N7](etapas/n07-whatsapp/spec.md) | 36–38 · `NA-WhatsApp` | — | — |
| [N8](etapas/n08-secuencias/spec.md) | 39–44 · `NA-Condiciones` | `LC3-V3D-Origenes`, `LC3-V3D-Secuencia`, `LC3-V3D-Empresa`, `LC2-V3D-Calendario` | — |
| [N9](etapas/n09-asistente-mcp/spec.md) | 46–47 | — | la 45 y `NA-Asistente` ya no son una pantalla aparte: es la tarjeta de la base común |
| [N10](etapas/n10-fuentes-externas/spec.md) | 48–51 | — | — |
| [N11](etapas/n11-canales/spec.md) | 52–57 · `NA-Forms`, `NA-Sesion` | `LC3-V3E-Catalogo`, `LC3-V3E-Canales`, `LC3-V3E-Dispositivos` | — |
| [N12](etapas/n12-operacion/spec.md) | 58–61 · `NA-Guardia`, `NA-Alerta`, `NA-Incidencias`, `NA-Detalle`, `NA-Operacion`, `NA-Operativa`, `NA-CampanaP` | — | — |

**Las fechas van completas en todas,** «26/12/2026, 10:12», aunque las listas compactas las dibujen cortas: es una decisión de Ezequiel del 25/10 y vale para todo el sistema.

**Una sola diferencia entre los tableros:** el marco. Los de V3B ponen Automatizaciones arriba y los del 20/12, un «Centro de avisos» dentro de Administración. Vale el menú de hoy (decisión 328): **Avisos** arriba, para todos. **Automatizaciones** dentro de Administración, para quien administra. Lo de Plataforma, en su Administración.

`NA-Cuenta` es el aviso de la baja de una cuenta: va con el [trabajo 2](../trabajos-de-fondo/10-tareas-de-plataforma/job-02-bajas-y-retenciones-por-rabbitmq.md).

## Dónde está cada una

- **El índice de las 61,** con su tarea, persona, ruta y pasos, está en el [Estudio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/docs/design/estudio/notificaciones.md). Ahí también, los siete recorridos entre áreas. Las 25 del 20/12, en [NA-Revision](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/docs/design/estudio/NA-Revision/README.md).
- **Para verlas:** `npm run estudio` en el front y, por ejemplo, `http://127.0.0.1:4179/?tablero=V3B-Bandeja&marca=generico`. La del celular lleva `M-` adelante.
- **Un número suelto** en una etapa (01 a 61) es la pantalla. «Caso 234» es una situación: su paso en el recorrido es el número más 14 en V3B y V3E, más 21 en V3C y más 12 en V3D.
- **Tres correcciones aprobadas que no se pierden:** pausar una regla (06, paso 118 de V3B), la hora que se repite (41, paso 122 de V3D) y silenciar por canal (44).

## Las personas de los ejemplos

Lucía carga solicitudes en Grupo Delta y también es parte de Bosque. Martín aprueba. Eva supervisa: ve, no decide. Noelia administra. Daniel aprueba envíos. Alicia opera Plataforma. Inés es clienta con cuenta y Bruno, un contacto sin cuenta. Nadie hereda los permisos de otro.

## Lo que vale en todas

- Atención y Novedades son dos listas, no un filtro: van con el selector de dos vistas. Guardadas es un filtro.
- Al volver se conservan los filtros, la posición y el foco. Si cambió la cuenta, el acceso o el período, no: se empieza limpio.
- Si llega algo nuevo se suma sin interrumpir, sin robar el foco y sin cartel emergente. «Hay cambios» si otro editó lo mismo.
- Si alguien pierde el acceso con la pantalla abierta, se van los datos, las acciones y lo que quedaba atrás, también en un diálogo. Lo ajeno, lo retirado y lo inexistente se ven igual.
- Fecha completa con su zona. El estado va escrito, además del color. Un diálogo no abre otro.
- Quien aprueba ve el alcance y el costo sin desplazarse. Guardar un borrador, aprobar y mandar son tres botones distintos.
- Donde se cambia algo que ya está andando se usa el mismo panel de impacto ([D7](spec-parte-decisiones.md#d7--qué-pasa-con-lo-que-ya-esperaba)).

## Qué falta probar, ya en la app

Los tableros no prueban nada de esto: lector de pantalla y teclado del teléfono, inglés, zoom y 320 y 768 de ancho; dos pestañas y dos cuentas; el permiso quitado entre mirar y confirmar; volver atrás, la caché y las descargas; y que un doble toque no repita. Va en la verificación de cada etapa.
