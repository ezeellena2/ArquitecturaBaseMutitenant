---
title: "Módulos · operación e integración"
sidebarTitle: "Operación e integración"
icon: "wrench"
description: "Cómo se contrata, se corta y se prueba un módulo."
---

<Tip>¿Querés usar o probar esta función? [Ver el manual](/manual/plataforma/modulos) · [Recorridos de QA](/manual/pruebas/index)</Tip>

**Alcance previsto.** Guía técnica de la [contratación de módulos](/features/modulos-y-suscripciones) para desarrollo y validación. Las garantías de esta página todavía se deben demostrar. La [spec](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/modulos-y-suscripciones/spec.md) y su [matriz de canales](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/modulos-y-suscripciones/spec-parte-canales.md) definen contrato y acceso.

## Añadir un módulo

1. Declarar clave estable, nombre y descripción en es y en, accesos, ubicación de cada dato y comportamiento sin filas. Registrar el contribuyente de catálogo: con eso aparece en Plataforma como «No se ofrece». El módulo decide qué hace un usuario autorizado y el núcleo calcula si hay un derecho de uso. Lo mínimo para venderlo son [cuatro puntos](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/modulos-y-suscripciones/spec.md#qué-trae-un-módulo-para-poder-venderse).
2. Definir permisos y contribuciones de límites. Incluir tipo, unidades, máximo, mínimo y valor inicial. La configuración de una organización siempre queda dentro del techo efectivo. Una reserva de consumo usa una operación durable que soporta dos réplicas.
3. Inventariar qué se exporta, qué se borra, qué se anonimiza y qué se conserva como evidencia. Declarar dependencias con otros módulos, vínculos de archivos, referencias compartidas y orden de retiro. Separar datos exclusivos de Personal.
4. Declarar acciones humanas, propuesta del Asistente, lecturas y exclusiones del dataset y de MCP. Registrar hechos con propietario, identidad, revisión, finalidad, vigencia, destinatario y señal de cancelación. Conservar el servicio esencial al retirar complementos.
5. Probar acceso por origen y por permiso, apagado por emergencia, reactivación, restitución de una copia y retirada física. Habilitar la oferta solo cuando se conozcan las consecuencias sobre contratos vivos, pendientes y archivos.

## Qué se conserva y dónde

La base central conserva catálogo, pedidos, pruebas, vínculos con el proveedor, cuotas, límites y derechos. La operativa de la organización conserva archivos vinculados, datos del módulo y avance por lote. Cada operación resuelve su destino y versión tras autorizar. Se confirma en una única base. El trabajo entre bases se acepta por identificador y el resultado vuelve por acuse. Es el criterio de [almacenamiento híbrido](/decisions/0081-almacenamiento-hibrido).

Mudar una organización de una base a otra está frenado hasta que un cliente lo necesite. Cada tabla nueva lleva su fila en el [inventario](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/almacenamiento/10-almacenamiento-hibrido/inventario.md), y nada se prueba con varias bases.

## Garantías de entrega y recuperación

Las lecturas de catálogo y las decisiones autorizadas se atienden en línea. La escritura comercial deja la intención durable junto al cambio. El transporte despierta al consumidor correspondiente. El [traspaso a RabbitMQ](/decisions/0083-transporte-rabbitmq) selecciona una ruta activa por familia. El estado de negocio y los pagos confirmados siguen en el almacenamiento dueño.

| Situación | Operación exigida | Señal de recuperación |
| --- | --- | --- |
| Falla la publicación después de confirmar la transacción | Reanudar por intención pendiente y generación válida. | Se procesa una única transición. |
| Falta el acuse de un pago | Consultar la referencia y el movimiento remoto antes de reintentar. | Coinciden cuenta, período, moneda, importe y actor comercial. |
| Se pierde el broker después de confirmar publicación | Comparar inventario de efectos y acuses. Simular el rescate por familia y separar inciertos. | Pendientes recuperados, aceptados sin repetir y discrepancias en revisión. |
| Redis deja de responder en una réplica | Invalidar decisiones que dependan de permisos o asignaciones obsoletas. Mantener control durable del último cupo. | Una reserva y una operación autorizada. |
| Vence una reserva de trabajo | Exigir dueño y revisión actuales al confirmar. | La copia vencida no publica el resultado viejo. |
| Se restaura una copia anterior | Contener salidas hasta reconciliar cobros, avisos, cancelaciones y purgas posteriores al corte. | Ningún pago repetido y ningún dato borrado vuelve a exponerse. |

El trabajo en reposo espera una señal o el próximo vencimiento de calendario. La verificación debe contar las consultas SQL de búsqueda de pendientes con el sistema vacío. Un turno nuevo o adelantado despierta a la réplica responsable. El reparto limita trabajo por organización y destino. Medir volumen y latencia por familia, edad del pendiente más viejo, reservas vencidas, cuarentena y casos inciertos sin datos personales.

## Relación con el Centro de avisos

El núcleo emite diez hechos. Los dos últimos, que un módulo está por terminar y que terminó, son solo de correo. Pedido decidido, prueba terminada, rechazo de pago, suspensión, riesgo de borrado y cambio de precio admiten correo y plantilla de WhatsApp si hay autorización. Baja y archivo listo son de correo. Solo recibe el archivo quien lo solicitó y sigue autorizado.

Un hecho puede tener varias personas y canales. Se identifica cada entrega por separado. Si el correo de Lucía ya fue aceptado y WhatsApp queda sin confirmación, se concilia solo WhatsApp. Si hay dos métodos de ingreso para el mismo correo, se resuelve un destino. Cambiar los permisos, el contacto o la organización obliga a revalidar antes de entregar. El modo de suspensión aplica la lista efectiva de avisos esenciales.

- **N0 y N1** reciben hechos, caducidad y vínculos de historial por acceso.
- **N2 y N3** incorporan tareas, recordatorios y correo operativo. El acuse de lectura no liquida una cuota.
- **N4 a N7** aplican revisión de contenido, finalidades, remitente y reglas de canal. Los contactos de clientes y los responsables institucionales no reemplazan al administrador comercial.
- **N8 a N12** incorporan reglas, conectores y canales con mandatos propios y recuperación verificada. Una fuente externa carece de autoridad para confirmar el cobro.

El relevo de `AccountNotice` identifica la versión propietaria por efecto. Probar dos versiones, reversión y retiro de Automatizaciones sin duplicación ni pérdida. Ver [integración del Centro](/features/notificaciones-integracion) y [operación de entrega](/features/notificaciones-entrega).

## Cobertura de la revisión

| Hallazgo | Tareas responsables | Resultado que se debe demostrar |
| --- | --- | --- |
| MS-01 | K2, B16, B17, F13 | Dos organizaciones y un precio conservan distintos primeros cobros al salir al checkout alojado. La vuelta del navegador no concede acceso. |
| MS-02 | B18, B19, F14 | Una autorización pendiente no acredita cobro. Duplicado técnico y segundo pago real se distinguen. |
| MS-03 | B17, B19, F13 | Acuse tardío de una baja no recorta el período pagado ni modifica otra contratación. |
| MS-04 | B9, B19, B20, F9 | El aumento diferido mantiene precio previo y nuevo preaviso por contrato. |
| MS-05 | B16–B19, F13 | Tras una respuesta perdida hay una intención, una recuperación correlacionada y ningún enlace ni token almacenado. Probar dos pestañas, regreso tardío y permiso revocado. |
| MS-06 | B16, B18, F15 | Una firma inválida no se guarda. Un evento de Prueba nunca actualiza Real. |
| MS-07 | B2, B5, B6, B10, F6 | Cortesía, prueba, pedido y pago conservan sus dueños ante escrituras simultáneas. |
| MS-08 | B3, B4, B5, F2, F4 | Retirar la oferta no impide gestionar obligaciones existentes. |
| MS-09 | K1, B11, F10 | Caducidad de topes sin escritura y conservación de permisos ocultos sin ampliar delegación. |
| MS-10 | — | No se prueba: mudar una organización de base está frenado. |
| MS-11 | B21, B22, F16 | ZIP protegido por solicitante y primer lote de purga excluyente frente a reactivación. |
| MS-12 | B10, B19, B22 | Cero sondeo en reposo, pérdida de broker y recuperación por efecto con dos réplicas. |
| MS-13 | B7, B12, B20 | Ocho hechos con propietario único y todos los destinos autorizados. |
| MS-14 | B8, F3 | Pantalla, Asistente, WhatsApp y MCP se revocan juntos, también por llamada directa. El pedido lo confirma una persona. |
| MS-15 | K0, K1, F1 | Detección y lectura de toda la spec, dos versiones y respuestas paginadas coherentes. |
| MS-16 | B16, B19, F15 | Bloqueo de dinero real hasta emisión fiscal de Plataforma. |

## Medición y responsables

Aplicar los [límites de auditoría](/operations/auditoria-tecnica#límites-aprobados) al mismo corte de ambos repositorios. Separar laboratorio local, ensayo en Azure y producción. Cada fila debe registrar perfil, duración, muestra, unidad, resultado y responsable. Todas las mediciones de MS están pendientes.

| Control y alcance | Muestra y unidad | Umbral y responsable |
| --- | --- | --- |
| A04.2–4 · O01–T01, SDK, imágenes y plantillas | Inventario completo de dependencias y licencias y análisis de ambos commits | Seguridad revisa 100 % de alertas y licencias, cero defectos confirmados abiertos. Tratar avisos críticos en 24 h, altos en 7 días, medios en 30 y bajos en 90. |
| A11.4 · páginas, topes, cuotas y lotes | X e Y con datos crecientes, 50 operadores y exportación en paralelo. P95 en ms, ocupación por grupo y planes SQL | Persistencia comprueba conexión hasta 50 ms, SQL interactivo hasta 100 ms, ocupación media hasta 70 % y hasta 85 % en 60 s. Cero agotamientos y dos conexiones de configuración libres en B1ms. |
| A12.4 · las pantallas de MS | 20 ciclos de lista, filtro, detalle y regreso. Navegador y perfil iguales | Front comprueba P95 de filtro hasta 750 ms y regreso hasta 1.000 ms, mediana desde última tecla hasta 250 ms. Incremento tras recolección hasta 5 MiB, máximo 25 MiB y sin crecimiento continuo. |
| A15.4 · trabajos y archivos | Pérdida de réplica y restauración total con cobros y archivos identificables | Operación verifica cero confirmaciones perdidas ante caída de réplica. Recuperación ante desastre hasta 60 minutos y pérdida admisible hasta 5 minutos. |
| A16.3–4 · servicio y destinos | Inyectar alerta, agotar una partición y recuperar. Medir segundos, errores, gasto mensual y costo por 1.000 solicitudes | Operación verifica aviso crítico en 120 s, margen mínimo 30 %, al menos 50 operadores y menos de 1 % de errores. Objetivo de infraestructura USD 100, máximo USD 150 mensuales. Separar proveedores y consumo por organización. |

## Carpetas

Las costuras se localizan en `Application/Services/Features`, `Infrastructure/Features` y `Api/Features`. Los archivos nuevos de cada entrega están en el [plan](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/modulos-y-suscripciones/plan.md). La recuperación se cruza con el inventario de despliegue y el [plan de mensajería](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/trabajos-de-fondo/10-mensajeria/plan.md).

## Lo verifica

La validación documental cubre trazabilidad e inventario. La etapa deberá ejecutar las pruebas dirigidas, integración con aislamiento real, revisión de seguridad, ensayos de restauración y recorrido comercial. Solo el entorno de prueba autorizado puede acreditar la compatibilidad del proveedor. El modo Real tiene su condición fiscal independiente.
