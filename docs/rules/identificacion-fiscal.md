# Identificación fiscal y documentos (CUIT, CUIL, DNI)

**Regla:** todo identificador fiscal o de persona es un `TaxId` con **país + tipo + número**, guardado **solo con dígitos** y validado con el algoritmo de su tipo. El formato con guiones es solo de presentación.

## Cómo se hace
1. **Entrada:** `{ "type": "AR-CUIT", "number": "20123456786" }`. `TaxIdTypes.Code` es único por país y tipo; Application busca ese código y deriva el país del catálogo. Si recibe también `country`, comprueba que coincida con `TaxIdTypes.CountryCode`.
2. **Tipo habilitado:** `ValidTaxIdType()` lo controla contra `ITaxIdTypeCatalog` para un dato nuevo ([datos-de-referencia](datos-de-referencia.md)).
3. **Número:** `TaxId.Create(país, tipo del catálogo, texto)` quita guiones, puntos y espacios, corre el algoritmo del tipo (`ValidatorKey`) y devuelve `Result<TaxId>`; el error es `TaxIds.TaxId.Invalid`, atado al campo.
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
- `TaxCountry character(2)`, `TaxType` y `TaxNumber` con dígitos solos; `TaxId.Create` limita el tipo a 16 caracteres.
- Unicidad por organización cuando el dato lo pide: dos empresas de la misma organización no comparten identificación (índice `UniqueKeys.CompanyTaxId`).
### Mostrar y cargar
- **Back:** `DisplayFormatter` da `20-12345678-6`, el tipo `taxId` de `docs/contracts/format-cases.json`.
- **Front:** `TaxIdText` muestra; `TaxIdNumberField` toma máscara y largo del catálogo y valida con `stdnum` mientras se escribe. Decide el back ([formatos del front](../../../ArquitecturaBaseMutitenantFront/docs/rules/formatos.md)).

## Prohibido
| Qué | Por qué | Lo frena |
|---|---|---|
| Un `string` suelto para un CUIT | se saltea el verificador | la revisión (ningún test) |
| Guardarlo con guiones o sin validar el verificador | el mismo número no se reconoce | `TaxIdTests` (lo que arma `TaxId.Create`), la revisión |
| Suponer que todos son argentinos | el tipo sale del catálogo y del país | `ReferenceDataHardcodeTests` |
| Copiar un CUIT de ejemplo de internet | puede ser de una persona real | la revisión: se usan los calculados de `format-cases.json` |
## Copiá de
- `Domain/ValueObjects/TaxId.cs` · `Domain/ValueObjects/TaxIdValidators/ArgentineCuitValidator.cs`
## Lo verifica
- `TaxIdTests` (E6): dígitos solos, verificador, prefijos, separadores quitados y los once ceros.
- `DisplayFormatterTests` (E1): el formato con guiones de `format-cases.json`.
- `ReferenceDataCatalogTests` (E1): cada tipo fiscal habilitado es de un país habilitado.
## Detalle
[backend.md §20](../architecture/backend-datos.md#20-reglas-de-datos-que-se-aplican-solas) · [datos-de-referencia.md](../architecture/datos-de-referencia.md)
