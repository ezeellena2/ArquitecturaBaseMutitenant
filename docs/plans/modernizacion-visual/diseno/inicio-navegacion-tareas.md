# Inicio, navegación y tareas de Plataforma · Diseño V2E

_Fecha de origen · 2026-12-16_

**Estado:** insumo · se retira cuando las decisiones visuales estén en las fichas y en el Estudio y cada verificación pendiente quede en su etapa.

[Modernización progresiva](../plan-maestro.md#v2e-aprobada) · Aprobación visual del 16/12/2026 en ambas vistas y cuatro marcas. Se mantienen los lienzos anteriores, la decisión 319 y los permisos vigentes. El [Estudio](https://github.com/ezeellena2/ArquitecturaBaseMutitenantFront/blob/4450d660208f937431595bf527df68b693c39075/docs/design/estudio/V2E-Inicio/README.md) incluye 24 vistas principales y 104 situaciones independientes en Genérico, Nexobyte, Tower Travel y Del Sud. Cada caso tiene escritorio y celular. Los pasos son estados de diseño y destinos de referencia. No representan 24 rutas nuevas.

## Alcance y fuentes

| Grupo | Fuentes del inventario | Contraste |
|---|---|---|
| 01–05 | `Inicio-Org` y `Inicio-Miembro`, ambos tamaños | [Inicio](../../../features/inicio.md), [ADR 0040](../../../decisions/0040-para-resolver.md), `BusinessHomePage`, V2A y V2B. |
| 06–12 | `M-Mas-Plat` y fuentes de Inicio | `MorePage`, `PlatformHomePage`, `PlatformToResolve`, el registro de módulos y los antecedentes de Asistente. La gestión de las conversaciones queda fuera de esta decisión. |
| 13–16 | `Error-Org` y `Avisos`, ambos tamaños | Estados de interfaz, [concurrencia](../../../rules/concurrencia.md), [errores](../../../rules/result-y-errores.md) y V2C. Campana y notificaciones conservan su recorrido propio. |
| 17–24 | `T22R-Tareas` y `T22R-Horario`, ambos tamaños | [Decisión 319](../../traspasos/22/spec.md#diseño-aprobado-del-traspaso-22) y [contrato previsto de E10](../../despliegue/10-contrato/plan.md#tareas-configurables-de-plataforma). |

Se contabilizan trece fuentes, incluidos los pares y el tablero de Más sin equivalente propio de escritorio. Los antecedentes auxiliares siguen en su familia. Cuando no existe un original exacto se muestra el antecedente de la tarea. El visor usa ejemplos ficticios y no realiza solicitudes. Los recorridos `v2e-escritorio` y `v2e-telefono` tienen 128 pasos cada uno. Las parejas y sus identificadores se detallan en el índice del Estudio.

## Lectura de cada paso

La columna Casos identifica el orden de las situaciones independientes en la guía y el PDF adicional. En ambos PDF las cuatro páginas de cada entrada siguen el orden de marcas indicado al inicio.

| Paso | Pantalla | Criterio visual | Casos |
|---|---|---|---|
| 01 | Inicio de Organización | Contrastá los totales de escritorio con los pendientes en los atajos del celular. La página despublicada va primero. | 01 Al día · 02 Cargando el inicio · 03 Falló la lectura · 04 Solo consulta de usuarios · 05 Sin módulos opcionales |
| 02 | Para resolver | Doce invitaciones vencidas. Se anticipan diez y el enlace conserva el filtro de vencidas en Usuarios. | 06 Solo vencidas · 07 Dos grupos con fechas · 08 Sin fecha al final · 09 Se revocó el permiso · 10 Página en borrador |
| 03 | Pendientes de módulos | Revisá avisos de WhatsApp y aprobaciones de Formularios. Cada destino exige módulo y permiso vigentes. | 11 Solo WhatsApp · 12 Solo Formularios · 13 Falta el medio de pago · 14 Difusión pendiente |
| 04 | Tus empresas | Sin permiso asignado de Organización, cada empresa muestra su alcance. En Sur no se permite contar miembros. | 15 Sin empresas disponibles · 16 Permiso proyectado · 17 Nombre largo · 18 Sin permiso de miembros |
| 05 | Administrar una empresa | La invitación vencida se resuelve en Norte. La otra empresa conserva el acceso limitado. | 19 Norte y su equipo · 20 Invitación en Norte · 21 Acceso retirado · 22 Otra empresa |
| 06 | Administración y Más | Compará el menú lateral con Más en el celular. Los destinos llevan a los circuitos ya aprobados. | 23 Menú reducido · 24 Cuenta de Organización · 25 Cerrar sesión · 26 Menú sin módulos |
| 07 | Cambiar de acceso | Elegí un contexto. No se combinan los datos de Organización con los personales. | 27 Acceso personal · 28 Otra organización · 29 Cambio cancelado · 30 Organización no disponible |
| 08 | Inicio con Asistente | El escritorio combina Inicio y Asistente cuando está habilitado. En celular se mantiene el inicio clásico con acceso separado. | 31 Sin Asistente · 32 Abrir el Asistente · 33 Asistente no disponible |
| 09 | Inicio de Plataforma | Dos fuentes de trabajo independientes para un operador exclusivo. En celular también se accede a ellas desde Inicio. | 34 Sin pendientes · 35 Sin permisos para las fuentes · 36 Referencia móvil vigente · 37 Cargando Plataforma |
| 10 | Organizaciones pendientes | Diferenciá el enlace a una ficha del listado filtrado por estado de aprobación. | 38 Solo organizaciones · 39 Ficha de organización · 40 Listado filtrado · 41 Falló Organizaciones |
| 11 | Recuperaciones pendientes | Abrí los pedidos en V2D. No hay aprobación directa desde Inicio ni datos de los métodos de acceso. | 42 Solo recuperaciones · 43 Pendientes de revisión · 44 Falló Recuperaciones |
| 12 | Administración de Plataforma | Recorré Gestión y Administración. El operador tiene permisos individuales y no cambia a un perfil personal. | 45 Operador limitado · 46 Panel técnico · 47 Cuenta de operador · 48 Salir de Plataforma |
| 13 | Acceso restringido | Acceso denegado sin revelar datos del destino. La salida vuelve a una sección disponible. | 49 Acceso denegado en un panel · 50 Perdió edición · 51 Perdió lectura · 52 Módulo no disponible |
| 14 | Página no encontrada | Un recurso ajeno y uno inexistente tienen la misma respuesta visual. Sin pista del propietario. | 53 Volver al listado · 54 Enlace vencido · 55 Error del servicio |
| 15 | Cambio simultáneo | Conservá el borrador y revisá la versión actual antes de volver a editar. Sin sobreescritura automática. | 56 Revisar versiones · 57 Conservar edición · 58 Descartar cambios · 59 Guardado confirmado |
| 16 | Interrupciones y avisos | Comprobá la salida al perder conexión. Diferenciá problemas de lectura y escrituras sin respuesta. | 60 Límite de solicitudes · 61 Reconexión · 62 Guardado sin respuesta · 63 Campo inválido · 64 Guardando |
| 17 | Tareas configurables | En Configuración de Plataforma se muestran solo las tareas registradas. El panel técnico sigue siendo de consulta. | 65 Solo consulta · 66 Sin tareas configurables · 67 Sin resultados · 68 Datos largos · 69 Cargando tareas · 70 Error recuperable · 71 Sin permiso · 72 Límite de solicitudes |
| 18 | Programación automática | Revisá frecuencia, zona, última y próxima ejecución. Guardar la política no ejecuta la tarea. | 73 Frecuencia no permitida · 74 Hora repetida · 75 Hora inexistente · 76 Horario diario · 77 Permiso de administración · 78 Solo lectura · 79 Conflicto de versiones · 80 Revisar política · 81 Política guardada |
| 19 | Ejecución manual | El modo manual no tiene próximo turno. Ejecutar ahora tiene su propio permiso y confirmación. | 82 Permiso de ejecución · 83 Motivo obligatorio · 84 Manual guardado · 85 Guardando política |
| 20 | Tarea desactivada | Sin próximos turnos ni disparos manuales. Solo es posible en tareas que admiten este modo. | 86 Desactivación guardada · 87 Tarea obligatoria · 88 Volver a automático |
| 21 | Confirmar ejecución | Revisá tarea, solicitante y motivo antes de aceptar. La programación se conserva. | 89 Sin motivo · 90 Enviando solicitud · 91 Sin ejecutar · 92 Política desactualizada |
| 22 | Solicitud aceptada | La ejecución 481 ya tiene identificador. Aceptada no equivale a completada. | 93 En curso · 94 Turno coincidente · 95 Ejecución completada · 96 Ejecución fallida |
| 23 | Historial de ejecuciones | Seguí la ejecución 481 por origen, estado y hora. Compará detalle, paginación y primera ejecución. | 97 Sin ejecuciones · 98 Página anterior · 99 Detalle del turno · 100 Historial no disponible |
| 24 | Resultado incierto | Consultá el estado de la misma ejecución antes de cualquier nueva acción. Sin repetir el efecto. | 101 Consultando estado · 102 Solicitud sin respuesta · 103 Resultado recuperado · 104 Error al consultar |

## Organización y empresa

- **01–03.** La vista depende de los permisos asignados en Organización. El permiso efectivo de lectura de usuarios, roles, empresas, configuración o auditoría autoriza su respectiva tarjeta. Página pública requiere gestión. Las tarjetas de los módulos dependen del registro, la habilitación y sus propios permisos. En escritorio se muestran datos del área. En celular el número del atajo expresa trabajo pendiente. Con 28 usuarios, una baja y una invitación vencida, el atajo indica 2.
- Leer los grupos de pendientes con su total real. Previsualizar hasta diez del grupo, con acceso al resto filtrado. Una página despublicada va antes de los casos ordinarios. Entre estos, primero el más antiguo y al final el que no tiene fecha. Abrir el destino y volver sin descartar nada. Al resolver se actualiza la próxima lectura. Si se revoca un permiso deben desaparecer grupo, enlace, total y previsualización asociada.
- En Usuarios distinguir `users.invite` de `users.manage`. Dirigir vencidas al listado filtrado y bajas a la ficha. Dominio sin verificar requiere `settings.manage`. Borrador y despublicación requieren `publicpage.manage`. El aviso de medio de pago abre Números. Difusiones y aprobaciones se gestionan en su módulo. La ausencia de un módulo no afecta a los demás.
- **04–05.** Sin permisos asignados de Organización mostrar solo empresas con acceso y roles propios. Un permiso proyectado no cambia esta selección. El total de miembros exige `company.members.read`. Para renovar una invitación vencida limitada a Norte exigir `company.members.manage` allí. La muestra compara Sur sin gestión. No presentar un cero cuando el dato se omite por permiso.

## Navegación y operador

- **06–08.** En escritorio contrastar el menú lateral y el de la cuenta con Más en celular. Adaptar grupos y barra a lo disponible, omitir grupos vacíos y no repetir destinos. Al elegir otro acceso, limpiar los datos visibles del contexto previo. Cancelar conserva el anterior. En el prototipo el cambio es una escena local. Los destinos fuera de la tanda solo indican adónde se iría.
- El Asistente integrado depende de su habilitación y permisos. Su ausencia deja Inicio operativo. En celular, conservar el acceso separado. La respuesta de muestra no acredita ninguna ejecución ni agrega privilegios. No trasladar información de una organización a otra.
- **09–12.** El operador de Plataforma es exclusivo y recibe permisos individuales. Leer altas con `platform.tenants.read` y recuperaciones con `platform.recoveries.manage`. Una fuente fallida no se representa como vacía. Verificar cada combinación de ambas autorizaciones. Para una organización, abrir su ficha de Plataforma o el listado de pendientes. Para recuperaciones, continuar en V2D sin decidir desde Inicio. No entrar en una organización como miembro.
- **Mejora aprobada, pendiente de implementar.** El front actual en teléfono usa el encabezado de Inicio de Plataforma. En escritorio el contenido se integra mediante `ModuleHome`. Se aprobó un acceso a Inicio y los pendientes autorizados también en teléfono, sin cambiar la autorización de las consultas. El caso de referencia de 09 permite contrastarlo. Validar la composición de la barra de navegación con cada módulo antes de implementar. El botón de Tareas en Administración representa la entrada por Configuración prevista por E10.

## Fallas y recuperación

- **13–14.** Separar denegación conocida de recurso ausente. Un identificador ajeno recibe el mismo tratamiento que uno inexistente. No exponer nombre, existencia, datos ni vínculos de otra organización. Si se pierde solo la edición, conservar la lectura autorizada. Si se pierde la lectura, retirar el contenido anterior. Distinguir el error de un panel del fallo de la página.
- **15–16.** Ante conflicto conservar el borrador y permitir comparar la versión recibida. Cancelar una salida no descarta la edición. Confirmar el descarte sí. Ante un fallo de lectura permitir reintentar. En una escritura sin respuesta consultar el estado antes de repetir. Respetar la espera del servidor ante cuota y marcar los errores junto al campo. Los controles del visor representan casos independientes y no conservan cambios entre ellos.

## Tareas y ejecuciones

- **17.** Mostrar solo el registro configurable de Plataforma. Mantener el panel técnico en consulta. Excluir invocación arbitraria, parámetros libres y horarios propios de organizaciones. Las obligaciones de seguridad, retención, recuperación y conciliación no se desactivan. Las tareas, frecuencias y fechas son ilustrativas. El registro efectivo determina las alternativas válidas.
- **18–20.** Separar consulta, administración y ejecución. Contrastar un operador con lectura, uno con lectura y administración y otro con lectura y ejecución. Una política incluye versión, motivo, modo, frecuencia y zona cuando correspondan. El ejemplo automático usa Buenos Aires. Los casos de Madrid prueban hora repetida una sola vez y hora inexistente al primer instante válido posterior. Guardar programa el próximo vencimiento y respeta lo ya aceptado. Manual no tiene vencimiento automático. Desactivado bloquea el disparo. Ante conflicto comparar el borrador con la política vigente.
- **21–22.** Confirmación específica con motivo y solicitante. El contrato exige versión e idempotencia. Una aceptación devuelve una referencia consultable. Dos réplicas o la coincidencia con un turno automático no deben iniciar otra ejecución de la misma ocurrencia y destino.
- **23–24.** Ordenar el historial por fecha e identificador, paginar y mostrar solo el motivo seguro y el origen permitido. No exponer datos privados de organizaciones. Diferenciar falla confirmada, solicitud sin respuesta y efecto incierto. Recuperar la identidad original, consultar el resultado y conciliar antes de cualquier nuevo efecto. No agregar sondeo periódico al visor.

## Revisión visual y límites

Usar V1E para contraste, densidad, zonas táctiles y edición. Revisar 1440 × 900 y 390 × 844. Probar también 768 y 320 de ancho, textos largos, hojas, teclado, foco, scroll interno y retorno al contexto. La guía local relaciona cada pantalla y situación con su página. Los PDF muestran el primer encuadre y el visor permite desplazarse.

Quedan para implementación las pruebas de autorización en servidor, aislamiento, cambio real de acceso, lectores de pantalla, traducciones, consulta paginada, conectividad, concurrencia, horario civil, idempotencia y recuperación entre réplicas. La aprobación visual de V2E mantiene pendiente la implementación y la verificación contractual de E10.
