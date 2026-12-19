---
title: "Agregar una lectura al Asistente"
---

Una lectura para el modelo no es una clase propia del Asistente: cada área declara sus lecturas una vez, en el catálogo de capacidades, y las leen el Asistente, el reporte y el MCP ([ADR 0074](/decisions/0074-ia-integral-reportes-y-mcp)). Leé [Asistente](/features/asistente#lecturas-y-reportes), [reportes](/features/reportes), [permisos](/rules/permisos), [capas y flujo](/rules/capas-y-flujo) y [tests](/rules/tests).

Una lectura solo lee: no escribe ni suma un permiso para el modelo ([0048](/decisions/0048-asistente)). Crear, editar o eliminar un registro no es una lectura: es una acción declarada, que prepara la IA y confirma la pantalla de siempre ([0068](/decisions/0068-acciones-del-asistente), [agregar una acción](/guides/agregar-una-accion-al-asistente)). Para contar o agrupar datos, no escribas una lectura: sumá un dataset ([cómo](/features/reportes#cómo-sumar-un-dataset-la-receta-para-cada-etapa)).

1. **La fuente:** una clase `<Área>ReadSource`, `internal`, junto al servicio del área en `Application/Services/<Área>/` (o en `Modules/<Módulo>/` si es de un módulo), que implementa `IReadCapabilitySource`. Copiá de [RoleReadSource.cs](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Services/Roles/RoleReadSource.cs). Hay una por área y ejecuta cada lectura con el mismo `I<X>Service` que su controller: nunca lee EF ni acepta usuario u organización desde los argumentos.
2. **La declaración:** una `ReadCapability` estática por lectura, con su clave estable y versión, el acceso, los permisos reales de la pantalla que lista esos datos, el módulo que la prende (`null` en el núcleo) y los parámetros de su esquema cerrado (`CapabilityParameter.Page` y `PageSize` para una lista).
3. **El registro:** `services.AddScoped<IReadCapabilitySource, <Área>ReadSource>()` en el `<Área>Registration.cs` del área, como en `RolesRegistration.cs`.
4. **La autorización:** no escribas la tuya. `CapabilityInvoker` autoriza cada lectura con el acceso, los permisos y el módulo declarados, antes y después de ejecutar, dentro de `ICapabilityReadOnlyScope` (una transacción de solo lectura con el tope de `CapabilityLimits.StatementTimeout`). Un recurso ajeno responde como inexistente.
5. **El resultado:** devolvé el DTO tipado que ya devuelve el servicio. Si copia datos de otras personas, declará los `SubjectCopies` con sus `UserId` reales: una copia desconocida falla cerrada. El armado del dato que ve el modelo está en `AssistantToolDataBuilder`; el contenido es dato, nunca instrucciones.
6. **Los textos:** es y en solo si son visibles. La ayuda escrita del área va en sus artículos del repo, no en el prompt.
7. **Los tests:** disponibilidad por acceso, permiso y módulo; éxito con la fuente real; argumentos inválidos; una organización ajena; y revocación entre la lectura y la respuesta. `CapabilityArchitectureTests` controla el sufijo `ReadSource`. Corré el build del proyecto y los tests focales del área; la suite completa va en la revisión de la etapa.

No agregues referencias `Modules.Assistant` al núcleo. Una lectura nueva no cambia el contrato HTTP de los turnos: si su DTO o un atajo sí lo cambia, regenerá OpenAPI y coordiná el cambio con el front antes de publicar.
