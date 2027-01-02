---
title: "Archivos"
icon: "folder"
description: "Dónde quedan los archivos que suben las personas."
---

Los archivos que suben las personas (adjuntos del asistente, fotos y documentos de WhatsApp, archivos de Formularios) tienen un solo registro en la tabla `StoredFiles` de la base, y sus bytes van a un almacenamiento privado detrás del puerto `IFileStore`. Cada módulo guarda solo el vínculo al registro. **Hoy el único almacenamiento que existe es el disco local de la copia**; el almacenamiento en la nube está planeado. La regla completa está en [la ficha de archivos](/rules/archivos).

## Cómo funciona hoy

- **Dónde quedan:** en la carpeta `Files:RootPath`, que por defecto es `.local/private-files` dentro de la carpeta de la Api. Cada archivo se guarda con una clave opaca al azar, nunca con su nombre original, y fuera de la carpeta web.
- **El diario de no confirmados:** al subir, se anota el archivo como pendiente al lado de sus bytes. El trabajo programado de rescate de archivos (una vez por día, a las 04:15 UTC) revisa los pendientes de más de 24 horas: si la base los nombra, los confirma, y si no, los borra. También borra la anotación que una caída dejó a medio escribir.
- **El temporal de las subidas:** mientras llega el cuerpo de un pedido, los bytes pasan por un archivo en la carpeta temporal del sistema, que se borra al terminar.
- **El aviso de que hay almacenamiento:** la Api solo considera configurado el almacenamiento en Development y Testing. En cualquier otro ambiente, Formularios no deja publicar preguntas con archivos (error `Forms.Publication.FilesUnavailable`) y no ofrece esa capacidad. Los adjuntos del asistente y de WhatsApp, en cambio, se siguen guardando en el disco.

## Qué tenés que hacer

**En local, nada.** Los archivos quedan en `.local/private-files` de la Api, que no se versiona. Si querés otra carpeta, la fijás con `Files:RootPath`.

**En producción, todavía no hay una opción buena.** Con el código de hoy:

1. Los archivos quedan en el disco de la copia que los recibió. En un contenedor, ese disco se pierde al reemplazarlo, salvo que `Files:RootPath` apunte a un volumen que persista.
2. Con dos copias, un archivo subido a una no se encuentra desde la otra, y el diario de no confirmados es de cada copia.
3. Formularios no permite archivos fuera de Development y Testing.

Por eso el despliegue en la nube espera al adaptador planeado (abajo). Si tenés que levantar un ambiente antes, usá una sola copia con `Files:RootPath` en un volumen persistente, y respaldá ese volumen junto con la base.

**El backup:** un backup de la base no contiene los bytes de los archivos. Se respaldan los dos, y al restaurar se reponen los objetos que la base nombra.

## Videos de Soporte: FFmpeg

Soporte convierte cada video a un MP4 nuevo, sin la ubicación ni los datos de la cámara. Para eso usa FFmpeg y FFprobe, que **no vienen con la aplicación**. Sin ellos no se ofrece adjuntar ni grabar video. El resto de Soporte funciona igual.

1. Instalá FFmpeg en cada servidor que corra la Api, desde una fuente de confianza. La [página oficial](https://ffmpeg.org/download.html) enlaza los paquetes de cada sistema. En Windows, `winget install Gyan.FFmpeg`. En Debian o Ubuntu, `apt-get install ffmpeg`. En un contenedor, sumalo a la imagen. Tiene que incluir `libx264`, el codificador AAC y los lectores de VP8 y VP9, como los paquetes completos.
2. Ubicá la carpeta que tiene los dos programas, `ffmpeg` y `ffprobe`. En Windows, `where ffmpeg`. En Linux, `which ffmpeg`, que suele responder `/usr/bin/ffmpeg`.
3. Indicá esa carpeta, no el programa, con una ruta absoluta. En el servidor, con la variable `Files__VideoToolDirectory`. En local, desde la raíz del repo, `dotnet user-secrets set "Files:VideoToolDirectory" "<carpeta>" --project src/ArquitecturaBaseMultitenant.Api`. La aplicación no busca en el `PATH`, para usar solo los programas que elegiste.
4. Reiniciá la Api. Si falta algo, el registro de arranque lo dice una vez con una advertencia que nombra la clave, y Plataforma lo ve en [Configuración de Soporte](/manual/plataforma/soporte-topes). `NotConfigured` es que no hay carpeta y `Missing`, que en esa carpeta no están los dos programas.

Cada copia convierte un video por vez, con un máximo de tres minutos, y usa el disco temporal para el original y el resultado. Todas las copias tienen que tener las herramientas: la que no las tenga no ofrece video. Fuera de Development y Testing, el video tampoco se ofrece hasta que exista el almacenamiento planeado.

## Qué pasa si falta

- **Sin `Files:RootPath`** se usa la carpeta por defecto: no hay error.
- **Sin FFmpeg** Soporte no ofrece video, avisa al arrancar y lo muestra en la configuración de Plataforma.
- **Si se pierde el disco**, la base sigue apuntando a archivos que no están: las descargas fallan y el rescate no los puede recuperar.
- **Nada frena hoy el arranque** con el disco local fuera de desarrollo. La guarda que lo impide es parte del plan.

## Lo planeado

Todo esto es **plan** (tarea B3 de la [Etapa 10](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/docs/plans/despliegue/10-despliegue/plan.md)), no existe en el código:

- **Azure Blob Storage**, nivel Hot LRS, en un contenedor privado, con TLS, cifrado en reposo y la identidad del host con los permisos mínimos. Sin URL públicas ni accesos firmados: las descargas pasan por la Api.
- **Un solo contenedor sin prefijo por organización.** Las claves siguen opacas; el aislamiento lo da la metadata de cada módulo, con RLS.
- **El adaptador implementa `IFileStore` e `IFileStoreMaintenance`** y pasa una suite de conformidad escrita contra esos puertos, que corre también con el disco local y con el emulador de Azure. Un adaptador para otra nube pasaría la misma suite.
- **El diario de no confirmados como objetos marcador** con su fecha, sin reglas de ciclo de vida del proveedor.
- **`LocalFileStore` deja de arrancar fuera de Development y Testing**, con un mensaje que nombra la clave que falta, y el aviso de almacenamiento configurado pasa a verdadero con el adaptador.
- **El temporal de las subidas sigue en el contenedor**: el tamaño máximo de una subida tiene que entrar en el disco efímero de Azure Container Apps.
- **Antes de recibir archivos de clientes reales**, activar el análisis de malware del almacenamiento y decidir qué pasa con un archivo marcado.

## Dónde está en el código

- El registro del almacenamiento y de `Files:RootPath`: [`DependencyInjection.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/DependencyInjection.cs) de Infrastructure.
- El disco local: [`LocalFileStore.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Files/LocalFileStore.cs).
- El aviso de almacenamiento configurado: [`LocalFileStorageStatus.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Files/LocalFileStorageStatus.cs).
- El temporal de las subidas: [`PrivateFileBuffer.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Files/PrivateFileBuffer.cs).
- El rescate de no confirmados: [`StoredFileSafetyNetJob.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Infrastructure/Files/StoredFileSafetyNetJob.cs).
- Los puertos: [`IFileStore.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Interfaces/Integrations/Files/IFileStore.cs) e [`IFileStoreMaintenance.cs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/src/ArquitecturaBaseMultitenant.Application/Interfaces/Integrations/Files/IFileStoreMaintenance.cs).
- La decisión: [ADR 0075](/decisions/0075-archivos-en-el-nucleo).
