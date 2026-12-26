# Módulos y suscripciones · Cómo se cierra

**Estado:** pendiente · parte de la [spec](spec.md).

## Condición de cierre, fila por fila

Qué tarea del [plan](plan.md) cumple cada regla de la [condición de cierre](../../guides/condicion-de-cierre.md). Al cerrar cada entrega se recorre fila por fila.

| Regla | Qué tarea la cumple |
|---|---|
| Arquitectura limpia y capas | B2 a B7. Un solo lugar decide si un módulo está vigente, su estado y qué se puede hacer, también en Plataforma. La pantalla lee `can` y no deduce |
| SOLID, clean code y responsabilidades | Una pieza escribe el derecho (B2) y otra elige el correo (B7). Consultar y decidir van en servicios separados (B4, B5) |
| Patrones y helpers | Los nombres salen de la lista cerrada. «Copia de» es la forma, no el bloque. El corte de emergencia y la elección del correo salen de donde están y los usan todos (B4, B7) |
| Guardado, errores y validación | K1 y B2 a B6 · VP-01, VP-02 y VP-13: dos personas, doble toque y respuesta perdida |
| Organizaciones, permisos y datos personales | K1, B4, B5 y B7 · VP-06, VP-12 y VP-14: otra organización, una sola empresa, permiso quitado y cuenta dada de baja |
| Paginado y volumen | B5, la bandeja, con un índice por cada orden. La lista de módulos y el Catálogo no crecen: una fila por módulo instalado |
| Textos, resources y traducciones | K1, B1, B7, F1 y las once [frases que cambian](diseno.md#frases-que-cambian). Galería en los dos idiomas |
| Fechas, montos, teléfonos y formatos | B5 y B7 · VP-08, con Buenos Aires y Madrid. Montos: no aplica hasta la entrega 2 (B9). Teléfonos: no se piden ni se muestran |
| Asistente, WhatsApp y MCP | B8 · VP-10 y VP-11, las preguntas y la [matriz](spec-parte-canales.md), con el motivo de cada exclusión y lo que un operador consulta fuera de la web |
| Pantallas y diseño | F2 a F6 y la galería: computadora y celular, cuatro marcas y teclado |
| Módulos que se apagan o se quitan | B1, B2 y B5 · VP-03, VP-09 y VP-10, también al sacarlo del producto |
| Trabajos de fondo, caché y cuotas | B2 y B7 · VP-01 y VP-09 con dos copias y el consumidor caído, VP-04 con Redis cortado. No suma trabajo, caché ni cuota propia |
| Base de datos y migraciones | K1 y B2 a B4. Solo se agrega, y se prueba volver atrás |
| Registros | Lo que dice la [spec](spec.md#datos-) sobre qué se registra y qué nunca, en todas las tareas |
| Carpetas con su `AGENTS.md` y `CLAUDE.md` | F1, para las dos carpetas nuevas del front. El back no suma carpetas |
| Resumen en cada archivo | «Vale para todas las tareas» |
| Documentación | B6, B8 y «Al cerrar»: ficha, dos manuales con «Para probar» y artículos de ayuda |
| Pruebas | Cada tarea dice la suya y qué listas cerradas toca, en los dos repos (K1, B3 a B5 y F2). Los ejemplos que valida el front los graba el back |

## Dónde mirar con más cuidado

Estas correcciones se hicieron en el plan y nadie las volvió a revisar:

- **Qué correo recibe cada persona** se decide en un solo lugar (`NoticeEmailPolicy`, B7). Copiando el ejemplo, un aviso podía llegar al buzón que administra otra organización.
- **Aprobar no puede volver a prender** lo que otro operador acaba de apagar (B5 y B6).
- **La pantalla de Plataforma no deduce** qué se puede hacer: lo dice `can`.
- **Los permisos nuevos del back dejan en rojo una prueba del front:** los dos PR entran seguidos.

Además, el plan se escribió sin ver terminados Carpetas ni la Base común de IA: K0 y «Qué verificar al arrancar» los contrastan con `main`.
