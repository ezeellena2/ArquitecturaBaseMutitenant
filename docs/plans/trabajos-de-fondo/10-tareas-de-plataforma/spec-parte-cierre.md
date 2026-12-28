# Trabajos de Plataforma · Cómo se cierra

**Estado:** pendiente · parte de la [spec](spec.md).

## Condición de cierre, fila por fila

Qué tarea del [plan](plan.md) cumple cada regla de la [condición de cierre](../../../guides/condicion-de-cierre.md). Al cerrar cada entrega se recorre fila por fila.

| Regla | Qué tarea la cumple |
|---|---|
| Arquitectura limpia y capas | K1 y B4 a B6. Qué palabra va, qué requiere atención y en qué orden se decide en un solo lugar; la base solo cuenta |
| SOLID, clean code y responsabilidades | B1, B4 y B6: un servicio por tema. Los estados, como enumeración, en K1 |
| Patrones y helpers | La columna «Copia de» de cada tarea |
| Guardado, errores y validación | K1, B1, B2 con su excepción escrita, B9 y B10. TR-03, TR-07 y TR-08 |
| Organizaciones, permisos y datos personales | B1, B5, B7 y B13. TR-04 y TR-09. Dos empresas no aplica: nada es de una empresa |
| Paginado y volumen | K1, B4, B5 y S1, con 100.000 mensajes |
| Textos, resources y traducciones | B3, F1, F2 y S1, que también lee el inglés |
| Fechas, montos, teléfonos y formatos | La hora de un horario va en la zona de quien mira: contrato, B7 y F1. Montos, teléfonos y correos no aplican: no se muestran |
| Asistente, WhatsApp y MCP | [Canales](spec-parte-canales.md), operación por operación, B7 y B11 |
| Pantallas y diseño | F1 a F5 y S1. Cada pantalla, con axe y con teclado |
| Integrarse con lo común | B3 y `WorkFunctionCatalogTests`. [Alta de otra área y próximas incorporaciones](spec-parte-catalogo.md#cómo-sumar-una-función-a-los-paneles). Inicio en F1 y consultas de IA en B7. |
| Módulos que se apagan o se quitan | B3, TR-06 y S1. Lo de una organización con el módulo apagado no cuenta: B5, B6 y TR-05 |
| Trabajos de fondo, caché y cuotas | B2, B8, B10 y S1, con RabbitMQ y Redis caídos. Sin caché ni cuota propias |
| Base de datos y migraciones | B1, B5 y B8, con la vuelta atrás probada |
| Registros | B1, B2, B4 y B6 |
| Carpetas con su `AGENTS.md` y `CLAUDE.md` | «En todas las tareas» |
| Resumen en cada archivo | «En todas las tareas» |
| Documentación | «Documentos de cada entrega», y S1 a S3 |
| Pruebas | Cada tarea tiene la suya, y S1 a S3 |

## Qué se reusa del código adelantado

Hay código de la entrega 1 escrito sobre una versión anterior de la especificación, sin integrar. **No se integra así:** sirve de base para B1, B4, B5, B6, F1 y F2, con un solo dueño. Si no lo tenés, pedíselo al coordinador; las tareas alcanzan sin él. No compiló el back ni corrieron sus pruebas.

**Se toma tal cual**

- El permiso `platform.jobs.read`, su reparto y su evento.
- El reparto entre los esquemas `messaging` y `dispatch`: la función vive en `messaging`, con permisos propios y ruta cerrada, devuelve solo cantidades y fechas, y la aplicación sigue sin leer `dispatch`.
- Ningún texto muestra datos de una organización.
- La lectura del calendario, la entrada del menú, la pantalla del historial, la página del manual, el guion de capturas, el registro de cada consulta y el uso con teclado.
- El trabajo va en `?trabajo=`, porque su nombre lleva un punto y en la dirección daría 404. El Asistente también contesta el detalle técnico.

**Contradice la especificación (manda la especificación)**

- Todo lo que no falló dice «Sin datos», porque se apoya en Hangfire: no contesta si terminó bien.
- Los nombres de WhatsApp, Formularios y el Asistente están en textos del núcleo, y los elige una clase del núcleo. `CoreTextsNeutralTests` lo rechaza.
- Cuenta los 30 días desde que se pidió, no desde cuándo tocaba: una baja que vence al mes nunca aparece entre lo reciente.
- La lista de mensajes que solo avisan está escrita a mano en la función; la declara el catálogo (`IsDrainSignal` y los turnos).
- La escucha de una cola sale de la configuración, no de si está atendiendo.
- Las dos vistas van en pestañas; va el selector de vistas.
- El horario sale en UTC, no en la zona de quien mira.
- Un solo servicio para todo, con los estados como texto suelto.

**Falta**

- Que cada trabajo diga cómo terminó, y su historial.
- Correo caído, archivos sin borrar, difusiones en pausa y avisos que nadie recibió.
- Qué nota la gente, qué hacer y cuántos requieren atención.
- La migración, `openapi.json` con sus tipos y lo que pide la Base común de IA. El índice solo se probó en un ensayo, que falló.
- `AGENTS.md` y `CLAUDE.md` en `src/areas/platform/jobs` del front, y el resumen arriba de cada archivo nuevo.

## Dónde mirar con más cuidado

- **Lo sumado al final, que no revisó nadie más:** la decisión en un solo lugar (B4 a B6), la hora en la zona de quien mira, el inglés, axe y teclado, el módulo apagado, RabbitMQ y Redis caídos y la vuelta atrás.
- **El volumen de lo trabado (B5).** El código adelantado, con 100.000 mensajes, se cortaba a los 5 segundos porque recorre la tabla entera. El tope es 500 ms por índice.
- **Decir «al día» sin saberlo,** y el nombre de un módulo en los textos del núcleo: son los dos errores en que ya se cayó.
- **Punto 7:** si retira las políticas con que se cuentan archivos y difusiones de todas las organizaciones, la entrega 1 crea las suyas.
