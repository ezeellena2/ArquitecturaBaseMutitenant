# Centro de avisos y comunicaciones · programa de desarrollo

**Estado:** pendiente · Diseño y planificación de N1–N12. La [hoja de ruta](2026-09-27-plan-de-desarrollo.md) conserva el orden general. La [campana actual](../features/notificaciones.md) sigue siendo la referencia de lo implementado.

La propuesta permite que Plataforma informe a sus clientes por organización, que cada organización automatice trabajo interno y se comunique con sus clientes y que una persona controle lo que recibe. Un área futura aporta el hecho, la autorización y sus campos. El sistema común programa, elige destinos habilitados, registra cada resultado y explica lo ocurrido sin entregar acceso al recurso de origen.

| Necesito | Documento de trabajo |
|---|---|
| Ver cómo lo usa cada persona y quién controla cada opción | [Comunicaciones y pantallas](../features/notificaciones-comunicaciones.md) |
| Empezar los lienzos | [Texto para Diseño, mapa de pantallas y escenas](2026-12-15-notificaciones-diseno.md) |
| Integrar un área nueva, el Asistente o un sistema externo | [Orígenes e integraciones](../features/notificaciones-integracion.md) |
| Implementar con contratos consistentes | [API, registros y autoridades](2026-12-15-notificaciones-contratos.md) |
| Dimensionar réplicas y recuperar trabajo | [Entrega y recuperación](../features/notificaciones-entrega.md) |
| Comprobar el resultado | [Reglas, pruebas y condiciones de salida](2026-12-15-notificaciones-verificacion.md) |

## Decisiones y alcance

### Las cinco decisiones de la revisión

1. **Empaquetado.** Bandeja, novedades internas, preferencias y recordatorios propios en el núcleo. Automatizaciones, escalamientos, resúmenes y envío externo configurable de la organización en `notifications`, quitable y sujeto a [módulos y suscripciones](formularios/modulos-y-suscripciones.md). Recibir comunicaciones esenciales de Plataforma y retirar autorizaciones sigue disponible sin suscripción.
2. **Alcance.** Administración por organización al inicio. Probar por recurso el permiso de origen incluso al simular. El filtro de una empresa no demuestra la propiedad del dato. N8 propone la delegación empresarial como ampliación separada, solo para orígenes con autoridad de empresa comprobable.
3. **Recordatorios propios.** Personal y Organización independientes, por campana en N2. Sin textos libres ni correo personal arbitrario. El correo de N3 se limita al circuito de miembros elegibles.
4. **WhatsApp.** N3 cierra primero la entrega por correo. N7 incorpora el número propio de la organización, sus plantillas aprobadas y la conciliación del módulo, después de medir el consumo de E10. El número de Plataforma sigue reservado.
5. **Orden.** Después de E10 con almacenamiento y mensajería, y del catálogo comercial. Antes de Soporte y ARCA para que ambos puedan reutilizar el contrato. Sus casos de negocio pertenecen a sus propias etapas.

### Ampliaciones confirmadas

- Comunicaciones operativas, internas, comerciales y de servicio. Plataforma elige organizaciones por tema. Cada organización designa responsables autorizados y un canal institucional verificado.
- Para clientes se admiten cuentas vinculadas y contactos externos con autorización para esa organización, finalidad y canal. Las preferencias y la evidencia de retiro sobreviven a una importación repetida.
- Confirmación propia reforzada o aprobación independiente según riesgo. Plataforma fija mínimos y cada organización puede endurecerlos. Ninguna aprobación se hereda al ampliar el público.
- Catálogo extensible de campana, correo, WhatsApp, mensajes dentro de la app, push web y móvil, SMS, webhooks y chat. Plataforma habilita y cada organización configura lo suyo.
- Asistente e integraciones pueden consultar información autorizada, preparar borradores y disparar reglas aprobadas. Toda ampliación de audiencia vuelve a una persona. Los contactos, credenciales, mínimos y autorizaciones de terceros están fuera de ese mandato.

### Qué se propone para ejecutar

La división en doce entregas, nombres de pantallas, permisos, datos y rutas son de planificación. La confirmación visual corresponde al lienzo. En N8 la opción recomendada para delegar es limitar cada permiso a una empresa con autoridad propia. La alternativa es mantener solo administración de organización. Hasta validar la ampliación se conserva el alcance de N2. En N10, observar automáticamente un servidor externo exige extender expresamente el alcance interactivo de KAN-476 y aprobar la lectura. En N11 cada adaptador debe tener proveedor, entorno y receptor comprobables antes de activarse.

## Entregas y estado

| Etapa y comportamiento | Especificación | Tareas y textos para los chats | Estado |
|---|---|---|---|
| N1 · Bandeja e historial del núcleo | [Spec](formularios/n1-bandeja.md) | [Plan N1](2026-12-15-etapa-n1-bandeja.md) | Pendiente |
| N2 · Recordatorios y escalamientos | [Spec](formularios/n2-escalamientos.md) | [Plan N2](2026-12-15-etapa-n2-escalamientos.md) | Pendiente |
| N3 · Correo, resúmenes y diagnóstico | [Spec](formularios/n3-correo.md) | [Plan N3](2026-12-15-etapa-n3-correo.md) | Pendiente |
| N4 · Políticas, plantillas y aprobaciones | [Spec](formularios/n4-politicas.md) | [Plan N4](2026-12-15-etapa-n4-politicas.md) | Pendiente |
| N5 · Plataforma comunica a organizaciones | [Spec](formularios/n5-plataforma.md) | [Plan N5](2026-12-15-etapa-n5-plataforma.md) | Pendiente |
| N6 · Clientes, consentimientos y campañas | [Spec](formularios/n6-clientes.md) | [Plan N6](2026-12-15-etapa-n6-clientes.md) | Pendiente |
| N7 · WhatsApp y conversaciones | [Spec](formularios/n7-whatsapp.md) | [Plan N7](2026-12-15-etapa-n7-whatsapp.md) | Pendiente |
| N8 · Catálogo de eventos, empresas y secuencias | [Spec](formularios/n8-secuencias.md) | [Plan N8](2026-12-15-etapa-n8-secuencias.md) | Pendiente |
| N9 · Asistente y servidor MCP | [Spec](formularios/n9-asistente-mcp.md) | [Plan N9](2026-12-15-etapa-n9-asistente-mcp.md) | Pendiente |
| N10 · MCP saliente y bases externas | [Spec](formularios/n10-fuentes-externas.md) | [Plan N10](2026-12-15-etapa-n10-fuentes-externas.md) | Pendiente |
| N11 · Push, SMS, avisos internos, webhooks y chat | [Spec](formularios/n11-canales.md) | [Plan N11](2026-12-15-etapa-n11-canales.md) | Pendiente |
| N12 · Resultados, operación y cierre integral | [Spec](formularios/n12-operacion.md) | [Plan N12](2026-12-15-etapa-n12-operacion.md) | Pendiente |

**Primera salida, N1–N3.** Lucía envía una solicitud. Si sigue pendiente, el equipo autorizado recibe el escalamiento. La decisión se ve en la bandeja aun después de salir del resumen. Si la autorización cambia, el correo se suprime. Esta salida es útil sin campañas, sin WhatsApp y sin fuentes externas.

**Segunda salida, N4–N7.** Plataforma anuncia mantenimiento y constata cobertura. Delta envía una campaña autorizada a cuentas vinculadas y contactos externos. Se prueba la baja con el lote en curso y se concilia WhatsApp sin un envío paralelo.

**Tercera salida, N8–N12.** Un origen instalado publica un hecho, una secuencia aplica el calendario y una integración consulta o solicita un disparo autorizado. Un cambio de esquema externo bloquea esa observación. Un incidente de canal se puede contener sin frenar la identidad ni los demás canales.

## Preparación y dependencias reales

| Entrada | Qué tiene que quedar demostrado | Qué se puede adelantar |
|---|---|---|
| [E10-H](2026-12-12-etapa-10-almacenamiento-hibrido.md) | H01 clasifica cada dato. H02–H06 resuelven asignación, provisión, destino, contexto y barreras. H07 confirma trabajo y aceptación por identidad. H08–H09 demuestran traslado, restauración, bajas y compatibilidad. | Diseño, casos de prueba y contratos. No dar por existente una transacción que cruza bases. |
| [Mensajería M2](2026-12-15-etapa-10-mensajeria.md) | Confirmar por familia el transporte activo, presupuesto, orden, reanudación y topología de despliegue. El pase de archivos no prueba el pase de notificaciones. | Modelar identidad del efecto y simulación sin publicar mensajes. |
| Módulos y suscripciones | Catálogo, topes efectivos, baja, período de prueba y reactivación. | Mantener las funciones gratuitas separadas desde el primer diseño. |
| Formularios, WhatsApp y catálogos | El área ya declara la transición y la visibilidad. Acordar el único dueño de cada efecto existente. | Dibujar con un caso de aprobación conocido y datos ficticios. |
| Integraciones | KAN-341 para el borde propio. KAN-476 y [KAN-477](2026-12-07-bases-externas-por-tunel.md) para sus respectivos conectores. | Validar con dobles. La espera por un conector no habilita un atajo por SQL o HTTP ni bloquea las entregas internas. |

El orden de la tabla es una propuesta de ejecución. N11 puede trabajar con los contratos aprobados de N4, N6 y N8 mientras espera una certificación externa de N10. N12 muestra explícitamente la cobertura pendiente. Ninguna familia sin prueba se da por verificada.

## Cómo arrancar

1. Pasar a Multitenant · Diseño el [pedido con escenas](2026-12-15-notificaciones-diseno.md#texto-para-diseño). Revisar con el usuario la tanda correspondiente antes de programar. Registrar tableros y recorridos definitivos.
2. Abrir el texto **Contrato** del [plan N1](2026-12-15-etapa-n1-bandeja.md). Confirmar K0 contra el código del momento y cerrar K1. Los desvíos de producto vuelven al usuario. Los técnicos se anotan en el plan.
3. Con el contrato generado, usar los textos **Back** y **Front** de esa etapa en paralelo. El conductor reúne la revisión, los arreglos y el cierre. Verificar sobre el corte y repetir la secuencia para la siguiente.
4. Al cerrar, pasar conducta y pruebas a la ficha y al manual. Retirar cada plan y reemplazar sus vínculos por las fuentes vigentes. Conservar los indicadores de Código listo y Verificada por separado. Al final del bloque, revisión de arquitectura y recorrido integral con el usuario.
