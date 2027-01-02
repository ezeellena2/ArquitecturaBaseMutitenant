---
title: "Fechas y zonas horarias"
sidebarTitle: "Fechas y horas"
icon: "calendar"
---

<Info>
**Regla:** guardá los instantes en **UTC**. La API acepta `Z` o un desplazamiento explícito, normaliza a UTC y responde con `Z`. Una fecha sin hora es `DateOnly`. Para mostrar usá `shared/format` en el front y `DisplayFormatter` en correos y WhatsApp.
</Info>

**El camino de una fecha, desde que llega hasta que se muestra:**

```mermaid
%%{init: {'theme':'base','themeVariables':{'primaryColor':'#ECFDF5','primaryBorderColor':'#059669','primaryTextColor':'#064E3B','lineColor':'#059669','edgeLabelBackground':'#ECFDF5','fontSize':'15px'},'flowchart':{'nodeSpacing':24,'rankSpacing':34,'padding':9,'wrappingWidth':150}}}%%
flowchart TD
  A["Llega una fecha en el pedido"] -->|"Tiene hora"| B["Se pasa a UTC; sin zona indicada, 400"]
  A -->|"Es solo una fecha"| C["Se toma tal cual, sin zona"]
  B --> D["Se guarda en la base"]
  C --> D
  D --> E["La API la devuelve; con Z si tiene hora"]
  E --> F["Se muestra según la cultura y, si tiene hora, la zona"]
```

## Cómo se hace
1. **Reloj:** `TimeProvider` inyectado, `timeProvider.GetUtcNow().UtcDateTime`; en los tests, `FakeTimeProvider`.
2. **Instante:** `DateTime` con sufijo **`Utc`** (`CreatedAtUtc`, `ExpiresAtUtc`) y columna `timestamptz`.
3. **Fecha civil** (vencimiento, nacimiento): `DateOnly`, columna `date`. **Hora civil** (horario de atención): `TimeOnly`, columna `time`.
4. **JSON:** `"2026-09-27T17:35:00Z"`, `"2026-09-27"` y `"14:30:00"`. Un instante sin offset se rechaza con 400.
5. **Días civiles.** Usá `ITimeZoneService.GetDayRangeUtc(fecha, zona)` con la zona del contexto. Calculá el inicio y el fin de un mes con sus límites civiles. Sumar 24 horas a un instante puede dejar afuera parte del día o incluir horas del siguiente.
6. **Pruebas de períodos.** Para consultar el mes de un consumo, usá el instante del consumo y la zona que rige ese período. Probá el cambio de mes con reloj controlado antes y al llegar a la medianoche local. En el Asistente, el uso de la organización sigue su mes lógico y el tope personal sigue UTC.

```csharp
if (text is null
    || !IsoInstant().IsMatch(text)
    || !DateTime.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.RoundtripKind, out var parsed)
    || parsed.Kind == DateTimeKind.Unspecified
    || !DateTimeOffset.TryParse(text, CultureInfo.InvariantCulture, DateTimeStyles.None, out var withOffset))
{
    throw new JsonException("Dates must be ISO 8601 with an explicit offset, for example 2026-09-18T17:32:00Z.");
}
```
### Zonas
- **Zona efectiva:** la de la cuenta; si no hay, la de la empresa de la pantalla; si no, `TenantSettings.DefaultTimeZoneId`; al principio, la zona por defecto de la cultura. Son IDs IANA.
- `ValidTimeZone()` acepta solo una zona habilitada de `ITimeZoneCatalog`; `ITimeZoneService` hace la aritmética.
- **Offset:** `ITimeZoneService.GetUtcOffset(id, instantUtc)` para un instante dado, también histórico; la sobrecarga sin instante usa «ahora». El offset de hoy no sirve para otra fecha y nunca se guarda.
- **Catálogo:** `GET /api/reference-data` (o `/api/reference-data/time-zones`) devuelve los IDs y las ciudades traducidas ([Monedas, países y zonas](/rules/datos-de-referencia)).
### Mostrar una fecha
- **Solo con números:** con hora, después de una coma (`dd/MM/yyyy, HH:mm`; `MM/dd/yyyy, h:mm tt`); nunca la fecha larga ni el mes en letras.
- El patrón es un dato de `Cultures`, igual para todas las organizaciones; `generar.mjs` rechaza una fuente con el mes en letras o sin la coma.
- `CultureProfiles` fija calendario gregoriano, separadores `/` y `:`, los designadores AM/PM del catálogo y el signo `-`, sin heredar nada del ICU del host.
- **En un correo o WhatsApp:** un instante con `FormatDate`, `FormatTime` o `FormatInstant` en la zona del contexto; una fecha civil con `FormatDate(DateOnly)`; cuánto pasó, con `FormatElapsed` («25 minutos»).
- **Un mes:** sin zona, como rango con `FormatMonthRange`: `MonthRangeStyle.Sentence` («del 01/10/2026 al 31/10/2026») o `MonthRangeStyle.Label` («01/10/2026 – 31/10/2026»).

## Prohibido
| Qué | Por qué | Lo frena |
|---|---|---|
| `DateTime.Now`, `DateTime.UtcNow`, `DateTime.Today`, `DateTimeOffset.Now`, `DateTimeOffset.UtcNow` | el reloj global impide fijar el tiempo en un test | [arnés de reglas](/guides/reglas-del-cambio) y `BannedSymbols.txt` |
| Exponer un instante `DateTime` sin sufijo `Utc`, o con `Kind` distinto de UTC | el consumidor podría interpretarlo en otra zona | el arnés avisa por propiedades sin sufijo. `QueuedMessageShapeTests` verifica el nombre en mensajes. El valor requiere revisión |
| Tomar la zona del servidor como zona de la persona o guardar solo el offset para fechas futuras | el desplazamiento puede cambiar según el día | el arnés avisa por conversiones locales reconocibles |
| Formatear con `ToString("dd/MM/yyyy")` | el formato depende de la cultura | `NoManualFormattingTests` |
| El mes en letras o la fecha larga | la fecha se escribe solo con números | `generar.mjs` (en el patrón), la revisión |

| Excepción | Dónde | Motivo |
|---|---|---|
| `DateTimeKind.Unspecified` al convertir una hora civil | `TimeZoneService` | la hora de pared se interpreta con una zona explícita. El instante resultante se guarda en UTC |
| Fecha con el mes en letras («22 Nov. 2026») | calendario de una pregunta de fecha en un formulario de WhatsApp (`CalendarPicker`) | lo dibuja Meta con su formato; lo que arma la app sigue solo con números |
| `ToString` con formato invariante | `UtcDateTimeConverter`, `DateOnlyConverter`, `TimeOnlyConverter` | escriben el valor técnico del JSON; los declara `NoManualFormattingTests` |
## Copiá de
- `Api/Json/UtcDateTimeConverter.cs` · `Infrastructure/Time/TimeZoneService.cs`
## Lo verifica
- `UtcDateTimeTests`: un instante sin offset se rechaza y la salida lleva `Z`.
- `TimeZoneServiceTests`: rangos de día y offsets, también históricos y con cambio de horario.
- `AssistantUsageMonthTests`: al empezar enero en UTC todavía corresponde diciembre en Buenos Aires hasta la medianoche local.
- `NoManualFormattingTests`: nadie formatea fechas ni números fuera de `DisplayFormatter`.
- `DisplayFormatterTests`: fechas, horas, meses y lo transcurrido, con los casos de `format-cases.json`.
- `CultureProfilesTests`: calendario, separadores y caída de cultura.
## Detalle
[backend.md §11](/architecture/backend-datos#11-fechas-utc-y-zonas-horarias) · [backend.md §18](/architecture/backend-datos#18-representación-y-formato-de-datos-unificado)
