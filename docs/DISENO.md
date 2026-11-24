# Diseño técnico

Documento de referencia para entender cómo está armado CyberCafé, por qué se tomaron
ciertas decisiones y dónde extenderlo sin romper la contabilidad ni la operación.

---

## 1. Visión general

```text
┌─────────────────────────────────────────────────────────────┐
│                  CyberCafe.Desktop (Avalonia)                │
│  PCs · Billar · Consolas · Caja · Productos · Ajustes        │
│                                                              │
│  ┌────────────────────────────────────────────────────────┐  │
│  │           CyberCafe.Server (en el mismo proceso)       │  │
│  │  CentralService · AgentHub · AgentRegistry · Worker    │  │
│  │  Kestrel + SignalR en 0.0.0.0:5080                     │  │
│  └────────────────────────────────────────────────────────┘  │
│                          │ EF Core / SQLite                  │
│                     cybercafe.db                             │
└──────────────────────────┬───────────────────────────────────┘
                           │ LAN (HTTP + WebSocket SignalR)
             ┌─────────────┼─────────────┐
             │             │             │
        CyberCafe.Agent  CyberCafe.Agent  ...
        PC-01            PC-02
```

La central es **una aplicación de escritorio**, no una web. El servidor web vive
embebido dentro del proceso de escritorio para que el dueño no tenga que abrir ni
administrar dos programas. Los agentes son la única pieza que se instala en cada PC.

### Proyectos

| Proyecto | Responsabilidad | Depende de |
| --- | --- | --- |
| `CyberCafe.Contracts` | DTOs, enums de protocolo y nombres de métodos SignalR | Domain |
| `CyberCafe.Domain` | Entidades, enums de negocio, cálculo de cobro, resumen de turno, PBKDF2 | — |
| `CyberCafe.Data` | `CafeDbContext`, semillas, rutas, conversión de fechas | Domain |
| `CyberCafe.Server` | `CentralService`, `AgentHub`, `AgentRegistry`, host Kestrel, worker de expiración | Contracts, Data, Domain |
| `CyberCafe.Desktop` | Interfaz Avalonia, view models, navegación, diálogos | Server, Data, Domain, Contracts |
| `CyberCafe.Agent` | Ventana de bloqueo, configuración, conexión SignalR, estado local | Contracts |
| `CyberCafe.Tests` | Pruebas unitarias e integración | Todos los anteriores |

La regla de dependencias es intencional: el agente **no** conoce la base de datos ni
la lógica de negocio; solo habla con la central mediante contratos. Así se puede
cambiar la implementación interna sin recompilar las PCs cliente.

---

## 2. Modelo de dominio

### Entidades principales

- **Employee:** perfil de acceso. `Role` distingue `Owner` de `Staff`.
- **RatePlan:** tarifa reutilizable por tipo de recurso.
- **Resource:** PC, billar o PS5. Tiene código único (`PC-01`), tipo, IP
  opcional, tarifa asignada y estado activo. El sector ya no se edita: queda fijo en
  `General` para simplificar el alta.
- **CafeSession:** sesión de uso de un recurso. Guarda inicio, fin, modo
  (`Open`/`Prepaid`), estado, minutos planificados, monto prepago y una **copia de la
  tarifa** (`BillingSnapshot`) al momento de iniciar.
- **Shift:** turno de caja de un empleado. Tiene fondo inicial, conteo final y notas.
- **Sale:** venta de sesión, producto o ajuste manual, con `PaymentMethod`.
- **Product:** producto vendible, con categoría, precio, stock opcional, estado e
  `ImageSource` (ruta relativa administrada de su foto).
- **CashMovement:** ingreso, gasto o retiro de efectivo del turno.
- **AppSetting:** pares clave/valor (nombre del negocio, puerto, hashes, clave de agentes).
- **AuditEntry:** bitácora de acciones relevantes.

### Por qué se congela la tarifa

Si una sesión empezó con 4 Bs/h y a mitad de camino el dueño sube a 5 Bs/h, el
cliente no debe enterarse de un cambio retroactivo. Por eso `CafeSession.Billing`
guarda los cuatro valores de la tarifa al iniciar. Los reportes históricos siguen
siendo correctos aunque las tarifas se editen muchas veces.

### Una sesión activa por recurso

La base tiene un índice único filtrado sobre `(ResourceId)` para sesiones con estado
`Active`. Es la última defensa contra condiciones de carrera: aunque dos operadores
toquen “iniciar” al mismo tiempo, solo una sesión puede quedar activa. La lógica de
`CentralService` también lo valida antes de insertar.

---

## 3. Cálculo de cobro

`BillingCalculator` es puro y determinista:

```text
minutosTranscurridos = ceil(fin - inicio)
si minutosTranscurridos <= gracia → cobro = 0
bloque = max(mínimo, redondearArriba(minutosTranscurridos, incremento))
monto  = round(bloque / 60 * precioPorHora, 2)
```

- El redondeo es **hacia arriba** por bloque.
- El mínimo se aplica siempre (salvo gracia).
- `ExtraDue = max(0, total - prepago)`.
- `UnusedPrepaid = max(0, prepago - total)`.

`SessionChargeCalculator` combina esto con una `CafeSession` y una hora de corte,
para que la UI muestre el mismo número que luego se cobra.

### Prepago

- Al iniciar, se cobra y registra una `Sale` por el monto prepago.
- `PlannedEndAt = StartedAt + PlannedMinutes`.
- La central finaliza la sesión automáticamente al llegar a `PlannedEndAt`.
- El agente también bloquea el equipo por su cuenta, con reloj local.
- Si al detener la sesión el consumo total supera el prepago, se registra una venta
  adicional por la diferencia.
- Si el cliente se fue antes, el prepago no se reembolsa: la cancelación solo se
  permite en sesiones libres dentro de los primeros 5 minutos.

---

## 4. Turnos y cuadre de caja

`ShiftSummaryCalculator.Build` es la única fuente de verdad para los números del
turno. Recibe el turno, sus ventas y sus movimientos de caja:

```text
efectivoEsperado = fondoInicial
                 + ventasPagadasEnEfectivo
                 + ingresos
                 - gastos
                 - retiros

diferencia = conteoReal - efectivoEsperado   (solo al cerrar)
```

Ventas por QR, tarjeta u otro se calculan y se muestran **por separado**. No entran
en `efectivoEsperado`. Esa separación es la que evita que un cobro por QR haga
parecer que falta dinero en el cajón.

El historial de Caja muestra los **últimos 5 turnos** con el perfil y el monto
generado por cada uno. El dueño ve los de todos los perfiles; cada empleado ve solo
los suyos. Los turnos nunca se suman entre sí: cada fila conserva su propio efectivo
esperado, ventas y diferencia.

### Reglas de propiedad de la sesión

- Una sesión pertenece al empleado que la inició y a su turno.
- Otro empleado no puede detenerla ni cobrarla.
- El dueño sí puede detenerla o cancelarla.
- Para cobrar una sesión ajena, el dueño debe tener su propio turno abierto: el
  dinero tiene que entrar a una caja concreta.
- La cancelación con “no cobrar extra” es exclusiva del dueño y queda auditada.

---

## 5. Seguridad

### Contraseñas

- Algoritmo **PBKDF2** con sal aleatoria, iteraciones y comparación en tiempo
  constante.
- El personal comparte un único `StaffPasswordHash`; el perfil elegido es lo que
  separa la operación diaria.
- El dueño tiene `OwnerPasswordHash` independiente.
- Las claves iniciales (`1234`, `admin`) se siembran solo si no existen; se cambian
  desde *Ajustes → Seguridad*.

### Clave de agentes

- Se genera aleatoriamente de 16 bytes (32 caracteres hex) al crear la base.
- Se muestra en *Ajustes → Red y agentes*.
- El agente la envía en cada registro. La comparación usa tiempo constante.
- Cambiarla obliga a reconfigurar todos los agentes, por eso la UI lo advierte.

### Verificación sin efectos secundarios

El agente necesita comprobar la clave del dueño para abrir su propia configuración.
Usa `VerifyOwnerPassword`, que **solo verifica** y no inicia mantenimiento. El
desbloqueo real usa `RequestMaintenanceUnlock`, que además valida que no haya una
sesión activa y registra auditoría.

### Limitaciones

El bloqueo de pantalla no es una medida de seguridad fuerte. La aplicación corre en
la sesión del usuario de Windows y puede ser interrumpida con `Ctrl+Alt+Del`,
`Alt+F4` sobre ventanas ajenas o el Administrador de tareas. Para un kiosco real se
recomienda una cuenta restringida, Assigned Access o directivas de grupo. El sistema
lo documenta explícitamente para no generar una falsa sensación de seguridad.

---

## 6. Agente: estado y resiliencia

### Máquina de estados

```text
        Lock
   ┌──────────────┐
   │   Locked     │◄──────────────┐
   └──────┬───────┘               │
          │ StartSession          │ Lock / MaintenanceLock
          ▼                       │
   ┌──────────────┐               │
   │  InSession   │───────────────┘
   └──────┬───────┘
          │ MaintenanceUnlock (solo si no hay sesión)
          ▼
   ┌──────────────┐
   │ Maintenance  │──── 30 min / Lock ──► Locked
   └──────────────┘
```

### Persistencia local

El agente guarda dos archivos:

- `agent.json`: IP/puerto de la central, código de recurso, clave y nombre de máquina.
- `agent.state.json`: último estado conocido (sesión, hora de fin, prepago, mensaje).

Gracias a esto:

- Un reinicio del agente durante una sesión prepaga no pierde la cuenta regresiva.
- Un corte de red no detiene el conteo local.
- El modo mantenimiento **no** se restaura al reiniciar (decisión de seguridad).

### Conexión

- El agente inicia la conexión hacia la central (no al revés). Eso simplifica el
  firewall: solo hay que abrir el puerto en la central.
- Registro -> la central valida clave, código y tipo de recurso.
- La central envía inmediatamente el estado actual: bloquear, restaurar sesión o
  mantenimiento.
- Heartbeat cada 10 segundos con estado, sesión y segundos restantes.
- Si la conexión cae, el agente reintenta cada 5 segundos y mantiene su estado local.
- Al desconectarse, la central marca el equipo como “sin conexión”, pero **no**
  finaliza la sesión: el agente sigue contando y la sesión se corrige al reconectar.

### Órdenes de la central

| Comando | Efecto |
| --- | --- |
| `Lock` | Bloquea la PC con un mensaje |
| `StartSession` | Muestra cuenta regresiva o sesión libre |
| `ExtendSession` | Suma minutos y actualiza el prepago |
| `MaintenanceUnlock` | Oculta la ventana de bloqueo por 30 minutos |
| `MaintenanceLock` | Vuelve a bloquear |
| `Shutdown` / `Restart` | Ejecuta `shutdown` en Windows |
| `ShowMessage` | Cambia el mensaje visible |

---

## 7. Persistencia y fechas

- SQLite mediante EF Core.
- `EnsureCreated` + semillas idempotentes en el primer arranque. No se usa migraciones
  todavía para mantener simple el despliegue inicial; al evolucionar el esquema hay
  que agregar migraciones o un mecanismo de versión.
- Las fechas se guardan como **ticks UTC** con un `ValueConverter`. SQLite no ordena
  correctamente `DateTimeOffset` como texto, y esto afecta consultas de expiración y
  reportes. Guardar ticks permite comparar y ordenar sin ambigüedad.
- Las rutas se resuelven en `AppPaths`, con `CYBERCAFE_DATA_DIR` como override. Las
  imágenes administradas (QR, logo y fotos de perfiles) se copian a
  `<datos>/images/products` y las referencias se guardan como rutas relativas, de modo
  que la app funciona sin internet.

### Semillas

- 14 PCs, 3 billares, 2 PS5.
- 3 tarifas.
- 4 perfiles.
- 9 productos (incluye alcohol), con imagen opcional por producto.
- Ajustes: puerto, clave de agentes, hashes, moneda y políticas.

Las semillas comprueban si ya hay datos antes de insertar, así que reiniciar la
aplicación no duplica nada.

---

## 8. Concurrencia y consistencia

- `CentralService` usa un `SemaphoreSlim` para serializar operaciones que tocan
  sesiones, ventas y caja. La UI y el hub pueden llamar en paralelo.
- El índice único de sesión activa refuerza la regla a nivel de base.
- `AgentRegistry` es un `ConcurrentDictionary` en memoria: el estado “en línea” es
  efímero y se pierde si la central se reinicia. Al reconectar, cada agente vuelve a
  registrarse.
- Las operaciones de mantenimiento tienen una ventana en memoria
  (`ConcurrentDictionary<int, DateTimeOffset>`). Si la central se reinicia, el
  mantenimiento se pierde; el agente vuelve a bloquearse al reconectar. Es aceptable
  para una revisión técnica y evita dejar equipos libres por un fallo.

---

## 9. Interfaz de escritorio

- Avalonia 12 con tema oscuro y estilos reutilizables en `App.axaml`.
- MVVM con `CommunityToolkit.Mvvm` (`ObservableObject`, `RelayCommand`).
- `MainViewModel` refresca el snapshot cada 3 segundos y actualiza relojes cada 1.
- `SessionWindow` tiene su propio temporizador para mostrar el consumo en vivo.
- `UiService` centraliza la apertura de diálogos para que los view models no
  dependan de ventanas concretas.
- `ResourceModuleViewModel` sincroniza tarjetas por `Id` para no recrear controles en
  cada refresco (evita parpadeo y pérdida de foco). Se usa una instancia por módulo:
  PCs, Billar y Consolas; cada una filtra solo su tipo de recurso.

### Navegación

`LoginWindow` -> `MainWindow` con seis páginas: PCs, Billar, Consolas, Caja y turnos,
Productos y Ajustes. Los tres módulos de recursos comparten la misma vista
(`ResourceModuleView`) y solo muestran los equipos de su tipo, con contadores y
resumen independientes. El dueño tiene en cada módulo los botones **Añadir** y
**Eliminar**: el alta fija el tipo del módulo, sugiere el siguiente código y filtra las
tarifas compatibles; la baja pide confirmación, rechaza recursos con sesión activa y
desactiva en lugar de borrar cuando ya existe historial de sesiones. Ajustes solo se
abre para el dueño. Al cerrar sesión se vuelve al login sin detener el servidor
embebido.

### Alarma de fin de tiempo

`SessionExpiryWorker` llama a `CentralService.AutoExpireAsync` cada 10 segundos. Por
cada prepago que se queda sin tiempo, el servicio emite `SessionTimeExpired` con el
recurso, su tipo y la hora de fin. `MainViewModel` escucha ese evento en el hilo de
UI y, solo para `Billar` y `Ps5`, muestra `AlarmViewModel`: un panel abajo a la derecha
con el nombre del equipo y el botón **Detener alarma**. El sonido se reproduce en
bucle hasta detenerlo.

El audio se administra con `SoundFileStore` en `sounds/` dentro de la carpeta de
datos y se guarda con la clave `AlarmSoundFile`. `AlarmPlayer` usa `PlaySound` para
WAV y MCI (`winmm`) para MP3 en Windows, sin dependencias extra; en Linux usa
`ffplay`, `mpv` o `paplay`/`aplay` si están instalados. Si no hay audio configurado,
`AlarmTone` genera un timbre WAV propio.

---

## 10. Extensibilidad

### Más sucursales

Hoy hay una central por sucursal. El modelo ya separa recursos, turnos y ventas, así
que el camino natural es:

1. Agregar `BranchId` a recursos, turnos y ventas.
2. Una central por sucursal (misma base local).
3. Un servicio de consolidación que lea reportes de cada central, sin exponer las
   bases a internet.

No se recomienda una sola central controlando varias sucursales por internet: un
corte de red dejaría a todas sin operación. La arquitectura local-first es una
ventaja, no una limitación.

### QR automático

El QR hoy es un **medio de pago manual**: el empleado verifica el abono en su app
bancaria y registra la venta como `Qr`. La imagen que se muestra al cliente se
configura en **Ajustes → Pagos QR** y se guarda como copia administrada con
`ProductImageStore` (clave `SettingKeys.QrPaymentImage`).
El snapshot de la central expone esa ruta en `QrPaymentImage`, de modo que la ventana
de sesión y el punto de venta pueden mostrarla sin leer archivos sueltos.

Cada cobro guarda **un solo** `PaymentMethod`. Por decisión operativa, si el cliente
paga parte en efectivo y parte por QR se registran **dos cobros separados**, no un
pago dividido dentro de la misma venta o sesión. Esto mantiene simple el cuadre:
cada cobro cae completo en su columna. Integrar una pasarela implica:

- Crear una venta pendiente con referencia única.
- Recibir la confirmación del proveedor (webhook o polling).
- Conciliar monto y referencia antes de marcarla como pagada.
- No mezclar el estado “pendiente” con el efectivo esperado.

Ver [RED-Y-QR.md](RED-Y-QR.md) para las recomendaciones operativas.

### Cuentas, prepagas y fiado

El dominio actual no los incluye. Para agregarlos conviene:

- `Customer`, `PrepaidCard` y `CreditAccount` como entidades nuevas.
- Movimientos de saldo en lugar de mutar un número directamente.
- Límites y autorización del dueño para fiado.
- Reportes de deuda por cliente.

---

## 11. Estrategia de pruebas

- **Unitarias puras:** `BillingCalculator`, `ShiftSummaryCalculator`, `PasswordHasher`.
- **Integración con SQLite en memoria:** semillas, flujo de turno/sesión/venta,
  restricciones de propiedad y expiración automática.
- **Alarma:** el aviso de fin de tiempo incluye el recurso correcto y el audio se
  valida, se copia a la carpeta administrada y se expone en el snapshot.
- **Hub falso:** captura los mensajes enviados a los agentes para verificar órdenes.
- **Integración real:** `CentralHost` levanta Kestrel y SignalR en un puerto libre;
  un `HubConnection` real se registra, recibe órdenes, envía heartbeat y se
  desconecta. Esto valida serialización, ruteo y ciclo de vida del host.

Comando:

```bash
dotnet test tests/CyberCafe.Tests/CyberCafe.Tests.csproj
```

---

## 12. Decisiones pendientes / deuda técnica

- Migraciones formales de EF Core para cambios grandes. La columna de imágenes ya
  cuenta con una migración mínima automática (`ALTER TABLE` controlado).
- Autoarranque de central y agente al iniciar Windows.
- Cola local de operaciones en el agente para funcionar sin central.
- Reportes históricos y exportación.
- Bloqueo duro de Windows.
- Integración real de QR.
- Múltiples sucursales y consolidación.
