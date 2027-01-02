---
title: "Arneses del cambio"
sidebarTitle: "Qué revisa Git"
icon: "git-commit-horizontal"
description: "Qué se controla en cada commit y cómo resolver lo que frena."
---

Al hacer commit, Git revisa **lo que preparaste en ese repositorio**. Primero busca infracciones a las reglas. Después ejecuta las pruebas asociadas a los archivos de producción que tocaste. En el back también comprueba el formato de los archivos C# que entran al commit.

**Si algo falla**, mirá la terminal del commit. Un error frena el commit. Un aviso te pide revisar el contexto y permite continuar. [Dónde aparece cada resultado](#qué-pasa-cuando-hacés-un-commit) · [Cómo leer un mensaje](#cómo-leer-el-resultado) · [Cómo anticipar las pruebas](#cómo-ver-la-selección)

## Cobertura y alcance

| Repositorio | Fichas con algún control | Fuentes con prueba asociada | Selección máxima del catálogo |
|---|---|---|---|
| Back | [35 de 35](#los-35-temas-del-back) | 101 rutas | 46 métodos de xUnit |
| Front | [15 de 15](#los-15-temas-del-front) | 22 rutas | 20 archivos de Vitest |

| Para consultar | Back | Front |
|---|---|---|
| Controles sobre el cambio | [13 casos de ambos repos](#los-13-casos-de-revisión-manual) | [Casos compartidos](#los-13-casos-de-revisión-manual) y [12 controles del front](#los-12-controles-del-front) |
| Pruebas de comportamiento | [Casos 1 a 23](#los-23-casos-de-comportamiento) y [24 a 29](#seis-casos-de-réplicas-mcp-y-colas) y [30](#datos-de-las-respuestas) | [Edición, reintentos y porcentajes](#qué-se-comprueba) y [casos F1 a F12](#los-12-casos-de-comportamiento-del-front) |
| Qué requiere criterio | [9 casos revisados](#los-9-casos-de-revisión-manual) | [18 casos revisados](#los-18-casos-de-revisión-manual-del-front) |

Los números de caso identifican recorridos. En la primera serie, el 7 y el 14 corresponden al front y el 18 tiene pruebas en ambos repositorios. Una misma prueba puede cubrir más de un recorrido.

Los tests del arnés comparan las fichas con ejemplos que producen hallazgos. También verifican que existan las fuentes y las pruebas del [catálogo](#cómo-ver-la-selección). Por ejemplo, al preparar solo `requestUuid.ts` se ejecuta `useIdempotentMutation.test.ts`. Al preparar solo `CacheTagInvalidator.cs` se comprueba que el cambio llegue a la otra réplica.

**Cuándo corre.** Git lo hace al intentar el commit. Guardar un archivo en el editor no dispara pruebas. La [preparación de cada clon](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/scripts/hooks/README.md#instalación) activa los hooks locales. También los comprueban el AppHost al compilar, el front al instalar con npm y los asistentes al iniciar una sesión con los hooks permitidos. Si faltan o hay un aviso, ejecutá `node scripts/hooks/activar.mjs` en la raíz del repositorio y revisá el resultado. La sincronización con GitHub se configura por separado. Antes de subir, [`tocado.mjs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/scripts/arneses/README.md#turnos-de-pruebas) selecciona pruebas y reglas para el cambio. No reproduce todos los hooks. Antes de subir, verificá también el manual de cada commit con `node scripts/docs-site/impacto.mjs back --ci <base> <punta>`. El CI vuelve a comprobarlo.

**Qué queda afuera.** Si una fuente no figura en el catálogo, se aplican los controles estáticos que correspondan y el selector no agrega pruebas por semejanza de nombres. En el PR corre [lo que toca el cambio](/architecture/backend-hosting#22-qué-corre-el-ci) y todo entero corre de noche. De las dos revisiones manuales quedaron [4 decisiones del back](#los-9-casos-de-revisión-manual) y [8 del front](#ocho-decisiones-que-siguen-siendo-manuales) que requieren criterio. Los avisos también requieren leer el contexto.

## Cuando cambia una regla

En el back y en el front, quien agrega o modifica una regla **revisa primero los tests y crea o actualiza el arnés correspondiente en el mismo cambio**. Si un test ya cubre la conducta, reutilizalo.

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Regla nueva o modificada"] --> B{"¿Hay un test que falle si se incumple?"}
  B -->|Sí| C["Reutilizarlo"]
  B -->|Falta cobertura| D["Ampliar el test o crear el caso que falta"]
  C --> E["Crear o actualizar el arnés"]
  D --> E
  E --> F["Probar un incumplimiento y un caso válido"]
  F --> G["Confirmar que un cambio ajeno queda fuera"]
  G --> H["Actualizar Lo verifica en la ficha"]
```

1. **Comprobá qué cubre el test.** Leé las condiciones y el resultado que exige. Una prueba que solo recorre la pantalla puede pasar aunque falte una validación.
2. **Elegí el control más chico que sirva.** Para una llamada prohibida, revisá las líneas cambiadas. Para una conducta, asociá la prueba a sus [rutas exactas](#cómo-ver-la-selección). Si hace falta criterio, usá un aviso específico y explicá qué mirar.
3. **Probá el alcance.** Verificá que el arnés detecte la infracción, acepte un ejemplo válido y deje afuera archivos ajenos y cambios sin preparar. Si el detector ya alcanza, agregá el nuevo caso a sus pruebas.
4. **Actualizá la ficha.** En «Lo verifica» indicá el nombre de la prueba y la etapa en que se incorporó (`E#` entre paréntesis), qué controla el arnés y qué queda para revisión manual. Si cambia el funcionamiento del control, actualizá también esta guía.

**Ejemplo.** Si cambia la regla de reintentos, revisá si el test comprueba que se reutilice la misma clave. Si solo comprueba que el segundo intento termina bien, agregá la comprobación de la clave. Verificá que el selector elija esa prueba al tocar el código de reintentos y que la omita al cambiar solo un texto.

**Dónde aparece el aviso.** El arnés lee las fichas de `docs/rules/` incluidas en el cambio. Avisa una vez por ficha nueva o con cambios en «Regla», «Cómo se hace» o «Prohibido». Omite el índice y las ediciones limitadas a referencias, «Lo verifica» o «Detalle». Se ve en la terminal del commit, en el coordinador de tickets y en el resumen de GitHub Actions. El aviso permite continuar. La revisión de cobertura es obligatoria y requiere leer las pruebas.

## Qué falta comprobar

Cada ficha tiene al menos un control automático. Una sola ficha puede reunir varias obligaciones. Por ejemplo, el arnés reconoce una escritura directa en `AuditEntries`. Para comprobar si el historial ocultó el correo de la persona hay que mirar qué quedó guardado después de la operación.

| Qué querés saber | Dónde comprobarlo |
|---|---|
| ¿Introduje una llamada prohibida o quité una protección reconocible? | El arnés revisa el cambio preparado antes del commit. |
| ¿Una persona puede leer datos ajenos o repetir un cobro al reintentar? | Probá la operación con dos organizaciones, permisos revocados y pedidos simultáneos. |
| ¿La consulta sigue siendo económica al crecer los datos? | Medí consultas y planes de ejecución con volumen representativo. |
| ¿El cambio tiene sentido para quien usa la pantalla? | Revisá el flujo real, la accesibilidad, los textos y el diseño en el navegador. |

En las [fichas](/rules/index), leé la columna «Lo frena». Distingue las pruebas existentes, los avisos del cambio y las decisiones que requieren revisión manual.

## Los 18 casos de revisión manual del front

**Qué hacer ante un aviso.** Revisá la línea que aparece en la terminal y comprobá el caso en la pantalla o en el test. Por ejemplo, si un botón quita el contorno, llegá con Tab y volvé con Mayús+Tab. Si el foco se distingue gracias al tema compartido, podés continuar. Si se pierde, corregí el estilo.

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["18 casos revisados"] --> B["4 ya tenían un control"]
  A --> C["6 avisos nuevos"]
  A --> D["8 decisiones de revisión humana"]
  B --> E["2 en tipado y snapshots y 2 en Vitest: corregí antes del commit"]
  C --> F["Revisá la línea y el contexto"]
  D --> G["Contrastá con el diseño, el flujo o el servidor"]
```

Los números de las tablas corresponden al inventario de reglas del front. El [arnés del cambio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/tree/main/scripts/reglas) usa el código TypeScript y JSX ya preparado. En un ticket revisa lo modificado dentro de la reserva. Estos controles no agregan pruebas a la [selección de Vitest](#los-12-casos-de-comportamiento-del-front).

### Dos errores que se detectan antes

| Caso | Qué ya se probaba | Qué frena el commit |
|---|---|---|
| 49 · Piezas de interfaz | `ui-usage.test.ts` revisa las primitivas y el uso de elementos propios. | Importar directamente Radix, `vaul` o `cmdk` fuera de `shared/ui`. Compará igualmente las columnas y acciones con el tablero aprobado. |
| 85 · Ayudas agregadas | `InfoTip.test.tsx` comprueba el teclado, el foco y las propiedades usadas para agregar leyendas. | Agregar `hint` o `description` a `FormField`, `CheckboxField`, `Section` o `Page`. Si el diseño prevé una ayuda, usá `help`. |

### Seis avisos que permiten continuar

| Caso | Qué dispara el aviso | Cómo resolver la duda |
|---|---|---|
| 3 · Foco visible | Un control quita el contorno con una clase literal o un estilo directo, sin un reemplazo reconocible ahí. | `theme-tokens.test.ts` comprueba contraste. Probá el foco con teclado. El indicador puede venir de otra regla CSS. |
| 25 · Errores silenciosos | Un `catch` vacío tras una escritura reconocible, incluso si se borró el manejo, o una captura vacía de la promesa. | Confirmá dónde se muestra el fallo. `useFileUpload.test.tsx` comprueba que cancelar una carga no muestre un error. Evitá repetir avisos globales. |
| 30 · Componentes anidados | Un componente declara otro que devuelve JSX y lo monta dentro de sí. | Revisá si al escribir o guardar se pierde el foco o el estado. Extraé el componente. Una función para dibujar una celda puede llamarse directamente. |
| 61 · Alcance privado | Una llamada directa de la API de Personal envía `tenant`, `tenantId` o `tenant_id` en un cuerpo o consulta reconocible. | `useAccess.test.tsx` y `AccessRoute.test.tsx` cubren el perfil y los enlaces. El destino de un cambio de perfil puede indicar una organización. El servidor decide el alcance privado desde la sesión. |
| 76 · Selector de prueba | Una interacción directa usa `getByTestId`, por ejemplo al hacer clic. | Si el control tiene rol y nombre accesibles, usá `getByRole`. Leer el estado de prueba de la ubicación queda fuera del aviso. |
| 86 · Frases traducidas | Dos llamadas directas a `t` o `i18n.t` se unen con suma o en una plantilla. | Probá otro idioma. Si cambia el orden, usá una clave con variables. Las etiquetas separadas por «·» quedan fuera. `parity.test.ts` verifica las variables. |

Los [tests del arnés](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/scripts/reglas/cambio.test.mjs) incluyen ejemplos que deben avisar y otros que deben pasar en silencio. El análisis local no sigue valores a través de otros archivos. Para ver los hallazgos antes del commit, prepará los archivos y ejecutá `node scripts/reglas/cambio.mjs` desde el front.

### Dos casos que ya tenían control

| Caso | Control existente | Qué revisar |
|---|---|---|
| 31 · Atajos de tipado | **Error** por agregar `as any` o `@ts-ignore`. | Comprobá que otras conversiones estén justificadas por el contrato o una validación. |
| 77 · Snapshots completos | **Aviso** al capturar `document.body`, `container` o `asFragment()` en un test. | Determiná si representa una pantalla entera. Para un flujo, verificá el resultado de la interacción. |

### Ocho decisiones que siguen siendo manuales

| Caso | Cobertura actual | Qué falta decidir |
|---|---|---|
| 21 · Lógica duplicada | `duplicate-code.test.ts` detecta copias exactas de tokens. | Si cambian nombres u orden, averiguá si ambas implementaciones deberían cambiar juntas. |
| 39 · Paneles y grillas | `EditableTable.test.tsx` prueba anchos y columnas fijas. | Compará las excepciones con el tablero. La tabla editable puede desplazarse dentro de su caja. La página completa debe caber. |
| 50 · Avisos y campana | `NotificationBell.test.tsx` prueba el contador, los enlaces y los reintentos. | Un aviso que permite seguir trabajando va a la campana. Identificá qué bloquea realmente la tarea. |
| 54 · Acciones apagadas, ayuda y espera | `button.test.tsx`, `Page.test.tsx` e `InfoTip.test.tsx` prueban espera, motivos y teclado. | Comprobá que la explicación sirva para resolver el problema y que se vea el progreso de cada acción. |
| 59 · Aprobación del tablero | `harness.test.ts` verifica que las capturas usen el lienzo vigente. | Confirmá la aprobación y los estados previstos para la pantalla. |
| 62 · Código creado para una prueba | `structure.test.ts` controla dependencias. `ModuleRegistry.test.tsx` prueba el montaje según el acceso. | Confirmá que los permisos, rutas o módulos respondan a un requisito real. Los datos de prueba van en las pruebas. |
| 64 · Conservación y autorización | `MessagesPage.test.tsx` cubre lectura y desvinculación en la interfaz. | Verificá en el servidor qué puede leer cada parte y qué conserva después de desvincularse. |
| 66 · Pantalla móvil duplicada | `Page.test.tsx` y `MessagesPage.test.tsx` prueban variantes de teléfono. | Una presentación específica puede ser válida. Revisá si la variante duplicó consultas, permisos o acciones. |

## Los 9 casos de revisión manual

**Cinco tienen un aviso nuevo y cuatro quedan a criterio de quien revisa.** Los avisos aparecen en la terminal al hacer el commit y en el resumen de GitHub Actions. Permiten continuar. Cada uno señala una línea del cambio y la ficha que explica qué decidir.

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Cambio preparado o reservado"] --> B{"¿Qué se puede reconocer?"}
  B --> C["4 avisos del back"]
  B --> D["1 aviso del front"]
  B --> E["4 decisiones manuales"]
  C --> F["Limpieza de archivos, zona, país del teléfono o plantilla"]
  D --> G["Respuesta simulada en un recorrido real"]
  E --> H["Fuente vigente, uso de antecedentes, lógica común o retiro de un módulo"]
  F --> I["Revisá la línea y el motivo"]
  G --> I
  H --> J["Revisá la decisión si tocaste ese tema"]
```

La columna de pruebas indica **qué cobertura ya existía**. Estos avisos usan el código que el arnés ya lee y, en el front, los scripts del recorrido que cambiaste. Por sí solos no arrancan Docker, Playwright ni una suite, ni consultan Meta. La [selección de pruebas de comportamiento](#los-23-casos-de-comportamiento) es independiente.

| Caso | Qué cubre la prueba existente | Qué hacer al revisar el cambio |
|---|---|---|
| 1 · [Archivos](/rules/archivos) | `StoredFileArchitectureTests` limita quién guarda las claves. `StoredFileLifecycleTests` comprueba liberaciones y reintentos. | **Aviso** ante nombres como `OrderFileCleanupJob` o `PendingFileDeletion`. El módulo puede vencer un vínculo. Confirmá que el núcleo haga el borrado físico y que no haya otra cola o categoría del diario. |
| 2 · [Zonas y referencias](/rules/datos-de-referencia) | `NoManualFormattingTests` detecta formatos manuales. `ReferenceDataHardcodeTests` busca valores fijos. | **Aviso** por propiedades como `UtcOffsetMinutes` o `TimeZoneOffset`. Para calcular fechas futuras guardá la zona IANA. Un comprobante puede conservar la hora o el texto emitido. |
| 3 · [Datos repetidos en documentos](/rules/documentacion) | `estado-docs` encuentra documentos huérfanos y problemas de formato. | **Manual**. Si mañana cambia un límite, ¿hay dos lugares que obligan a corregirlo? Elegí una fuente y enlazala desde el ejemplo. |
| 4 · [Uso de antecedentes](/rules/documentacion) | El arnés comprueba estados de planes y destinos de enlaces. | **Manual**. Se puede citar un plan cerrado como antecedente. Para exigir una conducta, enlazá la ficha o la decisión vigente. |
| 5 · [Lógica duplicada](/rules/duplicacion) | `DuplicateCodeTests` busca 100 tokens iguales seguidos. El control local compara los archivos tocados. | **Manual**. Si cambia la regla, ¿habría que editar ambos métodos? Revisá el propósito aunque cambien nombres u orden. |
| 6 · [Habilitaciones antiguas](/rules/modulos-habilitados) | `FeatureGateTests` comprueba el acceso y el vencimiento de pruebas. | **Manual**. Antes de retirar una clave, comprobá planes, excepciones y apagado de emergencia. Que hoy esté activa para todos no alcanza. Registrá la decisión en un ADR. |
| 7 · [Plantillas de WhatsApp](/rules/modulos) | `WhatsAppTemplateTests` verifica idiomas, parámetros y botones del sistema. | **Aviso** al reemplazar una definición de la misma clave en el formato actual de una línea o cambiar una línea de categoría en `WhatsAppTemplateCatalog.cs`. Verificá el nombre configurado y lo aprobado por idioma en Meta. Si cambian variables o categoría, versioná la plantilla. |
| 8 · [País del teléfono](/rules/telefonos) | `PhonePropertyTests` comprueba el tipo y `LibPhoneNumberParserTests` la conversión a E.164. | **Aviso** ante propiedades como `PhoneCountryCode`. Si el país solo servía para interpretar la entrada, alcanza con el teléfono normalizado. El país de residencia tiene otro uso. |
| 9 · [Recorrido real](/rules/tests) | `test-e2e-real.test.mjs` usa la API, la sesión, PostgreSQL y el correo del entorno aislado. | **Aviso del front** por `routeFromHAR` o `fulfill`. Confirmá que el sistema produjo la respuesta, la sesión y el correo. Demorar una respuesta real o simular un proveedor externo puede ser válido. |

**Alcance de los avisos.** Para datos de referencia y teléfono se revisan propiedades automáticas de clases de dominio que heredan directamente de `Entity`. El nombre orienta la revisión. Para los recorridos se inspeccionan los scripts `.mjs` de `test-e2e-real*`, `recorrido-usuario*`, `e2e-completo*` y `e2e/`. Se excluyen las pruebas de los propios scripts, salvo la entrada real `test-e2e-real.test.mjs`. Pasar solo `{ response }` o declarar HTML explícito sin JSON queda fuera del aviso. Comprobá a mano el origen de esos datos y de los dobles introducidos por otras vías.

## Los 23 casos de comportamiento

Si cambiás `IdempotencyStore.cs`, dos pruebas intentan repetir un pedido. Si solo editás su ficha, ninguna de las dos arranca. **La unidad de selección es el archivo de producción preparado en Git.** Dos archivos pueden activar el mismo caso. El arnés elimina las repeticiones y muestra el número de caso en la terminal.

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Cambio preparado o archivos del ticket"] --> B{"¿Hay una fuente del catálogo?"}
  B -->|No| C["Sin pruebas de comportamiento adicionales"]
  B -->|Sí| D["Agrupar y quitar repetidos"]
  D --> E["Back · métodos de xUnit por proyecto"]
  D --> F["Front · archivos de Vitest afectados"]
  E --> G{"¿Pasaron las pruebas elegidas?"}
  F --> G
  G -->|Sí| H["Continúa el cierre"]
  G -->|No| I["Se frena el cierre y se ve el error en la terminal"]
  style C fill:#e0f2fe,stroke:#0369a1,color:#0c4a6e
  style H fill:#dcfce7,stroke:#15803d,color:#14532d
  style I fill:#fee2e2,stroke:#b91c1c,color:#7f1d1d
```

### Qué se comprueba

| Caso | Cambio de ejemplo | Resultado que se exige |
|---|---|---|
| 1 · [Archivos privados](/rules/archivos) | Descarga en Formularios o WhatsApp | Sin sesión se recibe 401. Otra organización no puede abrir el adjunto. La descarga exige el vínculo correcto. |
| 2 · [Permisos en caché](/rules/cache) | Etiquetas, permisos de roles o `HelpdeskAccessGuard` | Dos miembros ven los permisos nuevos después del commit. Un worker comparte la lectura de permisos dentro de una decisión y la renueva en la siguiente. En Soporte, retirar la lectura durante la última comprobación de membresía impide entregar contenido privado en lista y detalle. |
| 3 · [Carga fallida](/rules/cache) | Carga de caché compartida | Tras una excepción se vuelve a consultar. La siguiente lectura reutiliza la respuesta exitosa. |
| 4 · [Generaciones](/rules/cache) | Lectura de versiones de caché | Una escritura sin confirmar queda fuera de la lectura. Una carga que cruza un commit descarta el valor anterior. Los datos comunes se reutilizan sin SQL y se invalidan en la otra réplica. |
| 5 · [Dos versiones](/rules/cache) | Etiquetas y claves de roles | Una escritura que omite la etiqueta deja el valor anterior. Avanzarla permite leer el nuevo. Revisá el orden del despliegue. |
| 6 · [Estado de cuenta](/rules/concurrencia) | Acciones de Plataforma | Suspender, reactivar, cerrar sesiones o pedir la baja funciona sin enviar la versión de una ficha de edición. |
| 7 · [Edición en el front](/rules/concurrencia) | Formulario de edición o editor de Roles | Una relectura en segundo plano conserva la versión del borrador. Un cambio ajeno produce 409. |
| 8 · [Correo](/rules/cuotas) | Contadores de invitaciones | Dos instancias de la API comparten el límite global. Agotar solo el de una organización deja enviar a la otra. |
| 9 · [Cuota de ruta](/rules/cuotas) | Validación de una clave del asistente | El 429 deja intacto el contador de llamadas al proveedor simulado. |
| 10 · [Baja](/rules/datos-personales) | Ciclo de cuenta y procesamiento | Antes de vencer la gracia se impide completar la baja. Al vencer se permite y ya no se puede cancelar. |
| 11 · [Métodos de ingreso](/rules/datos-personales) | Alta, verificación y retiro | El método pendiente exige prueba de posesión. Se protege el último método propio activo. |
| 12 · [Identidad del correo](/rules/emails) | Normalizador de direcciones | Se conservan los puntos y el sufijo con `+` incluso en Gmail. |
| 13 · [Comparación de correos](/rules/emails) | Registro o búsqueda del método | Las formas equivalentes se comparan normalizadas. Cambiar mayúsculas no permite registrar otra cuenta. |
| 14 · [Reintento en el front](/rules/idempotencia) | Mutación o alta de un rol | Reintentar tras un corte conserva la clave. Corregir la operación puede requerir una nueva. |
| 15 · [Reserva](/rules/idempotencia) | Índice, filtro o servicio durable | La reserva es única. Dos pedidos con la misma clave en el mismo alcance ejecutan una vez y el concurrente recibe 409. |
| 16 · [Repetición desde otro cliente](/rules/idempotencia) | Almacén de idempotencia | El segundo cliente recupera el resultado y la ubicación de la creación. El efecto se produce una sola vez. |
| 17 · [Ventana de WhatsApp](/rules/modulos) y [teléfono verificado](/rules/telefonos) | Chat, envío en cola o autorización de un aviso | Al cumplirse 24 horas se rechaza el envío libre. Para los avisos se comprueba con dobles que ni el texto ni la plantilla salgan si cambia el vínculo del número durante la autorización o se revoca el permiso al verificarlo. |
| 18 · [Porcentajes](/rules/numeros-y-moneda) | Campo, formateador o presupuesto del asistente | Para 12,5 % se emite `0.125`. La API devuelve el gasto guardado dividido por el presupuesto, incluso si supera el 100 %. |
| 19 · [Paginado](/rules/paginado-y-busqueda) | Consulta común por cursor | Cada una de las tres páginas emite una consulta sin `COUNT`, incluida la primera. |
| 20 · [Último cupo](/rules/rendimiento) | Reservas de Formularios o códigos de WhatsApp | Dos pedidos compiten por el último lugar y solo uno lo obtiene. |
| 21 · [Teléfonos en logs](/rules/telefonos) | Lector del webhook | El teléfono completo queda fuera del mensaje y de los campos estructurados del log. |
| 22 · [Textos opcionales](/rules/textos-libres) | Guardado del perfil | Tanto el vacío como los espacios se releen como `null`. |
| 23 · [Enums](/rules/textos-y-traducciones) | Configuración de JSON | En español e inglés la API conserva el mismo código. El front traduce la etiqueta. |

### Seis casos de réplicas, MCP y colas

Estos seis casos agregan nueve métodos del [catálogo del back](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/scripts/arneses/reglas/comportamiento.mjs). Se seleccionan por archivo. Si cambiás solo una ficha, el control documental no levanta Redis ni PostgreSQL.

| Caso | Cambio de ejemplo | Resultado que se exige |
|---|---|---|
| 24 · [Cuotas](/rules/cache) | `RedisRateLimitCounter` | Dos API comparten el consumo sin Redis. Si Redis cae y vuelve durante la ventana, se conserva el consumo. |
| 25 · [Reservas](/rules/cache) | `RedisExclusiveSlots` | Cuando se pierde la clave, el titular recibe la señal de pérdida de la reserva y deja de renovarla. |
| 26 · [Permisos del Asistente](/rules/cache) | `AssistantNoticePolicy` o `AssistantSessionPolicy` | El worker consulta la vigencia una vez por decisión. La siguiente detecta una revocación en otra copia y conserva el acceso de la otra organización. |
| 27 · [Catálogo MCP](/rules/modulos) | `McpCapabilityCatalog` | El catálogo excluye acciones si se apaga un módulo requerido. Al ejecutar una consulta, se revisan los permisos antes y después de leer. |
| 28 · [Reentrega](/rules/trabajos-de-fondo) | `DispatchReceiver` | Se conservan el alcance, la reserva y el límite de reintentos hasta el cierre durable. |
| 29 · [Relevo por organización](/rules/trabajos-de-fondo) | `OrganizationTurnQueue` | Un relevo fallido se revierte. El último intento interrumpido permite una recuperación acotada. Cada carril reemplaza solo su propio turno. |

### Datos de las respuestas

**30 · [Respaldo de cada dato](/rules/capas-y-flujo#cómo-se-hace).** Que una dirección incluya 1500 no acredita un precio de 1500. Para «hoy» usá la fecha local del mensaje y la excepción de ese día antes que el horario habitual. Si falta respaldo, indicá qué dato falta aunque el modelo omita el faltante. Conservá lo que sí podés responder. Ver [Asistente en WhatsApp](/features/asistente-whatsapp).

Al tocar las políticas de propuesta, resolución o precio, `AssistantChannelResolutionTests` contrasta importe, servicio, moneda, condición, duración y fecha excepcional. Un horario de preguntas frecuentes también se coteja con el calendario. Una pregunta doble conserva la dirección autorizada si faltan horarios. En la ejecución y recuperación del agente, `AssistantConversationAgentTests` comprueba el precio sin fuente y el horario especial sin repetir la llamada al proveedor simulado. Al cambiar el simulador, `Simulation_uses_the_local_day_for_todays_special_hours` ejecuta `SimulateAsync` con un proveedor de prueba y una fecha local distinta de la UTC. El selector toma los métodos concretos una sola vez.

**Avisos del cambio.** Al registrar un trabajo con `AddScheduledJob`, confirmá que sea mantenimiento por calendario o un rescate existente. Al declarar el reparto con `QueuedMessageFairness`, revisá la ruta de RabbitMQ, la reentrega y qué ocurre si una organización manda una ráfaga. Al declarar un mensaje con `QueuedMessageDefinition` o un interruptor por copia con `AddQueuedMessageCopySwitch`, seguí la ficha de [RabbitMQ](/rules/rabbitmq): el alta en todos sus lugares y la cola que fuera de Development hay que crear. La conmutación real de Redis, el transporte de cada instalación y las consultas en reposo se comprueban en el entorno correspondiente.

**Matriz por operación.** En una spec activa con sección de acciones del asistente o en un resumen funcional, el arnés avisa si falta la [matriz](/guides/nuevo-desarrollo#matriz-por-operación) al crear el documento o si se pierde una matriz reconocida. Busca las seis columnas con una fila completa o un enlace local a la matriz. También reconoce una parte titulada «Matriz por operación» y avisa si se retira «Carpetas» o «Lo verifica» del resumen. Revisá que estén todas las operaciones, permisos, exclusiones y pruebas. La [guía de desarrollo](/guides/nuevo-desarrollo) explica cómo comparar la spec con la implementación.

### Cómo ver la selección

Desde la raíz de cada repositorio, después de preparar los archivos, podés anticipar qué va a correr.

| Repositorio | Vista previa | Mapa de archivos y pruebas |
|---|---|---|
| Back | `node scripts/arneses/reglas/comportamiento.mjs --listar` | [Métodos de xUnit](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/scripts/arneses/reglas/comportamiento.mjs) |
| Front | `node scripts/reglas/comportamiento.mjs --listar` | [Archivos de Vitest](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/scripts/reglas/comportamiento.mjs) |

Sin `--listar` se ejecuta la selección. Si la lista queda vacía, el comando termina sin abrir un ejecutor de pruebas. El hook lo hace automáticamente después del control estático. Cuando hay cambios de código sin preparar, usa una copia temporal del índice en `.local/` y la retira al terminar. Al verificar un ticket se usa su copia con los cambios reservados y se conservan las pruebas dirigidas de la tarea.

**Costo y fallas.** Las pruebas de integración pueden levantar PostgreSQL y Redis con Docker. Los proveedores externos se simulan. Si falta una dependencia o falla una prueba, el detalle queda en la terminal y se frena el commit. Las suites de CI mantienen su alcance habitual.

**Límites.** El catálogo sigue las rutas indicadas. Al crear otra pantalla, reader o módulo, agregá su prueba y su asociación. En el caso 5 se simula un escritor que omite el avance de la etiqueta. La secuencia de publicación se revisa con la [guía de migraciones](/guides/migracion). En el 10, [Exportar mis datos](/features/identidad) todavía no tiene ruta. En el 18, cada campo persistido debe probar su escala al guardar y releer. La regla de los archivos privados también requiere revisar que el almacenamiento externo no exponga enlaces directos.

## Los 12 casos de comportamiento del front

**Si preparás solo `usePermissions.ts`, se ejecuta solo `usePermissions.test.ts`.** Las doce pruebas ya existían. Ahora el [selector del front](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/scripts/reglas/comportamiento.mjs) las conecta con las fuentes que ejercitan. Los [12 controles estáticos](#los-12-controles-del-front) se ejecutan primero.

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["¿Qué preparaste en Git?"] --> B["Solo permisos"]
  A --> C["Permisos y teléfono"]
  A --> D["Solo documentación"]
  B --> E["F3 · un archivo de prueba"]
  C --> F["F3 y F12 · dos archivos de prueba"]
  D --> G["Vitest no arranca"]
  E --> H["Una corrida de Vitest"]
  F --> H
  H --> I["Si falla, Git frena el commit"]
  style G fill:#e0f2fe,stroke:#0369a1,color:#0c4a6e
  style I fill:#fee2e2,stroke:#b91c1c,color:#7f1d1d
```

Cada fila indica la ruta exacta desde `src/` y enlaza la prueba que se ejecuta completa. Los números F1 a F12 son los que aparecen en la terminal.

| Caso | Archivo modificado y prueba | Qué tiene que pasar |
|---|---|---|
| **F1 · Cambio de acceso** | `tenancy/useSwitchAccess.ts` → [useSwitchAccess.test.tsx](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/src/tenancy/useSwitchAccess.test.tsx) | Si falla el ingreso conserva la caché. Al cambiar de organización o volver a Personal, limpia los datos anteriores. |
| **F2 · Cierre de sesión** | `auth/useSignOut.ts` → [useSignOut.test.tsx](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/src/auth/useSignOut.test.tsx) | Limpia la caché y usa el acceso correcto al salir. Si el navegador sigue en la página, permite recuperar el control. |
| **F3 · Permisos efectivos** | `auth/usePermissions.ts` → [usePermissions.test.ts](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/src/auth/usePermissions.test.ts) | Distingue organización, empresa y Plataforma. Si falta el mapa de una empresa, usa los permisos de la organización. |
| **F4 · Sitio público** | `app/routes.tsx` → [routes-by-host.test.ts](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/src/app/routes-by-host.test.ts) | En el subdominio quedan la página publicada y el retorno del ingreso. Las rutas privadas quedan en el dominio principal. |
| **F5 · Enlace a otra organización** | `auth/AccessRoute.tsx` → [AccessRoute.test.tsx](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/src/auth/AccessRoute.test.tsx) | El editor se abre cuando la sesión corresponde al destino. Si se pierde la membresía, deja de ofrecer el cambio. |
| **F6 · Sesión vencida** | `shared/api/httpClient.ts` → [httpClient.auth.test.ts](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/src/shared/api/httpClient.auth.test.ts) | Dos 401 simultáneos comparten la renovación y cada pedido se repite a lo sumo una vez. Con algo sin guardar, la pantalla se queda y los pedidos siguen solo si vuelve a ingresar la misma cuenta ([sessionHold.test.tsx](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/src/auth/sessionHold.test.tsx)). Una petición de cookie propia queda fuera. |
| **F1/F6/E14 · Guardados pendientes** | Sesión, aceptación, cliente HTTP, confirmación, reintentos y propuestas | `AuthProvider.test.tsx` y `useAssistantProposal.test.tsx` según la ruta. Cambiar de cuenta, acceso o espacio cancela la espera aunque se vuelva al anterior. |
| **F7 · Avisos en vivo** | `shared/api/liveNotices.ts` → [liveNotices.test.ts](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/src/shared/api/liveNotices.test.ts) | Cancela la conexión anterior y espera la identidad confirmada para escuchar los avisos de la organización nueva. |
| **F8 · Errores y reintentos** | `shared/api/queryClient.ts` → [queryClient.test.ts](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/src/shared/api/queryClient.test.ts) | Un 429 conserva la espera sin reintento automático. Una respuesta tardía de la organización anterior no bloquea la actual. |
| **F9 · Listado paginado** | `shared/hooks/usePagedQuery.ts` → [usePagedQuery.test.tsx](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/src/shared/hooks/usePagedQuery.test.tsx) | Toma los filtros de la URL. Si la página quedó vacía y hay filas en otras, corrige la página sin sumar historial. |
| **F10 · Borrador** | `shared/hooks/useUnsavedChangesGuard.ts` → [useUnsavedChangesGuard.test.tsx](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/src/shared/hooks/useUnsavedChangesGuard.test.tsx) | Al volver con Atrás permite seguir editando o descartar. Un parámetro ajeno al editor puede cambiar sin disparar el aviso. |
| **F11 · Confirmación** | `shared/ui/ConfirmDialog.tsx` → [ConfirmDialog.test.tsx](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/src/shared/ui/ConfirmDialog.test.tsx) | Al cerrar con Escape devuelve el foco al botón de origen. Una acción destructiva explica qué se pierde. |
| **F12 · Teléfono** | `shared/ui/fields/PhoneField.tsx` → [PhoneField.test.tsx](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/src/shared/ui/fields/PhoneField.test.tsx) | Entrega país y número nacional. En WhatsApp ofrece los países habilitados y conserva visible uno retirado si ya estaba guardado. |

### Cómo comprobar qué se va a ejecutar

Después de preparar los archivos, corré desde el front `node scripts/reglas/comportamiento.mjs --listar`. Por ejemplo, si tocaste permisos y teléfono, vas a ver estas dos líneas.

```text
Comportamiento · F3 · src/auth/usePermissions.test.ts
Comportamiento · F12 · src/shared/ui/fields/PhoneField.test.tsx
```

- **Al hacer commit**, el hook agrupa los archivos sin repetirlos y usa hasta dos procesos de Vitest. Si algo quedó sin preparar, prueba la versión del índice en una copia temporal. Si falta una prueba elegida o falla, el detalle aparece en la terminal y el commit se frena.
- **En un ticket**, se consideran las fuentes modificadas dentro de la reserva. Se conserva la prueba dirigida del ticket y se agregan las del catálogo una sola vez.
- **Si solo cambiaste una ficha o un test**, esta selección automática queda vacía. Para verificar el propio test, ejecutalo directamente.

El catálogo incluye además las pruebas de [edición, idempotencia y porcentajes](#los-23-casos-de-comportamiento). En total hay **22 rutas de producción y 20 archivos de prueba**. El selector trabaja por ruta exacta. Si movés una fuente o agregás una función en otro archivo, revisá su asociación. Las pruebas de interfaz simulan las respuestas del servidor. El aislamiento real se comprueba también en el back.

## Los 13 casos de revisión manual

Los 13 casos pertenecen a fichas que ya existían. API HTTP y multitenancy comparten el control de rutas y generan un solo diagnóstico. El arnés corre en el repositorio donde se hace el cambio, incluso cuando la regla se explica en la ficha del otro.

| Caso y repositorio | Qué detecta el arnés | Qué sigue requiriendo una prueba o revisión |
|---|---|---|
| 1 y 2 · Rutas y multitenancy · back | **Error** por segmentos de acceso como `api/business` y `api/consumer`, o por un tenant privado en un atributo de ruta | `api/platform/tenants` identifica un recurso administrado. Probá los permisos y el aislamiento con otra organización. |
| 3 · Permisos · back | **Error** por una constante con prefijo `tenant.` en `Permissions.cs` | El test de textos exige ambos idiomas. Revisá qué operación consume el permiso, incluso si carece de ruta propia. |
| 4 · Listas de referencia · front | **Aviso** por listas literales de monedas, países, zonas, culturas o tipos fiscales, incluidas opciones con `code`, `id` o `value` | Confirmá el origen del catálogo. `format-usage.test.ts` también busca listas y ramas de `switch` en el proyecto completo. |
| 5 · Moneda · back | **Aviso** por una escala numérica fija en un posible monto, aun con modo explícito de redondeo | `MoneyTests` prueba el cálculo. Revisá que la precisión venga de la moneda elegida. |
| 6 · Evidencias · back | **Aviso** al agregar logs, resultados de pruebas o archivos en carpetas de evidencia. Para clasificarlos se usa la ruta | Guardá las salidas en `.local/`. Las capturas del manual quedan fuera de este aviso. |
| 7 · Logs · back | **Error** al activar explícitamente `Include Error Detail` en C# o `appsettings*.json`. El mensaje omite la cadena de conexión | Revisá también las opciones que llegan desde el entorno. |
| 8 · Módulos · back | **Aviso** por comparaciones de canal o lecturas literales de configuración de WhatsApp fuera de su módulo y de la composición | `ModuleIsolationTests` comprueba dependencias entre tipos. Al retirar el módulo, probá el flujo que queda. |
| 9 · Opciones y eventos · front | **Aviso** por una consulta incondicional con estado de apertura. **Error** si la URL de `new EventSource` contiene un parámetro explícito de autenticación | Verificá cuándo se monta el selector y cómo se construyen las URL indirectas. El mensaje omite la dirección. |
| 10 · Errores · back | **Aviso** por interpolar datos en el respaldo del dominio o asignar `error.Description` directamente a `detail` o `message` en un controller | Un respaldo fijo en inglés es válido. Si falta la traducción puede llegar al usuario. Comprobá el texto localizado y el respaldo. |
| 11 · Banderas · front | **Error** por emojis de países en literales de teléfono o atributos de un campo telefónico | Probá el SVG y el código de país accesible si la imagen falla. |
| 12 · Persistencia · back | **Aviso** ante dependencias de persistencia en un validador de entrada | Revisá las llamadas indirectas y comprobá que la unicidad se resuelva dentro de la transacción. |
| 13 · Validación de teléfono · back | **Aviso** por el parser o reglas de formato telefónico en el validador | El validador puede exigir un valor. El servicio interpreta el número con el país y el uso correspondientes. |

### Cuándo tiene sentido consultar opciones

Un diálogo para asignar empresas puede seguir montado aunque esté cerrado. En ese caso la consulta debe esperar. Si el selector se crea recién al abrirlo, su montaje ya limita el pedido.

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Selector de empresas"] --> B{"¿Se monta al abrir o siempre se ve?"}
  B -->|Sí| C["Puede consultar al montarse"]
  B -->|No| D{"¿La consulta depende de la apertura?"}
  D -->|Sí| E["Comprobá también el permiso"]
  D -->|No| F["Aviso · revisá useResourceOptions"]
  F --> G["Pasá la condición al segundo argumento"]
  G --> E
  style C fill:#dcfce7,stroke:#15803d,color:#14532d
  style F fill:#fef3c7,stroke:#b45309,color:#78350f
```

En el navegador, cerrá el diálogo y comprobá que no siga pidiendo opciones. Abrilo, buscá una empresa y verificá que solo lleguen las opciones que podés elegir.

## Qué pasa cuando hacés un commit

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Preparás un cambio"] --> B{"¿Tocaste un archivo que revisa el arnés de ese repo?"}
  B -->|No| C["Sigue el resto del commit"]
  B -->|Sí| D["El arnés lee el cambio preparado"]
  D --> E{"¿Hay errores?"}
  E -->|Sí| F["Se frena el commit"]
  F --> G["Corregí y volvé a preparar"]
  G --> A
  E -->|No| H["Muestra los avisos si los hay"]
  H --> K{"¿Se seleccionaron pruebas?"}
  K -->|No| M{"¿Entran archivos C# del back?"}
  K -->|Sí| L{"¿Pasaron?"}
  L -->|Sí| M
  L -->|No| F
  M -->|No| C
  M -->|Sí| N{"¿Pasa el formato del índice?"}
  N -->|Sí| C
  N -->|No| F
  classDef freno fill:#fee2e2,stroke:#b91c1c,color:#7f1d1d
  classDef aviso fill:#fef3c7,stroke:#b45309,color:#78350f
  classDef sigue fill:#dcfce7,stroke:#15803d,color:#14532d
  class F freno
  class H aviso
  class C sigue
```

**Ejemplo de un commit parcial.** Cambiaste dos métodos del mismo archivo y preparaste solo el primero. El arnés lee el archivo preparado para entender el contexto, por ejemplo qué atributos tiene el método. Informa las líneas tocadas, las llamadas atravesadas por el cambio y el retiro de protecciones reconocidas. El segundo método queda para cuando lo prepares. El formato de C# se verifica sobre los archivos completos preparados y los `.editorconfig` correspondientes del índice.

**Si solo cambiaste una traducción**, también se ejecuta el control. Compara las claves que agregaste, editaste o quitaste con su pareja en el otro idioma. Una traducción que todavía no preparaste en Git queda fuera del commit.

**Si preparaste solo documentación del back**, el hook también corre. Compara las versiones de los archivos `.md` y `.mdx` de `docs/`. Las pruebas en `tests/` tienen controles propios y quedan fuera de la búsqueda de copias de producción. En el front, el hook revisa las fichas de reglas modificadas y omite el resto de la documentación. Una edición exclusiva de fichas no inicia Vitest ni pruebas de .NET.

| Momento | Qué entra | Dónde lo ves |
|---|---|---|
| Antes del commit, con el [hook instalado](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/scripts/hooks/README.md) | Lo preparado en Git | Terminal del commit |
| Ticket individual, al revisar, verificar o entregar | Cambios de la reserva respecto de HEAD, incluidos archivos nuevos sin agregar | Salida del coordinador |
| GitHub Actions del back | Cambio acumulado del push o del PR | [Compilar y probar](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/actions/workflows/ci.yml) → Summary → Reglas del cambio |
| GitHub Actions del front | Cambio acumulado del push o del PR | [CI](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/actions/workflows/ci.yml) → Summary → Reglas del cambio del front |

Al crear una rama sin una punta anterior, se usa el primer padre del último commit. En un PR se usa el primer padre del merge. En tickets mixtos, solo las rutas y los fragmentos modificados de C# en `src/` del back seleccionan los controles adicionales de arquitectura.

En GitHub, abrí la corrida del commit. El resumen muestra los hallazgos del control estático. Para ver el detalle, en el back abrí **Compilar y tests rápidos → Revisar reglas del cambio** y en el front **build-and-test → Revisar reglas del cambio del front**. Si falló una prueba de la suite, buscala en el paso que la ejecutó. Si el error frenó el commit localmente, todavía no hay una corrida de ese cambio en GitHub.

## Cómo leer el resultado

Supongamos que agregás una caché para consultar precios. La terminal puede mostrar algo así, con los mensajes abreviados.

```text
Error · src/App.Application/Services/PriceService.cs:18 · cache · Usá SharedCache…
Aviso · src/App.Application/Services/PriceService.cs:32 · cache · Revisá el alcance de la clave…
```

- **Error en la línea 18.** El servicio usa `IMemoryCache`. Si una copia actualiza un precio, la otra podría seguir mostrando el anterior. Usá una entrada del inventario compartido, corregí el código y volvé a preparar el archivo.
- **Aviso en la línea 32.** Apareció un texto que empieza con `t:`. Si es una clave de organización, construíla con `CacheKeys`. Si tiene otro uso, el aviso permite continuar. Cada mensaje termina con la ruta de la ficha.

## Los 12 controles del front

**Diez frenan el commit y dos avisan.** Son controles dentro de los [15 temas del front](#los-15-temas-del-front). Se ejecutan en el mismo arnés. Podés ver el resultado en la salida de Git y en **GitHub Actions → CI → Summary → Reglas del cambio del front**.

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Preparás archivos con Git"] --> B{"¿Qué tocaste?"}
  B --> C["Código y pruebas · líneas y protecciones retiradas"]
  B --> D["Traducciones · claves cambiadas y su par"]
  B --> E["Duplicación · límites anteriores y nuevos"]
  C --> F["10 controles con error"]
  D --> F
  E --> F
  C --> G["2 avisos · permisos y snapshots"]
  F --> H["Si falla alguno, corregí y volvé a preparar"]
  G --> I["Revisá el contexto. Podés continuar"]
  style F fill:#fee2e2,stroke:#b91c1c,color:#7f1d1d
  style G fill:#fef3c7,stroke:#b45309,color:#78350f
```

| Control | Qué mira antes del commit | Qué cubrían las pruebas y qué queda |
|---|---|---|
| 1 · Claves anidadas | **Error** si agregás, modificás o quitás una clave y queda sin pareja en español o inglés, incluso dentro de subcarpetas de módulos. | `parity.test.ts` comprueba los recursos cargados. El hook también considera qué versión preparaste. |
| 2 · Variables | **Error** si una traducción pierde o cambia una variable como `{{nombre}}`. Podés reordenarlas o repetirlas. | Comparte con `parity.test.ts` la lista de nombres. Leé la frase para validar su sentido. |
| 3 · Permisos planos | **Aviso** al leer, por ejemplo, `me.permissions`. Para decidir acceso usá `usePermissions`. | `usePermissions.test.ts` prueba el permiso efectivo. Revisá si la lectura decide acceso o muestra información. `role.permissions` puede describir un catálogo. |
| 4 · Accesibilidad | **Error** al crear o renombrar un test de pantalla sin axe o quitar su comprobación, incluso fuera de `pages/`. | `harness.test.ts` amplió su alcance a nombres con inicial mayúscula y terminados en `Page.test.tsx`, o en `.spec.tsx` con el mismo nombre. `FormSettingsPage` ahora ejecuta axe en Vitest. El teclado, el foco y el contraste se prueban en navegador. |
| 5 · Columnas móviles | **Error** si un array estático de columnas de `DataTable` o de `columns.tsx` queda sin una única columna principal. | `columns-mobile.test.ts` ahora cubre módulos además de áreas. Las columnas calculadas se comprueban al construir la tabla. |
| 6 · Sesión | **Error** por acceso directo a `sessionStorage` fuera de los adaptadores y las excepciones de ingreso. | `datos-y-api-guard.test.ts` comparte la lista de excepciones. Revisá qué se conserva al salir o cambiar de acceso. |
| 7 · Errores de la API | **Error** por decidir según el texto de un error, leer `traceId` o repetir el código de conflicto fuera de la capa correspondiente. | `error-usage.test.ts` revisa el proyecto. Probá la recuperación del formulario ante un conflicto. |
| 8 · Límites | **Error** por `maxLength="12"` o `.max(12)` en áreas y módulos. Se admiten `Math.max` y límites del contrato. | `validation-limits.test.ts` busca límites fijos. Probá que el formulario use el dato correcto del contrato. |
| 9 · Tipado | **Error** por agregar `@ts-ignore` o `as any`. Una conversión como `as const` sigue permitida. | El compilador y el lint siguen verificando tipos. Revisá si las demás conversiones son válidas. |
| 10 · Presentación e idioma | **Error** por usar `Intl` fuera de los formatos y el tiempo compartidos, fijar rótulos visibles o introducir vocabulario prohibido. | `format-usage`, `text-props` y `vocabulary` ya revisaban el proyecto. Para registros decimos «Reactivar». Para el segundo factor vale «Activar». |
| 11 · Duplicación | **Error** al agregar o aumentar una excepción de la línea base, subir el techo o el umbral de tokens o quitar el detector. Se permite reducirlos. | `duplicate-code.test.ts` busca copias en todo el árbol. El arnés compara la configuración con la anterior solo si la tocaste. |
| 12 · Snapshots | **Aviso** por capturar `document.body`, `container` o `asFragment()` completos en una prueba. | Un contenedor puede incluir solo un componente. Revisá si conviene afirmar qué cambió al interactuar. Un snapshot de datos queda fuera. |

**Probalo con una traducción.** Prepará una clave con `{{nombre}}` en español y dejá el inglés sin preparar. El arnés informa el archivo y la clave aunque ya hayas escrito el inglés en el editor. Prepará la pareja y repetí `node scripts/reglas/cambio.mjs` desde el front. Una clave vieja sin modificar queda fuera del control.

El [arnés del front](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/tree/main/scripts/reglas) lee el contexto de los archivos tocados. En tickets usa la reserva. Estos doce controles no inician Vitest ni el navegador. Las [pruebas de comportamiento del front](#los-12-casos-de-comportamiento-del-front) mantienen su selección independiente.

## Los 15 temas del front

El [hook del front](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/scripts/hooks/pre-commit) usa el TypeScript instalado en el proyecto para leer los archivos `.ts` y `.tsx` modificados dentro de `src/`. Excluye los contratos generados. Para cada JSON de traducciones del núcleo o de un módulo, compara las claves tocadas con el otro idioma del mismo índice o commit. La prueba global de paridad revisa el conjunto completo. En los [scripts del recorrido real](#los-9-casos-de-revisión-manual) solo busca señales de respuestas simuladas.

| Ficha del front | Qué frena el commit | Qué queda por comprobar |
|---|---|---|
| [Estructura y features](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/docs/rules/estructura-y-features.md) | Importar otra feature, cruzar módulos por alias o ruta relativa, o crear o mover un archivo con lógica sin su resumen | Que la dependencia compartida tenga un dueño claro y que el resumen diga algo que el nombre no dice |
| [Personal](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/docs/rules/personal.md) | Importar una feature de Empresa desde Personal o al revés | Que cambiar de acceso separe datos, caché y acciones |
| [Accesos y permisos](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/docs/rules/accesos-y-permisos.md) | Decidir con `user.roles.includes(...)` | Revocar permisos y comprobar ruta, menú y respuesta de la API |
| [Datos y API](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/docs/rules/datos-y-api.md) | Usar `fetch` fuera de la capa de API, acceder a `localStorage` o `sessionStorage` fuera de las excepciones permitidas, fijar sondeo periódico o incluir un token en la URL de `EventSource` | Cancelación, reintentos, contrato y cambio de organización |
| [Errores](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/docs/rules/errores.md) | Decidir por `detail`, `title` o `message` o construir `new ApiError` fuera de la capa de API | Mensaje y recuperación según el código devuelto |
| [Formatos](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/docs/rules/formatos.md) | Usar `Intl`, `toFixed` o `new Date` fuera de los formatos y el tiempo compartidos | Zona, moneda y valores vacíos en pantalla |
| [Teléfonos](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/docs/rules/telefonos.md) | Usar un input de tipo `tel` fuera de `PhoneField` o un emoji de bandera en un campo de teléfono | Número enmascarado, cambio de país y error del servidor |
| [Formularios](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/docs/rules/formularios.md) | Fijar un `maxLength` o `.max()` con un número en un área o módulo o usar una fecha HTML cruda | Que un error o un conflicto conserve lo escrito |
| [Paginado y listados](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/docs/rules/paginado-y-listados.md) | Llamar a `useInfiniteQuery` fuera de `useCursorList` | Cambio de filtro, última página y respuestas fuera de orden |
| [Textos y traducciones](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/docs/rules/textos-y-traducciones.md) | Escribir texto visible directamente en JSX o dejar claves o variables desparejas en español e inglés o agregar las [leyendas prohibidas](#dos-errores-que-se-detectan-antes) | Plurales, contexto y vocabulario en ambos idiomas |
| [Pantallas y UI](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/docs/rules/pantallas-y-ui.md) | Importar las pestañas fuera de `Page`, `SidePanel` e `ImportReview` o primitivas de Radix, `vaul` y `cmdk` fuera de `shared/ui` | Comparación con el tablero aprobado |
| [Accesibilidad](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/docs/rules/accesibilidad.md) | Usar `onClick` en `div` o `span`, crear una prueba `*Page.test.tsx` o `*Page.spec.tsx` de pantalla sin axe o retirar su comprobación | Foco, teclado y contraste reales. El control reconoce las llamadas, el test las ejecuta |
| [Responsive](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/docs/rules/responsive.md) | Declarar las columnas de `DataTable` en el JSX o en `columns.tsx` con valores literales y sin exactamente una columna `primary` | Las columnas calculadas se validan al renderizar. Probar los anchos 320, 390, 768 y 1440 px |
| [Tests](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/docs/rules/tests.md) | Dejar `.only` o `.skip` en un caso o grupo. Un `setTimeout` con plazo numérico y los snapshots de contenedores solo avisan | Que la prueba falle cuando se rompe la conducta. Revisá también las respuestas simuladas del recorrido real. |
| [Duplicación](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/main/docs/rules/duplicacion.md) | Repetir 100 tokens de producción dentro de los archivos modificados o ampliar la línea base | La prueba global busca también copias contra archivos intactos |

### Ejemplo de una pantalla de roles

Agregaste una acción y preparaste la pantalla, el test y el texto en español. La traducción inglesa quedó sin preparar. Si hacés el commit, el arnés te muestra la clave que falta. El aviso de la prueba permite continuar.

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Preparás el cambio en Roles"] --> B["El arnés lee el índice de Git"]
  B --> C["Falta la clave en inglés"]
  B --> D["El test espera 140 ms"]
  C --> E["Error · prepará los dos idiomas"]
  D --> F["Aviso · revisá si podés esperar una señal"]
  E --> G["Volvé a intentar el commit"]
  G --> H["Probá guardar con y sin permiso"]
  style E fill:#fee2e2,stroke:#b91c1c,color:#7f1d1d
  style F fill:#fef3c7,stroke:#b45309,color:#78350f
```

Desde la raíz del front podés repetir el control con `node scripts/reglas/cambio.mjs` o comprobar el último commit con `node scripts/reglas/cambio.mjs --ultimo`. En tickets se revisan los cambios de la reserva contra HEAD. Una traducción ajena a la reserva se toma de HEAD.

## Los 35 temas del back

Cada fila muestra ejemplos de lo que reconoce el arnés. Abrí el nombre del tema para ver la regla completa, sus excepciones y las pruebas que la respaldan.

### Datos y aislamiento

| Tema | Error que frena | Aviso para revisar |
|---|---|---|
| [Auditoría](/rules/auditoria) | Escribir en `AuditEntries` fuera de los caminos admitidos | Crear un `AuditEntry`, encontrar SQL sin ejecución visible o quitar `NotAudited` |
| [Multitenancy](/rules/multitenancy) | Llamar a `IgnoreQueryFilters` sin argumentos o con filtros literales no permitidos | La lista de filtros viene de una variable |
| [Guardado](/rules/guardado) | Llamar directamente a `SaveChanges` o `SaveChangesAsync` fuera del límite permitido | Abrir una transacción, hacer una operación masiva o quitar `RequireTransaction` |

### Acceso y respuestas

| Tema | Error que frena | Aviso para revisar |
|---|---|---|
| [Permisos](/rules/permisos) | Autorizar por rol o política manual, o usar `IsInRole` | Quitar un permiso o escribir su clave a mano |
| [Validación](/rules/validacion) | Validar la entrada en el controller, construir el validador en el servicio o escribir un mensaje literal | Mensaje interpolado o uso directo de `IValidator<T>` en servicios fuera de las fuentes de acciones |
| [Result y errores](/rules/result-y-errores) | Construir a mano una respuesta de error reconocible en el controller | Lanzar una excepción en un servicio que podría representar una regla de negocio |

### Ediciones, reintentos y rendimiento

| Tema | Error que frena | Aviso para revisar |
|---|---|---|
| [Concurrencia](/rules/concurrencia) | Incrementar la versión propia de una entidad `IVersioned` | Retirar una versión del contrato, capturar un conflicto o incrementar una versión de tipo incierto |
| [Idempotencia](/rules/idempotencia) | Devolver 201 o 202 en un `POST` sin `[Idempotent]`, o usar modo durable sin verificador | Posible alta o envío con otra respuesta, retiro de la protección o contrato 501 temporal |
| [Ciclo de vida](/rules/ciclo-de-vida) | Plan nuevo sin estrategia o exclusión concreta. Nueva tabla marcada con `?` en H01. Materializar, contar o paginar por desplazamiento una consulta directa reconocida sin acotar sobre una entidad marcada | Revisar el paso 3 si hay lectores, controladores o configuraciones nuevos sin plan en el cambio. Comprobar los filtros ambiguos contra SQL, índice y prueba de volumen. Una consulta indirecta puede escapar al control estático |
| [Rendimiento](/rules/rendimiento) | Bloquear el hilo esperando una tarea, por ejemplo con `GetAwaiter().GetResult()`, fuera de las excepciones técnicas | Posible espera sobre una variable, paginar en memoria o expandir JSON en un listado |

### Varias copias de la aplicación

| Tema | Error que frena | Aviso para revisar |
|---|---|---|
| [Caché](/rules/cache) | Usar una caché local o acceder directamente a Redis desde las capas de la aplicación fuera de los adaptadores | Armar una clave con prefijo de alcance o invalidar una etiqueta a mano |
| [Cuotas](/rules/cuotas) | Registrar un limitador HTTP local con `AddRateLimiter`, `UseRateLimiter` o `[EnableRateLimiting]` | Retirar un perfil, repetir uno general o crear un contador local de ventana |
| [Trabajos de fondo](/rules/trabajos-de-fondo) | Crear un sondeo con `PeriodicTimer`, usar las API estáticas de Hangfire, delegar la transacción a Wolverine o programar intervalos simples menores a cinco minutos | Incorporar un `IHostedService` o crear un `Timer` de tipo incierto |
| [RabbitMQ](/rules/rabbitmq) | Las pruebas de arquitectura rechazan un mensaje sin ruta en la base, sin recuperación o sin su fila en la tabla de trabajos | Dar de alta un mensaje, para completar todos sus lugares en el mismo cambio, o ponerle a uno un interruptor de copia |

### Logs, fechas y dinero

| Tema | Error que frena | Aviso para revisar |
|---|---|---|
| [Logs](/rules/logs) | Llamar directamente a extensiones como `logger.LogInformation` | Retirar `OperationLog` de un servicio o pasar a un log un argumento que podría contener datos sensibles |
| [Fechas y zonas](/rules/fechas-y-zonas) | Consultar el reloj global con `DateTime.UtcNow`, `DateTime.Today` y similares | Usar la zona del servidor, exponer una propiedad `DateTime` sin sufijo `Utc` o dar formato a una fecha a mano |
| [Números y moneda](/rules/numeros-y-moneda) | Declarar una propiedad `double` o `float` en una clase que hereda de `Entity`, o redondear un decimal reconocido sin indicar el modo | Un posible importe sin moneda, un redondeo de tipo incierto o al par fuera de las fórmulas, o un formato numérico manual |

### Correos, teléfonos e identificación fiscal

| Tema | Error que frena | Aviso para revisar |
|---|---|---|
| [Correos](/rules/emails) | Declarar una propiedad pública de instancia `string` terminada en `Email` en Domain, Infrastructure.Identity o Application.Models, salvo entradas `*Request` y `*Query` de este último | Validar el correo con una expresión regular o `.EmailAddress()`, o pasarlo a minúsculas a mano en Application |
| [Teléfonos](/rules/telefonos) | Declarar una propiedad de instancia `string` terminada en `Phone` o `PhoneNumber` en Domain o Infrastructure.Identity | Usar `PhoneNumber.Create` sobre el pedido, una expresión regular o la biblioteca directamente en Application. También avisa por un país del teléfono guardado aparte. |
| [Identificación fiscal](/rules/identificacion-fiscal) | Escribir el tipo fijo `"AR-CUIT"`, `"AR-CUIL"` o `"AR-DNI"` en código de producción | Declarar un documento como texto o entero suelto en Domain, o pasar datos del pedido a `TaxId.Restore` |

### Textos libres, traducciones y datos personales

| Tema | Error que frena | Aviso para revisar |
|---|---|---|
| [Textos libres](/rules/textos-libres) | Repetir el largo como número en una llamada como `HasMaxLength(100)` o `MaximumLength(100)` | Usar `RawText` en una descripción o volver a recortar un nombre del pedido con `Trim()` |
| [Textos y traducciones](/rules/textos-y-traducciones) | Dejar una clave sin pareja, cambiar los argumentos en un idioma, mostrar «tenant» o usar `IStringLocalizer` | El estilo, el sentido de la traducción y el contexto de los literales requieren revisión humana |
| [Datos personales](/rules/datos-personales) | Borrar directamente una cuenta o una aceptación legal, o abrir otra transacción o alcance desde un participante de baja | Consultar datos globales de identidad desde un módulo |

### Paginado y búsqueda, datos de referencia y archivos

| Tema | Error que frena | Aviso para revisar |
|---|---|---|
| [Paginado y búsqueda](/rules/paginado-y-busqueda) | Repetir en un lector o repositorio la fórmula `Skip((request.Page - 1) * request.PageSize).Take(request.PageSize)` | Armar un `PagedResult` a mano, buscar con `Contains(request.Search)` o usar `Like` o `ILike` sin escape explícito |
| [Datos de referencia](/rules/datos-de-referencia) | Fijar en C# un código reconocido de país, moneda, zona o cultura, o declarar un enum de catálogo | La habilitación para un uso concreto se comprueba al validar el dato. El arnés no consulta la base. Revisá si un desplazamiento fijo reemplaza una zona. |
| [Archivos](/rules/archivos) | Declarar `StorageKey` o `ThumbnailKey` en una entidad de negocio que hereda directamente de `Entity`, o importar SkiaSharp u OpenMcdf en Application | Devolver un archivo directamente desde un controller o escribir o borrar contenido desde un módulo. También avisa por nombres de trabajos y entidades de limpieza. |

### Persistencia EF, API HTTP y capas y flujo

| Tema | Error que frena | Aviso para revisar |
|---|---|---|
| [Persistencia EF](/rules/persistencia-ef) | Llamar a `ExecuteSqlRawAsync`, comparar `ConstraintName` con un literal o declarar `Get…` con `Task` en un puerto de lectura de persistencia | `EF.CompileQuery` y `EF.CompileAsyncQuery` pueden dejar a un conversor sin el contexto de la operación |
| [API HTTP](/rules/api-http) | Registrar una ruta con `MapPost` o sus equivalentes, quitar el límite del cuerpo o exponer `DateTimeOffset` en un contrato | Un parámetro `[FromBody]` o `[FromQuery]` con nombre de tipo terminado en `Request` sin `HttpRequest` puede ser un modelo de Application. El test de arquitectura comprueba el tipo |
| [Capas y flujo](/rules/capas-y-flujo) | Importar Infrastructure desde Application, declarar un repositorio genérico, inyectar un reader o repositorio en un controller, o crear o mover un archivo sin su resumen | Tocar un archivo viejo que no tiene resumen. El conteo de dependencias, los sufijos de helpers y las llamadas entre servicios se verifican sobre código compilado |

### Módulos, módulos habilitados y duplicación

| Tema | Error que frena | Aviso para revisar |
|---|---|---|
| [Módulos](/rules/modulos) | El núcleo o un módulo importa tipos de otro módulo con el namespace completo. La composición en `Api/Program.cs` está permitida | Las referencias indirectas y la posibilidad de retirar cada módulo se comprueban con las pruebas de arquitectura. Revisá los cambios del catálogo de plantillas de WhatsApp. |
| [Módulos habilitados](/rules/modulos-habilitados) | Omitir la protección en un controller de módulo, mezclar `FeatureGate` con `InstalledModuleRoute` o aplicar esas restricciones al núcleo | Comparar el plan de la organización con un literal o quitar la protección en una clase parcial. Otra parte de la clase puede conservarla |
| [Integrarse con lo común](/rules/integrarse-con-lo-comun) | Las pruebas de arquitectura rechazan un área sin respuesta, un «sí» o un «no» que el código desmiente y un pendiente sin tarea | Sumar un puerto del núcleo que otras áreas podrían usar sin tocar `CommonPieces.txt` |
| [Duplicación](/rules/duplicacion) | La prueba completa de arquitectura rechaza copias exactas de 100 tokens en el código de producción | El arnés estima el mismo umbral solo en los archivos del cambio. Muestra dónde están los dos tramos |

### Tests y documentación

| Tema | Error que frena | Aviso para revisar |
|---|---|---|
| [Tests](/rules/tests) | Importar Moq, NSubstitute o FluentAssertions, desactivar una prueba con `Skip` incondicional o declarar una prueba xUnit `async void` | Usar `Thread.Sleep`, leer el reloj real, afirmar enseguida cuántos consumidores tiene una cola o pasar `CancellationToken.None` directamente en una llamada con `await` |
| [Documentación](/rules/documentacion) | Romper la plantilla de una regla, superar 60 líneas sin contar el dibujo, omitir el estado de un plan, dejar una tarea del manual sin «Para probar» o agregar un enlace relativo a un archivo inexistente | Agregar estado a un documento vivo. Revisá si el contenido corresponde a un plan |

## Cómo corregir una prueba y su explicación

Supongamos que cambiaste la edición de un rol. La prueba tarda demasiado y alguien la deja con `[Fact(Skip = "pendiente")]`. En el manual se explica cómo guardar el rol, pero se borró el caso que mostraba cómo comprobarlo.

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Preparás la prueba y el manual"] --> B{"¿Qué encontró el arnés?"}
  B -->|Prueba omitida| C["Error en el archivo de tests"]
  B -->|Falta Para probar| D["Error en la tarea del manual"]
  B -->|Espera con Thread.Sleep| E["Aviso en la línea de la espera"]
  C --> F["Corregí la causa y ejecutá la prueba"]
  D --> G["Describí el caso y el resultado esperado"]
  E --> H["Revisá si podés esperar una señal con cancelación"]
  F --> I["Volvé a preparar lo corregido"]
  G --> I
  style C fill:#fee2e2,stroke:#b91c1c,color:#7f1d1d
  style D fill:#fee2e2,stroke:#b91c1c,color:#7f1d1d
  style E fill:#fef3c7,stroke:#b45309,color:#78350f
```

Un caso útil para el manual sería «Cambiá el nombre del rol, guardá y volvé a abrirlo. Debés ver el nombre nuevo y los mismos permisos». El arnés verifica que la sección tenga contenido. La prueba de comportamiento y la revisión confirman que ese resultado se cumple.

**Al agregar enlaces**, el hook comprueba archivos relativos con extensión contra el índice de Git y anclas de la misma página Markdown. Si el archivo de destino existe solo en tu carpeta de trabajo, preparalo también. Los enlaces web y las rutas absolutas de Mintlify quedan fuera de este control. La publicación valida el sitio completo.

## Qué pasa al apagar un módulo

Una organización deja de usar Formularios. Sus datos y permisos siguen guardados. Si vuelve a habilitarlo, recupera el acceso según los permisos de cada persona. La ruta de gestión de Plataforma puede seguir disponible para administrarlo.

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A{"¿Qué ruta se pidió?"}
  A -->|Organización| B["FeatureGate con acceso válido"]
  B --> C{"¿Está habilitado el módulo?"}
  C -->|No| D["404 · Módulo apagado"]
  C -->|Sí| E{"¿Tiene el permiso?"}
  A -->|Gestión de Plataforma| F["InstalledModuleRoute"]
  F --> G{"¿Está disponible la ruta global?"}
  G -->|No| H["404 · Ruta no disponible"]
  G -->|Sí, con acceso de Plataforma| E
  E -->|No| I["403 · Falta permiso"]
  E -->|Sí| J["Se ejecuta la acción"]
  style D fill:#fee2e2,stroke:#b91c1c,color:#7f1d1d
  style H fill:#fee2e2,stroke:#b91c1c,color:#7f1d1d
  style I fill:#fef3c7,stroke:#b45309,color:#78350f
  style J fill:#dcfce7,stroke:#15803d,color:#14532d
```

**Retirar un módulo** implica sacar su código, sus registros y sus tablas. Para que el resto compile, Formularios y WhatsApp intercambian información mediante interfaces del núcleo. Por ejemplo, si necesitás los datos de un formulario desde otro módulo, buscá primero el puerto compartido.

**Si copiás un bloque**, el aviso puede mencionar una parte intacta del mismo archivo. Al menos uno de los dos tramos debe tener un token en una línea que preparaste. Si el original está en otro archivo que quedó fuera del cambio, lo puede encontrar `DuplicateCodeTests` al revisar todo el código de producción.

## Cómo se consulta y se edita un rol

Para mostrar un rol alcanza con leer una proyección. Para editarlo hay que cargar la entidad con la versión que envió la pantalla. El servicio decide qué camino seguir.

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["RolesController traduce el pedido HTTP"] --> B{"¿Qué hace RoleService?"}
  B -->|Consultar| C["IRoleReader.FindByIdAsync proyecta una fila"]
  C --> D["El servicio devuelve los datos del rol"]
  B -->|Editar| E["Valida el pedido antes de abrir la transacción"]
  E -->|Pedido válido| F["IRoleRepository.GetByIdAsync carga la entidad y su versión"]
  F --> G["Si se cumplen las reglas, aplica el cambio y confirma"]
  G --> H["El servicio devuelve la versión nueva"]
  E -->|Pedido inválido| I["El controller devuelve ProblemDetails con code y traceId"]
  style D fill:#dbeafe,stroke:#2563eb,color:#1e3a8a
  style H fill:#dcfce7,stroke:#15803d,color:#14532d
  style I fill:#fee2e2,stroke:#b91c1c,color:#7f1d1d
```

Si cambiás solo la consulta de Roles, el arnés revisa las líneas que tocaste. Si ponés `IRoleRepository` en el constructor de `RolesController`, frena en esa línea. Conservá `IRoleService` en el controller y resolvé la escritura en `RoleService.UpdateAsync`.

## Cuándo se borra un archivo compartido

Una respuesta de formulario y un documento conservan el mismo adjunto. Si se borra la respuesta primero, el documento todavía necesita el archivo. El núcleo conserva una sola copia y registra los vínculos que siguen vigentes.

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Se quita un vínculo en la transacción"] --> B{"¿Queda el uso original u otro vínculo?"}
  B -->|Sí| C["Se conserva el archivo"]
  B -->|No| D["Se marca como liberado y se encola el borrado"]
  D --> E["Después del commit, el consumidor verifica la liberación"]
  E --> F["Borra el original, la miniatura si existe y el registro"]
  style C fill:#dbeafe,stroke:#2563eb,color:#1e3a8a
  style F fill:#dcfce7,stroke:#15803d,color:#14532d
```

El módulo guarda el `FileId`. Para descargar un archivo guardado, `OpenAsync` vuelve a comprobar el permiso y la identidad del archivo después de abrirlo. Si se perdió el acceso, cierra el flujo y devuelve 404. Una planilla generada al vuelo puede salir directamente con `ToFileResult` sin crear un registro permanente.

## Una página vacía puede tener resultados

Supongamos que una búsqueda devuelve **23 filas** y se muestran 10 por página.

| Página pedida | Filas que se devuelven | Total que debe ver la pantalla |
|---|---|---|
| 1 | 1 a 10 | 23 |
| 3 | 21 a 23 | 23 |
| 4 | Ninguna | 23 |

Para la cuarta página, `ToPagedResultAsync` conserva el total. Usar `PagedResult.Empty` daría cero y la persona perdería la referencia de las tres páginas disponibles. Si varias filas tienen el mismo nombre, una clave única como `MemberId` permite desempatar. En un historial por cursor alcanza con saber si quedan filas.

**Un código deshabilitado puede seguir apareciendo en la lista.** Si una moneda deja de estar habilitada, los registros históricos conservan el código y su nombre traducido. Al cargar un importe nuevo, Application verifica la habilitación con `ICurrencyCatalog`. Que el código tenga tres letras solo demuestra que cumple el formato.

## Cómo cambiar un mensaje en dos idiomas

Supongamos que una pantalla muestra cuántos caracteres admite una descripción. El largo se define en `TextLimits.Description`. Los textos reciben ese valor como argumento para que el mensaje acompañe cualquier cambio del límite.

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Editás el mensaje en español"] --> B{"¿La clave existe en inglés?"}
  B -->|Falta| C["Prepará la traducción"]
  B -->|Sí| D{"¿Ambos mensajes reciben los mismos argumentos?"}
  D -->|Falta uno| E["Corregí el argumento en el idioma que corresponda"]
  D -->|Sí| F["La clave pasa la comparación"]
  style C fill:#fee2e2,stroke:#b91c1c,color:#7f1d1d
  style E fill:#fee2e2,stroke:#b91c1c,color:#7f1d1d
  style F fill:#dcfce7,stroke:#15803d,color:#14532d
```

| Español | Inglés | Resultado |
|---|---|---|
| `Ingresá como máximo {MaxLength} caracteres.` | `Enter up to {MaxLength} characters.` | Pasa. El sistema completa el mismo dato en ambos idiomas. |
| `Ingresá como máximo {MaxLength} caracteres.` | `Enter up to 500 characters.` | Frena. El número quedó fijo y falta el argumento. |

**El texto que escribe la persona** se trata de otra forma. Una descripción puede conservar saltos de línea. Para un nombre, `CleanName` convierte varios espacios internos en uno. El validador de largo por sí solo conserva esos espacios.

**Cuando la persona da de baja su cuenta**, se anonimiza la identidad y se retiran la IP y el agente del navegador de las aceptaciones. Se conservan el documento aceptado, su versión y la fecha. El arnés puede detectar un borrado directo. Verificar que cada tabla tenga su política de retención y que los reintentos respeten el aislamiento requiere las pruebas de arquitectura e integración.

## Por qué importa el uso del teléfono

Una persona escribe **11 4321 5678** y elige Argentina. Si completa la ficha de una empresa, puede dejar un teléfono fijo. Si quiere ingresar con su celular, el sistema necesita un número móvil. Este ejemplo sale de las pruebas del parser.

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Argentina · 11 4321 5678"] --> B{"¿Para qué se pide?"}
  B -->|Contacto| C["Any · admite fijo"]
  B -->|Ingreso| D["Mobile · prueba con el 9"]
  C --> E["Fijo · +541143215678"]
  D --> F["Celular válido · +5491143215678"]
  style E fill:#dbeafe,stroke:#2563eb,color:#1e3a8a
  style F fill:#dcfce7,stroke:#15803d,color:#14532d
```

Por eso el arnés **avisa** si ve `PhoneNumber.Create(request.Phone)`. Si el texto lo escribió una persona, usá `IPhoneNumberParser` con el país y el uso. Si estás leyendo un valor ya normalizado, puede estar bien usar `Create` directamente.

| Entrada de ejemplo | Qué debe conservar el cambio |
|---|---|
| Correo `Ana.Ventas+web@EXAMPLE.COM` | `Email.Create` devuelve `ana.ventas+web@example.com`. Quitar el punto o el alias podría mezclar cuentas. |
| DNI `01.234.567` | Con el tipo de DNI habilitado, `TaxId.Create` conserva `01234567`. Para DNI comprueba el largo. Para CUIT y CUIL también controla prefijo y dígito verificador. |

En Empresas, guardar país, tipo y número en columnas separadas es válido. El punto a revisar es dónde se validó el documento antes de guardarlo.

## Una venta cerca de la medianoche

Imaginá que una venta se confirma el **27 de septiembre a las 23:30** en una zona con desplazamiento de tres horas al oeste de UTC. En la base ya es 28 de septiembre. ¿En qué día del reporte aparece la venta?

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Venta local · 27 de septiembre, 23:30"] --> B["Instante UTC · 28 de septiembre, 02:30"]
  B --> C{"¿Cómo se agrupa la venta?"}
  C -->|Fecha de la columna UTC| D["28 de septiembre · día equivocado"]
  C -->|Rango del día en la zona del reporte| E["27 de septiembre · día correcto"]
  style D fill:#fee2e2,stroke:#b91c1c,color:#7f1d1d
  style E fill:#dcfce7,stroke:#15803d,color:#14532d
```

Para ese reporte, pedí a `ITimeZoneService.GetDayRangeUtc` los límites del día 27 en la zona elegida. Incluí el inicio y dejá afuera el límite final. Así también funciona cuando cambia el horario de verano.

**Qué queda en el log.** Si falla el guardado, el código del error y la traza ayudan a encontrar el pedido. Evitá pasar el pedido completo, el correo o el mensaje de la excepción. Usá `OperationLog` para la operación y `ExceptionLog.Write` para registrar una excepción de forma saneada.

**Cómo se redondea.** Supongamos que el valor exacto es `2,205` y se necesitan dos decimales. Está justo a mitad de camino entre `2,20` y `2,21`.

| Qué se calcula | Regla para el empate | Resultado |
|---|---|---|
| Un importe con `Money.Round` | `AwayFromZero` elige el más alejado de cero | **2,21** |
| Una fórmula de Formularios | `ToEven` elige el que termina en cifra par | **2,20** |

El arnés puede detectar `decimal.Round(importe, 2)` sin modo explícito. La revisión del caso confirma qué regla corresponde y de dónde salen los decimales. Para un importe, consultá el catálogo de la moneda.

## Un ejemplo con dos copias

Imaginá que una persona puede enviar **dos solicitudes por ventana**. La siguiente secuencia usa un cupo ficticio. Las dos copias consultan el mismo contador, aunque el tráfico se reparta entre ellas.

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
sequenceDiagram
  autonumber
  participant P as Persona
  participant A as Copia A
  participant B as Copia B
  participant C as Cuota compartida
  P->>A: Primer pedido
  A->>C: Pedir un lugar
  C-->>A: Admitido · queda uno
  P->>B: Segundo pedido
  B->>C: Pedir un lugar
  C-->>B: Admitido · quedan cero
  P->>A: Tercer pedido
  A->>C: Pedir un lugar
  C-->>A: Cupo agotado
  A-->>P: 429 y plazo para reintentar
```

Con un contador por copia, A habría visto un solo pedido anterior y habría dejado pasar el tercero. Por eso el arnés frena `app.UseRateLimiter()`. En cambio, limitar cuántos archivos procesa una copia a la vez protege su memoria y es válido.

## De un error a un cambio aceptado

Un equipo necesita rescatar archivos que quedaron pendientes. Agrega un trabajo recurrente con un intervalo de dos minutos y el commit se frena. Para una revisión periódica, este cambio cumple el mínimo.

```diff
- public static string Cron => "*/2 * * * *";
+ public static string Cron => "*/5 * * * *";
```

¿Y si la persona necesita que el procesamiento empiece apenas sube el archivo? Encolá una señal al guardar. El trabajo por reloj queda como respaldo para recuperar pendientes.

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Se guarda el archivo"] --> B["Se encola la señal en la misma transacción"]
  B --> C["El consumidor reclama el pendiente"]
  C --> D["Archivo procesado"]
  E["Rescate periódico"] --> F{"¿Quedó un pendiente vencido?"}
  F -->|Sí| C
  F -->|No| G["Termina el rescate"]
```

El arnés detecta expresiones simples como `*/2` en el horario de un `IScheduledJob`. La [prueba de frecuencia](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/tests/ArquitecturaBaseMultitenant.ArchitectureTests/ScheduledJobFrequencyArchitectureTests.cs) comprueba también las combinaciones de minutos y horas.

## Cómo probar antes de confirmar

Desde la raíz de cada repositorio, prepará en Git las líneas que querés incluir. Estos comandos muestran el resultado sin crear un commit.

| Para qué | Back | Front |
|---|---|---|
| Revisar lo preparado | `node scripts/arneses/reglas/cambio.mjs` | `node scripts/reglas/cambio.mjs` |
| Revisar el último commit | `node scripts/arneses/reglas/cambio.mjs --ultimo` | `node scripts/reglas/cambio.mjs --ultimo` |
| Comparar desde un commit hasta HEAD | `node scripts/arneses/reglas/cambio.mjs --desde SHA` | `node scripts/reglas/cambio.mjs --desde SHA` |

Reemplazá `SHA` por el identificador del commit de base. Para generar un informe local de lo preparado en el back, ejecutá `node scripts/arneses/arnes.mjs reglas --detectar`.

El análisis estático usa Git y Node. Para ver también qué pruebas ejecutaría el hook, consultá la [selección de comportamiento](#cómo-ver-la-selección). Los flujos nuevos necesitan su prueba dirigida y la revisión de los permisos, los efectos y el costo de las consultas.

[Cómo se organizan las reglas](/architecture/arnes) · [Agregar un arnés](/guides/agregar-un-arnes) · [Tickets en paralelo y reservas](/operations/jira#antes-de-repartir-el-trabajo) · [Guía de comandos](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/scripts/arneses/README.md#flujo-de-un-ticket)
