# Arquitectura del backend

Cómo está hecho el backend por dentro: por dónde pasa un pedido, qué hace cada capa y qué corre sin que nadie lo pida. La plantilla trae los accesos y la separación entre organizaciones, y cada producto agrega sus módulos. Las reglas están en [AGENTS.md](../../AGENTS.md) y en las [fichas](../rules/README.md); el mapa de carpetas, en [arbol.md](arbol.md); y lo que hace cada área, en su ficha, como [Roles](../features/roles.md).

## El recorrido de un pedido

```mermaid
flowchart TD
  A["Llega un pedido"] --> B["Se comprueba quién es y en qué organización está"]
  B --> C["Se comprueban el módulo y el permiso"]
  C --> D["El controller lo traduce a una operación"]
  D --> E["El servicio aplica las reglas"]
  E --> F["El repositorio lee y guarda en la base"]
  F --> G["La respuesta vuelve a la pantalla"]
  E -.-> H["Lo que puede esperar queda en una cola"]
```

**Por ejemplo:** para crear un rol, el pedido entra por `RolesController`, `RoleService` comprueba que nadie dé un permiso que no tiene y `RoleRepository` lo guarda. El recorrido completo, desde el clic, está en [Seguir un pedido completo](../guides/leer-backend.md).

## Partes

| Parte | Qué cubre |
|---|---|
| [Stack y proyectos](backend-stack.md) | Las herramientas que usa el backend y cómo se reparte la solución en proyectos. |
| [Capas y patrón de código](backend-capas.md) | Cómo se separan las capas, dónde va cada archivo y el recorrido de controller a repositorio. |
| [Petición y pipeline HTTP](backend-peticion.md) | Qué sabe el backend de cada petición y por qué pasos pasa antes de llegar a un controller. |
| [Datos, fechas y formatos](backend-datos.md) | Cómo se guarda, se audita y se valida un dato, y cómo se representan fechas, textos y números. |
| [Autenticación y autorización](backend-seguridad.md) | Cómo entra una persona con Identity y OpenIddict, y cómo se decide qué puede hacer. |
| [Observabilidad y trabajos de fondo](backend-operacion.md) | Logs, OpenAPI, health, cuotas, caché y los trabajos que corren sin una petición. |
| [Módulos, hosting y CI](backend-hosting.md) | Cómo es un módulo que se puede sacar, con WhatsApp de ejemplo, cómo se sirve el front y qué corre el CI. |

## Índice por tema

Cada título conserva su número de siempre, así los enlaces de las fichas siguen llevando al lugar correcto.

## 1. Stack

Está en [Stack y proyectos](backend-stack.md#1-stack).

## 2. Solución y proyectos

Está en [Stack y proyectos](backend-stack.md#2-solución-y-proyectos).

## 3. Capas y dependencias

Está en [Capas y patrón de código](backend-capas.md#3-capas-y-dependencias).

## 4. Carpetas y archivos que marcan el patrón

Está en [Capas y patrón de código](backend-capas.md#4-carpetas-y-archivos-que-marcan-el-patrón).

## 5. Patrón MVC: controller → servicio → repositorio

Está en [Capas y patrón de código](backend-capas.md#5-patrón-mvc-controller--servicio--repositorio).

## 6. Result pattern y manejo de errores

Está en [Capas y patrón de código](backend-capas.md#6-result-pattern-y-manejo-de-errores).

## 7. Inyección de dependencias

Está en [Capas y patrón de código](backend-capas.md#7-inyección-de-dependencias).

## 8. Contexto de la petición

Está en [Petición y pipeline HTTP](backend-peticion.md#8-contexto-de-la-petición).

## 9. Persistencia

Desde el plan aplicá [ciclo de vida, históricos y escala](../rules/ciclo-de-vida.md) a las tablas y a las consultas. La [ADR 0084](../decisions/0084-ciclo-de-vida.md) define qué medir antes de cambiar de almacenamiento.

Está en [Datos, fechas y formatos](backend-datos.md#9-persistencia).

## 10. Auditoría

Está en [Datos, fechas y formatos](backend-datos.md#10-auditoría).

## 11. Fechas, UTC y zonas horarias

Está en [Datos, fechas y formatos](backend-datos.md#11-fechas-utc-y-zonas-horarias).

## 12. Idioma, traducciones y resources

Está en [Datos, fechas y formatos](backend-datos.md#12-idioma-traducciones-y-resources).

## 13. Autenticación: Identity + OpenIddict

Está en [Autenticación y autorización](backend-seguridad.md#13-autenticación-identity--openiddict).

## 14. Autorización

Está en [Autenticación y autorización](backend-seguridad.md#14-autorización).

## 15. WhatsApp: un módulo quitable

Está en [Módulos, hosting y CI](backend-hosting.md#15-whatsapp-un-módulo-quitable).

## 16. Pipeline HTTP (`Program.cs`)

Está en [Petición y pipeline HTTP](backend-peticion.md#16-pipeline-http-programcs).

## 17. Logging, OpenAPI, health, rate limiting, caché

Está en [Observabilidad y trabajos de fondo](backend-operacion.md#17-logging-openapi-health-rate-limiting-caché).

## 18. Representación y formato de datos (unificado)

Está en [Datos, fechas y formatos](backend-datos.md#18-representación-y-formato-de-datos-unificado).

## 19. Front y hosting

Está en [Módulos, hosting y CI](backend-hosting.md#19-front-y-hosting).

## 20. Reglas de datos que se aplican solas

Está en [Datos, fechas y formatos](backend-datos.md#20-reglas-de-datos-que-se-aplican-solas).

## 21. Trabajos de fondo

Está en [Observabilidad y trabajos de fondo](backend-operacion.md#21-trabajos-de-fondo).

## 22. Qué corre el CI

Está en [Módulos, hosting y CI](backend-hosting.md#22-qué-corre-el-ci).
