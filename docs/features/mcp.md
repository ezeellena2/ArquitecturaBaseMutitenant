# Integraciones MCP

Una organización con el módulo Integraciones puede darles a sistemas externos credenciales con roles propios. Desde Configuración › Integraciones, quien tiene permiso puede crear, editar, rotar y dar de baja las credenciales. Los operadores de Plataforma las administran a pedido de la organización y registran un motivo en cada escritura.

## Conectar un cliente

`POST /mcp` acepta MCP Streamable HTTP sin sesión en el servidor. Configurá el cliente con la dirección HTTPS de la instalación terminada en `/mcp` y el encabezado `Authorization: Bearer <secreto>`. Guardá el secreto cuando lo copies al crear o rotar la credencial. La rotación corta el acceso con el secreto anterior.

El servidor enumera las herramientas disponibles en cada llamada según los roles, las empresas y los módulos habilitados. Esas condiciones se comprueban también cuando se pide ejecutar una herramienta.

## Herramientas

La etapa KAN-341 incorpora lecturas de la organización, reportes semánticos, acciones y comentarios. Cada ficha de herramienta documentará el permiso, los argumentos y un ejemplo de llamada y respuesta al implementar el servidor.

## Comentarios del agente

`submit_feedback_v1` permite que una integración explique qué le faltó o qué resultado no esperaba. La organización ve el comentario en la ficha de la credencial que lo mandó. Plataforma recibe cantidades por tipo y herramienta. El plazo de conservación se configura en Privacidad y retención.
