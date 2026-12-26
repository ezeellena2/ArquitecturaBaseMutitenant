---
title: "Módulos, hosting y CI"
sidebarTitle: "Módulos, front y CI"
icon: "boxes"
description: "Cómo es un módulo que se puede sacar, con WhatsApp de ejemplo, cómo se sirve el front y qué corre el CI."
---

## 15. WhatsApp: un módulo quitable

[Módulos](/rules/modulos) define el límite quitable; [WhatsApp](/features/whatsapp) describe disponibilidad, webhook, bot, mensajes y cuotas. [Configuración](/despliegue/index) y [plantillas](/operations/whatsapp-plantillas) explican la operación. El [Asistente](/features/asistente) usa la misma composición neutral.

## 19. Front y hosting

- El SPA vive en `../ArquitecturaBaseMutitenantFront`. El SPA y la Api se sirven desde el **mismo origen en cada host**, el dominio principal y cada `<slug>.plataforma.com`: en producción desde wwwroot, con DNS y certificado comodín; en desarrollo, con el proxy de Vite por host (`*.localtest.me`). **No hay CORS**, tampoco en los subdominios.
- Los prefijos del back son una lista a mano, `SpaExtensions.BackendPrefixes`, y se atienden igual en todos los hosts; lo demás cae en el SPA. Incluye `/swagger` y `/openapi` para que fuera de Development devuelvan 404 en vez del SPA. Un prefijo nuevo se suma ahí, al `SpaHostingTests` y al `server.proxy` de `vite.config.ts` ([prefijo de backend](/guides/prefijo-de-backend)).
- En desarrollo, el issuer es `https://localtest.me:5174/`: AppHost pasa el mismo valor a Api, Vite y RealE2ESetup. Los callbacks fijos son del dominio principal; los dinámicos conservan origen y puerto del subdominio publicado. Google registra `https://localtest.me:5174/signin-google`. No se siembran sitios de ejemplo en Development.
- **Encabezados:** toda respuesta, también los 4xx y 5xx, lleva `X-Content-Type-Options`, `Referrer-Policy`, una `Permissions-Policy` que apaga cámara, micrófono, ubicación, pagos, USB y sensores, y la CSP. Fuera de Development, HSTS dura un año e incluye los subdominios, donde viven las páginas públicas de las organizaciones. La CSP se arma por directivas, sin scripts en línea ni eval y con `object-src 'none'`; los estilos en línea de los componentes son la única excepción y viven solo en `style-src`. Un módulo suma orígenes https a `script-src`, `frame-src` o `connect-src` con `IContentSecurityPolicySource`, y el núcleo los valida al arrancar: WhatsApp aporta el SDK y los marcos de Meta.
- La arquitectura del front está en `../ArquitecturaBaseMutitenantFront/docs/architecture/frontend.md`.

## 22. Qué corre el CI

`.github/workflows/ci.yml` prueba en cada subida lo más cercano al cambio, en unos diez minutos. Todo junto corre una vez por noche y una al cerrar un grupo de PR. Usa solo el checkout del back ([arnés](/architecture/arnes#5-el-arnés-se-verifica-a-sí-mismo)). El trabajo «Elegir qué se prueba» decide con [`alcance-ci.mjs`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/scripts/arneses/reglas/alcance-ci.mjs) y lo deja escrito en el resumen de la corrida:

**Qué corre el CI en un cambio y de noche:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#EEF2FF','primaryBorderColor':'#4F46E5','primaryTextColor':'#312E81','lineColor':'#4F46E5','edgeLabelBackground':'#EEF2FF','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Llega un PR o una subida a main"] --> B["Se elige qué probar según lo que cambió"]
  B -->|"Hay que probar"| C["Formato, compilación y pruebas elegidas"]
  B -->|"Ya pasó, o es solo del manual"| D["No se compila ni se prueba otra vez"]
  H["De noche si main cambió, o a mano"] --> I["Se prueba todo, con cobertura"]
  C --> E["Un solo resultado"]
  I --> E
  E -->|"Rojo en main"| F["Se abre el aviso «main en rojo»"]
```

| Cuándo | Qué corre |
|---|---|
| Un PR | formato de los `.cs` tocados, compilación, tests rápidos, contrato, reglas y las clases de integración más cercanas. Un push nuevo corta la corrida vieja del PR |
| Un PR solo del manual, sobre un `main` en verde | reglas, dependencias y el sitio |
| Una subida a `main` | nada más si ese contenido ya pasó en su PR contra `main` (compara el árbol de git, y el resumen enlaza esa corrida); un PR que sale de otro PR no cuenta. Si no, la misma selección contra el commit anterior. Con `main` en rojo no se recorta: corre todo lo que toca el cambio desde el último verde |
| De noche, si `main` cambió, y a mano con `gh workflow run ci.yml` | todo, con la cobertura |

**Cómo se eligen las clases de integración** ([`scripts/tocado/`](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/scripts/tocado/destinos.mjs)): la carpeta de cada archivo dice su área o módulo, y se suman las clases que nombran los tipos cambiados y las que corren siempre (aislamiento, permisos, rutas, arranque y modelo). Si un archivo de un módulo cumple un contrato del núcleo que usa otro módulo, corren también las de ese otro. Una migración suma todas las de migraciones. Lo que usan todas las áreas (guardado, tenant, permisos, puertos entre módulos) corre un conjunto representativo. **Al subir corren las más cercanas al cambio** hasta juntar 30 minutos sumados: las que se tocaron, las que nombran los tipos cambiados, las del mismo tema y las del área. Las que corren siempre entran aunque no quede lugar. El resumen de la corrida nombra las que esperan la pasada completa. Si una de esas falla de noche, se abre «main en rojo». Los paquetes y los proyectos corren todo. Las clases se reparten en trabajos de unos 3 minutos según `Support/api-test-durations.json`.

| Trabajo | Qué hace |
|---|---|
| Verificar formato | `dotnet format --verify-no-changes` |
| Compilar y tests rápidos | los tests de los scripts, las reglas del cambio, el detector `realinear-docs` (informativo: no frena), `dotnet build` en Release, la comparación de `docs/contracts/openapi.json` y `assistant-actions.json` con los generados, y los tests de Domain y Application |
| Reglas de arquitectura | los tests de ArchitectureTests |
| Integración N de M | las clases elegidas, con el Docker del runner para Testcontainers |
| `build-and-test` | junta el resultado de los anteriores en un solo check. Un trabajo salteado solo vale si se eligió saltearlo |
| Avisar si main queda en rojo | si falla una subida a `main` o una pasada completa, abre el issue «main en rojo». Lo cierra el verde que vuelve a probar lo que falló: tras una pasada completa en rojo, otra pasada completa |

Cada trabajo en rojo escribe en su resumen qué falló y el comando para repetirlo en la PC.

Los tests corren con `--hangdump`: si ninguno avanza en 10 minutos, se corta la corrida y queda el volcado como artefacto.

| Otro workflow | Cuándo | Qué hace |
|---|---|---|
| `docs-site.yml` | push a `main` que toca `docs/` o `scripts/docs-site/` | prueba el convertidor, arma la web, la valida con la CLI de Mintlify y la deja en la rama `docs-site` |
| `bot-pruebas.yml` | cambios en `.github/bot/` o en los workflows del bot | los tests del orquestador del bot |
| `bot-planificar.yml` · `bot-programar.yml` | a mano o desde Jira | el [bot de desarrollo](/guides/bot-de-desarrollo) |
