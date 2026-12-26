---
title: "API, contrato y front"
sidebarTitle: "Todas las de este tema"
icon: "list"
description: "Cómo se entienden el back y el front."
---

- **0002** (heredada, enmendada). Cada body o query de entrada tiene su contrato en `Api/Contracts/<Área>`, con mapeo manual. Las respuestas son los `*Response` de Application, o un `*HttpResponse` si llevan value objects o son de protocolo.
- **0003** (heredada). Sin eventos de dominio.
- **0004** (heredada). Roles es el área de referencia para copiar.
- **0005** (heredada). Sin versionado de API: el primer cambio incompatible trae `Asp.Versioning`.
- **0016**. El front genera sus tipos desde `docs/contracts/openapi.json`, y el CI de cada repo verifica que no haya diferencias; el del front, contra la rama del back con el mismo nombre.
- **0022**. Las integraciones usan las mismas claves de configuración que ArquitecturaBase (`Authentication:Google:*`, `Email:Smtp:*`, `WhatsApp:*`). Gmail por SMTP también en desarrollo; los secretos, solo en user-secrets o variables de entorno (`scripts/secretos/`).
- **0029**. Accesibilidad WCAG 2.2 AA, con `vitest-axe` en cada test de pantalla, y diseño adaptable a 390, 768 y 1440 px, declarado por columna.
