---
title: "IA"
icon: "sparkles"
description: "Las claves de Anthropic y OpenAI, y qué funciona sin ellas."
---

El asistente usa modelos de Anthropic, y la transcripción de los audios de WhatsApp usa OpenAI. Las dos son opcionales: sin ninguna clave la app arranca y todo lo demás funciona. Casi todo se configura en pantalla, no en archivos: las claves de proveedor quedan cifradas en la base y mandan sobre cualquier valor de configuración.

## Qué tenés que hacer

### La clave de Anthropic de Plataforma

Es la que paga Plataforma cuando una organización usa el asistente con la clave de la plataforma. Hay dos formas de cargarla, y la de pantalla manda:

1. **En pantalla (la recomendada):** un operador con el permiso `platform.assistant.configure` entra a `/plataforma/asistente/configuracion` y usa «Reemplazar». La Api prueba la clave con un pedido mínimo y la guarda cifrada en `platform.AssistantPlatformSettings`. «Quitar» también queda guardado, y desde ahí la clave de arranque ya no la repone.
2. **Como secreto de arranque:** `Assistant:Platform:ApiKey`, en local con

   ```powershell
   dotnet user-secrets set "Assistant:Platform:ApiKey" "<tu-valor>" --project src/ArquitecturaBaseMultitenant.Api
   ```

   y en producción como `Assistant__Platform__ApiKey` en el gestor de secretos. Se usa mientras nadie haya guardado ni quitado una clave desde la pantalla. Reiniciá la Api después de cargarla.

Las pantallas muestran solo si hay clave y sus últimos cuatro caracteres.

### La clave propia de cada organización

Una organización puede usar su propia clave de Anthropic. La carga quien la administra en `/org/asistente/configuracion`, que guarda también el modo (clave de Plataforma o propia), el modelo, el cupo y el presupuesto. Va cifrada en `tenant.AssistantOrganizationSettings`, con un propósito de cifrado distinto por organización: una no puede leer la de otra.

### Los modelos y sus precios

El catálogo de modelos y precios vive en la base y se edita en la pestaña de catálogo de la configuración del asistente de Plataforma (`/plataforma/asistente/configuracion?tab=catalog`). No hace falta archivo, reinicio ni clave para cambiarlo. Verificá capacidades y tarifas con las fuentes oficiales antes de guardarlas.

### La transcripción

La clave y el modelo se administran en `/plataforma/asistente/configuracion?tab=operations`, sección Transcripción. La clave se guarda cifrada y se muestra solo su presencia y sufijo. El precio del modelo sale del catálogo y su costo cuenta en el tope mensual de la organización. `Speech:OpenAI:ApiKey` y `Speech:OpenAI:Model` quedan como respaldos de compatibilidad; reemplazar o quitar la clave desde pantalla tiene prioridad y el modelo guardado manda sobre el respaldo. No hace falta reiniciar para aplicar cambios a operaciones nuevas. La presencia de clave no acredita una conexión probada con el proveedor.

### Funcionamiento sin despliegues

En la misma pestaña se seleccionan modelos del catálogo para autoría, canal y documentos. Los ajustes avanzados reúnen el plazo del turno, espera del proveedor y capacidad y plazo de subidas. Los demás tiempos de coordinación son internos. Se guarda con motivo, auditoría y revisión; un cambio concurrente conserva el borrador y exige revisar la versión nueva. Las llamadas y subidas iniciadas conservan sus valores; los pasos posteriores vuelven a comprobar la configuración vigente.

### La clasificación de Soporte

La paga Plataforma con su conexión de OpenRouter, que se carga en `/plataforma/configuracion`, sección Integraciones. La clave queda cifrada en `platform.OpenRouterConnections` y no tiene respaldo en archivos. Los topes diario y mensual se cargan en la configuración de Soporte. Sin las dos cosas no sale ninguna consulta.

`Helpdesk:Classification:*` fija el modelo, el proveedor, los tamaños y los precios máximos por millón de tokens. Los valores iniciales son `anthropic/claude-haiku-5.5` en `anthropic`, con 0,11 dólares de entrada y 0,55 de salida ([tarifa publicada](https://openrouter.ai/anthropic/claude-haiku-5.5), consultada el 1/1/2027: 0,10 y 0,50). Esos máximos viajan con cada consulta: si el proveedor cobra más, no la atiende y el pedido sale sin clasificar. Están en la configuración, y no en pantalla, porque describen una ruta técnica y no cuánto se quiere gastar. Cambiarlos exige reiniciar y los valores se validan al arrancar.

### El anillo de claves

Todas las claves guardadas se cifran con Data Protection, cuyo anillo vive en `platform.DataProtectionKeys` y, fuera de desarrollo, lo protege el certificado `DataProtection:Certificate` ([Identidad y certificados](/despliegue/identidad-y-certificados)). Para no mezclar anillos, cada copia compara al arrancar sus claves con un valor de control guardado en `platform.AiKeyRingControls`: la primera copia que tiene una clave escribe su control y las demás lo recalculan.

Una copia no coincide si una clave suya tiene un control distinto (otros bytes bajo el mismo id, u otro nombre de aplicación), si no puede abrir una clave que tiene control (le falta el certificado con que se protegió) o si ya hay controles y ninguna de sus claves tiene uno (el anillo de otra instalación). Una clave sin control que la copia no abre no la frena, así la rotación automática de Data Protection no detiene a nadie.

Lo que tenés que hacer es una sola cosa: **cargar en todas las copias el mismo certificado y la misma configuración**, y reiniciar la que no coincide. Nunca se borra ni se cambia un control para que pase una copia (`mt_app` solo puede leerlos y agregarlos): si dos copias no coinciden, primero se decide cuál es el anillo correcto, porque lo cifrado con el otro no se puede leer.

### Interruptores

`FeatureManagement:assistant=false` apaga las rutas del asistente en una emergencia, sin borrar datos. `Assistant:TurnWorkerEnabled=false` hace que esa copia no tome turnos del asistente (sirve, por ejemplo, al levantar sobre una base restaurada). Los plazos internos del asistente y los límites de subida están en la [Referencia de configuración](/despliegue/referencia); no hace falta tocarlos.

## Qué pasa si falta

- **Sin clave de Anthropic**, el asistente muestra que no está configurado, con un acceso a la configuración solo para quien tiene permiso. No se llama a Anthropic al arrancar ni se usa un proveedor falso.
- **Una clave rechazada** al guardarla da el error `Assistant.Settings.KeyRejected`, sin mostrar la clave.
- **Sin clave de OpenAI**, el audio queda para escuchar y, si esperaba al asistente, se deriva con «No pudimos pasar este audio a texto». Esta clave no se valida al arrancar.
- **Una copia con otro anillo no queda lista**: el chequeo `ai-keyring` de `/health` queda en `Unhealthy`, nombrando solo el id de la clave, y la copia no toma turnos del asistente, nada de la cola de salida ni otro trabajo de fondo que necesite el anillo (entradas, difusiones y plantillas de WhatsApp, publicaciones de formularios). El veredicto dura hasta reiniciarla con el certificado correcto ([Salud, telemetría y /ops](/despliegue/salud-y-ops)).
- **`Assistant:UseFakeChatClient=true` fuera de Testing**, o de un ambiente `E2E` con `Assistant:IsolatedE2E=true`, frena el arranque: el proveedor falso es solo para las pruebas.

## Dónde está en el código

- Las opciones del asistente y su validación: [`AssistantOptions.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Modules/Assistant/Configuration/AssistantOptions.cs) y [`AssistantOptionsValidator.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Modules/Assistant/AssistantOptionsValidator.cs).
- La transcripción: [`AssistantSpeechOptions.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Modules/Assistant/Configuration/AssistantSpeechOptions.cs).
- El cifrado de las claves: [`AssistantKeyProtector.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Modules/Assistant/AssistantKeyProtector.cs).
- El control del anillo y el chequeo `ai-keyring`: [`AiKeyRingHealthCheck.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Modules/Assistant/AiKeyRingHealthCheck.cs), registrado en [`AssistantModule.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Modules/Assistant/AssistantModule.cs).
- Las reglas de toda la IA: [ADR 0064](/decisions/0064-reglas-de-toda-la-ia); la transcripción: [ADR 0055](/decisions/0055-transcripcion-de-audios).
