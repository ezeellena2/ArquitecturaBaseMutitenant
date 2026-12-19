# Formularios por WhatsApp: specs por etapa

**Modernización visual.** [V7A](v7a-modernizacion-visual.md) y su [plan de adopción](../2026-12-18-v7a-modernizacion-visual.md) son referencias de diseño y contratos previos al desarrollo. El piloto de Usuarios conserva las nueve operaciones vigentes.

**IA, atención y MCP.** El [plan maestro](../2026-12-18-ia-plan-maestro.md) distribuye el trabajo en ocho planes y ocho specs pendientes, de P0 a P7. Conserva el [diseño y la matriz originales](ia-empresas.md), los [ensayos](../2026-12-17-ia-empresas.md) y las dependencias del traspaso 22. No habilita la ejecución.

Cada etapa del bloque tiene acá su spec, y todas van hacia el mismo [formato](plantilla.md): qué leer, pantallas, contrato, datos, pasos, qué verificar al arrancar y cómo se cierra. Las decisiones de producto están en la [§5 de la hoja de ruta](../2026-10-12-formularios-dinamicos-hoja-de-ruta.md#5-decisiones-de-producto), y el alcance de cada etapa, en su §3. Se escriben antes de programar, para que al programar no haya que pensar de nuevo.

La [spec complementaria del traspaso 22](ampliaciones-traspaso-22.md) distribuye las decisiones 317–324 entre las áreas y planes existentes según la [secuencia aprobada](ampliaciones-traspaso-22.md#secuencia-de-implementación). La [matriz de diseño aprobada](ampliaciones-traspaso-22.md#diseño-aprobado-del-traspaso-22) vincula los 17 pares T22R con sus recorridos en las cuatro marcas. Los cuatro pares de SQL quedan sujetos a K0 de KAN-477. Las verificaciones de E12–E25 siguen referidas al alcance original.

**Documentos · lectura genérica con IA.** [Spec aprobada, pendiente de programar](documentos-lectura-generica.md): la IA lee la planilla entera y el servidor solo verifica contra el original. Reemplaza KAN-774, KAN-775 y los totales en código de KAN-773.

**Soporte · clave `soporte`.** Una etapa independiente después de N0–N12, antes de ARCA. [Spec y 36 tableros aprobados](soporte.md) · [H1–H9 y X1–X5](soporte-parte-contratos-y-pruebas.md) · [Matriz y auditoría](soporte-parte-matriz-y-auditoria.md) · [Plan S1–S7](../2026-12-16-etapa-soporte.md). El [programa de entregas](../../../scripts/arneses/README.md#programa-de-entregas) comprueba la dependencia de N12 y reconoce la spec y sus dos partes. En K0 verificar los siete recorridos funcionales y las 28 guías de Diseño.

**Cómo se sabe qué falta.** `node scripts/arneses/arnes.mjs alinear-etapas --detectar` no gasta tokens y dice qué etapa no está lista: secciones que le faltan, tableros que no coinciden con el lienzo, y permisos, decisiones, enlaces y estados que no cierran. No reemplaza leer las specs de punta a punta: una contradicción de sentido no la ve ningún script.

**Cómo se usa.** Antes de programar la base, [`/plan-etapa`](../../../.agents/skills/plan-etapa/SKILL.md) arma el plan de cada etapa. Toma su spec y contrasta «Qué verificar al arrancar» con el código real, y lo que deja una etapa anterior, con su spec y su plan. El contrato, los datos y los pasos ya están escritos: el plan corto anota solo lo que cambió, y suma el texto para cada chat. Al arrancar cada etapa, su chat del contrato confirma lo que dejó la anterior.

**La regla del orden** (decisión 78, que controla `/plan-etapa`):
- cada etapa usa solo lo que dejaron las anteriores;
- lo que suma se ve en todas las pantallas que ya existen: un tipo de pregunta nuevo, en la planilla, el detalle, el Excel y el PDF, si ya están;
- nada nombra, prueba ni dibuja algo de una etapa posterior: eso pasa a esa etapa.

**Antes de dibujar o especificar una pantalla:** mirar cómo está en `../ArquitecturaBaseFront` (126). Sus escenas de `src/test/visual` muestran la pantalla real.

**Sin la E10 y sin la maqueta** (123 y 124):
- las etapas se programan y se cierran sin la E10. Lo que pide Meta con un número conectado, o la nube, queda pendiente en el plan de cada etapa, y se prueba junto cuando esté la I1;
- las pruebas con Meta que van antes de programar la 19, la 21 y la 25 no esperan la I1: se hacen con la cuenta de desarrollo, la de la prueba de la 11 (`WhatsApp:BusinessAccountId` y su número, en [configuración](../../despliegue/README.md));
- lo que se ve sale del lienzo y cómo funciona, de las specs. Ninguna etapa copia de la maqueta.

**Qué no va acá:**
- **Código para copiar:** cada spec nombra el archivo real de este repo que sirve de modelo. ArquitecturaBase es referencia, no fuente de código.
- **La ficha de `docs/features/` y los `AGENTS.md` de cada carpeta:** nacen al cerrar la etapa, del código real. El detector de documentación los controla y no puede haber punteros a carpetas que no existen.

Esta carpeta está fuera de `realinear-docs` (`docs/plans/**`); la controla `alinear-etapas`.

## Las etapas

Las etapas van en el orden de la decisión 78, y **el número es el orden**. Las etapas E12–E25 están programadas y sus specs se retiraron. La prueba integral conserva los pendientes de E12 y de los arreglos de la revisión externa (313). Lo vigente está en:
- [Formularios](../../features/formularios.md), por etapa;
- [WhatsApp](../../features/whatsapp.md), con [lo que exige Meta en un Flow](../../features/whatsapp.md#lo-que-exige-meta-en-un-flow);
- [Asistente](../../features/asistente.md), con [cómo responde](../../features/asistente.md#cómo-responde);
- la [ADR 0082](../../decisions/0082-decisiones-tecnicas-de-formularios.md), con las decisiones técnicas `C1`–`C14` y `T1`–`T27` que cita el código;
- el [backlog](../../backlog.md), con lo que espera a la prueba integral y a Meta real.

[E26](../2026-10-12-formularios-dinamicos-hoja-de-ruta.md#e26--carpetas-de-formularios-y-catálogos-ab-cm1-a-cm6) (KAN-785, 231 y 265) tiene [spec funcional](26-carpetas.md) y seis pares CM1–CM6 aprobados. Completar contrato y plan durante E10/MS. Programación pendiente, en paralelo con Centro o Soporte. La 191 queda en listas dependientes para los casos de ARCA de la 253. La preparación de [Módulos y suscripciones](modulos-y-suscripciones.md) se coordina con E10 según el [orden aprobado](../2026-09-27-plan-de-desarrollo.md#orden-aprobado-del-traspaso-22).

**En la columna «Tableros»** de una spec abierta, cada estado va con su etiqueta, y `alinear-etapas` la compara con el lienzo:
- **Aprobados:** listos y al día.
- **A revisar:** están en el lienzo, y Diseño los revisa con su etapa.
- **Se redibujan:** están en el lienzo y una decisión posterior los cambia.
- **Por dibujar:** todavía no existen.

## Equivalencia con los números de antes

Hasta el 2026-10-25 los números de las etapas eran nombres, no orden, y los documentos anteriores usan los de antes.

| Antes | Ahora | Cambió el alcance |
| --- | --- | --- |
| E13 | E12 · Catálogos | Sin formularios; nace el módulo |
| E13b | E13 · Campos de los catálogos | Solo lo del catálogo |
| E12 | E14 · Formularios | Suma las preguntas de catálogo, la oferta, la presentación propia de una pregunta y el sellado |
| E15 | E15 · Respuestas | Sin las fotos, las líneas ni el canal «web», que suman sus etapas |
| E13c | E16 · Datos de las personas y filtros | Entera, con el papel «Filtro» de un campo |
| E12b | E17 · Ciclo de vida y copiar | — |
| E14 | E18 · Fotos y documentos | Suma los archivos a la planilla y el detalle |
| E13d | E19 · Condiciones, cálculos y líneas | Suma lo suyo a la planilla, el detalle y el Excel |
| E14b | E20 · Cargar desde la web | — |
| E16 | E21 · Reglas, aprobación, PDF y avisos | — |
| E17 | E22 · Biblioteca | Sin la lectura de documentos de una plantilla |
| E18 | E23 · Asistente | Con las sugerencias |
| E18b | E24 · Varios asistentes | — |
| E19 | E25 · Documentos | Con la lectura de documentos de una plantilla |
