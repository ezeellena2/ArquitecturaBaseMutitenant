---
title: "Arquitectura del backend"
sidebarTitle: "Resumen"
icon: "compass"
description: "Las piezas del back y el camino que hace un pedido."
---

Cómo está hecho el backend por dentro: por dónde pasa un pedido, qué hace cada capa y qué corre sin que nadie lo pida. La plantilla trae los accesos y la separación entre organizaciones, y cada producto agrega sus módulos. Las reglas están en [AGENTS.md](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/AGENTS.md) y en las [fichas](/rules/index); el mapa de carpetas, en [arbol.md](/architecture/arbol); y lo que hace cada área, en su ficha, como [Roles](/features/roles).

## El recorrido de un pedido

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Llega un pedido"] --> B["Se comprueba quién es y en qué organización está"]
  B --> C["Se comprueban el módulo y el permiso"]
  C --> D["El controller lo traduce a una operación"]
  D --> E["El servicio aplica las reglas"]
  E --> F["El repositorio lee y guarda en la base"]
  F --> G["La respuesta vuelve a la pantalla"]
  E -.-> H["Lo que puede esperar queda en una cola"]
```

**Por ejemplo:** para crear un rol, el pedido entra por `RolesController`, `RoleService` comprueba que nadie dé un permiso que no tiene y `RoleRepository` lo guarda. El recorrido completo, desde el clic, está en [Seguir un pedido completo](/guides/leer-backend).

## Partes

| Parte | Qué cubre |
|---|---|
| [Stack y proyectos](/architecture/backend-stack) | Las herramientas que usa el backend y cómo se reparte la solución en proyectos. |
| [Capas y patrón de código](/architecture/backend-capas) | Cómo se separan las capas, dónde va cada archivo y el recorrido de controller a repositorio. |
| [Petición y pipeline HTTP](/architecture/backend-peticion) | Qué sabe el backend de cada petición y por qué pasos pasa antes de llegar a un controller. |
| [Datos, fechas y formatos](/architecture/backend-datos) | Cómo se guarda, se audita y se valida un dato, y cómo se representan fechas, textos y números. |
| [Autenticación y autorización](/architecture/backend-seguridad) | Cómo entra una persona con Identity y OpenIddict, y cómo se decide qué puede hacer. |
| [Observabilidad y trabajos de fondo](/architecture/backend-operacion) | Logs, OpenAPI, health, cuotas, caché y los trabajos que corren sin una petición. |
| [Módulos, hosting y CI](/architecture/backend-hosting) | Cómo es un módulo que se puede sacar, con WhatsApp de ejemplo, cómo se sirve el front y qué corre el CI. |

## Índice por tema

Cada título conserva su número de siempre, así los enlaces de las fichas siguen llevando al lugar correcto.

## 1. Stack

Está en [Stack y proyectos](/architecture/backend-stack#1-stack).

## 2. Solución y proyectos

Está en [Stack y proyectos](/architecture/backend-stack#2-solución-y-proyectos).

## 3. Capas y dependencias

Está en [Capas y patrón de código](/architecture/backend-capas#3-capas-y-dependencias).

## 4. Carpetas y archivos que marcan el patrón

Está en [Capas y patrón de código](/architecture/backend-capas#4-carpetas-y-archivos-que-marcan-el-patrón).

## 5. Patrón MVC: controller → servicio → repositorio

Está en [Capas y patrón de código](/architecture/backend-capas#5-patrón-mvc-controller--servicio--repositorio).

## 6. Result pattern y manejo de errores

Está en [Capas y patrón de código](/architecture/backend-capas#6-result-pattern-y-manejo-de-errores).

## 7. Inyección de dependencias

Está en [Capas y patrón de código](/architecture/backend-capas#7-inyección-de-dependencias).

## 8. Contexto de la petición

Está en [Petición y pipeline HTTP](/architecture/backend-peticion#8-contexto-de-la-petición).

## 9. Persistencia

Desde el plan aplicá [ciclo de vida, históricos y escala](/rules/ciclo-de-vida) a las tablas y a las consultas. La [ADR 0084](/decisions/0084-ciclo-de-vida) define qué medir antes de cambiar de almacenamiento.

Está en [Datos, fechas y formatos](/architecture/backend-datos#9-persistencia).

## 10. Auditoría

Está en [Datos, fechas y formatos](/architecture/backend-datos#10-auditoría).

## 11. Fechas, UTC y zonas horarias

Está en [Datos, fechas y formatos](/architecture/backend-datos#11-fechas-utc-y-zonas-horarias).

## 12. Idioma, traducciones y resources

Está en [Datos, fechas y formatos](/architecture/backend-datos#12-idioma-traducciones-y-resources).

## 13. Autenticación: Identity + OpenIddict

Está en [Autenticación y autorización](/architecture/backend-seguridad#13-autenticación-identity--openiddict).

## 14. Autorización

Está en [Autenticación y autorización](/architecture/backend-seguridad#14-autorización).

## 15. WhatsApp: un módulo quitable

Está en [Módulos, hosting y CI](/architecture/backend-hosting#15-whatsapp-un-módulo-quitable).

## 16. Pipeline HTTP (`Program.cs`)

Está en [Petición y pipeline HTTP](/architecture/backend-peticion#16-pipeline-http-programcs).

## 17. Logging, OpenAPI, health, rate limiting, caché

Está en [Observabilidad y trabajos de fondo](/architecture/backend-operacion#17-logging-openapi-health-rate-limiting-caché).

## 18. Representación y formato de datos (unificado)

Está en [Datos, fechas y formatos](/architecture/backend-datos#18-representación-y-formato-de-datos-unificado).

## 19. Front y hosting

Está en [Módulos, hosting y CI](/architecture/backend-hosting#19-front-y-hosting).

## 20. Reglas de datos que se aplican solas

Está en [Datos, fechas y formatos](/architecture/backend-datos#20-reglas-de-datos-que-se-aplican-solas).

## 21. Trabajos de fondo

Está en [Observabilidad y trabajos de fondo](/architecture/backend-operacion#21-trabajos-de-fondo).

## 22. Qué corre el CI

Está en [Módulos, hosting y CI](/architecture/backend-hosting#22-qué-corre-el-ci).
