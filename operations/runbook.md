---
title: "Atención manual de solicitudes de datos personales"
sidebarTitle: "Pedidos de datos personales"
icon: "user-check"
description: "Qué hacer cuando alguien pide ver o borrar sus datos."
---

En el lanzamiento de [E10](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/despliegue/10-despliegue/plan.md#archivos-y-privacidad), cada persona pide sus datos desde [Mi cuenta](/manual/identidad/mi-cuenta#exportar-mis-datos). Soporte recibe el pedido y coordina la respuesta de quien no puede entrar. Este procedimiento no concede permisos ni habilita a un operador a actuar como la persona.

## Antes de abrir el servicio

En B5, registrar para cada instalación el canal atendido, el responsable, el reemplazo, el plazo de respuesta y el mecanismo autorizado de verificación de identidad, extracción y entrega. Probar en I1 que el canal publicado funciona desde fuera de la sesión, también para cuentas suspendidas. Contrastar el correo con `supportEmail` de `/api/contact` y descartar direcciones de ejemplo. Si falta alguna de estas garantías, escalar al responsable del lanzamiento antes de abrir el servicio.

## Tramitar un pedido

1. **Recibir.** Asigná una referencia, responsable y fecha límite según el plazo acordado. Vinculá los reintentos al mismo pedido. Si hace falta seguimiento en Jira, usá únicamente la referencia y el estado. No copies identidad, métodos de ingreso, adjuntos ni contenido del pedido.
2. **Verificar.** Comprobá la titularidad de la cuenta con el mecanismo aprobado. No alcanza con escribir desde un correo o teléfono. Nunca pidas la contraseña, códigos o enlaces de acceso. Si hay dudas, derivá el caso sin confirmar la existencia de una cuenta ni entregar datos.
3. **Preparar.** Registrá actor autorizado, motivo y referencia del pedido. Usá únicamente el procedimiento de acceso auditado aprobado para esa instalación. Si requiere acceso técnico, aplicá la autorización y el evento de seguridad antes del acceso. Si no hay herramienta autorizada o no se puede verificar la cobertura, detené la extracción y escalá. No hagas consultas directas a la base, suplantaciones ni copias de respaldos.
4. **Revisar.** Aplicá la [regla de datos personales](/rules/datos-personales). Incluí solo datos de la cuenta, su espacio personal y sus copias autorizadas. Verificá la autoría original incluso ante teléfonos reasignados y revisá lo retenido por módulos apagados. Excluí datos privados empresariales, datos de terceros, secretos y credenciales. Ante una fuente inaccesible, mantené pendiente el pedido.
5. **Entregar y cerrar.** Antes de entregar, revalidá identidad, acceso, vigencia de la cuenta y destino. Una baja o pérdida de acceso obliga a detener la entrega y revisar el caso. Usá el medio privado aprobado, sin enlaces públicos ni adjuntos en Jira o chats. Registrá fecha, resultado y limpieza de las copias temporales según la política vigente, sin guardar el contenido en la bitácora.

## Comprobar la atención

Con dos cuentas de prueba y un operador sin autorización, comprobá que solo el titular verificado recibe sus datos. Probá un teléfono reasignado, una baja durante la preparación y una fuente temporalmente caída. Verificá la trazabilidad sin exponer contenido. Al habilitar [Soporte](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/soporte/plan.md) o migrar una instalación, conciliá pedidos abiertos por referencia y conservá responsable y plazo sin duplicarlos.

## Si el pedido de datos llega por Soporte

Registrá el número del pedido, quién lo atiende y el plazo del caso. Derivá a la persona al circuito de verificación de identidad de esta guía. Evitá pedir documentos, claves o códigos en el pedido. No adjuntes la exportación ni copies datos en Jira. Si pide borrar información, incluí en el seguimiento tanto las capturas de la aplicación como el texto enviado al proyecto de soporte. Comprobá la resolución en cada sistema antes de confirmar el cierre.
