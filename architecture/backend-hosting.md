---
title: "Módulos, hosting y CI"
---

Parte de la [arquitectura del backend](/architecture/backend). El módulo quitable de WhatsApp, cómo se sirve el front y qué corre el CI.

## 15. WhatsApp: un módulo quitable

[Módulos](/rules/modulos) define el límite quitable; [WhatsApp](/features/whatsapp) describe disponibilidad, webhook, bot, mensajes y cuotas. [Configuración](/despliegue/index) y [plantillas](/operations/whatsapp-plantillas) explican la operación. El [Asistente](/features/asistente) usa la misma composición neutral.

## 19. Front y hosting

- El SPA vive en `../ArquitecturaBaseMutitenantFront`. El SPA y la Api se sirven desde el **mismo origen en cada host**, el dominio principal y cada `<slug>.plataforma.com`: en producción desde wwwroot, con DNS y certificado comodín; en desarrollo, con el proxy de Vite por host (`*.localtest.me`). **No hay CORS**, tampoco en los subdominios.
- Los prefijos del back son una lista a mano, `SpaExtensions.BackendPrefixes`, y se atienden igual en todos los hosts; lo demás cae en el SPA. Incluye `/swagger` y `/openapi` para que fuera de Development devuelvan 404 en vez del SPA. Un prefijo nuevo se suma ahí, al `SpaHostingTests` y al `server.proxy` de `vite.config.ts` ([prefijo de backend](/guides/prefijo-de-backend)).
- En desarrollo, el issuer es `https://localtest.me:5174/`: AppHost pasa el mismo valor a Api, Vite y RealE2ESetup. Los callbacks fijos son del dominio principal; los dinámicos conservan origen y puerto del subdominio publicado. Google registra `https://localtest.me:5174/signin-google`. No se siembran sitios de ejemplo en Development.
- **Encabezados:** toda respuesta, también los 4xx y 5xx, lleva `X-Content-Type-Options`, `Referrer-Policy`, una `Permissions-Policy` que apaga cámara, micrófono, ubicación, pagos, USB y sensores, y la CSP. Fuera de Development, HSTS dura un año e incluye los subdominios, donde viven las páginas públicas de las organizaciones. La CSP se arma por directivas, sin scripts en línea ni eval y con `object-src 'none'`; los estilos en línea de los componentes son la única excepción y viven solo en `style-src`. Un módulo suma orígenes https a `script-src`, `frame-src` o `connect-src` con `IContentSecurityPolicySource`, y el núcleo los valida al arrancar: WhatsApp aporta el SDK y los marcos de Meta.
- La arquitectura del front está en `../ArquitecturaBaseMutitenantFront/docs/architecture/frontend.md`.

## 22. Qué corre el CI

`.github/workflows/ci.yml` corre en cada PR y en cada push a `main`; un push nuevo a un PR corta la corrida vieja de ese PR. Usa solo el checkout del back ([arnés](/architecture/arnes#5-el-arnés-se-verifica-a-sí-mismo)). Los trabajos corren a la vez:

| Trabajo | Qué hace |
|---|---|
| Verificar formato | `dotnet format --verify-no-changes` sobre la solución |
| Compilar y tests rápidos | los tests del generador de datos de referencia, los `*.test.mjs` de los arneses y del reparto de la integración, el detector `realinear-docs` (informativo: no frena), `dotnet build` en Release, la comparación de `docs/contracts/openapi.json` y `assistant-actions.json` con los generados, y los tests de Domain, Application y Architecture |
| Integración, en cuatro partes | cada parte compila los tests de integración y corre un cuarto de las clases, repartidas según lo que tardaron en la última medición (`Support/repartir-clases.mjs`), con el Docker del runner para Testcontainers |
| `build-and-test` | junta el resultado de los anteriores en un solo check |
| Avisar si main queda en rojo | solo en un push a `main`: abre el issue «main en rojo» si falla, y lo cierra cuando el último commit de `main` vuelve a verde |

Los tests corren con `--hangdump`: si ninguno avanza en 10 minutos, se corta la corrida y queda el volcado como artefacto.

| Otro workflow | Cuándo | Qué hace |
|---|---|---|
| `docs-site.yml` | push a `main` que toca `docs/` o `scripts/docs-site/` | prueba el convertidor, arma la web, la valida con la CLI de Mintlify y la deja en la rama `docs-site` |
| `bot-pruebas.yml` | cambios en `.github/bot/` o en los workflows del bot | los tests del orquestador del bot |
| `bot-planificar.yml` · `bot-programar.yml` | a mano o desde Jira | el [bot de desarrollo](/guides/bot-de-desarrollo) |
