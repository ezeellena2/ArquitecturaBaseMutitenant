---
title: "ADR 0056 · Lectura de documentos con IA"
sidebarTitle: "Leer documentos"
icon: "circle-check"
---

<Info>
**Estado:** enmendada · **Programada:** sí · **Aceptada:** 2026-11-08
</Info>

## Contexto

Una foto, un PDF o un archivo de Office que llega por WhatsApp hoy queda como archivo del chat (E18). La E25 lo lee con IA y propone el formulario que corresponde, prellenado (decisiones 70, 71, 99 y 199). Esos documentos traen datos financieros y personales, como un CBU, un CUIT, montos y nombres, y leerlos implica mandarlos a un proveedor externo. Ningún tipo de documento puede quedar escrito en el código.

## Decisión

1. **Qué se lee.** Lo que manda un empleado activo, con teléfono verificado y `formrecords.create`, en Internos, y lo que manda cualquier contacto de Clientes (49 y 70), siempre para los formularios que son para esa persona (50). Se leen fotos JPEG y PNG, PDF de hasta 10 páginas, `.docx` y `.xlsx`; la ubicación y el contacto se usan sin IA. No se leen `.doc`, `.xls`, los archivos con macros, los que tienen contraseña ni un CSV por WhatsApp. El tipo sale del contenido (`IFileContentInspector`, E18), nunca de la extensión. **Se lee solo si se va a usar:** si ningún formulario publicado que esa persona puede completar tiene «Lectura de documentos», el archivo queda en el chat como antes, sin IA.
2. **Antes de la IA.** Word y Excel se pasan a texto y tablas en el servidor, sin ejecutar nada, con los topes de las planillas de la E12. Las bibliotecas son las que ya están: `DocumentFormat.OpenXml` (con ClosedXML) y PDFsharp. **Un PDF hostil no frena la lectura:** los flujos comprimidos se inflan con un tope acumulado, cada lectura tiene un plazo que da «ilegible» y libera su lugar, y los intentos de un mensaje se cuentan. Un PDF con `/Encrypt` queda «Protegido», sin leer, salvo el que solo restringe permisos, que se abre con la contraseña vacía.
3. **Al proveedor va solo el documento preparado y las preguntas candidatas.** Nada más de la persona ni de otras respuestas, **tampoco como ejemplo** (216): las correcciones de la bandeja las ve una persona en «Ver los ejemplos», con `formrecords.read`, y la lectura mejora con «Cómo reconocerlo» y las preguntas. Se registra el hash y el tamaño, nunca el contenido. Lee el modelo calificado de `Assistant:Documents:ProviderModelId`, dentro del tope mensual de IA de la organización (0051), con un tope por persona o contacto y por día (`Forms:DocumentReadsPerPersonPerDay`) y otro por organización y por día (`Forms:DocumentReadsPerOrganizationPerDay`, 50, 217), los dos en el día UTC (0064). Al llegar a un tope, el documento queda en la bandeja sin leer, y por WhatsApp sale el aviso fijo «Por hoy llegué al tope de documentos que puedo leer. Lo dejé para que lo revise el equipo.»; las cargas por archivo no gastan los ofrecimientos del día (66). La primera lectura guarda lo leído: cambiar de formulario en la bandeja vuelve a extraer desde ahí, sin mandar otra vez el documento.
4. **Lo leído es un dato, nunca una instrucción.** El modelo clasifica y propone; Forms valida y escribe. Un texto escondido en el documento no cambia lo que hace el sistema.
5. **Validaciones fijas en el servidor, sin IA.** Un conjunto cerrado en el código: CBU y CVU con sus dígitos verificadores, CUIT y CUIL con el validador de `platform.TaxIdTypes`, la entidad que sale de la cuenta (la tabla del BCRA, `platform.BankEntities`, un dato de referencia con su seed), el monto y la fecha. Más los duplicados: el mismo archivo, o la misma operación, monto y fecha. Un dato que no las pasa no se propone como válido, y todas se repiten al confirmar.
   Para la validación fija `Amount`, el importe de la transferencia debe ser mayor a cero (316). Se conserva el valor leído para que la persona lo corrija. Si el valor es negativo o cero, se marca, frena la carga automática y se valida de nuevo al confirmar.
6. **Confirma una persona.** «Cargar solo si es seguro» carga sola, por formulario, únicamente con las tres señales de la decisión 71: reconocido sin duda, validaciones bien y sin duplicado, y las últimas 20 cargas confirmadas sin correcciones. Nunca se usa la seguridad que declara el modelo. Un documento que se reconoce como un formulario solo para la app no se ofrece por WhatsApp: queda en «Documentos recibidos», para pasarlo al formulario desde la web (203).
7. **Un Flow no admite un archivo precargado.** La documentación de Meta dice que `PhotoPicker` y `DocumentPicker` no se inicializan con `init-values`. Con el perfil `flow-static-7.3-r14`, el selector que recibe el documento se oculta con `visible` por un dato del envío, y en su lugar se ve «Adjuntamos tu documento», sin «Cambiar documento». La captura toma la copia guardada. El `SourceKey` es `document:<id>` por el Flow, por «Pasar al formulario» y por «Cargar solo si es seguro», así un documento no se carga dos veces.
8. **Retención.** El documento usado sigue a su respuesta (23). El descartado o sin clasificar se borra a los 90 días, con su lectura (41). **Uno propuesto que nadie revisa vence** (215): a los 90 días desde su último cambio o el fin del envío pasa a descartado, con «Nadie lo revisó en 90 días: venció.», y sigue la misma purga; igual uno descartado que alguien reabre y deja. La purga recorre las organizaciones con `TenantJobRunner`, en lotes con su transacción y su tope de tiempo, y también corre al arrancar. La copia se confirma después del commit, y `FormDocuments` está en la consulta de lo que se usa, así la limpieza de la E18 no la borra.
9. **Genérico.** Ningún tipo de documento va en el código. Un estándar nuevo es una plantilla de la biblioteca (40), con su «Lectura de documentos».

## Consecuencias

- El asistente suma el propósito «leer documento», con su perfil calificado.
- Forms suma la bandeja «Documentos recibidos», la «Lectura de documentos» de un formulario y de una plantilla, y la precisión por formulario y por dato.
- WhatsApp entrega el documento a Forms por un puerto neutral (`IStructuredDocumentSink`). Forms pregunta por otro (`IStructuredInboxAccess`) si quien revisa atiende la bandeja de donde llegó.
- Queda el riesgo de un dato bien formado pero mal leído, como un monto en una foto. Lo acotan las validaciones fijas, la confirmación y el registro de correcciones, que una persona ve en «Cómo viene leyendo» (30 días, por formulario y por dato) y en «Ver los ejemplos».
- Una extracción en curso sobrevive a un despliegue: el pedido guarda las versiones con que se selló y se rearma con esas (0064 §6). Quitar la IA pide resolver antes las extracciones pendientes.

## Alternativas descartadas

- **Un lector entrenado por diseño fijo:** pide ejemplos marcados por cada tipo de documento. Puede volver más adelante como opción para un diseño con mucho volumen.
- **Cargar sin confirmar desde el principio:** sin precisión medida no hay forma de saber cuándo es seguro.
- **Leer lo que manda un número que no es contacto:** queda fuera de la etapa.
- **Precargar el archivo en el Flow, con «Cambiar documento»:** Meta no lo admite.

## Verificación

Antes de habilitar el perfil, se califica con casos ficticios: comprobantes de varios bancos, fotos movidas, documentos que no son de ningún tipo, instrucciones escondidas, Word y Excel. Los tests de la E25 prueban lo que se manda al proveedor (nunca una corrección ni otra respuesta), cada validación fija, los duplicados, las tres señales, los dos topes del día, el PDF protegido y el hostil, la retención y el vencimiento a los 90 días y que la copia sigue a las 24 horas. La prueba real con Meta queda para la I1 de la 10.

## Enmiendas

**2026-11-18.** Las correcciones no van al proveedor, ni como ejemplo; hay un tope diario de lecturas por organización; lo propuesto sin revisar vence; y se fijan cuándo se lee, el PDF protegido y volver a extraer sin releer. Las reglas de toda la IA están en la [0064](/decisions/0064-reglas-de-toda-la-ia).

**2026-11-23.** Las páginas de un PDF salen de la configuración de la organización (10 por defecto, de 1 a 10), y uno más largo no se lee y lo dice con el número. Los topes de lectura cortan a la medianoche de la organización. Vencer lo propuesto sin revisar y borrar lo descartado siguen los días de la configuración, 90 cada uno, y un dato leído que no tiene la forma de su validación queda sin leer, en lugar de marcado.

**2026-12-19.** Una planilla va entera a la IA como texto estructurado: todas sus hojas, cada celda con su referencia, su valor guardado y su fórmula. La IA elige el formulario, propone las operaciones citando la celda de cada valor y descarta totales o notas con un motivo. El servidor no reconoce casos: solo comprueba que cada valor coincida con la celda citada y aplica las validaciones del punto 5. Lo que no coincide queda para revisar. Los topes de hojas y de filas por hoja se configuran en pantalla: con la clave de Plataforma, 10 y 1000 por defecto; con clave propia pueden quedar sin tope. Un archivo que los supera no se lee y lo dice con los números. Reemplaza la lectura por encabezados y los totales en código. Detalle en la [spec](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/formularios/documentos-lectura-generica/spec.md).
