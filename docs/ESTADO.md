# Estado del proyecto · punto de reanudación

Última actualización: 2026-11-27 · Estado: **beta desplegable (`0.9.1-beta`)**

## Lo que ya está terminado

- Solución .NET 10 con proyectos `Contracts`, `Domain`, `Data`, `Server`, `Desktop`, `Agent` y pruebas.
- Central de escritorio Avalonia con:
  - Login por perfil y clave compartida del personal. La central recuerda el último
    perfil en `central.session.json` y lo restaura al reabrir, incluso después de
    cerrar con la X o desde la bandeja. «Cerrar sesión» sí borra el dato y vuelve a
    pedir clave; si otra persona va a usar la central, usa siempre **Cerrar sesión**.
    La pantalla de acceso ya no tiene texto descriptivo a la izquierda: solo el logo
    `Assets/logo.png` en grande sobre el degradado.
  - Turnos de caja con **Caja Inicial** (efectivo anotado al abrir), **caja chica**
    (efectivo cobrado en el turno) y venta de sesiones desglosada en PC, Billar y
    Consolas. El resumen quedó unido a «Turno actual»; en el panel lateral se muestra
    el historial del turno: sesiones con hora de entrada/salida, monto y perfil, y todas
    las ventas y movimientos con su hora. Ingresos, gastos, retiros y cierre con diferencia.
    Al abrir turno, el personal anota la Caja Inicial y las cantidades de productos
    que le dejaron (nombre fijo, solo cantidad editable, botón «Continuar»); el dueño
    abre directamente sin ese conteo. El conteo se guarda en la columna JSON
    `Shifts.InitialProductCounts` y se muestra en «Productos dejados al abrir».
    El texto del resumen es breve: Caja inicial, Ventas de internet (PC), Ventas juegos
    de mesa (billar + consolas), Ventas de otros servicios, Venta de productos y Total
    ventas; debajo, Ventas en efectivo, Ventas QR (registradas pero no sumadas) y Total
    VENTAS (sin QR). Las impresiones y cobros sueltos se registran como venta manual
    (`SaleKind.Manual`) desde el módulo **Otros servicios**, con concepto, monto y medio
    de pago; el concepto aparece en el historial del turno y en el de ese módulo.
    El botón **Generar PDF** (y el **PDF** de cada turno del historial) genera en A4 un
    **historial sencillo**: datos del turno con **hora de entrada y hora de salida**,
    resumen breve (caja inicial, ventas, efectivo, QR y total en caja), productos
    dejados al abrir y una sección **HISTORIAL DEL TURNO** con lo que pidieron o
    compraron, **en orden descendente** (más reciente primero). Ya no aparece la lista
    técnica de ingresos/gastos/retiros en ese historial. Los turnos cerrados cargan su
    historial con `GetShiftDetailAsync`.
    **Cerrar turno ya no exige terminar las sesiones:** las sesiones libres o prepagas
    activas se quedan vivas y, al abrir el siguiente turno, se traspasan a esa persona
    y a ese turno (`sesion-traspasada`). El cobro pendiente (total en libre, extra en
    prepago) se contabiliza en el turno que relevó; el prepago cobrado al inicio sigue
    en el turno anterior. El nombre de quien inició la sesión se conserva en `Notes`.
  - Módulos independientes de PCs, Billar y Consolas, con contadores y resumen propios.
    Las tarjetas usan color puro: verde `#33DE4F` (libre/sin uso) y celeste `#33D8DE`
    (en uso), con texto oscuro legible; sin conexión y mantenimiento conservan sus
    tonos apagados. El dueño puede añadir recursos con código sugerido y eliminarlos
    desde el mismo
    módulo; la baja conserva el historial desactivando el recurso cuando ya tiene
    sesiones.
    Cada módulo lleva su botón **Generar PDF**: genera un A4 con el historial **solo de
    ese módulo** dentro del turno abierto (sesiones de PC, de billar o de consolas;
    servicios sueltos en Otros servicios). Caja y turnos conserva su PDF del historial
    completo del turno.
  - **Otros servicios** como módulo propio debajo de Consolas: tabla con hora, concepto,
    detalle y monto de cada cobro suelto, total del turno, botón **+ Otro servicio** y
    su **Generar PDF**. Antes ese botón estaba en Caja y turnos; ahora solo está aquí.
  - Sesiones libres y prepagas, extensión y cobro. **Cancelar sesión** está disponible
    para todos los perfiles solo en sesiones libres y únicamente durante los primeros
    5 minutos: pasado ese tiempo el botón desaparece y la central rechaza el intento.
    Las sesiones prepago no se pueden cancelar.
  - **Productos y ventas** como tabla tipo Excel: **Detalle | Cantidad | Precio | Vendí…**.
    Hay **una casilla por unidad anotada**: si el dueño pone 5 galletas, la fila genera
    solo **5 casillas**. Cada casilla «Vendí» se marca con una **X** (= una unidad
    vendida) y se cobra al instante en efectivo; queda vacía si no se vendió. Tocar una
    X abre la ventana de motivo (ej. «estaba vencido»), anula esa venta concreta,
    devuelve el stock y deja constancia en el historial. Al vender la última unidad la
    fila muestra **«Agotado: producto»** en rojo y el aviso dice cuál se agotó. Los
    productos sin stock definido conservan 15 casillas y nunca marcan agotado. La
    columna **Total** suma cada fila y la fila final **Total-Ventas** suma todas las
    ventas del turno. **+ Nuevo producto** crea una fila abajo; el botón **⋮** abre
    categoría y stock. Sin imágenes ni botones Elegir/Quitar en este módulo, y Ajustes
    ya no tiene pestaña de productos.
  - Imagen por producto desde URL o archivo local, copiada a la carpeta de datos para
    que siga funcionando sin internet. La interfaz de Productos ya no muestra imágenes
    ni botones Elegir/Quitar; las fotos antiguas se conservan en la base.
  - Imagen del QR de cobro configurable en Ajustes → Pagos QR, visible en la ventana
    de sesión y en el punto de venta al elegir QR / transferencia.
  - Logo del negocio configurable en Ajustes → Marca, visible en la barra lateral y
    centrado y ampliado en la pantalla de bloqueo del agente, ahora
    sobre la imagen `Assets/fondobloq.jpg` a pantalla completa; si no hay logo se
    muestra el monograma CC. El recuadro del reloj se oculta cuando el equipo está
    bloqueado y vuelve a aparecer durante sesiones o mantenimiento.
  - Alarma de fin de tiempo para billares y consolas: aviso abajo a la derecha,
    sonido en bucle con botón **Detener alarma** y audio personalizable en
    Ajustes → Alarma. El aviso muestra el motivo si el audio no se pudo reproducir;
    WAV es recomendable porque no depende del codec MP3 de Windows.
  - Historial de Caja limitado a los últimos 5 turnos, con perfil y monto generado.
  - Historial del turno en PDF: botón **Generar PDF** en Caja y turnos y botón **PDF**
    en cada fila del historial. Genera un A4 con resumen breve, productos dejados al
    abrir, sesiones y ventas/movimientos, y lo guarda en **Descargas**
    (`yyyy-MM-dd_Historial_Nombre_Id.pdf`). Incluye paginación automática y funciona
    también con turnos cerrados. No requiere impresora ni drivers.
  - Gestión de perfiles en Ajustes → Perfiles: el dueño crea empleados y los elimina
    definitivamente (junto con su historial) tras confirmar en una ventana
    «¿Estás seguro?» con **Sí, eliminar** / **Cancelar**. También reactiva perfiles
    inactivos de bases anteriores. Nunca puede borrar el perfil de dueño ni uno con
    turno o sesión activos.
  - Foto o logo por perfil: clic en la tarjeta inferior izquierda revela **Editar**;
    cada empleado sube su propia imagen (archivo o URL) y la central guarda una copia.
    La foto se ve en acceso, Ajustes y barra lateral; el nombre y los perfiles ajenos
    solo los edita el dueño.
  - Perfiles Dueño, Luis, Andres y Willy; las bases existentes reconcilian Andres como
    activo y dejan a Victor inactivo sin borrar su historial.
  - Ajustes de tarifas, equipos, red, pagos QR, alarma, marca, perfiles y claves. En **Ajustes → Equipos** el
    alta es un formulario simple de nombre + tipo + tarifa (existente o nueva creada
    ahí mismo); la lista permite editar, activar y desactivar, y el equipo aparece en
    su módulo.
  - Confirmación antes de cerrar sesión para evitar salidas accidentales. En Windows y
    macOS la **X** del central oculta la ventana en la bandeja sin cortar turno, sesión
    ni SignalR; el menú del icono tiene **Abrir ventana** y **Salir del programa...**
    con confirmación. En Linux la X cierra normalmente porque la bandeja no es fiable.
  - Agente con icono de bandeja y miniventana de sesión: tiempo restante, hora de
    inicio, **cronómetro de tiempo transcurrido** (HH:MM:SS, también en el tooltip
    del icono) y monto (la central envía la tarifa congelada de la sesión). Durante
    la sesión la pantalla de bloqueo se oculta y vuelve al terminar.
  - Instalador Inno Setup (`scripts/instalar.iss`) con elección Servidor/Cliente,
    accesos directos, arranque automático y regla de firewall para la central.
- Agente Avalonia con pantalla de bloqueo, configuración por IP/puerto/código/clave,
  persistencia local, reconexión, mantenimiento y órdenes de suspensión, apagado y
  reinicio. El panel «Control del equipo» de cada PC puede usarlo cualquier perfil
  (dueño o personal); el alta/baja de equipos sigue siendo solo del dueño.
  La clave de agentes es corta (`XXXX-XXXX`, sin I/O/0/1) y se copia desde Ajustes > Red;
  las bases existentes migran a ese formato conservando la clave larga anterior como
  válida para no desconectar agentes ya configurados.
- Servidor SignalR embebido en la central (`0.0.0.0:5080`).
- Documentación:
  - `README.md`
  - `docs/DISENO.md`
  - `docs/RED-Y-QR.md`
- Scripts:
  - `scripts/abrir-puerto-firewall.ps1`
  - `scripts/publicar.ps1`
  - `scripts/instalar.iss` (Inno Setup, versión `0.9.1-beta`)
  - `scripts/compilar-instalador.ps1`

## Verificación actual

```bash
dotnet build CyberCafe.slnx
# 0 advertencias, 0 errores

dotnet test tests/CyberCafe.Tests/CyberCafe.Tests.csproj
# 78 pruebas correctas
```

Incluye una prueba de integración real que levanta Kestrel + SignalR y conecta un
cliente como si fuera un agente.

## Despliegue beta (0.9.1-beta)

Sí se puede desplegar ya como beta de uso interno. La condición es **probarlo antes en
las PCs reales**, porque aquí solo se puede verificar compilación, pruebas y el
servidor HTTP; la interfaz de Windows y la bandeja no se pueden validar en Linux.

### Instalador final

La entrega es un solo `CyberCafe-Setup.exe` (Inno Setup 6.7.4), compilado con
`-SelfContained`: **trae el runtime .NET 10 dentro**, así que no hay que instalar nada
más en ninguna PC. Generado el 2026-11-27 en
`/home/vanilors/Documentos/CyberCafe-Setup.exe` (116 MB) y también en
`instalador/CyberCafe-Setup.exe`. SHA256:
`0e2601095ad43705bc89ade2605db2cb6e15d600359413834260379ff55231cd`. Ya no se generan
ZIPs. Probado en modo silencioso con los componentes **Servidor** y **Cliente**: extrae
los `.exe`, crea los accesos y el arranque automático para todos los usuarios.

El instalador incluye, sin copias manuales:

- logo `Logo_Zona-Gamer.png`,
- fondo `fondobloq.jpg` de la pantalla de bloqueo,
- QR de cobro `Qr_cobro_Banco_Fie (2).png`,
- alarma `The Verve - Bitter Sweet Symphony [1lyu1KKwC74].mp3`.

`DefaultAssetSeeder` los copia una sola vez a la carpeta de datos y deja configurados
logo, QR y alarma en la instalación nueva. Si el dueño los cambia, no se sobrescriben.

En Windows, en la PC del dueño:

1. Ejecutar `CyberCafe-Setup.exe` eligiendo **Servidor**. Abre el puerto 5080, crea
   los accesos y arranca la central automáticamente.
2. Entrar con dueño `admin` (o personal `1234`) y revisar Ajustes → Marca, Perfiles y
   Pagos QR antes de abrir el primer turno. Cambia la clave del dueño.
3. En **Ajustes → Alarma** se puede probar y cambiar la canción incluida.

En cada PC cliente: ejecutar el mismo `CyberCafe-Setup.exe` eligiendo **Cliente**,
configurar IP de la central, puerto `5080`, código de PC y clave. Para que los clientes
no puedan instalar virus descargados, crear una cuenta **usuario estándar** y dejar la
contraseña de administrador solo al dueño: Windows pedirá esa clave al intentar
instalar algo. Pasos en [docs/PROTECCION_CLIENTES.md](PROTECCION_CLIENTES.md).

### Checklist antes de darlo por bueno

1. Probar la interfaz de escritorio en Windows de punta a punta:
   login → abrir turno → iniciar sesión → vender producto → cerrar sesión → cerrar turno.
2. Probar la central y un agente en dos PCs reales de la misma red.
3. Revisar el firewall con `scripts/abrir-puerto-firewall.ps1`.
4. Confirmar que la **X** oculta la central en la bandeja y que **Salir del programa...**
   cierra de verdad; comprobar que el icono de Zona Gamer aparece en la barra de tareas.
5. Generar un PDF en **Caja y turnos** y verificar que cae en `Descargas` y se imprime bien.
6. Confirmar que una instalación nueva arranca con logo, QR de Banco Fie y la canción
   Bitter Sweet Symphony; cambiar la canción en **Ajustes → Alarma** y verificar que se
   conserva. Si el MP3 no abre por codec, debe sonar el timbre de respaldo y avisar.
7. Confirmar que **Detener alarma** corta el sonido.
8. Crear la cuenta `Cliente` como **usuario estándar** y comprobar que un instalador
   descargado pide la clave de administrador del dueño.

### NO incluido en esta beta

- Impresión directa (solo PDF; el dueño lo imprime manualmente).
- Integración real con pasarela QR (el QR se registra como medio de pago).
- Bloqueo duro dentro de la app (no se interceptan instaladores); se recomienda usar
  cuenta estándar de Windows y UAC, explicado en `docs/PROTECCION_CLIENTES.md`.
- Cuentas de clientes, tarjetas prepagas y crédito (“fiado”).
- Cola local en el agente para operar sin central.
- Migraciones de EF Core (la base se crea y se ajusta sola al arrancar).

## Comandos para retomar

```bash
dotnet build CyberCafe.slnx
dotnet test tests/CyberCafe.Tests/CyberCafe.Tests.csproj
dotnet run --project src/CyberCafe.Desktop/CyberCafe.Desktop.csproj
dotnet run --project src/CyberCafe.Agent/CyberCafe.Agent.csproj
```

Credenciales iniciales: personal `1234`, dueño `admin`.
