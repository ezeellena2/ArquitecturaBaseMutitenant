---
title: "Identidad y cuentas"
sidebarTitle: "Todas las de este tema"
icon: "list"
description: "Cómo se crea una cuenta, cómo se entra y cómo se da de baja."
---

- **0020**. Las personas se registran solas; las empresas, aparte, desde «Registrá tu empresa» y nunca desde el acceso de persona. Plataforma puede cerrar cada registro (`ConsumerSignup`, `BusinessSignup`).
- **0030**. **Una cuenta, dos accesos que no se mezclan:** como persona (espacio personal) y como empresa (organizaciones). Se elige al entrar y se cambia sin volver a entrar. Una persona no crea empresas.
- **[Métodos de ingreso](/decisions/0033-metodos-de-ingreso)** (0033, enmendada). Varios métodos de ingreso por cuenta (correos, teléfonos, Google), verificados, únicos y con uno principal. Un correo del dominio de una organización deja de servir cuando termina la membresía.
- **[Baja de una cuenta](/decisions/0035-baja-de-cuenta)** (0035, enmendada). La baja da 30 días de gracia y cierra las sesiones. Al final anonimiza la identidad, borra los métodos y el espacio personal, y conserva la auditoría. El único Dueño de una organización no puede darse de baja.
- **[Decir si un correo tiene cuenta](/decisions/0043-las-pantallas-dicen-si-hay-cuenta)** (0043, enmendada). Las pantallas dicen si un correo o un teléfono tiene cuenta: el ingreso ofrece crearla y el registro ofrece entrar. Siguen los topes de intentos.
- **[Mi cuenta sin código](/decisions/0045-mi-cuenta-sin-codigo-de-confirmacion)** (0045). Mi cuenta no pide un código de confirmación: con la sesión iniciada alcanza para cambiar los métodos o darse de baja. Un correo nuevo sigue verificándose con su código.
- **[Nombre y apellido](/decisions/0046-nombre-y-apellido)** (0046). Nombre y apellido en dos campos; Google los completa solo si están vacíos.
- **[Entrar acepta la invitación](/decisions/0047-el-ingreso-acepta-la-invitacion)** (0047, enmendada). Entrar con código acepta una invitación pendiente, por correo o por teléfono: se crea la cuenta, se acepta la invitación y se entra. Vencida o revocada, no cuenta.
- **[Cuánto se guarda del ingreso](/decisions/0062-retencion-de-los-datos-del-ingreso)** (0062, enmendada). Los datos del ingreso se borran solos: códigos a los 30 días, ingresos a los 12 meses e invitaciones a los 30 de cerradas o vencidas, salvo la vencida de quien tiene datos cargados. Plazos en Plataforma, sin saltear RLS.
- **0009** (reemplazada por 0030). Una cuenta pertenece a una organización (la reemplazó la 0018 el mismo día). Sigue vigente que la organización sale solo del claim `tenant_id`.
- **0018** (reemplazada por 0030). Perfiles con un selector: uno Personal y uno por cada organización.
- **[No revelar cuentas](/decisions/0041-no-revelar-cuentas)** (0041, reemplazada por 0043). Nada revela si un correo tiene cuenta.
