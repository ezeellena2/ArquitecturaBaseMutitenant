---
title: "Datos y persistencia"
sidebarTitle: "Todas las de este tema"
icon: "list"
description: "Cómo se guarda, se versiona y se archiva."
---

- **0001** (heredada). Una sola forma de guardar: cada caso de uso escribe con `IUnitOfWork.ExecuteInTransactionAsync(work, CommitPolicy, ct)`, en una transacción explícita.
- **0006** (heredada, programada: parcial (E10)). El seed es idempotente siempre. Fuera de Development, las migraciones se aplican con un migration bundle; hasta la E10 las aplica el arranque, solo en Development y en los tests.
- **0015**. La auditoría de cambios es automática (`AuditTrailInterceptor`) y se suma a los eventos explícitos, en la misma transacción que el cambio.
- **0019**. Un solo formato de datos: la API usa UTC con `Z`, `DateOnly`, `decimal`, `Money` con moneda ISO, porcentajes como fracción y `null` para vacío; se formatea solo en `shared/format` y `DisplayFormatter`, contra `format-cases.json`.
- **0023**. Concurrencia optimista: `IVersioned` sobre `xmin`, `version` obligatoria al editar o borrar, y 409 `General.ConcurrencyConflict` si otro guardó antes.
- **0024**. Toda la base usa la collation ICU `es-AR`, verificada al arrancar.
- **0025**. Los datos de entrada llegan normalizados: textos limpios por un conversor global y con los topes de `TextLimits`; `Email`, `PhoneNumber` y `TaxId` son value objects.
- **0026**. Los `POST` que crean o envían son idempotentes: `[Idempotent]` con el encabezado `Idempotency-Key` y una reserva por índice único.
- **0036**. Monedas, países, zonas horarias, culturas y tipos de identificación fiscal viven en tablas, cargadas de los estándares (ISO 4217, ISO 3166, IANA y CLDR) por un seed idempotente; nunca en listas del código.
- **0053** (enmendada). Nada que escriba una persona o un modelo se ejecuta como SQL: los catálogos filtran con columnas y operadores de una lista cerrada, y los reportes de la IA usan fuentes tipadas de solo lectura (0074).
- **[Dos versiones conviven](/decisions/0060-dos-versiones-conviven)** (0060, enmendada, programada: parcial (E10)). Dos versiones conviven en cada despliegue: se agrega antes de borrar, un valor nuevo se lee un despliegue antes de escribirse y las colas no pierden lo que una copia no entiende.
- **[Archivos](/decisions/0075-archivos-en-el-nucleo)** (0075, enmendada). Un archivo vive solo en `StoredFiles` (de la organización, con RLS, o de Plataforma); cada módulo declara sus usos y guarda solo el vínculo. Se sube, se descarga y se borra por un solo camino.
- **[Almacenamiento híbrido](/decisions/0081-almacenamiento-hibrido)** (0081, enmendada, programada: parcial (E10-H)). Almacenamiento híbrido por organización: destinos compartidos o dedicados para los datos operativos, con compatibilidad entre los dos, mantenimiento por organización y una herramienta administrativa. En pausa hasta que un cliente lo necesite: hoy hay una sola base.
- **[Históricos y capacidad](/decisions/0084-ciclo-de-vida)** (0084, programada: parcial (E10-R)). Evaluar el ciclo de vida a diez años desde el plan. Separar estado e historial, preservar la integridad y activar almacenamiento adicional solo por medición.
