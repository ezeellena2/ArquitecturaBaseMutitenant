# ArquitecturaBaseMultitenant

Plantilla multitenant **B2B + B2C**: una persona tiene una sola cuenta con dos accesos que no se mezclan, **como persona** y **como empresa**, y cada organización puede tener su página pública en un subdominio. Trae los accesos y la mecánica; no trae módulos de negocio. Usa .NET 10, Aspire 13.6 y PostgreSQL. El front vive en `../ArquitecturaBaseMutitenantFront`.

Trae cuatro módulos que se pueden sacar: WhatsApp, Asistente, Formularios e Integraciones.

## Empezá por acá

| Quiero… | Abrí |
|---|---|
| trabajar con mi IA desde un clon nuevo | [Instrucciones del repositorio](AGENTS.md) y [crear un plan con Premisas](docs/guides/nuevo-desarrollo.md#premisas-del-plan) |
| levantarlo en mi máquina | [Levantar en local](docs/despliegue/levantar-en-local.md) |
| entender cómo viaja un pedido | [Desarrollo](docs/architecture/README.md) |
| leer el código sin perderme | [Cómo leer un flujo del backend](docs/guides/leer-backend.md) |
| sumar un área | [Agregar un área](docs/guides/agregar-un-area.md) |
| saber qué regla se aplica y por qué | [Reglas](docs/rules/README.md) · [Decisiones](docs/decisions/README.md) |
| configurarlo o desplegarlo | [Despliegue](docs/despliegue/README.md) |
| ver qué sigue | [Hoja de ruta](docs/plans/plan-de-desarrollo.md) |

La misma documentación, con buscador y con el manual de uso: <https://arquitectura-base-multitenant.mintlify.site>.

## Preparar Git

La [descarga guiada](docs/despliegue/levantar-en-local.md#requisitos) prepara ambos clones. Al compilar el AppHost local también se verifican los [hooks de calidad](scripts/hooks/README.md#instalación). Cada copia conserva su propia configuración.

## Probar

```powershell
dotnet build ArquitecturaBaseMultitenant.slnx
dotnet test --project tests/ArquitecturaBaseMultitenant.Domain.UnitTests/ArquitecturaBaseMultitenant.Domain.UnitTests.csproj
node scripts/tocado.mjs
```

El último prueba solo lo que cambiaste. La integración necesita Docker abierto. Cómo se entrega un cambio: [Forma de trabajo](AGENTS.md#forma-de-trabajo). Los agentes de IA empiezan por [`AGENTS.md`](AGENTS.md).
