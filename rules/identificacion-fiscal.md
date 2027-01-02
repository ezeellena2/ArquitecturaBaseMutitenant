---
title: "Identificación fiscal y documentos (CUIT, CUIL, DNI)"
sidebarTitle: "CUIT, CUIL y DNI"
icon: "id-card"
---

<Info>
**Regla:** Usá `TaxId` con **país, tipo y número**. El número se guarda como texto de dígitos ASCII para conservar los ceros iniciales. Validar el formato o el dígito verificador no acredita la identidad de la persona.
</Info>

**Qué se hace con un CUIT o DNI hasta guardarlo:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#ECFDF5','primaryBorderColor':'#059669','primaryTextColor':'#064E3B','lineColor':'#059669','edgeLabelBackground':'#ECFDF5','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Llega el número; el tipo se indica o sale del país"] --> B["Se comprueba que el tipo esté habilitado y corresponda"]
  B -->|"No"| E["Rechazo: identificación inválida"]
  B -->|"Sí"| C["Se quitan guiones, puntos y espacios"]
  C --> D["Se comprueba el largo o el dígito verificador"]
  D -->|"No pasa"| E
  D -->|"Pasa"| F["Se guardan país, tipo y solo los dígitos"]
```

## Cómo se hace
1. **Entrada:** `{ "type": "AR-CUIT", "number": "20123456786" }`. `TaxIdTypes.Code` es único por país y tipo; Application busca ese código y deriva el país del catálogo. Si recibe también `country`, comprueba que coincida con `TaxIdTypes.CountryCode`.
2. **Tipo habilitado.** Para un dato nuevo Application consulta `ITaxIdTypeCatalog` y comprueba que el tipo esté habilitado y corresponda al uso ([Monedas, países y zonas](/rules/datos-de-referencia)). `TaxId.Create` no comprueba la habilitación.
3. **Número.** `TaxId.Create(país, tipo del catálogo, texto)` comprueba la correspondencia con el país, quita guiones, puntos y espacios y aplica el algoritmo del tipo (`ValidatorKey`). Si falla devuelve `TaxIds.TaxId.Invalid`.
4. **Salida (JSON):** `{ "country": "AR", "type": "AR-CUIT", "number": "20123456786" }`; `type` significa lo mismo en la entrada y en la salida.

```csharp
var valid = type.ValidatorKey switch
{
    "ar-cuit-mod11" => ArgentineCuitValidator.IsValid(digits),
    "ar-dni-length" => digits.Length is 7 or 8,
    _ => false,
};
```
### Tipos y algoritmos
- Los tipos habilitados, sus etiquetas y máscaras salen de `ITaxIdTypeCatalog`. Hoy: `CUIT` y `CUIL` (11 dígitos con verificador) y `DNI` (7 u 8 dígitos), de Argentina.
- Sumar otro país es sumar sus datos y, si su algoritmo es nuevo, un validador en `Domain/ValueObjects/TaxIdValidators/`.
- **CUIT y CUIL:** los 10 primeros dígitos por `5 4 3 2 7 6 5 4 3 2`, sumados; `v = 11 − (suma mod 11)`; si `v = 11`, el dígito es `0`; si `v = 10`, es inválido.
- Ejemplo: `20-12345678-6` es válido (suma 148, 148 mod 11 = 5, 11 − 5 = 6).
- Prefijos admitidos: 20, 23, 24 y 27 (personas); 30, 33 y 34 (empresas). Once ceros nunca son válidos: `00` no es un prefijo admitido.
### El tipo según el país, en Empresas
- La ficha de Empresa pide solo el número. El tipo es el primero habilitado del país de la organización (la región de `TenantSettings.DefaultCulture`) que aplica a empresas (`Company` o `Both`), por `SortOrder` y después por código. En Argentina, la CUIT.
- Si el número no cambió, se conserva el tipo guardado. Un país sin tipo para empresas no admite número (`TaxIds.TaxId.Invalid`). Lo resuelve `CompanyReferenceDataResolver`.
### En la base
- Empresas persiste `TaxCountry`, `TaxType` y `TaxNumber` por separado. La restricción de dígitos se aplica a `TaxNumber`. `TaxId.Restore` reconstruye el dato ya validado al leerlo.
- Unicidad por organización cuando el dato lo pide: dos empresas de la misma organización no comparten identificación (índice `UniqueKeys.CompanyTaxId`).
### Mostrar y cargar
- **Back:** `DisplayFormatter` da `20-12345678-6`, el tipo `taxId` de `docs/contracts/format-cases.json`.
- **Front:** `TaxIdText` muestra; `TaxIdNumberField` toma máscara y largo del catálogo y valida con `stdnum` mientras se escribe. Decide el back ([formatos del front](https://github.com/ezeellena2/ArquitecturaBaseMutitenant/blob/main/../ArquitecturaBaseMutitenantFront/docs/rules/formatos.md)).

## Prohibido
| Qué | Por qué | Lo frena |
|---|---|---|
| Un documento suelto o un entero en lugar de `TaxId` | se puede perder el tipo o un cero inicial | el [arnés del cambio](/guides/reglas-del-cambio) avisa sobre propiedades sospechosas en Domain |
| Armar un documento nuevo con `Restore` | omite las validaciones de `Create` | el arnés avisa si reconoce datos del pedido. `TaxIdTests` prueba `Create` |
| Fijar el tipo en el código | el tipo sale del catálogo y del país | el arnés frena los literales `AR-CUIT`, `AR-CUIL` y `AR-DNI` en C# productivo. `ReferenceDataHardcodeTests` revisa el catálogo completo |
| Copiar un CUIT de ejemplo de internet | puede ser de una persona real | la revisión: se usan los calculados de `format-cases.json` |
## Copiá de
- `Domain/ValueObjects/TaxId.cs` · `Domain/ValueObjects/TaxIdValidators/ArgentineCuitValidator.cs`
## Lo verifica
- `TaxIdTests`: dígitos solos, verificador, prefijos, separadores quitados y los once ceros.
- `DisplayFormatterTests`: el formato con guiones de `format-cases.json`.
- `ReferenceDataCatalogTests`: cada tipo fiscal habilitado es de un país habilitado.
## Detalle
[backend.md §20](/architecture/backend-datos#20-reglas-de-datos-que-se-aplican-solas) · [datos-de-referencia.md](/architecture/datos-de-referencia)
