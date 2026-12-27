# Marca de cada organización · Cómo se cierra

**Estado:** pendiente · parte de la [spec](spec.md).

## Condición de cierre, fila por fila

Qué tarea del [plan](plan.md) cumple cada regla de la [condición de cierre](../../guides/condicion-de-cierre.md). Al cerrar cada entrega se recorre fila por fila.

| Regla | Qué tarea la cumple |
|---|---|
| Arquitectura limpia y capas | B1: la cuenta de colores vive en Domain. B2 y B3: controller, servicio y lector. El front la repite solo para la vista previa, y el mismo archivo de casos prueba que dé igual |
| SOLID, clean code y responsabilidades | B3: la marca se lee en `ProfilePreferencesResolver`, porque el armador de la sesión ya está en su tope. B1: la cuenta va en métodos chicos |
| Patrones y helpers | Cada tarea dice de qué archivo se copia. Sufijos de la lista cerrada. F3: el campo de color sale de `ParsedTextField` |
| Guardado, errores y validación | B3 y B8: una unidad de trabajo, 409 y doble toque. B3: su validador |
| Organizaciones, permisos y datos personales | B2, B3, B8, B9, B10, F2 y F9, con MO-02, MO-05 y MO-07. B7: Auditoría dice qué imagen cambió y quién. Dos empresas no aplica: la marca es de la organización |
| Paginado y volumen | No hay listas que crezcan: diez versiones y cuatro imágenes. B3: el tope va en el contrato. B9: el directorio no lee organización por organización |
| Textos, resources y traducciones | B1, B3 y F3, en es y en. El núcleo no nombra módulos («En todas las tareas») |
| Fechas, montos, teléfonos y formatos | F3: fechas con las piezas comunes. B1: el color no se formatea a mano. Montos y teléfonos no aplican |
| Asistente, WhatsApp y MCP | [Canales](spec-parte-canales.md): B3 (guardar por MCP, con su ejemplo), B4 (preguntar y ayuda), B5 (botón), B8 (exclusiones), B10 (pasa a la pantalla cuando lo ven los clientes) y B13 (piezas) |
| Pantallas y diseño | F1 a F3, F7 y F8, contra los tableros. F6: ocho marcas en lugar de cuatro. axe en cada estado, y la galería también a 320 y 768. F1: con un color casi negro, los enlaces van subrayados |
| Módulos que se apagan o se quitan | No aplica: Marca es del núcleo. Lo que usa cada módulo queda en ese módulo |
| Trabajos de fondo, caché y cuotas | B2: varias copias, Redis caído y la etiqueta pública un despliegue antes. B9: el logo viejo pasa sin reloj, con un mensaje por organización. B8: lugar propio para subir. Cuotas, las generales |
| Base de datos y migraciones | B2, B7 y B12. B9: el logo se escribe en los dos lugares, para poder volver atrás. B11: se aprende a leer antes de escribirse. K4 y B13: las piezas vuelven con cada versión |
| Registros | «En todas las tareas»: `OperationLog` en cada método público. B7: sin el nombre del archivo |
| Carpetas con su `AGENTS.md` y `CLAUDE.md` | «En todas las tareas»: en cada carpeta nueva, con su fila en `arbol.md` |
| Resumen en cada archivo | «En todas las tareas». Ninguna prueba lo controla: lo mira la revisión |
| Documentación | «Revisión y cierre»: ficha, manual, Tema, ayuda y herramientas MCP con cada entrega, y en cada commit que se nota |
| Pruebas | Cada tarea tiene la suya. Ninguna se afloja: los colores fijos van en un `.json` comparado con la hoja de estilos |

## Con qué se integra

Lo pide la regla «Integrarse con lo común», que está por entrar. **Marca no es un área nueva para la persona, pero sí una carpeta nueva de servicios:** B3 la suma a `CommonPieceIntegrationTests` y pasa estas respuestas a su lista.

| Pieza común | Respuesta |
|---|---|
| Preguntarle a la IA · pedirle que lo haga | B4 · B3 y B5 |
| Ayuda | B4 |
| WhatsApp | B5: se pregunta y se confirma desde el teléfono |
| Archivos | B7 |
| Baja de la cuenta | B2: quién guardó cada versión queda como «Cuenta borrada» |
| Auditoría | B3 |
| Reportes | No: es una sola configuración, y sus cambios ya salen en el reporte de auditoría |
| «Para resolver», campana e Inicio | No: cambiar un color no deja nada pendiente para nadie |
| En vivo | No: los demás la ven al recargar o en unos minutos, y la pantalla lo dice |
| Formularios | No: son siete datos fijos con su vista previa |
| Quien deja la organización | No: la marca es de la organización y sigue |
| Módulo que se apaga | No: viene incluida para todas |
| Trabajos de fondo | No en la 1. En la 2, un pase único del logo viejo |
| No repetir | No: guardar pide la versión que se está viendo, así que un segundo toque no pisa nada |

**Y quién la usa.** Marca es también una pieza que toman otros. La cuenta no devuelve la paleta entera: devuelve **solo lo que cambia**, y lo que falta vale el de fábrica.

| Área | ¿La usa? | Cómo |
|---|---|---|
| Pantallas de Empresa, con el Asistente, WhatsApp, Formularios e Integraciones | Sí, sin hacer nada | Los tokens de [Tema](../../../../ArquitecturaBaseMutitenantFront/docs/architecture/tema.md). F2 |
| Lo que está en camino: Soporte, Notificaciones, Módulos y los paneles | Sí, sin hacer nada, en Empresa | Lo mismo: el botón principal es `Button`, y sobre un encabezado va `--cab-acento` |
| Página pública y directorio | Pendiente | B9, B10 y F9: aplica la regla del front con la marca del sitio |
| Correos de una regla y PDF de un formulario | Pendiente | B11: `BrandPaletteRule.Derive`, y de ahí `--marca`, que se lee sobre blanco |
| Correos de Plataforma | Pendiente | B12: solo el logo |
| Ingreso, invitación, correos de la cuenta, Personal y Plataforma | No | Los manda o los muestra la aplicación, y no una organización (282 y 293) |
| Los mensajes de WhatsApp | No | Los colores y la foto son de WhatsApp y de Meta |

## Dónde mirar con más cuidado

**Antes de la entrega 2 y de la 3 se le pregunta a Ezequiel.** La especificación los trae como propuesta, sin confirmar:

1. **¿Quién cambia el logo?** Hoy alguien con «Administrar la página pública» lo cambia desde ahí, y ahora ese logo sale también en el menú de todos, los correos y los PDF. Recomendado: solo quien tiene «Cambiar la configuración»; el resto de la página sigue igual. Frena la 2.
2. **¿El logo sale en correos y PDF aunque la página pública no esté publicada?** Recomendado: sí, salvo que Plataforma la haya bloqueado. Cambia las decisiones 82 y 282. Frena la 3.

**En la revisión:**

- La última pasada contra esta lista marcó seis filas. Se corrigió en los documentos y no se volvió a mirar. Esa pasada no abrió los tableros ni el contrato de la Base común de IA, y no leyó enteras las fichas de permisos, validación, guardado, pruebas, formatos, estructura y duplicación: con el código hecho, se revisa todo.
- **Que nadie vea la marca de otra** está revisado solo sobre el plan. En el código lo prueban B2, B3, B8 y F2: caché, sesión, imágenes ajenas, dos pestañas y programas conectados.
- **Tres errores que el primer diseño tenía** y hay que probar: quitar el logo hacía reaparecer el viejo, el bloqueo de Plataforma dejaba de frenarlo y una invitación con marca contradecía la 282 y servía para engañar.
- **Un límite que no se corrige:** con una marca roja, «Guardar» se parece a «Borrar».
- En las láminas, los nombres del listado de la vista previa van con el color de la marca y en la app con el de los textos. Manda la app.
