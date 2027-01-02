---
title: "Módulos y WhatsApp"
sidebarTitle: "Todas las de este tema"
icon: "list"
description: "Módulos por organización, WhatsApp y Formularios."
---

- **0007** (heredada). WhatsApp es un módulo opcional y quitable: vive en `Modules/WhatsApp` de cada capa, se registra con `AddWhatsAppModule()` y el núcleo lo usa solo por puertos (`ILoginCodeChannel`, `IInvitationChannel`, `IPhoneLinkObserver`).
- **0027** (programada: parcial (E10)). Términos y privacidad versionados, con la aceptación de cada persona registrada, y exportar los datos propios. La baja de la cuenta está en la 0035.
- **0028**. Módulos por organización con `Microsoft.FeatureManagement` y un filtro por organización que lee `TenantFeatures` (0069). Un módulo no es un permiso, y uno apagado responde 404.
- **[WhatsApp de atención](/decisions/0038-whatsapp-de-atencion)** (0038, enmendada). WhatsApp de atención: Plataforma y cada organización atienden con el mismo módulo. Cada organización conecta sus números con el alta embebida de Meta y le paga directo; empleado o cliente se reconoce por la cuenta.
- **[«Para resolver»](/decisions/0040-para-resolver)** (0040). «Para resolver» en el inicio se calcula al abrirlo, sin guardar: cada área y cada módulo aportan sus pendientes por un puerto, los ve solo quien puede resolverlos y se van solos al cambiar el estado.
- **[Precisiones de WhatsApp](/decisions/0049-precisiones-whatsapp-y-asistente)** (0049, enmendada). El bot le contesta a una persona con un botón a `/login`, sin enlaces de ingreso; a un operador, una respuesta neutra. Los avisos de organización también salen por WhatsApp, y las alertas con clave propia van a los Dueños.
- **[Chats cifrados](/decisions/0065-contenido-del-chat-cifrado)** (0065, enmendada). El contenido de los chats de WhatsApp se guarda cifrado con Data Protection y una clave atada a cada organización; quedan en claro el nombre y el número del contacto.
- **[Módulos y suscripciones](/decisions/0069-modulos-y-suscripciones)** (0069, enmendada, programada: parcial). Habilitación por origen y topes por organización. D1–D7 separan cortesías, salida, cobro, avisos, reversiones, purga y consultas del Asistente, WhatsApp y MCP. Pedir va con un botón; por MCP solo se consulta.
- **[El motor que contesta](/decisions/0070-motor-que-contesta-whatsapp)** (0070, enmendada). El turno que contesta WhatsApp tiene pasos fijos, un helper por paso, y las acciones son estrategias declaradas en un registro que filtra por bandeja. El Asistente recibe las acciones como datos y no conoce WhatsApp.
- **[Formularios](/decisions/0082-decisiones-tecnicas-de-formularios)** (0082). Las decisiones técnicas de Formularios que cita el código: C1–C14 de los catálogos (guardado por diferencia, restricciones diferidas, barrera en PostgreSQL) y T1–T27 de los formularios por WhatsApp (puertos neutrales, fila de estado aparte, oferta cifrada).
