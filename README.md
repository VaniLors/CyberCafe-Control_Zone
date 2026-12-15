# CyberCafé Central

Sistema de gestión para un cybercafé con PCs, mesas de billar y PlayStation 5.
La central corre como **aplicación de escritorio** (Avalonia + .NET 10), levanta un
servidor SignalR dentro del mismo proceso y controla por red local a los equipos que
tienen instalado **CyberCafe.Agent**.

Pensado para un negocio real en Bolivia: interfaz en español, montos en **Bs**,
cobro por tiempo, venta de productos, control de caja por turno y perfiles separados
para cada empleado.

## Descargas

Instaladores de Windows x64. Cada versión trae la central y el agente en un solo
`.exe`; al instalar eliges **Servidor** o **Cliente**. Las versiones 1.0.x y 1.1.x
ya incluyen el runtime de .NET 10.

| Versión | Fecha | Descarga |
| --- | --- | --- |
| **1.1.1** (definitiva) | 2026-12-14 | [![Descargar 1.1.1](https://img.shields.io/badge/Descargar-1.1.1-22c55e?style=for-the-badge&logo=windows&logoColor=white)](https://github.com/VaniLors/CyberCafe-Control_Zone/releases/download/v1.1.1/CyberCafe-Control.v1.1.1.exe) |
| **1.0.4** | 2026-12-03 | [![Descargar 1.0.4](https://img.shields.io/badge/Descargar-1.0.4-22c55e?style=for-the-badge&logo=windows&logoColor=white)](https://github.com/VaniLors/CyberCafe-Control_Zone/releases/download/v1.0.4/CyberCafe-Control.v1.0.4.exe) |
| **1.0.3** | 2026-11-30 | [![Descargar 1.0.3](https://img.shields.io/badge/Descargar-1.0.3-22c55e?style=for-the-badge&logo=windows&logoColor=white)](https://github.com/VaniLors/CyberCafe-Control_Zone/releases/download/v1.0.3/CyberCafe-Control.v1.0.3.exe) |
| **1.0.2** | 2026-11-29 | [![Descargar 1.0.2](https://img.shields.io/badge/Descargar-1.0.2-22c55e?style=for-the-badge&logo=windows&logoColor=white)](https://github.com/VaniLors/CyberCafe-Control_Zone/releases/download/v1.0.2/CyberCafe-Control.v1.0.2.exe) |
| **1.0.1** | 2026-11-29 | [![Descargar 1.0.1](https://img.shields.io/badge/Descargar-1.0.1-22c55e?style=for-the-badge&logo=windows&logoColor=white)](https://github.com/VaniLors/CyberCafe-Control_Zone/releases/download/v1.0.1/CyberCafe-Control.v1.0.1.exe) |
| **1.0.0** | 2026-11-27 | [![Descargar 1.0.0](https://img.shields.io/badge/Descargar-1.0.0-22c55e?style=for-the-badge&logo=windows&logoColor=white)](https://github.com/VaniLors/CyberCafe-Control_Zone/releases/download/v1.0.0/CyberCafe-Control.v1.0.0.exe) |
| **Beta 0.9.1** | 2026-11-24 | [![Descargar Beta 0.9.1](https://img.shields.io/badge/Descargar-Beta_0.9.1-3b82f6?style=for-the-badge&logo=windows&logoColor=white)](https://github.com/VaniLors/CyberCafe-Control_Zone/releases/download/v0.9.1/CyberCafe-Beta-0.9.1-Windows.zip) |

> La beta 0.9.1 es un ZIP portable y necesita el **.NET 10 Desktop Runtime**.
> Todas las versiones se pueden descargar completas desde
> [GitHub Releases](https://github.com/VaniLors/CyberCafe-Control_Zone/releases).

---

## 1. Qué incluye

| Área | Funcionalidad |
| --- | --- |
| PCs | Módulo independiente con solo las PCs: libre, en uso, sin conexión o en mantenimiento; tarjeta verde `#33DE4F` si está libre y celeste `#33D8DE` si está en uso; el dueño puede añadir o eliminar equipos |
| Billar | Módulo independiente con solo las mesas de billar y su propio resumen; el dueño puede añadir o eliminar mesas |
| Consolas | Módulo independiente con solo las PS5 y su propio resumen; el dueño puede añadir o eliminar consolas |
| Sesiones | Inicio libre o prepago, cobro al finalizar, extensión de tiempo; «Cancelar sesión» visible para todos los perfiles en sesiones libres y prepago durante los primeros 5 minutos |
| Tarifas | Precio por hora, mínimo, bloque de cobro y minutos de cortesía, editables por el dueño |
| Caja | Resumen sencillo: Caja inicial, Ventas del turno, Cobrado en efectivo, Cobrado con QR y Total en caja, con hora de entrada y hora de salida. Su **Generar PDF** muestra el **historial del turno** con todo lo que pidieron o compraron, de más nuevo a más viejo. Ingresos, gastos, retiros y cierre con conteo real. El personal anota y corrige las cantidades de productos recibidos al abrir turno, con botones − y +; ese número queda como **Cantidad real** del producto en el módulo Productos, y el dueño no ve esa ventana y entra directo. Al cerrar el turno, los productos vuelven a la **cantidad predeterminada del dueño**. **No se puede cerrar sesión con un turno abierto**: primero hay que cerrar el turno |
| Productos | Tabla tipo Excel **Detalle \| Cantidad \| Precio \| Vendí**: hay una casilla por cada unidad anotada (5 galletas = 5 casillas); cada X es una venta al instante; destacharla pide un motivo y anula esa venta; al vender todo muestra «Agotado: producto»; el dueño puede corregir la **Cantidad** y ese valor queda guardado; sin imágenes en el módulo |
| QR | Imagen de cobro configurable (URL o archivo local) que se muestra al cliente al elegir QR o transferencia |
| Alarma | Sonido en bucle con aviso abajo a la derecha cuando un billar o una consola agota su tiempo prepago; ya trae **Bitter Sweet Symphony** incluida y se puede cambiar en Ajustes → Alarma |
| Marca | Logo **Zona Gamer** fijo en el acceso, la barra lateral y la pantalla de bloqueo de los clientes; no se puede quitar ni cambiar desde Ajustes |
| Personal | Perfiles de dueño y personal con clave compartida; el dueño crea, elimina y reactiva empleados desde Ajustes |
| Seguridad | Clave de dueño independiente para mantenimiento, ajustes y perfiles |
| Agentes | Bloqueo de pantalla, conteo local del tiempo, reconexión automática y una sola instancia por PC |
| Red | Direcciones IP de la central, puerto y clave de vinculación de agentes en pantalla; la clave es corta (`XXXX-XXXX`) y se puede copiar con un botón |

---

## 2. Requisitos

- **.NET 10 SDK** para compilar.
- **Windows 10/11** para la operación real (el agente ejecuta apagado/reinicio solo en Windows).
- La central y los equipos deben estar en **la misma red local** (mismo router/switch).
- No hace falta internet para operar. Solo se necesita electricidad y red local.

El proyecto también compila y ejecuta sus pruebas en Linux, lo que permite desarrollar
sin una PC con Windows. La interfaz de escritorio usa Avalonia, no un navegador.

### Compatibilidad con Linux y macOS

La interfaz es Avalonia, así que **el mismo código se puede publicar para otros
sistemas**. No hay que reescribir la app; solo cambia el *runtime identifier*:

```powershell
.\scripts\publicar.ps1 -Runtime linux-x64
.\scripts\publicar.ps1 -Runtime osx-arm64   # Mac con chip M1/M2/M3/M4
.\scripts\publicar.ps1 -Runtime osx-x64     # Mac Intel
```

Puntos a tener en cuenta:

- La central funciona igual: Kestrel, SignalR, SQLite y los archivos de datos son
  multiplataforma. En Linux/macOS la carpeta de datos es `~/.local/share/CyberCafe`.
- El icono de bandeja del agente y del central funciona perfecto en Windows y macOS.
  En Linux depende de que el escritorio soporte `StatusNotifierItem`/`AppIndicator`;
  en GNOME puede hacer falta una extensión. En macOS el clic muestra el menú.
- Las órdenes de **apagado y reinicio** de PCs solo se ejecutan en Windows; en Linux
  y macOS el agente muestra un aviso en vez de apagar la máquina.
- El sonido de la alarma en Linux usa `ffplay`, `mpv`, `paplay` o `aplay` si están
  instalados.
- El puerto `5080` se debe abrir con el firewall de cada sistema (`netsh` en Windows,
  `ufw`/`firewalld` en Linux). El script incluido es solo para Windows.
- **Inno Setup solo genera instaladores de Windows.** Para Linux habría que generar
  un `.deb`/`.tar.gz` y para macOS un `.app`/`.dmg`. Además, macOS pide firmar y
  notarizar la app con cuenta de Apple Developer para que no salga el aviso de
  “aplicación de desarrollador no identificado”.

---

## 3. Compilar y ejecutar

Desde la raíz del repositorio:

```bash
# Compilar todo
dotnet build CyberCafe.slnx

# Ejecutar la central (abre la interfaz de escritorio y el servidor interno)
dotnet run --project src/CyberCafe.Desktop/CyberCafe.Desktop.csproj

# Ejecutar el agente en una PC cliente (para probar en la misma máquina)
dotnet run --project src/CyberCafe.Agent/CyberCafe.Agent.csproj

# Ejecutar las pruebas
dotnet test tests/CyberCafe.Tests/CyberCafe.Tests.csproj
```

> La central debe estar abierta para que los agentes se conecten. Si cierras la
> aplicación central, las PCs ya iniciadas siguen funcionando con su conteo local,
> pero no se pueden abrir ni cobrar sesiones nuevas hasta que vuelva a estar arriba.

Para publicar ejecutables de Windows:

```powershell
# Desde PowerShell, en la raíz del repositorio
.\scripts\publicar.ps1
```

El resultado queda en `dist\central` y `dist\agente`. Revisa la sección
[Puesta en marcha](docs/RED-Y-QR.md#6-puesta-en-marcha-paso-a-paso) para el firewall
y las IPs.

### Instalador con elección de rol

Si quieres un `setup.exe` con una ventanita que pregunte **Servidor** o **Cliente**:

1. Instala **Inno Setup 6** en la PC donde compilas (es gratis).
2. Ejecuta en PowerShell:

```powershell
.\scripts\compilar-instalador.ps1
```

El script publica las dos aplicaciones y genera
`instalador\CyberCafe-Control v1.1.1.exe`, además de copiarlo a
`Documentos\CyberCafe-Control v1.1.1.exe`. Durante la instalación se elige
**Servidor (central)** o **Cliente (PC)**; el instalador copia solo los archivos de ese
papel, crea el acceso directo `CyberCafe-Control Servidor` / `CyberCafe-Control Agente`
y lo agrega al arranque de Windows para todos los usuarios. La opción Servidor también
abre el puerto `5080` en el firewall privado.

El instalador final se compila con `-SelfContained`: **incluye el runtime de .NET 10**,
así que no hay que instalarlo a mano en las PCs:

```powershell
.\scripts\compilar-instalador.ps1 -SelfContained
```

También quedan incluidos el logo, el QR de cobro y la canción de la alarma; no hay que
copiar archivos a mano. Si un MP3 no suena por falta de codec, la alarma cae al timbre
WAV de respaldo.

Para evitar que los clientes instalen virus descargados, sigue
[docs/PROTECCION_CLIENTES.md](docs/PROTECCION_CLIENTES.md): la cuenta de clientes debe
ser **usuario estándar** y la clave de administrador la tiene solo el dueño; Windows
será quien pida esa clave al intentar instalar algo.

### Icono de bandeja del agente

Cuando hay una sesión activa, la pantalla de bloqueo se oculta y el agente queda en
la bandeja del sistema (la flechita de la barra de tareas). Al hacer clic en el icono
se abre una miniventana con:

- tiempo restante,
- hora de inicio de la sesión,
- monto pagado o monto acumulado a pagar,
- estado de conexión con la central.

Al terminar la sesión, la pantalla de bloqueo vuelve a aparecer automáticamente. El
menú del icono también permite **Mostrar pantalla de bloqueo** si el dueño necesita
recuperar la PC.

El icono de bandeja y de ventana (barra de tareas) usa el logo «Zona Gamer». Para
cambiarlo, reemplaza `src/CyberCafe.Desktop/Assets/zona-gamer.ico` para la central y
`src/CyberCafe.Agent/Assets/zona-gamer.ico` para el agente, y vuelve a compilar o
publicar. El logo de las pantallas es fijo: `Assets/logo.png` en la central y el
recurso incluido en el agente.

---

## 4. Primer arranque y credenciales

La primera vez se crea automáticamente la base de datos y se cargan datos de ejemplo:

- **Personal:** `Luis`, `Andres`, `Willy` con clave **`1234`**.
- **Dueño:** perfil `Dueño` con clave **`admin`**.
- 14 PCs (`PC-01` … `PC-14`), 3 billares y 2 PS5.
- Tarifas iniciales: PC **4 Bs/h**, Billar **8 Bs/h**, PS5 **10 Bs/h**,
  mínimo 30 min y bloque de cobro de 30 min.
- Productos de ejemplo (bebidas, snacks y alcohol), con imagen opcional.

**Cambia `1234` y `admin` el primer día** desde *Ajustes → Seguridad*. La clave del
personal es compartida; lo que separa las cuentas es el perfil que cada uno elige al
entrar. La clave del dueño es distinta y autoriza las operaciones sensibles.

### Flujo diario resumido

1. Abrir la central y elegir el perfil.
2. Escribir la clave y abrir turno indicando el fondo inicial de caja.
3. En **PCs**, **Billar** o **Consolas**, tocar un equipo para iniciar una sesión libre o prepaga.
4. En **Productos**, marca una **X** en la columna **Vendí** por cada unidad; la venta entra a caja al instante.
5. Al final del turno, **Caja y turnos → Cerrar turno**, contar el efectivo real y
   registrar la diferencia si existe.

Al pulsar **Cerrar sesión**, la central muestra un panel pequeño de seguridad:
**“¿Quieres cerrar la sesión?”**. **Sí, cerrar sesión** vuelve a la pantalla de acceso;
**No, continuar** o `Esc` mantiene la sesión abierta y sigue el turno actual.

### Cierre accidental protegido

En **Windows y macOS**, el botón **X** de la central ya no apaga el programa: solo
oculta la ventana y deja el icono en la bandeja. El turno, la sesión y la conexión con
los agentes siguen activos. Haz clic en el icono o en **Abrir ventana** para volver.

Para apagar de verdad, abre el menú del icono y elige **Salir del programa...**, que
pide confirmación antes de cerrar los turnos. Puedes anclar el programa a la barra de
tareas sin miedo a perder el turno por un clic accidental.

En **Linux** la X sigue cerrando normalmente, porque la bandeja no siempre está
disponible y una ventana oculta sin icono sería imposible de recuperar.

### Agregar o eliminar equipos

Solo el dueño ve dos botones en cada módulo: **Añadir** y **Eliminar**.

- **Añadir** abre un formulario con el tipo ya fijado según el módulo (PC, billar o
  consola), sugiere el siguiente código y nombre disponibles y muestra solo las tarifas
  compatibles. Solo pide código, nombre, IP opcional, tarifa y notas; el recurso
  aparece de inmediato en su módulo.
- **Eliminar** activa el modo de baja y muestra un botón rojo en cada ficha. Si el
  recurso nunca tuvo sesiones, se borra. Si ya tiene historial, se **desactiva** para
  conservar ventas y reportes; deja de aparecer en el módulo pero sigue visible en
  **Ajustes → Equipos**, donde el dueño puede volver a activarlo.
- Si el recurso tiene una sesión activa, la central impide eliminarlo hasta finalizarla.

Este flujo permite empezar con los equipos de ejemplo y adaptar el negocio con el
tiempo, sin tocar la base de datos ni reiniciar la central.

### Alta rápida de equipos desde Ajustes

Si prefieres crearlo todo desde **Ajustes → Equipos**, el formulario pide solo:

- **Nombre** del equipo (por ejemplo, `Xbox`).
- **Tipo:** PC, Billar o Consola.
- **Tarifa:** una existente o una **tarifa nueva** con su precio por hora.

Al guardar, la central genera el código, crea la tarifa con el nombre del equipo si
hace falta y deja el equipo disponible en su módulo. La lista muestra todos los
equipos con su tipo, tarifa y estado, y desde ahí se puede **Editar**, **Activar** o
**Desactivar**.

Ejemplo: agregar «Xbox», tipo **Consola**, con Bs 8,00 por hora. La tarifa queda
creada y el equipo aparece en el módulo **Consolas** listo para abrir sesiones.

### Perfiles de empleados

En **Ajustes → Perfiles** el dueño administra quién puede entrar al sistema:

- **Crear perfil** pide solo el nombre. El empleado entra con la misma contraseña
  compartida del personal, pero cada turno y cada venta quedan registrados a su nombre.
- **Eliminar** abre una ventana **¿Estás seguro?** con botones **Sí, eliminar** y
  **Cancelar**. Al confirmar, borra el perfil **definitivamente** junto con sus turnos,
  ventas y movimientos. Es lo que se usa para corregir un nombre escrito por error.
- Los perfiles que ya estaban desactivados aparecen como **Inactivos**: se pueden
  **reactivar** o también eliminar definitivamente con el mismo botón.
- El perfil **Dueño** no se puede eliminar; para crear otro administrador se usa la
  misma cuenta de dueño.
- No se permite eliminar un perfil con turno abierto o con una sesión activa.
- **Foto del perfil:** al iniciar sesión, haz clic izquierdo en tu perfil abajo a la
  izquierda y pulsa **Editar**. Puedes elegir una foto o logo desde el equipo o pegar
  una URL; se guarda una copia en la central y aparece en el acceso, en Ajustes y en
  la barra lateral. Cada empleado puede cambiar su propia foto; solo el dueño puede
  cambiar nombres o editar el perfil de otra persona. **Quitar foto** vuelve a mostrar
  la inicial.

### Tabla de productos y ventas

**Productos** es una tabla con columnas **Detalle | Cantidad | Precio | Vendí… | Total**.
Cada producto es una fila y las casillas «Vendí» se generan según las unidades anotadas
en su stock: si el dueño pone **5 galletas**, la fila muestra **5 casillas**. Cada casilla
se deja vacía mientras no se venda esa unidad.

- Cada casilla que se marca con una **X** registra una unidad vendida y la suma a la
  caja del turno **al instante**, en efectivo.
- Al venderse la última unidad, el producto muestra **«Agotado: nombre del producto»**
  en rojo y el aviso confirma cuál se agotó. Si no hay stock definido, se mantienen 15
  casillas y el producto nunca marca agotado.
- La columna **Total** muestra lo vendido en cada fila. La última fila de la tabla,
  **Total-Ventas**, suma todos los totales. Ejemplo: 2 refrescos a Bs 4,00 = **Bs 8,00**
  en esa fila, 1 chocolate a Bs 3,00 = **Bs 3,00** en otra y **Total-Ventas = Bs 11,00**.
- Para anular, toca una **X** ya marcada. Aparece una ventana pidiendo el motivo
  (por ejemplo «estaba vencido»); esa venta concreta se descuenta de la caja, se
  devuelve el stock y el motivo queda en el historial.
- **+ Nuevo producto** crea una nueva fila abajo. Escribe el detalle y el precio y
  pulsa **Guardar**. El botón **⋮** de cada fila abre categoría y stock.
- Los productos ya no se administran desde Ajustes: todo está en este módulo.
  Solo el dueño puede crear y editar productos; cualquier persona de turno puede
  marcar las X.
- No hay imágenes ni botones **Elegir**/**Quitar** en este módulo (se quitaron a
  petición). Las fotos que ya estuvieran cargadas se conservan en la base, pero ya
  no se pueden cambiar desde la interfaz.

### Imagen del QR de cobro

Abre **Ajustes → Pagos QR** y escribe la URL o elige el archivo de la imagen del QR de
tu banco o billetera. Al guardar, la central hace una copia administrada en la carpeta
de datos, así que el cobro sigue mostrando el QR sin depender de internet. La imagen aparece en la ventana de sesión al cobrar con **QR / transferencia**;
si no hay imagen configurada, se muestra un aviso con la ruta para cargarla. Las ventas
de productos de la tabla se registran en efectivo; el QR se sigue usando para sesiones.

### Logo del negocio

El logo **Zona Gamer** (`Logo_Zona-Gamer.png`) viene fijo en el instalador y ya no
tiene opción en **Ajustes**: se ve en el acceso, en la barra lateral de la central y,
centrado y más grande, en la pantalla de bloqueo de las PCs clientes sobre
`fondobloq.jpg`. La central lo deja configurado en su carpeta de datos en cada arranque.
El agente también lo lleva incluido dentro de su propio `.exe`: primero usa el que
descarga de la central y, si no hay caché o la central no responde, usa ese recurso
embebido. Por eso nunca aparece el monograma **CC**.

### Alarma de fin de tiempo en billares y consolas

Cuando el tiempo prepago de un **billar** o una **consola** llega a cero, la central
muestra un aviso abajo a la derecha con el nombre del equipo y reproduce un sonido en
bucle hasta que alguien pulse **Detener alarma**. Las PCs no usan esta alarma porque
su agente se bloquea solo.

La instalación nueva ya trae **The Verve - Bitter Sweet Symphony** como alarma, junto
con el logo y el QR de cobro. Esos archivos van dentro del `.exe` del instalador y se
copian solos a la carpeta de datos la primera vez; no hay que buscarlos a mano. En
**Ajustes → Alarma** el dueño puede elegir otro audio (WAV o MP3, hasta 20 MB), probarlo
y guardarlo; esa elección se conserva y no se sobrescribe en futuros arranques.

**Si en otra PC no suena:** la base y el audio viven en `C:\ProgramData\CyberCafe`
(`cybercafe.db` y la carpeta `sounds\`), no junto al ejecutable. Con el instalador no
hay que copiar nada: la primera vez se configura sola. Si se cambia el audio, hazlo en
**Ajustes → Alarma**, pulsa **Probar sonido** y luego **Guardar audio**. Los **MP3**
necesitan el codec MPEG de Windows (ediciones N: *Paquete de funciones multimedia*);
si falla, CyberCafé avisa y usa el timbre WAV de respaldo para que el aviso no se
pierda. Si no hay aviso pero tampoco se oye, revisa el dispositivo y el volumen.

---

## 5. Cómo funcionan las tarifas

Cada tarifa define:

- **Precio por hora:** base de cálculo.
- **Mínimo (min):** tiempo mínimo que se cobra aunque el cliente se vaya antes.
- **Bloque (min):** cada cuántos minutos se redondea hacia arriba.
- **Gracia (min):** minutos sin cobro al inicio (opcional).

Con la tarifa de ejemplo (4 Bs/h, mínimo 30, bloque 30):

| Tiempo usado | Cobro |
| --- | --- |
| 10 min | 2 Bs (por el mínimo) |
| 30 min | 2 Bs |
| 31 min | 4 Bs (redondea a 60) |
| 60 min | 4 Bs |
| 90 min | 6 Bs |
| 61 min | 6 Bs |

La tarifa se **congela al iniciar la sesión**. Si el dueño cambia el precio después,
las sesiones que ya están corriendo conservan el precio anterior y las nuevas usan el
nuevo. Así el historial y la caja no se descuadran.

### Prepago

En una sesión prepaga el cliente paga por adelantado (por ejemplo 60 minutos). Al
cumplirse el tiempo:

- El agente bloquea el equipo automáticamente, incluso si la central está desconectada.
- La central también finaliza la sesión de respaldo cada 10 segundos.
- Si el cliente siguió usando el equipo después del tiempo prepago, al detener la
  sesión se cobra el **extra**.
- Por defecto **no se devuelve** el tiempo prepago no usado. Es una decisión de
  negocio; puede cambiarse más adelante si se agrega una política de reembolso.

---

## 6. Caja y medios de pago

Medios disponibles: **efectivo**, **QR**, **tarjeta** y **otro**.

El efectivo esperado se calcula así:

```text
Efectivo esperado = fondo inicial
                  + ventas cobradas en efectivo
                  + ingresos de caja
                  - gastos
                  - retiros
```

El dinero cobrado por **QR, tarjeta u otro** se muestra en una columna separada y
**no se suma al efectivo esperado**, porque no está físicamente en el cajón. Al
cerrar el turno se comparan por separado. Esto evita el error clásico de mezclar
ventas digitales con el conteo de billetes.

Ejemplo: si en un turno cobras **Bs 20 de billar en efectivo** y **Bs 40 por QR**, el
resumen muestra **Bs 20 en efectivo**, **Bs 40 en QR / transferencia** y **Bs 60 de
total vendido**. Solo los Bs 20 entran al efectivo esperado del cajón.

Cada cobro registra un solo medio de pago. Si un cliente paga una parte en efectivo y
otra por QR, registra dos cobros separados (por ejemplo, una venta manual por cada
parte) para que la caja y el QR queden cuadrados.

En **Caja y turnos → Últimos 5 turnos** cada fila muestra el perfil y el monto que
generó ese turno. El dueño ve los últimos cinco turnos de todos los perfiles; cada
empleado ve solo los suyos, así que los totales de un turno nunca se mezclan con los
del siguiente.

### Historial del turno en PDF

En **Caja y turnos** hay un botón **Generar PDF** junto a **Abrir/Cerrar turno**, y
cada fila del historial tiene su botón **PDF**. Ya no genera el resumen: ahora crea el
**historial del turno** en A4, con el resumen breve, los productos dejados al abrir,
las sesiones (equipo, tipo, perfil, entrada y salida) y todas las ventas y movimientos
con su hora. Si hay muchas filas, el PDF sigue en páginas adicionales. Se guarda en la
carpeta **Descargas** del usuario, por ejemplo:

```text
Descargas/2026-11-19_Historial_Jose_7.pdf
```

No hace falta tener impresora: el programa solo genera el archivo. El dueño lo abre
y decide si lo imprime en su impresora, lo archiva o lo envía por WhatsApp. Si vuelves
a generar el mismo turno, se añade un sufijo (`_2`, `_3`, ...) para no sobrescribir el
anterior.

Más detalle y recomendaciones: [docs/RED-Y-QR.md](docs/RED-Y-QR.md).

---

## 7. Conectar una PC cliente

1. En la central, ir a **Ajustes → Red y agentes**.
2. Anotar una de las **direcciones IP** que aparecen (por ejemplo `192.168.1.10`),
   el **puerto** (por defecto `5080`) y la **clave de agentes** (8 caracteres,
   por ejemplo `K7M2-Q9MB`; se puede copiar con el botón **Copiar clave**).
3. Instalar/abrir **CyberCafe.Agent** en la PC cliente.
4. Escribir la IP, el puerto, el código del equipo (por ejemplo `PC-01`) y pegar la clave.
5. Guardar. La PC muestra la pantalla de bloqueo y aparece en el salón como conectada.

El código debe existir antes en la central (*Ajustes → Equipos*). La **IP es solo un
dato de referencia**: la conexión real la inicia el agente hacia la central, así que
no hay que configurar redirecciones de puertos en el router. Lo que sí conviene es
que la central tenga una **IP fija o reservada por MAC** para que los agentes siempre
la encuentren.

Si el nombre del equipo no aparece al instante, revisa que el firewall de Windows
permita TCP `5080` y que ambos estén en la misma red. Script listo:
`scripts\abrir-puerto-firewall.ps1`.

---

## 8. Funcionamiento sin internet o sin central

El sistema está diseñado para que un corte de internet **no detenga el negocio**:

- La red local sigue funcionando aunque no haya internet.
- Las sesiones ya iniciadas conservan su estado en el agente.
- Si la central se cae, el agente sigue descontando el tiempo prepago y bloquea el
  equipo al terminar.
- Al volver la conexión, el agente se reconecta solo y la central retoma el control.
- Al reiniciar la PC cliente, el agente arranca bloqueado y se vuelve a conectar.

Lo que **no** se puede hacer sin la central arriba: abrir sesiones nuevas, cobrar,
vender productos, extender tiempo o cerrar caja. Para eso la central debe estar
operativa. Si se necesita operación totalmente autónoma, el siguiente paso sería
agregar una cola local de eventos en el agente y sincronización diferida.

---

## 9. Mantenimiento y energía

Desde la ficha de una PC, **cualquier perfil de turno** (dueño o personal) puede usar
los botones de **Control del equipo**:

- **Mantenimiento:** libera la PC durante 30 minutos y oculta la ventana de bloqueo
  para poder usar Windows. (Si se hace desde el propio agente, sí pide la clave del dueño.)
- **Suspender PC:** suspende el equipo; despiértalo con el mouse o el teclado y el
  agente se vuelve a conectar.
- **Reiniciar PC / Apagar PC:** envía la orden al agente. En Windows se ejecuta con
  `shutdown`; la suspensión usa `powrprof.dll`; en Linux el agente solo muestra un aviso.

Al reiniciar, el agente **vuelve bloqueado** y se reconecta. El modo mantenimiento no
se restaura tras un reinicio, por diseño.

> **Limitación importante:** el bloqueo es una barrera de uso, no una jaula de
> seguridad. Un usuario con acceso físico puede salir con `Ctrl+Alt+Del` o el
> Administrador de tareas. Para un bloqueo duro hay que usar una cuenta restringida
> de Windows, Assigned Access o directivas de grupo. Esto se explica también en
> *Ajustes → Seguridad*.

---

## 10. Dónde se guardan los datos

| Dato | Windows | Linux |
| --- | --- | --- |
| Base de datos y logs de la central | `%ProgramData%\CyberCafe` | `~/.local/share/CyberCafe` |
| Configuración del agente | `%ProgramData%\CyberCafe\agent.json` | `~/.local/share/CyberCafe/agent.json` |
| Estado local del agente | `%ProgramData%\CyberCafe\agent.state.json` | `~/.local/share/CyberCafe/agent.state.json` |
| Imágenes de productos | `%ProgramData%\CyberCafe\images\products` | `~/.local/share/CyberCafe/images/products` |

Se puede cambiar la carpeta de datos con la variable de entorno:

```powershell
$env:CYBERCAFE_DATA_DIR = "D:\CyberCafeDatos"
```

Para el agente existe además `CYBERCAFE_AGENT_DATA_DIR`. La base es SQLite
(`cybercafe.db`); para respaldar, copia esa carpeta con la central cerrada.

---

## 11. Estructura del proyecto

```text
src/
  CyberCafe.Contracts/   DTOs compartidos entre central y agente
  CyberCafe.Domain/      Entidades, enums, cálculo de cobro y seguridad
  CyberCafe.Data/        EF Core + SQLite, semillas y rutas de datos
  CyberCafe.Server/      Lógica de negocio, SignalR, host Kestrel y trabajadores
  CyberCafe.Desktop/     Aplicación Avalonia de la central
  CyberCafe.Agent/       Aplicación Avalonia del equipo cliente
tests/
  CyberCafe.Tests/       Pruebas unitarias e integración SignalR real
docs/
  DISENO.md              Decisiones de arquitectura y modelo de datos
  RED-Y-QR.md            Red local, IPs, firewall y contabilidad del QR
scripts/
  abrir-puerto-firewall.ps1
  publicar.ps1
```

Arquitectura detallada: [docs/DISENO.md](docs/DISENO.md).

---

## 12. Pruebas

```bash
dotnet test tests/CyberCafe.Tests/CyberCafe.Tests.csproj
```

Cubren, entre otras cosas:

- Cobro por tiempo, mínimos, bloques, gracia y prepago con extra.
- Resumen de turno: efectivo esperado, QR separado, diferencias.
- Contraseñas PBKDF2.
- Semillas de base de datos y restricción de una sesión activa por equipo.
- Que un empleado no pueda cerrar la sesión de otro.
- Verificación de la clave del dueño sin desbloquear.
- Entrega de órdenes al agente.
- Aviso de fin de tiempo para billares/consolas y guardado del audio de la alarma.
- **Integración real:** host Kestrel + SignalR + cliente, registro, heartbeat,
  orden de inicio de sesión y desconexión.

---

## 13. Estado y siguientes pasos

Esta es la **versión 1.1.1 definitiva**, apta para uso en el local después de probarla en las PCs
reales. No se harán más cambios de esta entrega. Siguientes iteraciones naturales:

- Cuentas de clientes, tarjetas prepagas y crédito (“fiado”).
- Integración automática con una pasarela QR (hoy el QR se registra como medio de pago).
- Varias sucursales con una central por sucursal y consolidación de reportes.
- Exportación a Excel y arqueos por fecha (el PDF de cada turno ya está disponible).
- Impresión directa desde el programa, cuando se confirme el modelo de impresora.
- Bloqueo duro de Windows con cuenta restringida o Assigned Access.
- Autoarranque del agente y de la central al iniciar Windows.
- Cola local en el agente para operar sin central y sincronizar después.
