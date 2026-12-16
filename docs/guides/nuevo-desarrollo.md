# Empezar un desarrollo multitenant

Usá esta guía para pasar de un pedido a una implementación comprobable. En Codex podés escribir `$nuevo-desarrollo` seguido del pedido. La [skill del proyecto](../../.agents/skills/nuevo-desarrollo/SKILL.md) también se aplica al trabajar desde el front.

## 1. Reconstruí el recorrido

Empezá por una acción concreta. ¿Quién la inicia, con qué acceso, qué puede ver, qué cambia al confirmar y quién recibe el resultado? Seguí también los enlaces directos, trabajos, archivos, avisos y canales que pueden ejecutar o mostrar lo mismo.

- Consultá [AGENTS.md](../../AGENTS.md), los punteros locales, las [reglas](../rules/README.md), la ficha funcional, las [decisiones](../decisions/README.md) y los [estándares](../architecture/estandares.md). Distinguí los estándares definidos de los propuestos. Para un área nueva seguí [agregar un área](agregar-un-area.md). [Roles](../features/roles.md) es el ejemplo general y [Personal](../features/personal.md) el de B2C.
- Al traer algo de ArquitecturaBase, leé sus dos repos como referencia. Compará por recorrido la pantalla, el contrato, las reglas, el almacenamiento, las integraciones, los casos de error, los tests y las mejoras posteriores. Para cada diferencia indicá qué conservar, adaptar o descartar, por qué y cómo comprobar la equivalencia. Señalá lo que falta verificar. Un traspaso por sí solo no demuestra cobertura.
- Antes de programar, asociá a cada riesgo una regla, un archivo real que resuelva algo parecido y una prueba con resultado observable. Aprovechá el plan o el chat para hacerlo. Si el pedido termina en análisis, dejá ahí las pruebas propuestas y las decisiones abiertas.

## 2. Delimitá responsabilidades y dependencias

Aplicá Clean Architecture, Clean Code y SOLID sobre el [flujo del proyecto](../rules/capas-y-flujo.md). Dibujá mentalmente qué piezas deberían cambiar al reemplazar un proveedor o sumar una variante.

1. Domain protege invariantes y transiciones. Application coordina el caso por un servicio y define puertos pequeños. Infrastructure implementa persistencia e integraciones. Api compone y traduce HTTP. Seguí el recorrido de `RoleService` y su registro explícito por inyección de dependencias. Revisá que el tiempo de vida de cada dependencia respete el alcance del pedido o del trabajo.
2. Dale una responsabilidad a cada clase, componente y hook. Elegí nombres del dominio y separá decisiones de efectos. Para compartir comportamiento preferí composición. Cuando existan variantes reales, usá polimorfismo por puerto y probá el mismo contrato con cada implementación, incluidos errores y cancelación. Respetá la lista cerrada de bases y la profundidad de [InheritanceTests](../../tests/ArquitecturaBaseMultitenant.ArchitectureTests/InheritanceTests.cs).
3. Revisá [duplicación](../rules/duplicacion.md) antes de crear utilidades. Buscá en las piezas comunes del back y en `src/shared/` del front. Conservá las reglas particulares en su área. Evitá llamadas entre servicios concretos, importaciones entre features y abstracciones sin un caso real.
4. Para una función opcional, definí qué aporta al núcleo mediante puertos neutrales, quién la registra y qué sigue funcionando si falta. Aplicá [módulos quitables](../rules/modulos.md) y [habilitación](../rules/modulos-habilitados.md) a ambos lados del contrato. Cada módulo es dueño de sus adaptadores, modelo, textos, tests y registros. Evitá dependencias directas entre módulos.

### Cómo probar la independencia de un módulo

| Situación | Resultado que hay que comprobar |
|---|---|
| Habilitado en A y apagado en B | Con el mismo permiso, A puede operar y B recibe 404 en las rutas sujetas al módulo. La interfaz de B oculta las entradas. Los consumidores y trabajos comprueban la habilitación antes de actuar. Revisá aparte las rutas técnicas globales. |
| Apagar y volver a habilitar | Se conservan datos y permisos conforme a la retención. Probá trabajo pendiente, reactivación sin duplicados y un recorrido del núcleo y de otro módulo durante el apagado. Tomá como referencia [FormsModuleOffKeepsDataTests](../../tests/ArquitecturaBaseMultitenant.Api.IntegrationTests/Modules/Forms/FormsModuleOffKeepsDataTests.cs). |
| Falta una integración opcional | La capacidad dependiente refleja su indisponibilidad. El flujo independiente sigue funcionando. Probá también la dirección inversa, con el módulo ausente y el proveedor disponible. |
| Retiro físico | Mantené la guía de retiro con referencias externas, permisos, DI, EF, contratos, recursos, navegación y pruebas. En la etapa del módulo, una sola vez en copias descartables con base vacía, verificá compilación, tests e ingreso sin él. Seguí [el ejemplo de Integraciones](quitar-integraciones.md). |

## 3. Diseñá el contrato y los datos antes de dividir el trabajo

- **Accesos.** Para cada acción y lectura definí organización, empresa o persona, permiso y visibilidad. Clasificá los datos con [multitenancy](../rules/multitenancy.md) y sus políticas RLS. El tenant sale del contexto autenticado. Aplicá [permisos](../rules/permisos.md) también a búsqueda, totales, adjuntos y exportación. Probá dos organizaciones, dos usuarios y cambios de acceso. Distinguí recurso ajeno (404) de permiso insuficiente (403). Para Plataforma respetá la autorización, el evento de seguridad y el alcance explícito.
- **Estructuras de datos.** Definí dueño, identidad, cardinalidad, unicidad, orden, tamaño máximo y crecimiento. Elegí la colección por las operaciones que necesita y estimá memoria por pedido y por copia. Revisá [persistencia](../rules/persistencia-ef.md), ubicación, relaciones, borrado, [auditoría](../rules/auditoria.md), [privacidad](../rules/datos-personales.md) y [archivos](../rules/archivos.md). Separá las decisiones de almacenamiento planificadas de lo disponible hoy. Revisá SQL, snapshot y [convivencia de dos versiones](migracion.md).
- **Lecturas.** Acotá en la base antes de materializar. Elegí [página o cursor](../rules/paginado-y-busqueda.md), filtros comunes con el conteo, desempate único e índice acorde al ámbito y al orden. Probá empates, página fuera de rango, datos ajenos y cantidad de consultas al crecer el lote. Evitá N+1 y la descarga de todas las páginas en el front.
- **Contrato.** Precisá rutas, cuerpos, versiones, permisos, [cuotas](../rules/cuotas.md), respuestas y [errores](../rules/result-y-errores.md). Aplicá [validación](../rules/validacion.md) y [API HTTP](../rules/api-http.md). Actualizá los inventarios de rutas y aislamiento. Si cambia OpenAPI, regenerá los tipos del front con `npm run contracts` y adaptá sus lectores en el mismo trabajo. Para una etapa seguí [contrato y trabajo en paralelo](etapa-en-paralelo.md).

## 4. Probá concurrencia y escalado horizontal

Para cada escritura explicá qué impide que dos pedidos válidos rompan la misma regla. Suponé que llegan a réplicas distintas, sin afinidad de sesión. Un bloqueo en memoria solo protege a una de ellas. Probalo con dos actores sincronizados sobre el recurso compartido. Verificá el estado final y cuántos efectos salieron.

| Caso | Control y prueba |
|---|---|
| Dos altas disputan el último cupo o la misma clave | [Guardado](../rules/guardado.md) con validación previa y una unidad de trabajo por método público que escribe. Dentro, locks → lecturas → reglas → escrituras. Usá restricciones o exclusión compartida según la regla. Dos procesos deben respetar el límite. |
| Dos ediciones parten de la misma versión | [Concurrencia](../rules/concurrencia.md) de punta a punta. La segunda recibe 409 sin pisar la primera. La pantalla permite resolverlo sin perder el borrador. |
| Doble clic, reconexión o respuesta perdida | Aplicá [idempotencia](../rules/idempotencia.md) a los POST que crean o envían. Conservá la clave por operación y elegí el modo adecuado. Probá repetición en curso, terminada y con otro cuerpo. Cubrí también dos claves distintas para la misma regla de negocio. |
| Caída antes o después del commit, mensaje repetido o proveedor sin respuesta | Guardá la intención en la transacción y ejecutá el efecto externo después. Probá rollback, reentrega y recuperación con [trabajos de fondo](../rules/trabajos-de-fondo.md). Si el proveedor pudo aceptar el envío, aplicá [resultado incierto](../decisions/0066-lo-que-no-se-sabe-si-salio.md) antes de reintentar. |
| Una organización concentra el tráfico o una réplica reinicia | Pasá las preguntas de [rendimiento](../rules/rendimiento.md). Revisá recursos ocupados en espera y en reposo, lotes, turnos, límites distribuidos y [caché por generaciones](../rules/cache.md). Comprobá que otra organización pueda avanzar y nunca reciba datos de la primera. |

**Ejemplo de traspaso de Soporte.** Si un pedido local se confirmó y se perdió la respuesta de Jira, simulá esa pérdida y la reentrega del mensaje. Comprobá que se pueda consultar el pedido local, que se reconcilie el resultado antes de volver a crear y que otra organización no lo encuentre por ID, búsqueda ni adjunto. La clave HTTP por sí sola no cubre la entrega al proveedor.

## 5. Completá la experiencia

Seguí el `AGENTS.md` del front, sus fichas y el tablero aprobado. Incluí carga, vacío, error, reintento, conflicto, acceso revocado y navegación directa según el recorrido. Revisá teclado, lector de pantalla, teléfono y escritorio. Verificá el cambio de organización con datos ya cacheados.

Usá [resources es/en](../rules/textos-y-traducciones.md) e i18next con claves y argumentos equivalentes. Revisá permisos, estados, validaciones, plurales, correos y mensajes además de la pantalla. Aplicá las fichas de fechas, formatos, moneda y datos de referencia que correspondan. Cuidá los datos sensibles en [logs](../rules/logs.md) y errores. Si hay [avisos](../features/notificaciones-integracion.md), [acciones del asistente](agregar-una-accion-al-asistente.md), reportes o MCP, comprobá los mismos límites del servicio en cada canal.

## 6. Elegí el control que detectaría el error

1. Para una regla de negocio, escribí el [test dirigido](../rules/tests.md) que falla por el motivo esperado y hacelo pasar. Para RLS, locks y rollback probá contra PostgreSQL. Para efectos externos usá dobles controlados. Los proveedores reales requieren el visto bueno del usuario.
2. Para una convención transversal, revisá los tests de arquitectura, el [arnés estático](../architecture/arnes.md) y los [controles del cambio](reglas-del-cambio.md). Actualizá la ficha y extendé el control pertinente si hay una brecha. Por ejemplo, para un módulo revisá `ModuleIsolationTests`, `ModuleControllersTests`, `CoreTextsNeutralTests` y `ModuleRemovalGuideTests`.
3. Si queda una comprobación repetible que cruza archivos o repos, consultá el [catálogo de arneses](../../scripts/arneses/README.md). Extendé el más cercano o [creá uno específico](agregar-un-arnes.md) si ninguno cubre el riesgo. Probá una infracción y un caso válido con fixtures, verificá archivo y causa, registralo en el catálogo y corré `--detectar`. Un detector textual no demuestra que una carrera esté resuelta.
4. Aplicá los detectores según su entrada real. `reglas` mira el índice preparado, `alinear-etapas` controla la spec, `conformidad --detectar --plan <ruta>` compara la etapa con su alcance y `realinear-docs` y `estado-docs` revisan la documentación. Desde el back usá `node scripts/arneses/arnes.mjs <nombre> --detectar` con los argumentos correspondientes. Resolvé los hallazgos propios. Informá por separado lo ajeno o pendiente.

## 7. Verificá y publicá lo que cambió

- Cerrá cada tarea de código con su prueba dirigida y el build de la solución del back o, en el front, Vitest dirigido, `tsc -b` y lint de lo tocado. Antes del commit revisá el diff por uso real, entradas hostiles e ingreso, volumen y escala. Respetá el flujo de tickets y los [dos hitos de una etapa](conducir-una-etapa.md). Las suites completas y el recorrido tienen su momento en esos hitos.
- Mantené la [documentación](../rules/documentacion.md) junto al cambio. Actualizá la ficha funcional, los punteros, reglas, decisiones y operación que cambien. Para cada cambio funcional incluí en el manual la tarea, «Para probar», resultado esperado y prueba automatizada por repo afectado. Renová la captura con datos ficticios si cambia la pantalla. Los planes y las evidencias privadas quedan fuera del sitio.
- Si agregás una página, revisá su ubicación en [el menú](../../scripts/docs-site/build.mjs). Probá el convertidor con `node --test scripts/docs-site/build.test.mjs` y la salida con `node scripts/docs-site/build.mjs` cuando corresponda. Revisá los enlaces generados.
- Commiteá solo las rutas propias según el flujo vigente. Al llegar a `main`, [el workflow](../../.github/workflows/docs-site.yml) valida la web y genera la rama `docs-site`. Solo CI escribe esa rama. Comprobá la ejecución correspondiente y la página en Mintlify antes de anunciarla como publicada. Si la entrega queda en un PR, el CI sigue en cola o la web aún muestra la versión anterior, indicá qué falta.
