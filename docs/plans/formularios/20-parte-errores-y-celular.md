# E20 · Cargar una respuesta desde la web: textos, errores, cierre y celular (spec, parte)

**Estado:** cerrado · código listo · parte de la [spec de la E20](20-cargar-desde-la-web.md), que dice qué leer y qué se construye.

## Los textos

Los del bloque:

| Dice | En inglés |
| --- | --- |
| «Agregar ítem» · «Hasta 20 ítems.» · «Agregá al menos 1 ítem.» | «Add item» · «Up to 20 items.» · «Add at least 1 item.» |
| «Ítem 2», en la banda de un recuadro | «Item 2» |
| «En WhatsApp se cargan hasta 10 ítems; en la app, hasta el máximo.» | «WhatsApp loads up to 10 items; the app, up to the maximum.» |

Los de «Dónde se completa» (229):

| Dice | En inglés |
| --- | --- |
| «Dónde se completa» · «En la app y por WhatsApp» · «Solo en la app» | «Where it's completed» · «In the app and on WhatsApp» · «Only in the app» |
| «Los clientes responden solo por WhatsApp.», el tooltip de «Solo en la app» apagada | «Customers answer only on WhatsApp.» |
| «Pasar a «Solo en la app»», en «Problemas» y debajo de una condición | «Switch to “Only in the app”» |
| «Se completa solo en la app.», en «Enviar formulario» | «It's completed only in the app.» |
| «App · No se carga más», en «Dar de baja» | «App · No longer filled in» |
| «Usa una lista dependiente, y WhatsApp no las muestra.» · «Por WhatsApp se pide una sola ubicación.», en «Problemas», debajo del nombre de la pregunta | «It uses a dependent list, and WhatsApp doesn't show them.» · «Only one location can be requested on WhatsApp.» |
| sin número, en «Avisos»: «Queda solo para la app» · «La organización no tiene un número de WhatsApp conectado. Para mandarlo cuando se conecte, hay que volver a publicar.» | «Only for the app» · «The organization has no WhatsApp number connected. To send it once one is connected, publish again.» |
| sin número, uno solo para clientes, en «Problemas»: «No se puede publicar» · «Este formulario es solo para clientes, y ellos responden por WhatsApp. Conectá un número o cambiá «Para quién es».» · «Ir a «Para quién es»» | «It can't be published» · «This form is for customers only, and they answer on WhatsApp. Connect a number or change “Who it's for”.» · «Go to “Who it's for”» |

Los de «Ubicación» (230). El punto se escribe igual en los dos idiomas, con punto decimal y seis decimales: «-34.603722, -58.381592»; la precisión sigue el idioma.

| Dice | En inglés |
| --- | --- |
| «Ubicación» · «Ubicación · Obligatoria» | «Location» · «Location · Required» |
| «Usar mi ubicación» · «Buscando tu ubicación…» | «Use my location» · «Finding your location…» |
| «Ver en el mapa» · «Volver a pedirla» · «Quitar la ubicación», el nombre de la ✕ | «View on the map» · «Ask for it again» · «Remove the location» |
| «± 15 m» · «± 2.400 m» | «± 15 m» · «± 2,400 m» |
| la (i) de más de 100 m: «Es una ubicación aproximada: sin GPS, el navegador la calcula por la red y puede errar por kilómetros. Desde un celular sale más precisa.» | «It's an approximate location: without GPS, the browser estimates it from the network and can be off by kilometers. A phone gives a more precise one.» |
| sin permiso: «No hay permiso para usar tu ubicación. Permitilo en la configuración del sitio, en el navegador, y volvé a tocar «Usar mi ubicación».» | «There's no permission to use your location. Allow it in the browser's site settings and press “Use my location” again.» |
| sin señal o sin tiempo: «No se pudo obtener tu ubicación. Revisá que la ubicación del dispositivo esté activada y volvé a tocar «Usar mi ubicación».» | «Your location couldn't be obtained. Check that the device's location is on and press “Use my location” again.» |
| el motivo del botón apagado: «Este navegador no da la ubicación. Abrí el formulario en otro navegador o en el celular.» | «This browser doesn't provide the location. Open the form in another browser or on a phone.» |
| el Excel: «Visita · Latitud», «Visita · Longitud» y «Visita · Precisión (m)» | «Visita · Latitude», «Visita · Longitude» and «Visita · Accuracy (m)» |
| por WhatsApp: «Para completar «Visita a cliente», mandanos tu ubicación.» · «La ubicación es opcional.» · «Seguir sin ubicación», que Meta corta en 20 caracteres | «To fill in “Visita a cliente”, send us your location.» · «The location is optional.» · «Continue without it» |
| en el detalle: «Se pidió la ubicación» · «Llegó la ubicación» · «Siguió sin la ubicación» | «Location requested» · «Location received» · «Continued without the location» |
| en el chat: «Pedido de ubicación» · «Esperando la ubicación» · «Ubicación recibida» · «Siguió sin la ubicación» · «Venció sin la ubicación» · «El pedido de ubicación venció.» | «Location request» · «Waiting for the location» · «Location received» · «Continued without the location» · «Expired without the location» · «The location request expired.» |

## Errores y sus textos

Cuándo sale cada uno está en la [parte de contrato](20-parte-contrato-datos-y-pasos.md#contrato). Los textos van en `FormsTexts.resx` y `.en.resx`, y los de `WhatsApp.Flow`, en `WhatsAppTexts.resx`.

| Código | Tipo | es | en |
| --- | --- | --- | --- |
| `Forms.Entry.VersionChanged` | Conflict | {0} tiene una versión nueva. Pasá a ella para enviar: lo que cargaste se conserva. | {0} has a new version. Switch to it to send: what you entered is kept. |
| `Forms.Entry.Deactivated` | Conflict | {0} se dio de baja y ya no se puede cargar. | {0} was deactivated and can no longer be filled in. |
| `Forms.Entry.NotForEmployees` | Conflict | {0} es solo para clientes: se responde por WhatsApp. | {0} is for customers only: it's answered on WhatsApp. |
| `Forms.Entry.QuestionNotFound` | NotFound | Esa pregunta no es de este formulario. | That question isn't part of this form. |
| `Forms.Entry.AnswersInvalid` | Validation (`questions.<id>`; en un ítem, `questions.<bloque>.<n>.<pregunta>`) | Revisá las respuestas marcadas. | Check the highlighted answers. |
| `Forms.Entry.TooLarge` | PayloadTooLarge | Lo que mandás pasa de 100 MiB. Sacá algún archivo y volvé a enviar. | What you're sending is over 100 MiB. Remove a file and send it again. |
| `Forms.Draft.DependentListInvalid` | Validation (`questions[i].recipientFilters[j]`) | Tiene que ser una pregunta anterior que elija de «{0}». | It has to be an earlier question that picks from «{0}». |
| `Forms.Draft.DependentListForCustomers` | Validation (`questions[i]`) | Una lista dependiente no se puede usar en un formulario solo para clientes. | A dependent list can't be used in a form for customers only. |
| `Forms.Draft.AppOnlyForCustomers` | Validation (`appOnly`) | Los clientes responden solo por WhatsApp. | Customers answer only on WhatsApp. |
| `WhatsApp.Flow.DependentListNotSupported` | Validation (`questions[i]`) | Usa una lista dependiente, y WhatsApp no las muestra. | It uses a dependent list, and WhatsApp doesn't show them. |
| `WhatsApp.Flow.TooManyLocations` | Validation (`questions[i]`) | Por WhatsApp se pide una sola ubicación. | Only one location can be requested on WhatsApp. |
| `Forms.Record.LocationInvalid` | Validation (`questions.<id>`) | Revisá la ubicación y volvé a pedirla. | Check the location and ask for it again. |
| `Forms.Entry.UploadBusy` | TooManyRequests (`Retry-After`) | Ya estás enviando una respuesta. Esperá a que termine. | You're already sending a response. Wait for it to finish. |
| `Forms.Entry.UploadQueueFull` | TooManyRequests (`Retry-After`) | Se están enviando muchas respuestas. Probá de nuevo en un momento. | Many responses are being sent. Try again in a moment. |
| `Forms.Entry.UploadTimedOut` | Validation | La respuesta tardó demasiado en subir. Volvé a enviarla. | The response took too long to upload. Send it again. |

Cada error de `AnswersInvalid` lleva el código de la captura en su pregunta, también `Forms.Record.OptionWithdrawn`, `FileRejected` y `RowsInvalid`, y `Forms.Offer.RecipientDataMissing`, con el nombre del dato.

## Desde el celular

Como allá, un Android entra por USB con el reenvío de puertos de `chrome://inspect` (el 5174, a `localhost:5174`), sin exponer nada en internet. Acá se abre `https://localtest.me:5174`, que resuelve a 127.0.0.1 también en el teléfono, con un subdominio por organización y la carga en el dominio principal; el proxy de Vite recibe el `Host` tal cual. Si el DNS del teléfono filtra las direcciones privadas, se prueba con los datos móviles o sin el DNS privado de Android. El certificado de desarrollo no cubre `localtest.me`: Chrome avisa una vez por host, y se sigue con «Configuración avanzada». Si el ingreso no anda así, se anota en el plan, sin cambiar la configuración. Con iPhone no hay reenvío desde Windows.

## Cómo se cierra

La revisión, con su lista de control; el **recorrido real**, en la verificación de la etapa y en la prueba integral:
1. cargar una respuesta con una condición, dos ítems, un cálculo y una foto, y ver que queda igual que una por WhatsApp, con el canal «App»;
2. repetir el envío después de un corte: devuelve el primer número, sin saltos;
3. publicar otra versión con la página abierta: pasa a la nueva sin perder lo cargado, ni los ítems;
4. entrar con una cuenta que solo tiene `formrecords.create`: ve sus formularios, carga y ve solo lo suyo. Una dirección directa a una respuesta ajena da 404;
5. en una organización sin número conectado, publicar, cargar desde la web y, al conectar un número, volver a publicar y mandarlo por WhatsApp;
6. elegir en una lista dependiente, cambiar la respuesta de la que depende y ver que se limpia; con WhatsApp, ver que frena al publicar, pasar a «Solo en la app», publicar al instante y, en el chat, verlo apagado con «Se completa solo en la app.»;
7. en un teléfono real, sacar una foto con la cámara, cargar dos ítems en sus recuadros y usar la ubicación;
8. en «Visita a cliente», cargar la ubicación y ver el punto en la planilla, el detalle y el Excel, y en un pedido, ver el cálculo en gris cambiar al escribir y quedar igual al del servidor.

## Lo que ya se pagó allá (no repetir)

Cada punto lleva su test, escrito durante la etapa:
1. **Los renglones de la grilla se arman con las columnas en uso.** Se armaban siempre de a tres, y en el teléfono dos preguntas quedaban sin línea entre ellas.
2. **Las columnas salen del ancho de la zona, no del de la pantalla.** Se mide con `ResizeObserver`.
3. **En el panel, número y fecha siguen angostos.**
4. **Las migas también miden su contenedor.**
5. **Cada envío es otra respuesta.** Allá, con «Mantener las respuestas» y sin archivos, el segundo envío repetía la clave del primero y recibía su número. Después de un envío que llegó, el front arma otra clave; solo un reintento después de un corte repite la anterior.
6. **Un dato nuevo se omite cuando no aplica** (traspaso 7): la pregunta de la que depende una lista no viaja en null, así las versiones selladas, sus huellas y los cuerpos que ya lee el front no cambian.
7. **Lo propio lo acota el servidor, también en los conteos:** el dueño va en el pedido interno, nunca desde el cliente.
8. **Cada test arma sus datos:** allá, con datos compartidos, un test perdía su fila en la purga de borradores y a otro se le colaba una foto sembrada.
9. **Una respuesta que el front no sabe leer rompe la pantalla entera.** Allá, un valor del bloque que el esquema no conocía dejaba sin planilla al formulario: el bloque entra al contrato de la carga y de «Enviada», con su ejemplo, a la vez en el back y en el front.
10. **Un rechazo pasajero dejaba recibo** (F8 de allá): un permiso perdido en carrera guardaba el 403, y repetir lo devolvía aunque el permiso volviera. No deja recibo, y repetir se decide de nuevo.
