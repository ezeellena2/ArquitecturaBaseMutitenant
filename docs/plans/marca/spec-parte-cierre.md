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
| Integrarse con lo común | [Más abajo](#con-qué-se-integra), pieza por pieza. B3 contesta por Marca, y B11 por todas las áreas cuando entrega el membrete |
| Trabajos de fondo, caché y cuotas | B2: varias copias, Redis caído y la etiqueta pública un despliegue antes. B9: el logo viejo pasa sin reloj, con un mensaje por organización. B8: lugar propio para subir. Cuotas, las generales |
| Base de datos y migraciones | B2, B7 y B12. B9: el logo se escribe en los dos lugares, para poder volver atrás. B11: se aprende a leer antes de escribirse. K4 y B13: las piezas vuelven con cada versión |
| Registros | «En todas las tareas»: `OperationLog` en cada método público. B7: sin el nombre del archivo |
| Carpetas con su `AGENTS.md` y `CLAUDE.md` | «En todas las tareas»: en cada carpeta nueva, con su fila en `arbol.md` |
| Resumen en cada archivo | «En todas las tareas». Ninguna prueba lo controla: lo mira la revisión |
| Documentación | «Revisión y cierre»: ficha, manual, Tema, ayuda y herramientas MCP con cada entrega, y en cada commit que se nota |
| Pruebas | Cada tarea tiene la suya. Ninguna se afloja: los colores fijos van en un `.json` comparado con la hoja de estilos |

## Con qué se integra

Lo pide «Integrarse con lo común», una de las [fichas de reglas](../../rules/README.md). **Marca contesta como un área más, `marca`:** B3 suma su carpeta, `Branding`, a `CommonPieceIntegrationTests`, su nombre a las áreas de la ficha y estas respuestas a `CommonPieces.txt`. No va adentro de `organizacion`: cada área tiene una sola respuesta por pieza, y taparía lo que esa tiene pendiente, como cambiar la zona horaria por chat (KAN-334). Lo que llega con una tarea posterior entra como `pendiente`, con este plan y su tarea.

| Pieza común | Respuesta |
|---|---|
| `preguntar` · `hacer` | B4 · B3 y B5 |
| `ayuda` | B4 |
| `whatsapp` | B5: se pregunta y se confirma desde el teléfono, con `Assistant/ConversationAgentService` |
| `archivos` | B7. Las filas de `organizacion` y `pagina-publica`, que hoy esperan a Marca, pasan a nombrarla |
| `auditoria` | `OrganizationBrand`, y desde B7 la imagen. Si B2 entra sin B3, va mientras tanto en la fila de `organizacion` |
| `baja-de-cuenta` | No: la marca es de la organización y sigue. Quién guardó cada versión se lee «Cuenta borrada» (B2) |
| `reportes` | No: es una sola configuración, y sus cambios ya salen en el reporte de auditoría |
| `resolver` · `inicio` | No: cambiar un color no deja nada pendiente para nadie |
| `en-vivo` | No: los demás la ven al recargar o en unos minutos, y la pantalla lo dice |
| `formularios` | No: son siete datos fijos con su vista previa |
| `fin-de-membresia` | No: la marca es de la organización y sigue |
| `modulo` | No: viene incluida para todas |
| `trabajos` | No en la 1. En la 2, un pase único del logo viejo |
| `no-repetir` | No: guardar pide la versión que se está viendo, así que un segundo toque no pisa nada |

**Y quién la usa.** Marca es también una pieza que toman otros. La cuenta no devuelve la paleta entera: devuelve **solo lo que cambia**, y lo que falta vale el de fábrica.

| Área | ¿La usa? | Cómo |
|---|---|---|
| Pantallas de Empresa, con el Asistente, WhatsApp, Formularios e Integraciones | Sí, sin hacer nada | Los tokens de [Tema](../../../../ArquitecturaBaseMutitenantFront/docs/architecture/tema.md). F2 |
| Lo que está en camino: Soporte, Notificaciones, Módulos y los paneles | Sí, sin hacer nada, en Empresa | Lo mismo: el botón principal es `Button`, y sobre un encabezado va `--cab-acento` |
| Página pública y directorio | Pendiente | B9, B10 y F9: aplica la regla del front con la marca del sitio |
| Correos de una regla y PDF de un formulario | Pendiente | B11: `BrandPaletteRule.Derive`, y de ahí `--marca`, que se lee sobre blanco |
| Un correo o un PDF de otra área, como los correos a clientes ([N6](../notificaciones/etapas/n06-clientes/spec.md)) | Pendiente | B11, con [la misma pieza](#un-correo-o-un-pdf-de-otra-área) |
| Correos de Plataforma | Pendiente | B12: solo el logo |
| Ingreso, invitación, correos de la cuenta, Personal y Plataforma | No | Los manda o los muestra la aplicación, y no una organización (282 y 293) |
| Los avisos por correo: chats esperando, tope del Asistente, respuesta a un pedido de módulo y el resumen del día ([N3](../notificaciones/etapas/n03-correo/spec.md)) | No | Es la aplicación avisándole a quien la usa. El remitente tampoco cambia |
| El PDF de una charla con el Asistente | No | Es una copia de lo que uno habló, no algo que manda la organización |
| Los mensajes de WhatsApp | No | Los colores y la foto son de WhatsApp y de Meta |

### Un correo o un PDF de otra área

**Lleva la marca lo que la organización le manda a alguien.** Lo que la aplicación le avisa a quien la usa, no.

- **B11 saca la pieza de Formularios y la deja en el núcleo.** `OrganizationLetterheadBuilder`, en `Services/Branding`, reemplaza a `FormEmailBrandingBuilder` y a `FormPdfOrganizationBuilder`. Da el nombre, el logo, el contacto y el color ya resuelto, y aplica el freno de Plataforma: nadie más lo tiene que recordar.
- **Un correo** la pone en `EmailNotice.Header` y sale por `RenderNoticeAsync`, como hace `FormEmailActionNotifier.cs`. Sin `Header` sale con la cara de la aplicación, como hoy.
- **Un PDF** se la pasa a `PdfRenderer.cs`, que dibuja el encabezado. Hoy lo dibuja `FormPdfRenderer.cs`, solo para Formularios.
- **Nadie lee por su cuenta** el logo de `PublicPages` ni un color de la paleta.
- **B11 la declara como pieza común nueva, `membrete`:** su fila en la ficha, su control en la prueba y la respuesta de todas las áreas. Quien la necesite antes la adelanta, y no copia la de Formularios.

### Una pantalla nueva

- **Un color fijo ya lo frena `theme-tokens.test.ts`, en el front.** Mira todo `src/` menos `index.css`, donde viven los colores, y corre en cada PR: `#2F80ED`, `bg-blue-500` o `white` no pasan. F2 le suma `oklab`, `lab`, `lch`, `hwb` y `color()`, que se le escapan y hoy nadie usa.
- **Un color del tema mal combinado,** como `--marca-tx` sobre `--cab`, lo frenan las pruebas de F1.
- **Una imagen con los colores de fábrica no la ve ninguna prueba.** La mira la revisión, y la pasada de F6 con ocho marcas.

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
