---
title: "ADR 0082 · Decisiones técnicas de Formularios"
sidebarTitle: "Decisiones técnicas de Formularios"
---

<Info>
**Estado:** vigente · **Programada:** sí · **Aceptada:** 2026-11-01
</Info>

## Contexto

Los catálogos (E12) y los formularios por WhatsApp (E14) tomaron decisiones técnicas que el código cita por número: `(C4)`, `(C11)`, `(T7)`, `T14`. Las de producto están en la §5 de la [hoja de ruta de formularios](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/2026-10-12-formularios-dinamicos-hoja-de-ruta.md); lo que hace hoy el módulo, en la ficha [Formularios](/features/formularios). Esta ADR conserva la numeración para que esas citas tengan destino.

## Decisión

### Catálogos (C1–C14, E12)

| # | Qué se decidió | Por qué |
| --- | --- | --- |
| C1 | Los catálogos son de la organización: `ITenantOwned`, esquema `tenant`, módulo `Forms`. | Como los formularios. |
| C2 | La fuente «Miembros» se define en el código (`MembersCatalogSource`: columnas, operadores y `Version`) y se lee con `IMemberDirectoryReader`, del núcleo. Si cambia la versión, el catálogo viejo queda «No se puede usar» (`SourceOutdated`). | El repo no tiene vistas SQL, y un módulo no lee `ApplicationUser` (`IdentityAccessTests`). |
| C3 | Un solo `PUT` con la versión lleva solo lo que cambió: opciones nuevas o cambiadas, hasta 500 movimientos y 500 borrados, y `sort`, en hasta 512 KiB (`FormCatalogLimits`). Toca siempre la fila del catálogo y audita solo las opciones cambiadas. | Guardar 10.000 opciones no reescribe 10.000 filas, y un guardado sin cambios compara la versión. |
| C4 | Código y posición son únicos por catálogo con restricciones `DEFERRABLE INITIALLY DEFERRED` (`UniqueKeys`), validadas antes bajo el bloqueo del catálogo. | Permite intercambiar códigos o posiciones en un guardado; la restricción queda de respaldo. |
| C5 | Una sola gramática de condiciones: `{column, operator, values[]}`, unidas con «y» (`FormConditionOperators`). | La reusan los catálogos, las respuestas y los filtros. |
| C6 | Tipo de valor fijo desde el alta (`Text`, `Integer`, `Decimal`, `Date`), hasta 18 enteros y 10 decimales sin redondeo, guardado como texto canónico. | Lo que se ve en WhatsApp sigue siendo el texto, y el valor se compara sin perder dígitos. |
| C7 | Pegar agrega e importar reemplaza (lo que falta se da de baja). Aplicar relee los mismos bytes, compara el SHA-256 y la versión en una UoW; más de 25 % de bajas o 10 % de errores piden confirmar. | La revisión no guarda, y lo que se aplica es lo que se revisó. |
| C8 | Los topes del archivo son constantes de `FormCatalogLimits` y `SpreadsheetScanner` (ver la ficha); se lee con ClosedXML detrás de `IFormCatalogSpreadsheet`. | Las celdas vacías con formato pasaban los topes; Application no referencia ClosedXML. |
| C9 | Números y fechas de un archivo se leen con la cultura del pedido; lo ambiguo da `Forms.CatalogImport.ValueAmbiguous` en su celda. Una celda numérica o de fecha conserva su valor. | «1.500» no se adivina. |
| C10 | Exportar escribe lo que se ve, con las columnas de la plantilla; el valor va como número o fecha de Excel, salvo lo que Excel no guarda ([numeros-y-moneda](/rules/numeros-y-moneda)). | Exportar y reimportar no da diferencias. |
| C11 | Revisar, aplicar y exportar van de a uno por persona, con un lease en PostgreSQL (`FormWorkLeases`, `IFormWorkLease`) que no espera (`Forms.CatalogImport.Busy`), más un tope por organización y otro de la instalación (`Forms:CatalogFiles`, 429 `TooManyAtOnce`). En multipart lo toma `FormCatalogFileSlotAttribute` antes de leer el archivo. | Nunca un limitador por proceso, y los topes valen entre copias aunque no haya Redis. |
| C12 | La fuente «Contactos» la da WhatsApp por `IStructuredContactSource`; sin WhatsApp, la versión apagada no devuelve contactos. | Forms nunca referencia a WhatsApp (`ModuleIsolationTests`). |
| C13 | El módulo nace con `AddFormsModule` en las tres capas y la feature `forms`, apagada por defecto. | El módulo nace con su primera etapa. |
| C14 | El nombre del perfil de WhatsApp se guarda cifrado en el mensaje (`EncryptedProfileName`) y completa una sola vez un contacto sin nombre (`WhatsAppCustomer.ProfileNameTakenAtUtc`). | Un nombre que la persona cambió o vació no se vuelve a llenar. |

### Formularios por WhatsApp (T1–T27, E14)

| # | Qué se decidió | Por qué |
| --- | --- | --- |
| T1 | `Forms` y `WhatsApp` se hablan solo por puertos neutrales del núcleo (`Application/Interfaces/Integrations/StructuredData/`). | `ModuleIsolationTests`. |
| T2 | «Enviar formulario» es de WhatsApp: pantalla, ruta, sesión y mensaje; lista los formularios con `IStructuredFormSource`. | Manda el operador desde el chat. |
| T3 | El borrador usa `IVersioned` y 409 común, sin recibos. | Edición interna. |
| T4 | Publica solo Forms: `ExecuteFormPublication` en la cola `forms` y `FormPublicationRunner`, que reclama en `platform.FormPublicationWorks` y llama al canal fuera de toda UoW. | Separa la coordinación de las fases del servicio. |
| T5 | La publicación entra con `ExecutionActor` (quien publicó, revalidado). La captura no: corre en una fase aparte de la entrada, con `SetFromAccess` de la organización. | Con `Enter` solo, `IFeatureService` da `false`, y un cliente no tiene cuenta para un actor. |
| T6 | Un Flow por versión y por WABA. Los textos del sistema van en el `data` del mensaje, en el idioma de quien recibe. | El contenido no tiene idioma; los textos del sistema sí. |
| T7 | Lo que cambia sin que nadie edite va en `FormDefinitionStates`: versión activa, bloqueo del prefijo y `LastRecordNumber`. El prefijo es único por organización. | Si no, cada respuesta daría un 409 falso a quien edita. |
| T8 | Sin ticket: `publication-checks` devuelve el `contentHash`, y `publications` lo recompara adentro (`Forms.Publication.DraftChanged`). Ninguna lleva `version`. | La comprobación final es la que vale. |
| T9 | «Número con decimales»: de 0 a 6 decimales y hasta 15 enteros, leídos con el idioma de la sesión; lo ambiguo da `WhatsApp.Flow.NumberAmbiguous`. | El Flow publicado no cambia por idioma. |
| T10 | El mensaje por defecto y el botón van en el idioma de T6; `text: null` lo arma el servidor. | Se manda igual con el menú en cualquier idioma. |
| T11 | Los valores van en filas tipadas (`FormRecordValues`), una por opción en «elegir varias». | Una sola fuente que se filtra por columna. |
| T12 | Una captura rechazada no crea nada en Forms: el rechazo queda en la sesión de WhatsApp. | La idempotencia la da el índice único de `SourceKey`. |
| T13 | «Elegir varias» es un tipo propio (`MultiChoice`), de 1 a 20 opciones, obligatoria si el mínimo es mayor que cero; cambiar de tipo crea otra identidad. | Con el tope de WhatsApp. |
| T14 | Un mensaje sin datos no lleva `data`. | Un mapa vacío no abre el Flow en Android. |
| T15 | Quien recibe es un miembro (se revisan membresía y `formrecords.create`) o un contacto de Clientes (el formulario tiene que ser para clientes). | Un cliente no tiene cuenta ni permisos. |
| T16 | La respuesta de un cliente es de la organización; si vinculó su cuenta, ve la tarjeta en la copia compartida de la conversación. | El acceso personal no lee `tenant`. |
| T17 | Una pregunta de elegir toma opciones propias o de un catálogo; cambiar el catálogo de una publicada crea otra pregunta. | Las respuestas viejas no cambian de sentido. |
| T18 | Los ids que viajan a Meta son locales a la oferta (`o1`…`oN`); la sesión guarda a qué opción corresponde cada uno. | No salen ids internos ni de personas. |
| T19 | La oferta la arma Forms y la guarda WhatsApp cifrada en la sesión (`ProtectedOffer`, `IPayloadProtector`); la borra `WhatsAppFlowSessionCleanupJob`. | Tiene nombres de personas. |
| T20 | De un catálogo a mano, la captura exige la opción activa (`Forms.Record.OptionWithdrawn`); de uno con filtros, alcanza con que esté en la oferta. | Con filtros, vale lo que vio la persona. |
| T21 | Cada pregunta de catálogo es un `Dropdown` o un `CheckboxGroup` con `data-source` del `data` inicial, declarado con `__example__`. | Opciones distintas por persona sin endpoint de intercambio. |
| T22 | La presentación (la del catálogo o la de la pregunta) se sella con la versión; un campo que la usa no se quita (`Forms.Catalog.FieldInUse`). La captura sella los campos de la opción elegida. | Editar el catálogo no cambia lo respondido. |
| T23 | Un catálogo a mano con más de 200 opciones activas («elegir una») o 20 («elegir varias») no se publica (`Forms.Draft.CatalogTooLarge`); los de miembros y contactos se comprueban al mandar. | Si no, se publicaría algo que nunca se puede mandar. |
| T24 | Un título de sección es un elemento del borrador, no una pregunta: hasta 80 caracteres, sin valor, y en WhatsApp un `TextSubheading`. | Evita filas vacías en las respuestas. |
| T25 | El diálogo de publicar arma sus zonas con `publication-checks`, y «Publicar» apagado dice su motivo. | Lo eligió el usuario. |
| T26 | Cada problema de largo de `ChannelIssues` trae `limit` y `length`, medidos por el canal. | El límite es del canal: ni Forms ni el front lo conocen. |
| T27 | `WhatsAppChatMessageKind.Form`, la variante Flow del outbox y el `nfm_reply` se escribieron en el mismo despliegue que los lee: excepción de la [0060](/decisions/0060-dos-versiones-conviven), anotada en `20261204010054_WhatsAppFlowSessions.cs`. | No había despliegue previo al que volver. |

## Consecuencias

- El código cita estas filas por su número; una decisión que cambia se enmienda acá, con fecha, sin renumerar.
- Los números concretos (topes, plazos) viven en las piezas que se nombran y en la ficha [Formularios](/features/formularios), no en esta tabla.
