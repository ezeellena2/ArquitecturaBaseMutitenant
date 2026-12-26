---
title: "Identificación fiscal"
sidebarTitle: "CUIT, CUIL y DNI"
icon: "id-card"
description: "Qué documentos se aceptan y cómo se controla que sean válidos."
---

Los tipos de identificación fiscal (CUIT, CUIL, DNI…) viven en `platform.TaxIdTypes`, con su nombre por cultura en `TaxIdTypeTranslations`. La tabla dice qué tipos existen y con qué algoritmo se valida cada uno; el algoritmo sí es código. Lo común a todos los catálogos está en el [resumen](/architecture/datos-de-referencia).

## Las tablas

| Tabla | Columnas |
|---|---|
| `TaxIdTypes` | `Code` (`AR-CUIT`, PK), `CountryCode` (FK), `Label`, `Mask` (`99-99999999-9`), `ValidatorKey` (`ar-cuit-mod11`), `AppliesTo` (`Person` \| `Company` \| `Both`), `IsEnabled`, `SortOrder?` |
| `TaxIdTypeTranslations` | `TaxIdTypeCode`, `Culture`, `Name` ("CUIT") |

`Companies.TaxIdType` apunta con FK a `TaxIdTypes`.

## De dónde salen

- **Fuente:** la normativa de cada país (AFIP, en Argentina). Las entradas las decide el producto en `tax-id-types.source.json`, y de ahí se genera `tax-id-types.json`.
- **Habilitados por defecto:** los tipos del país habilitado.

## Los algoritmos

El dígito verificador del CUIT es una clase, `ArgentineCuitValidator`, registrada con su `ValidatorKey`. Un país nuevo suma su fila y, si hace falta, su validador.

## Cómo se usan

`ValidTaxIdType()` valida el tipo contra `ITaxIdTypeCatalog`. En el front, el campo es `TaxIdField`.

## Sumar un tipo

Se suma su entrada en `scripts/datos-de-referencia/tax-id-types.source.json` y se regenera `tax-id-types.json`. Si el tipo trae un algoritmo nuevo, también se registra su validador con el `ValidatorKey`.

## Seguí con

[Identificación fiscal](/rules/identificacion-fiscal), la regla para recibir y validar un CUIT, CUIL o DNI.
